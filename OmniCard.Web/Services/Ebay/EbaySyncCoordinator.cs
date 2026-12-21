using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection;
using OmniCard.Collection.Notifications;
using OmniCard.Collection.Sales.Ebay;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Games;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Helpers;

namespace OmniCard.Web.Services.Ebay;

/// <summary>What one sync pass did, per part (null = not run).</summary>
public sealed record EbaySyncReport(
    EbayImportResult? Orders, EbayFinanceResult? Finances, EbayEngagementResult? Engagement, int? TrackingPushed,
    int? DriftCount, IReadOnlyDictionary<string, string> Errors);

/// <summary>
/// Keeps OmniCard and eBay in step (issue #308). A background loop runs each part when it's due (orders every few
/// minutes, finances hourly, engagement every few hours, tracking with orders, drift daily) or as soon as something
/// <see cref="Nudge"/>s it (a webhook, an eBay order shipping here, Sync now). Runs never overlap (one gate), and every
/// write is idempotent by eBay's ids, so a webhook racing a poll changes nothing twice.
/// </summary>
public sealed class EbaySyncCoordinator(
    IEbayAuthService auth,
    IEbaySyncSettingsService settings,
    IEbayFulfillmentClient fulfillment,
    IEbayFinancesClient finances,
    IEbayEngagementClient engagement,
    IEbayNegotiationClient negotiation,
    EbayOrderImporter importer,
    IListingService listings,
    IEbayListingService ebayListings,
    OmniCard.Web.Services.Sales.SellableStockService stock,
    ICardService cards,
    IEnumerable<ICardGameService> gameServices,
    IDbContextFactory<OmniCardDbContext> factory,
    TimeProvider time,
    ILogger<EbaySyncCoordinator> logger) : BackgroundService, IEbaySyncTrigger
{
    /// <summary>How far back the very first order sync looks.</summary>
    public static readonly TimeSpan FirstSyncWindow = TimeSpan.FromDays(14);
    /// <summary>Each order poll re-reads this much before the last change it saw (clocks, slow writes).</summary>
    public static readonly TimeSpan OrderOverlap = TimeSpan.FromMinutes(10);
    /// <summary>Payout statuses keep changing for days: they're always re-read this far back.</summary>
    public static readonly TimeSpan PayoutWindow = TimeSpan.FromDays(30);
    public static readonly TimeSpan FirstFinanceWindow = TimeSpan.FromDays(90);
    public static readonly TimeSpan TransactionOverlap = TimeSpan.FromDays(3);
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);

    private readonly IReadOnlyDictionary<CardGame, ICardGameService> _games = gameServices.ToDictionary(g => g.Game);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0);
    private readonly ConcurrentQueue<string> _orderHints = new();
    private int _nudged;

    public void Nudge(EbaySyncParts parts, string? orderId = null)
    {
        if (!string.IsNullOrWhiteSpace(orderId) && _orderHints.Count < 500) _orderHints.Enqueue(orderId.Trim());
        Interlocked.Or(ref _nudged, (int)parts);
        if (_wake.CurrentCount == 0) _wake.Release();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let startup (migrations, catalogs) finish first.
        try { await Task.Delay(TimeSpan.FromSeconds(20), time, stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                PurgeDaily();
                var nudged = (EbaySyncParts)Interlocked.Exchange(ref _nudged, 0);
                var due = DueParts() | nudged;
                if (due != EbaySyncParts.None)
                    await RunAsync(due, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "eBay sync pass failed");
            }
            try { await _wake.WaitAsync(Tick, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    private DateTime _lastPurge = DateTime.MinValue;

    /// <summary>Once a day, connected or not: old in-app notifications go.</summary>
    private void PurgeDaily()
    {
        var now = time.GetUtcNow().UtcDateTime;
        if (now - _lastPurge < TimeSpan.FromDays(1)) return;
        _lastPurge = now;
        using var ctx = factory.CreateDbContext();
        var dropped = NotificationService.Purge(ctx, now);
        if (dropped > 0) logger.LogInformation("Dropped {Count} old notification(s)", dropped);
    }

    /// <summary>The parts whose time has come (none while disconnected or switched off).</summary>
    public EbaySyncParts DueParts()
    {
        var s = settings.Get();
        if (!s.Enabled || !auth.IsConnected) return EbaySyncParts.None;
        var state = settings.GetState();
        var now = time.GetUtcNow().UtcDateTime;
        var due = EbaySyncParts.None;
        if (state.LastOrderSyncAt is not DateTime o || now - o >= s.PollInterval) due |= EbaySyncParts.Orders | EbaySyncParts.Tracking;
        if (state.LastFinanceSyncAt is not DateTime f || now - f >= s.FinancesInterval) due |= EbaySyncParts.Finances;
        if (state.LastEngagementSyncAt is not DateTime e || now - e >= s.EngagementInterval) due |= EbaySyncParts.Engagement;
        if (s.DriftAlerts && (state.LastDriftCheckAt is not DateTime d || now - d >= TimeSpan.FromDays(1))) due |= EbaySyncParts.Drift;
        return due;
    }

    /// <summary>Runs <paramref name="parts"/> now (waiting for a run in progress). Nothing runs while disconnected.</summary>
    public async Task<EbaySyncReport> RunAsync(EbaySyncParts parts, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await RunLockedAsync(parts, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<EbaySyncReport> RunLockedAsync(EbaySyncParts parts, CancellationToken ct)
    {
        var errors = new Dictionary<string, string>();
        if (!auth.IsConnected)
            return new EbaySyncReport(null, null, null, null, null, new Dictionary<string, string> { ["connection"] = EbayApiNotConnected });
        CheckScopes();

        EbayImportResult? orders = null;
        EbayFinanceResult? money = null;
        EbayEngagementResult? activity = null;
        int? pushed = null, drift = null;

        if (parts.HasFlag(EbaySyncParts.Orders))
            orders = await Step("orders", errors, () => SyncOrdersAsync(ct));
        if (parts.HasFlag(EbaySyncParts.Finances))
            money = await Step("finances", errors, () => SyncFinancesAsync(ct));
        if (parts.HasFlag(EbaySyncParts.Tracking) && settings.Get().PushTracking)
            pushed = await Step("tracking", errors, () => PushTrackingAsync(null, ct));
        if (parts.HasFlag(EbaySyncParts.Engagement))
            activity = await Step("engagement", errors, () => SyncEngagementAsync(ct));
        if (parts.HasFlag(EbaySyncParts.Drift) && settings.Get().DriftAlerts)
            drift = await Step("drift", errors, () => Task.FromResult<int?>(CheckDrift()));

        return new EbaySyncReport(orders, money, activity, pushed, drift, errors);
    }

    private const string EbayApiNotConnected = "Connect to eBay first (Settings ▸ eBay).";

    /// <summary>Runs one part, recording its error (or clearing it) in the sync state and the log.</summary>
    private async Task<T?> Step<T>(string kind, Dictionary<string, string> errors, Func<Task<T?>> run)
    {
        try
        {
            var result = await run();
            settings.UpdateState(s => s.Errors.Remove(kind));
            return result;
        }
        catch (EbaySyncException ex)
        {
            errors[kind] = ex.Message;
            settings.UpdateState(s => s.Errors[kind] = ex.Message);
            Log(kind, false, ex.Message);
            return default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "eBay {Kind} sync failed", kind);
            var message = "Something went wrong; see the server log.";
            errors[kind] = message;
            settings.UpdateState(s => s.Errors[kind] = message);
            Log(kind, false, ex.Message);
            return default;
        }
    }

    private sealed class EbaySyncException(string message) : Exception(message);

    // ── Orders ──

    private async Task<EbayImportResult?> SyncOrdersAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var state = settings.GetState();
        var since = (state.OrdersModifiedThrough ?? now - FirstSyncWindow) - OrderOverlap;
        var page = await fulfillment.GetOrdersModifiedSinceAsync(since, ct);
        if (!page.Ok) throw new EbaySyncException(page.Error!);
        var snapshots = page.Value!.ToDictionary(o => o.OrderId);

        // Orders a notification named: getOrder also carries cancellation requests.
        var hinted = new HashSet<string>(StringComparer.Ordinal);
        while (_orderHints.TryDequeue(out var id)) hinted.Add(id);
        foreach (var id in hinted)
        {
            var one = await fulfillment.GetOrderAsync(id, ct);
            if (one.Ok && one.Value is { OrderId.Length: > 0 } order) snapshots[order.OrderId] = order;
        }

        var result = importer.Apply(snapshots.Values.OrderBy(o => o.CreationDate).ToList(), now);
        var newest = snapshots.Values.Select(o => (DateTime?)o.LastModifiedDate).Max();
        settings.UpdateState(s =>
        {
            s.LastOrderSyncAt = now;
            s.OrdersModifiedThrough = Max(s.OrdersModifiedThrough, newest) ?? now - OrderOverlap;
        });
        if (result.Created > 0 || result.Updated > 0 || result.Cancelled > 0)
            Log("orders", true, $"{snapshots.Count} read: {result.Created} new, {result.Updated} updated, {result.Cancelled} cancelled.");
        return result;
    }

    // ── Finances ──

    private async Task<EbayFinanceResult?> SyncFinancesAsync(CancellationToken ct)
    {
        if (!auth.HasScope(EbayScopes.Finances))
            throw new EbaySyncException("Connect to eBay again to let OmniCard read payouts (Settings ▸ eBay).");
        var now = time.GetUtcNow().UtcDateTime;
        var state = settings.GetState();
        var payoutsFrom = state.LastFinanceSyncAt is null ? now - FirstFinanceWindow : now - PayoutWindow;
        var txFrom = (state.TransactionsThrough ?? now - FirstFinanceWindow) - TransactionOverlap;

        var payouts = await finances.GetPayoutsAsync(payoutsFrom, ct);
        if (!payouts.Ok) throw new EbaySyncException(payouts.Error!);
        var txs = await finances.GetTransactionsAsync(txFrom, ct);
        if (!txs.Ok) throw new EbaySyncException(txs.Error!);
        var funds = await finances.GetFundsSummaryAsync(ct);

        EbayFinanceResult result;
        using (var ctx = factory.CreateDbContext())
            result = EbayFinanceLedger.Apply(ctx, payouts.Value!, txs.Value!, now);

        var newestTx = txs.Value!.Select(t => (DateTime?)t.TransactionDate).Max();
        settings.UpdateState(s =>
        {
            s.LastFinanceSyncAt = now;
            s.TransactionsThrough = Max(s.TransactionsThrough, newestTx) ?? now;
            if (funds.Ok) s.Funds = funds.Value;
        });
        if (result.NewPayouts > 0 || result.ChangedPayouts > 0 || result.NewTransactions > 0)
            Log("finances", true, $"{result.NewPayouts} new payouts, {result.ChangedPayouts} changed, {result.NewTransactions} new transactions.");
        return result;
    }

    // ── Engagement ──

    private async Task<EbayEngagementResult?> SyncEngagementAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var active = await engagement.GetActiveItemsAsync(ct);
        if (!active.Ok) throw new EbaySyncException(active.Error!);

        EbayEngagementResult result;
        List<string> itemIds;
        using (var ctx = factory.CreateDbContext())
        {
            result = EbayEngagementUpdater.ApplyActive(ctx, active.Value!, now);
            itemIds = ctx.EbayListings.AsNoTracking()
                .Where(e => e.Status == EbayListingStatus.Active && e.EbayItemId != "")
                .Select(e => e.EbayItemId).ToList();
        }
        // Copies eBay no longer offers are no longer listed here either.
        if (result.EndedLotIds.Count > 0)
            listings.Unlist(result.EndedLotIds);
        result = result with { Lowered = await LowerOversoldAsync(active.Value!) };

        string? trafficError = null;
        if (itemIds.Count > 0 && auth.HasScope(EbayScopes.Analytics))
        {
            var traffic = await engagement.GetTrafficAsync(itemIds, now.Date.AddDays(-EbayEngagement.WindowDays), now.Date, ct);
            if (traffic.Ok)
            {
                using var ctx = factory.CreateDbContext();
                EbayEngagementUpdater.ApplyTraffic(ctx, traffic.Value!, now);
            }
            else trafficError = traffic.Error;
        }
        if (itemIds.Count > 0)
        {
            var eligible = await negotiation.FindEligibleItemsAsync(ct);
            if (eligible.Ok)
            {
                using var ctx = factory.CreateDbContext();
                EbayEngagementUpdater.ApplyOfferEligibility(ctx, eligible.Value!);
            }
        }

        settings.UpdateState(s => s.LastEngagementSyncAt = now);
        if (trafficError is not null) throw new EbaySyncException($"Views: {trafficError}");
        return result;
    }

    /// <summary>Two-way delist backstop: a listing offering copies the lot no longer has is lowered to what's left, or
    /// ended when nothing is (see <see cref="EbayEngagementUpdater.Oversold"/>).</summary>
    private async Task<int> LowerOversoldAsync(IReadOnlyList<EbayActiveItem> active)
    {
        IReadOnlyList<EbayOversold> oversold;
        using (var ctx = factory.CreateDbContext())
            oversold = EbayEngagementUpdater.Oversold(ctx, active, stock.ReservedCopies(ctx));
        var lowered = 0;
        foreach (var o in oversold)
        {
            var error = o.Left > 0
                ? await ebayListings.SetQuantityAsync(o.LotId, o.Left)
                : await EndAsync(o.LotId);
            if (error is null)
            {
                lowered++;
                Log("delist", true, $"Lot {o.LotId}: eBay offered {o.OnEbay}, {o.Left} left");
            }
            else Log("delist", false, $"Lot {o.LotId}: {error}");
        }
        return lowered;

        async Task<string?> EndAsync(int lotId)
        {
            EbayListing? listing;
            using (var ctx = factory.CreateDbContext())
                listing = ctx.EbayListings.AsNoTracking().FirstOrDefault(e => e.LotId == lotId && e.Status == EbayListingStatus.Active);
            if (listing is null) return null;
            return await ebayListings.EndListingAsync(listing) ? null : "eBay would not end the listing.";
        }
    }

    // ── Tracking ──

    /// <summary>Sends tracking to eBay for shipped eBay orders it doesn't have yet (just <paramref name="orderId"/> when
    /// given, even one that failed before). Returns how many went.</summary>
    public async Task<int?> PushTrackingAsync(int? orderId, CancellationToken ct = default)
    {
        List<EbayTrackingCandidate> candidates;
        using (var ctx = factory.CreateDbContext())
            candidates = EbayTracking.Candidates(ctx, orderId, ignoreAttempts: orderId is not null);
        var pushed = 0;
        string? lastError = null;
        foreach (var c in candidates)
        {
            var result = await fulfillment.PushTrackingAsync(c.EbayOrderId, c.Lines, c.CarrierCode, c.TrackingNumber, c.ShippedAt, ct);
            using var ctx = factory.CreateDbContext();
            EbayTracking.Record(ctx, c, result.Error, time.GetUtcNow().UtcDateTime);
            if (result.Ok)
            {
                pushed++;
                Log("tracking", true, $"Tracking {c.TrackingNumber} ({c.CarrierCode}) sent for eBay order {c.EbayOrderId}.");
                continue;
            }
            lastError = result.Error;
            Log("tracking", false, $"eBay order {c.EbayOrderId}: {result.Error}");
            var attempts = ctx.EbayOrders.AsNoTracking().Where(r => r.Id == c.EbayOrderRowId).Select(r => r.TrackingPushAttempts).First();
            if (attempts == EbayTracking.MaxAttempts || orderId is not null)
            {
                var siteId = ctx.Orders.AsNoTracking().Where(o => o.Id == c.OrderId).Select(o => (int?)o.SiteId).FirstOrDefault();
                Notifier.Add(ctx, NotificationKinds.EbayTrackingFailed,
                    new { orderNumber = c.EbayOrderId, error = result.Error }, EbayOrderImporter.OrderLink(c.OrderId),
                    Permissions.SalesOrdersView, siteId, warning: true);
                ctx.SaveChanges();
            }
        }
        if (orderId is not null && lastError is not null) throw new EbaySyncException(lastError);
        return pushed;
    }

    // ── Price drift ──

    /// <summary>Counts live eBay listings priced more than the drift percentage away from market, and tells staff once
    /// a day when there are any. Returns the count.</summary>
    private int? CheckDrift()
    {
        var s = settings.Get();
        var drifting = DriftingLotIds(s.DriftAlertPercent);
        var now = time.GetUtcNow().UtcDateTime;
        if (drifting.Count > 0)
        {
            using var ctx = factory.CreateDbContext();
            Notifier.Add(ctx, NotificationKinds.EbayPriceDrift, new { count = drifting.Count, percent = s.DriftAlertPercent },
                $"/sales/listings?q={Uri.EscapeDataString($"channel:ebay drift:{s.DriftAlertPercent.ToString(System.Globalization.CultureInfo.InvariantCulture)}")}",
                Permissions.SalesListingsView, warning: true, at: now);
            ctx.SaveChanges();
        }
        settings.UpdateState(st => st.LastDriftCheckAt = now);
        return drifting.Count;
    }

    /// <summary>Lots of live eBay listings whose listed price is more than <paramref name="percent"/> % above or below
    /// their market price (lots without a market price never drift).</summary>
    public IReadOnlyList<int> DriftingLotIds(decimal percent)
    {
        using var ctx = factory.CreateDbContext();
        var listed = (from l in ctx.Listings.AsNoTracking()
                      where l.Channel == SalesChannel.Ebay && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked)
                      join e in ctx.EbayListings.AsNoTracking() on l.LotId equals e.LotId
                      where e.Status == EbayListingStatus.Active
                      select new { l.LotId, l.ListedPrice }).ToList();
        if (listed.Count == 0) return [];
        var lotIds = listed.Select(l => l.LotId).Distinct().ToList();
        var lotCards = CollectionQueryBuilder.BuildFilteredQuery(ctx, "", null, containerFilter: null, filterPreset: null, _games)
            .Where(c => lotIds.Contains(c.Id))
            .ToList();
        MarketPriceHydrator.Populate(cards, lotCards);
        var market = lotCards.ToDictionary(c => c.Id, c => c.MarketPrice);
        return listed.Where(l => EbayDrift.IsDrifting(l.ListedPrice, market.GetValueOrDefault(l.LotId), percent))
            .Select(l => l.LotId).Distinct().ToList();
    }

    // ── Helpers ──

    /// <summary>Tells admins once (per missing set) that eBay must be connected again for the new features.</summary>
    private void CheckScopes()
    {
        var missing = auth.MissingScopes;
        if (missing.Count == 0) return;
        var key = string.Join(" ", missing.Order());
        var state = settings.GetState();
        if (state.Errors.TryGetValue("scopes", out var noted) && noted == key) return;
        using (var ctx = factory.CreateDbContext())
        {
            Notifier.Add(ctx, NotificationKinds.EbayReconnect, new { count = missing.Count }, "/settings/ebay", Permissions.EbayManage, warning: true);
            ctx.SaveChanges();
        }
        settings.UpdateState(s => s.Errors["scopes"] = key);
    }

    private void Log(string kind, bool ok, string message, string? topic = null)
    {
        try
        {
            using var ctx = factory.CreateDbContext();
            ctx.EbaySyncLog.Add(new EbaySyncLogEntry
            {
                Kind = kind,
                Ok = ok,
                Topic = topic,
                Message = message.Length > EbaySyncLogEntry.MaxMessageLength ? message[..EbaySyncLogEntry.MaxMessageLength] : message,
                At = time.GetUtcNow().UtcDateTime,
            });
            // The log keeps a month.
            var cutoff = time.GetUtcNow().UtcDateTime.AddDays(-30);
            ctx.EbaySyncLog.Where(l => l.At < cutoff).ExecuteDelete();
            ctx.SaveChanges();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Writing the eBay sync log failed");
        }
    }

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;
}

/// <summary>When a listed price is "off market".</summary>
public static class EbayDrift
{
    /// <summary>Whether <paramref name="listed"/> is more than <paramref name="percent"/> % above or below
    /// <paramref name="market"/>. No market price (0) never drifts.</summary>
    public static bool IsDrifting(decimal listed, decimal market, decimal percent) =>
        market > 0 && percent > 0 && Math.Abs(listed - market) / market * 100m > percent;

    /// <summary>The listed price's distance from market as a fraction (+0.25 = 25 % above); null without a market price.</summary>
    public static decimal? Off(decimal listed, decimal market) => market > 0 ? (listed - market) / market : null;
}
