using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardNexus;
using OmniCard.Collection.Sales.CardNexus;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>What a sync did, and why it failed for the accounts it failed for.</summary>
public sealed record CardNexusSyncReport(CardNexusImportResult Orders, IReadOnlyList<string> Errors);

/// <summary>
/// Reads CardNexus sales into OmniCard. CardNexus itself is the source of truth: a webhook only names an order to read
/// (kept as a <see cref="CardNexusWebhookEvent"/> until that worked), so it doesn't matter in which order webhooks and
/// polls arrive. Runs never overlap.
/// </summary>
public sealed class CardNexusOrderSync(
    CardNexusApiClient api,
    CardNexusSettingsService settings,
    CardNexusOrderImporter importer,
    IDbContextFactory<OmniCardDbContext> factory,
    TimeProvider clock,
    ILogger<CardNexusOrderSync> logger,
    CardNexusExchange? exchange = null)
{
    /// <summary>Each poll reads this much again before the newest order it saw (clocks, slow writes).</summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromHours(1);
    /// <summary>How often an order that isn't waiting on the seller is asked about.</summary>
    public static readonly TimeSpan QuietInterval = TimeSpan.FromHours(6);
    /// <summary>An order's payout isn't waited for longer than this.</summary>
    private static readonly TimeSpan PayoutWait = TimeSpan.FromDays(120);
    /// <summary>Single orders read, and orders stamped, in one pass at most: CardNexus allows 60 calls a minute in all.</summary>
    private const int MaxSingleCalls = 20;
    public const int MaxEventAttempts = 8;
    public const int MaxStampAttempts = 5;
    /// <summary>How long finished webhook events are kept, to know a delivery that is sent again.</summary>
    private static readonly TimeSpan KeepEvents = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _gate = new(1, 1);
    /// <summary>Per connection: CardNexus asked not to be called before this.</summary>
    private readonly ConcurrentDictionary<int, DateTime> _notBefore = new();

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Works through the webhooks that came in and polls the accounts whose time has come.</summary>
    public async Task RunDueAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var accounts = settings.Active();
            await ProcessEventsAsync(accounts, ct);
            foreach (var account in accounts.Where(IsDue))
                await SyncAsync(account, ct);
            if (exchange is not null) await exchange.RunAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsDue(CardNexusSettings s) =>
        s.PollingIntervalMinutes > 0
        && (s.LastOrderSyncAt is not DateTime last || Now - last >= TimeSpan.FromMinutes(s.PollingIntervalMinutes))
        && Now >= _notBefore.GetValueOrDefault(s.Id);

    /// <summary>Syncs the active accounts <paramref name="which"/> picks, due or not. Null when there are none.</summary>
    public async Task<CardNexusSyncReport?> SyncNowAsync(Func<CardNexusSettings, bool> which, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var accounts = settings.Active().Where(which).ToList();
            if (accounts.Count == 0) return null;
            var result = CardNexusImportResult.Empty;
            var errors = new List<string>();
            foreach (var account in accounts)
            {
                var (orders, error) = await SyncAsync(account, ct);
                result += orders;
                if (error is not null) errors.Add(error);
            }
            if (exchange is not null) await exchange.RunAsync(ct);
            return new CardNexusSyncReport(result, errors);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Reads one order again. Throws <see cref="CardNexusSettingsException"/> or <see cref="CardNexusApiException"/>.</summary>
    public async Task RefreshAsync(CardNexusOrder order, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            importer.Apply([await api.GetSaleAsync(KeyFor(order), order.OrderNumber, ct)], order.AccountSiteId, Now);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The API key of the account <paramref name="order"/> came from. Throws <see cref="CardNexusSettingsException"/>
    /// when it isn't connected and turned on.</summary>
    public string KeyFor(CardNexusOrder order)
    {
        var account = settings.Active().FirstOrDefault(s => s.SiteId == order.AccountSiteId)
            ?? throw new CardNexusSettingsException("The CardNexus account this order came from isn't connected any more.");
        return settings.ApiKey(account) ?? throw new CardNexusSettingsException(KeyUnreadable);
    }

    /// <summary>Takes in a sale CardNexus answered a change with.</summary>
    public async Task ApplyAsync(CardNexusSale sale, int? accountSiteId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            importer.Apply([sale], accountSiteId, Now);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Runs <paramref name="work"/> while no order can come in, so that free copies and the listings' last synced
    /// quantities are read as they belong together.</summary>
    public async Task<T> ExclusiveAsync<T>(Func<T> work, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return work();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Reads the account's orders and, when that worked, runs <paramref name="work"/> before any other order can
    /// come in: what CardNexus then says it has can be compared with OmniCard's stock. Returns why it didn't work.</summary>
    public async Task<string?> SyncThenAsync(CardNexusSettings account, Func<Task> work, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            // The sync before this one may have changed how far the orders were read.
            var current = settings.Active().FirstOrDefault(a => a.Id == account.Id);
            if (current is null) return "Not connected any more.";
            var (_, error) = await SyncAsync(current, ct);
            if (error is null) await work();
            return error;
        }
        finally
        {
            _gate.Release();
        }
    }

    internal const string KeyUnreadable = "The saved API key can't be read any more. Enter it again (Administration ▸ CardNexus).";

    // ── One account ──

    private async Task<(CardNexusImportResult Orders, string? Error)> SyncAsync(CardNexusSettings account, CancellationToken ct)
    {
        var now = Now;
        var result = CardNexusImportResult.Empty;
        string? error = null;
        try
        {
            var key = settings.ApiKey(account) ?? throw new CardNexusSettingsException(KeyUnreadable);
            result += await ReadListsAsync(account, key, now, ct);
            result += await ReadOpenOrdersAsync(account, key, now, ct);
            error = await StampAsync(account, key, ct);
        }
        catch (CardNexusApiException ex)
        {
            error = CardNexusSettingsService.Describe(ex);
            if (ex.RetryAfter is { } wait) _notBefore[account.Id] = now + wait;
        }
        catch (CardNexusSettingsException ex)
        {
            error = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The CardNexus order sync failed");
            error = "Something went wrong; see the server log.";
        }
        Update(account, s => s.SetProperty(x => x.LastOrderSyncAt, now).SetProperty(x => x.LastOrderSyncError, Cut(error)));
        if (result.Created > 0 || result.Cancelled > 0)
            logger.LogInformation("CardNexus sync: {Created} new, {Updated} updated, {Cancelled} cancelled", result.Created, result.Updated, result.Cancelled);
        return (result, error);
    }

    /// <summary>The sales waiting on the seller, whatever their age, and every sale placed since the last sync (one that was
    /// shipped on CardNexus at once would be in no other list).</summary>
    private async Task<CardNexusImportResult> ReadListsAsync(CardNexusSettings account, string key, DateTime now, CancellationToken ct)
    {
        var sales = (await api.GetSalesAsync(key, needsAction: true, ct: ct)).ToDictionary(s => s.OrderNumber);
        if (account.OrdersPlacedThrough is DateTime through)
            foreach (var sale in await api.GetSalesAsync(key, placedFrom: through - Overlap, ct: ct))
                sales[sale.OrderNumber] = sale;

        var result = importer.Apply(Wanted(sales.Values, account), account.SiteId, now);
        // One that couldn't be saved may only be in the "placed since" list: don't move past it.
        if (result.Failed.Count == 0)
        {
            var newest = sales.Values.Select(s => s.PlacedAt).Append(account.OrdersPlacedThrough ?? now).Max();
            Update(account, s => s.SetProperty(x => x.OrdersPlacedThrough, newest));
        }
        return result;
    }

    /// <summary>
    /// Leaves out the sales that are none of OmniCard's business: one it doesn't have, that shipped before the account was
    /// connected (its copies left the stock some other way), and one that isn't paid yet.
    /// </summary>
    private List<CardNexusSale> Wanted(IReadOnlyCollection<CardNexusSale> sales, CardNexusSettings account)
    {
        using var ctx = factory.CreateDbContext();
        var numbers = sales.Select(s => s.OrderNumber).ToList();
        var known = ctx.CardNexusOrders.AsNoTracking().Where(o => numbers.Contains(o.OrderNumber)).Select(o => o.OrderNumber).ToHashSet();
        return sales.Where(s => s.Status != CardNexusSaleStatus.PendingPayment
            && (known.Contains(s.OrderNumber) || CardNexusSaleStatus.IsToShip(s.Status)
                || (account.OrdersPlacedThrough is DateTime through && s.PlacedAt >= through - Overlap))).ToList();
    }

    /// <summary>The orders the lists didn't have that may have changed: CardNexus can't be asked what changed. Ones that
    /// were waiting on the seller just stopped doing so; the others are looked at now and then. Also gets the details of
    /// cancellations, which the lists leave out.</summary>
    private async Task<CardNexusImportResult> ReadOpenOrdersAsync(CardNexusSettings account, string key, DateTime now, CancellationToken ct)
    {
        List<string> numbers;
        using (var ctx = factory.CreateDbContext())
        {
            var quiet = now - QuietInterval;
            var unpaidSince = now - PayoutWait;
            numbers = ctx.CardNexusOrders.AsNoTracking()
                .Where(o => o.AccountSiteId == account.SiteId && o.MissingSince == null
                    && ((CardNexusSaleStatus.NeedsAction.Contains(o.Status) && o.LastSyncedAt < now)
                        || (CardNexusSaleStatus.Open.Contains(o.Status) && o.LastSyncedAt < quiet)
                        || (o.Status == CardNexusSaleStatus.Completed && o.PaidOutAt == null && o.PlacedAt > unpaidSince && o.LastSyncedAt < quiet)
                        || (o.CancelReason == null && o.PlacedAt > unpaidSince && (o.Status == CardNexusSaleStatus.CancellationRequested || o.Status.StartsWith("cancelled"))
                            && (o.LastSyncedAt == now || o.LastSyncedAt < quiet))))
                .OrderBy(o => o.LastSyncedAt).ThenBy(o => o.Id).Select(o => o.OrderNumber).Take(MaxSingleCalls).ToList();
        }
        var result = CardNexusImportResult.Empty;
        foreach (var number in numbers)
        {
            if (await FindAsync(key, number, ct) is { } sale)
                result += importer.Apply([sale], account.SiteId, now);
            else
            {
                using var ctx = factory.CreateDbContext();
                ctx.CardNexusOrders.Where(o => o.OrderNumber == number).ExecuteUpdate(s => s.SetProperty(o => o.MissingSince, now));
            }
        }
        return result;
    }

    /// <summary>The sale, or null when this account has none by that number.</summary>
    private async Task<CardNexusSale?> FindAsync(string key, string orderNumber, CancellationToken ct)
    {
        try
        {
            return await api.GetSaleAsync(key, orderNumber, ct);
        }
        catch (CardNexusApiException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>Writes OmniCard's order id onto the sales that don't carry it yet. Returns what CardNexus said when the key
    /// may not do it; the orders themselves are in by then.</summary>
    private async Task<string?> StampAsync(CardNexusSettings account, string key, CancellationToken ct)
    {
        using var ctx = factory.CreateDbContext();
        var rows = ctx.CardNexusOrders
            .Where(o => o.AccountSiteId == account.SiteId && o.OrderId != null && o.StampedAt == null && o.MissingSince == null
                        && o.StampAttempts < MaxStampAttempts)
            .OrderBy(o => o.StampAttempts).ThenBy(o => o.Id).Take(MaxSingleCalls).ToList();
        foreach (var row in rows)
        {
            try
            {
                await api.SetSaleMetadataAsync(key, row.OrderNumber, new Dictionary<string, string>
                {
                    ["internal_order_ref"] = row.OrderId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["fulfillment_stage"] = "synced",
                }, ct);
                row.StampedAt = Now;
                row.StampError = null;
            }
            // Not this order's fault: tried again at the next sync, without counting.
            catch (CardNexusApiException ex) when (ex.Status == HttpStatusCode.Forbidden)
            {
                return CardNexusSettingsService.Describe(ex);
            }
            catch (CardNexusApiException ex) when (ex.Status is { } status && (int)status < 500 && status != HttpStatusCode.TooManyRequests && status != HttpStatusCode.Unauthorized)
            {
                row.StampAttempts++;
                row.StampError = Cut(CardNexusSettingsService.Describe(ex));
            }
            ctx.SaveChanges();
        }
        return null;
    }

    /// <summary>Changes the connection's sync state, unless its key was replaced meanwhile (maybe by another account's).</summary>
    private void Update(CardNexusSettings account, Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<CardNexusSettings>> set)
    {
        using var ctx = factory.CreateDbContext();
        ctx.CardNexusSettings.Where(s => s.Id == account.Id && s.EncryptedApiKey == account.EncryptedApiKey).ExecuteUpdate(set);
    }

    // ── Webhooks ──

    /// <summary>Keeps a verified webhook for the next run. False when it isn't one to act on: another kind of event, the
    /// account's own purchases (<c>recipientRole</c> buyer), or a delivery already taken.</summary>
    public bool Accept(CardNexusSettings account, JsonElement payload)
    {
        Update(account, s => s.SetProperty(x => x.LastWebhookAt, Now));
        var type = Text(payload, "type");
        // Stock CardNexus changed because of an order: the order is what OmniCard acts on. Every other reason (edit, import,
        // listing) is either OmniCard's own change coming back or one the reconciliation puts right; reacting to it would loop.
        if (type == "inventory.quantity.changed")
            return payload.TryGetProperty("data", out var change) && Text(change, "reason") is "order" or "order_cancelled"
                && Keep(account, type, Text(payload, "eventId"), AnyOrder);
        if (type is not ("order.created" or "order.status.changed" or "order.ship_by.changed")) return false;
        if (Text(payload, "recipientRole") != "seller") return false;
        var eventId = Text(payload, "eventId");
        var orderNumber = payload.TryGetProperty("data", out var data) ? Text(data, "orderNumber") : null;
        if (eventId is not { Length: > 0 and <= CardNexusWebhookEvent.MaxIdLength } || orderNumber is not { Length: > 0 and <= 64 })
        {
            logger.LogWarning("A CardNexus {Type} webhook names no order or event OmniCard can use", type);
            return false;
        }
        return Keep(account, type, eventId, orderNumber);
    }

    /// <summary>The order number of an event that doesn't say which order it is about.</summary>
    private const string AnyOrder = "";

    private bool Keep(CardNexusSettings account, string type, string? eventId, string orderNumber)
    {
        if (!account.IsEnabled || eventId is not { Length: > 0 and <= CardNexusWebhookEvent.MaxIdLength }) return false;

        using var ctx = factory.CreateDbContext();
        if (ctx.CardNexusWebhookEvents.Any(e => e.EventId == eventId)) return false;
        ctx.CardNexusWebhookEvents.Add(new CardNexusWebhookEvent
        {
            EventId = eventId, Type = type, SettingsId = account.Id, OrderNumber = orderNumber, ReceivedAt = Now,
        });
        try
        {
            ctx.SaveChanges();
            return true;
        }
        catch (DbUpdateException)
        {
            // The same delivery twice at once: the other one has it. Anything else is a failure CardNexus should retry.
            using var again = factory.CreateDbContext();
            if (again.CardNexusWebhookEvents.Any(e => e.EventId == eventId)) return false;
            throw;
        }
    }

    public static bool IsImportCompleted(JsonElement payload) => Text(payload, "type") == "inventory.import.completed";

    private async Task ProcessEventsAsync(IReadOnlyList<CardNexusSettings> accounts, CancellationToken ct)
    {
        var now = Now;
        using var ctx = factory.CreateDbContext();
        var cutoff = now - KeepEvents;
        ctx.CardNexusWebhookEvents.Where(e => e.ReceivedAt < cutoff).ExecuteDelete();
        var pending = ctx.CardNexusWebhookEvents
            .Where(e => e.ProcessedAt == null && (e.NextAttemptAt == null || e.NextAttemptAt <= now))
            .OrderBy(e => e.Id).Take(200).ToList();

        // Several events about one order are one read of it.
        foreach (var events in pending.GroupBy(e => (e.SettingsId, e.OrderNumber)).Take(MaxSingleCalls))
        {
            var account = accounts.FirstOrDefault(a => a.Id == events.Key.SettingsId);
            var error = account is null ? "Not connected any more."
                : events.Key.OrderNumber == AnyOrder ? (await SyncAsync(account, ct)).Error
                : await ReadForEventAsync(account, events.Key.OrderNumber, now, ct);
            foreach (var e in events)
            {
                e.Attempts++;
                e.Error = Cut(error);
                if (error is null || account is null || e.Attempts >= MaxEventAttempts) e.ProcessedAt = now;
                else e.NextAttemptAt = now + TimeSpan.FromSeconds(30 * Math.Pow(2, e.Attempts - 1));
            }
            ctx.SaveChanges();
        }
    }

    /// <summary>Reads the order a webhook named. Returns why it didn't work.</summary>
    private async Task<string?> ReadForEventAsync(CardNexusSettings account, string orderNumber, DateTime now, CancellationToken ct)
    {
        try
        {
            if (settings.ApiKey(account) is not { } key) return KeyUnreadable;
            var sale = await api.GetSaleAsync(key, orderNumber, ct);
            var result = importer.Apply(Wanted([sale], account), account.SiteId, now);
            if (result.Failed.Count > 0) return "The order couldn't be saved.";
            await StampAsync(account, key, ct);
            return null;
        }
        catch (CardNexusApiException ex)
        {
            return CardNexusSettingsService.Describe(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reading CardNexus order {OrderNumber} for a webhook failed", orderNumber);
            return ex.Message;
        }
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Cut(string? s) => s is { Length: > CardNexusSettings.MaxErrorLength } ? s[..CardNexusSettings.MaxErrorLength] : s;
}
