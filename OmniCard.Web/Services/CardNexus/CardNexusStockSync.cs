using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardNexus;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Helpers;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>A row CardNexus refused in a reconciliation.</summary>
public sealed record CardNexusJobRowError(int? LotId, string Code, string? Message);

/// <summary>
/// Keeps the store's CardNexus lines (<see cref="CardNexusListing"/>) equal to the copies free to sell. It never reacts to a
/// single sale: each run compares every listed lot's free copies with what CardNexus has as far as OmniCard knows, and sends
/// the difference as an adjustment. So whatever takes copies away needs no hook here, and a sale made on CardNexus, which
/// lowers both sides in one transaction (<c>CardNexusOrderImporter</c>), sends nothing back.
///
/// A call is written down (<see cref="CardNexusPush"/>) before it is made and repeated with the same key until its outcome is
/// known. When that can't be found out the lines are read again (<see cref="CardNexusListing.NeedsCheck"/>).
/// </summary>
public sealed class CardNexusStockSync(
    CardNexusApiClient api,
    CardNexusSettingsService settings,
    CardNexusOrderSync orders,
    SellableStockService stock,
    CounterSettingsService counter,
    IEnumerable<ICardGameService> games,
    CardNexusStockSignal signal,
    CardNexusExchange exchange,
    IDbContextFactory<OmniCardDbContext> factory,
    TimeProvider clock,
    ILogger<CardNexusStockSync> logger)
{
    /// <summary>Calls planned in one run at most: CardNexus allows 60 a minute in all.</summary>
    private const int MaxCalls = 10;
    /// <summary>Lines read one by one; with more of them the whole list is read.</summary>
    private const int MaxSingleReads = 5;
    /// <summary>TCGplayer ids looked up in one call.</summary>
    private const int MaxLookups = 200;
    /// <summary>How long copies that vanished from a line aren't offered again, waiting for their order.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromHours(24);
    /// <summary>CardNexus remembers an idempotency key for 24 hours.</summary>
    private static readonly TimeSpan PushLife = TimeSpan.FromHours(23);
    private static readonly TimeSpan PriceInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan JobLife = TimeSpan.FromHours(6);
    /// <summary>The nightly reconciliation starts in these hours of the server's day.</summary>
    private const int NightFrom = 3, NightTo = 6;
    private const int KeepJobs = 50;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<int, DateTime> _notBefore = new();
    private readonly Dictionary<int, DateTime> _pricedAt = [];
    /// <summary>Lines (by <c>customId</c>) whose call was refused as a whole together with others: sent on their own.</summary>
    private readonly HashSet<string> _alone = [];

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Brings every account up to date. True when there is more to do soon.</summary>
    public async Task<bool> RunAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var accounts = settings.Active();
            if (accounts.Count == 0) return false;
            if (signal.TakePricesChanged()) _pricedAt.Clear();
            Assign(accounts);
            var more = false;
            foreach (var account in accounts)
                if (Now >= _notBefore.GetValueOrDefault(account.Id))
                    more |= await RunAccountAsync(account, accounts, ct);
            return more;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Tries again at the next run whatever was put off.</summary>
    public void RetryNow(IReadOnlyCollection<int>? lotIds = null)
    {
        using (var ctx = factory.CreateDbContext())
        {
            var rows = ctx.CardNexusListings.AsQueryable();
            if (lotIds is not null)
            {
                var ids = lotIds.Distinct().ToList();
                rows = rows.Where(l => ids.Contains(l.LotId));
            }
            rows.ExecuteUpdate(s => s.SetProperty(l => l.NextAttemptAt, (DateTime?)null).SetProperty(l => l.SettleUntil, (DateTime?)null));
        }
        _notBefore.Clear();
        signal.Wake();
    }

    /// <summary>The account the copies of a site are sold through: the site's own, else the store's.</summary>
    public static CardNexusSettings? AccountOf(IReadOnlyList<CardNexusSettings> active, int siteId) =>
        active.FirstOrDefault(a => a.SiteId == siteId) ?? active.FirstOrDefault(a => a.SiteId is null);

    // ── One account ──

    /// <summary>The account can't be worked with now; the message is shown with it.</summary>
    private sealed class BlockedException(string message, TimeSpan wait) : Exception(message)
    {
        public TimeSpan Wait { get; } = wait;
    }

    private async Task<bool> RunAccountAsync(CardNexusSettings account, IReadOnlyList<CardNexusSettings> accounts, CancellationToken ct)
    {
        string? error = null;
        var more = false;
        try
        {
            var key = settings.ApiKey(account) ?? throw new BlockedException(CardNexusOrderSync.KeyUnreadable, TimeSpan.FromMinutes(5));
            if (OpenJob(account.Id) is { RowsJson: not null } running)
            {
                // Stock is locked there while it runs.
                if (!await PollJobAsync(account, key, running, ct)) return true;
            }
            await FlushAsync(account, key, ct);
            if (HasWork(account))
            {
                account = await WithCurrencyAsync(account, ct);
                var settled = await CheckAsync(account, key, ct);
                AddNightly(account);
                if (OpenJob(account.Id) is { } job)
                    more = await StartJobAsync(account, accounts, key, job, settled, ct);
                else
                {
                    more = !settled | await MapAsync(account, accounts, key, forFile: false, ct);
                    await RefreshPricesAsync(account, ct);
                    more |= await PlanAsync(account, accounts, ct);
                    await FlushAsync(account, key, ct);
                }
            }
        }
        catch (BlockedException ex)
        {
            error = ex.Message;
            _notBefore[account.Id] = Now + ex.Wait;
        }
        catch (CardNexusApiException ex)
        {
            error = CardNexusSettingsService.Describe(ex);
            _notBefore[account.Id] = Now + WaitAfter(ex);
        }
        catch (CardNexusSettingsException ex)
        {
            error = ex.Message;
            _notBefore[account.Id] = Now + TimeSpan.FromMinutes(1);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The CardNexus stock sync failed");
            error = "Something went wrong; see the server log.";
            _notBefore[account.Id] = Now + TimeSpan.FromMinutes(1);
        }
        using var ctx = factory.CreateDbContext();
        ctx.CardNexusSettings.Where(s => s.Id == account.Id && s.EncryptedApiKey == account.EncryptedApiKey)
            .ExecuteUpdate(s => s.SetProperty(x => x.LastStockSyncAt, x => error == null ? Now : x.LastStockSyncAt)
                .SetProperty(x => x.LastStockSyncError, Cut(error, CardNexusSettings.MaxErrorLength)));
        return more && error is null;
    }

    private static TimeSpan WaitAfter(CardNexusApiException ex) => ex.RetryAfter
        ?? (IsAccountRefusal(ex) ? TimeSpan.FromMinutes(5) : TimeSpan.FromMinutes(1));

    private static bool IsAccountRefusal(CardNexusApiException ex) =>
        ex.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden && ex.Code != UnreleasedSealed;

    private const string UnreleasedSealed = "UNRELEASED_SEALED_PRO_ONLY";
    private const string CurrencyMismatch = "CURRENCY_MISMATCH";

    private bool HasWork(CardNexusSettings account)
    {
        using var ctx = factory.CreateDbContext();
        return ctx.CardNexusListings.Any(l => l.SettingsId == account.Id) || OpenJob(account.Id) is not null;
    }

    /// <summary>Prices are in the seller's currency, which only a connection test tells.</summary>
    private async Task<CardNexusSettings> WithCurrencyAsync(CardNexusSettings account, CancellationToken ct)
    {
        if (account.SellerCurrency is not null) return account;
        var tested = await settings.TestAsync(account.SiteId, ct);
        if (tested.SellerCurrency is not null) return tested;
        throw new BlockedException(tested.LastTestError ?? "The CardNexus account can't sell yet. Finish setting up selling on CardNexus.", TimeSpan.FromMinutes(5));
    }

    // ── What there is ──

    private sealed record Item(CardNexusListing Row, InventoryLot? Lot, Product? Product, int SiteId)
    {
        public string? Identity { get; } = Lot is null ? null : CardNexusStockMapping.Identity(Lot, Product!);
    }

    /// <remarks>Without AsNoTracking on the joined tables: that would untrack the rows too.</remarks>
    private static List<Item> Load(OmniCardDbContext ctx, IQueryable<CardNexusListing> rows) =>
        (from row in rows
         join lot in ctx.Lots on row.LotId equals lot.Id into lots
         from lot in lots.DefaultIfEmpty()
         join product in ctx.Products on lot.ProductId equals product.Id into products
         from product in products.DefaultIfEmpty()
         join place in ctx.StorageContainers on lot.LocationId equals (int?)place.Id into places
         from place in places.DefaultIfEmpty()
         orderby row.Id
         select new { row, lot, product, SiteId = (int?)place.SiteId })
        .AsEnumerable().Select(x => new Item(x.row, x.lot, x.product, x.SiteId ?? Site.DefaultSiteId)).ToList();

    private static int Free(Item item, Dictionary<int, int> reserved) =>
        item.Lot is not { IsMissing: false, IsTraded: false } lot ? 0 : Math.Max(0, lot.Quantity - reserved.GetValueOrDefault(lot.Id));

    /// <summary>Gives the rows that are on no account the one their site sells through.</summary>
    private void Assign(IReadOnlyList<CardNexusSettings> accounts)
    {
        using var ctx = factory.CreateDbContext();
        foreach (var item in Load(ctx, ctx.CardNexusListings.Where(l => l.SettingsId == null)))
        {
            if (item.Lot is null || !item.Row.IsListed) ctx.CardNexusListings.Remove(item.Row);
            else if (AccountOf(accounts, item.SiteId) is { } account)
            {
                item.Row.SettingsId = account.Id;
                // It may have been there before.
                item.Row.NeedsCheck = true;
            }
        }
        ctx.SaveChanges();
    }

    // ── Reading lines ──

    /// <summary>
    /// Reads the lines whose state isn't known. A sale made while they are read could be counted twice, so each is read
    /// before and after the orders: only one that didn't change in between counts. False when some are still open.
    /// </summary>
    private async Task<bool> CheckAsync(CardNexusSettings account, string key, CancellationToken ct)
    {
        for (var round = 0; round < 3; round++)
        {
            List<string> ids;
            using (var ctx = factory.CreateDbContext())
                ids = ctx.CardNexusListings.Where(l => l.SettingsId == account.Id && l.NeedsCheck).Select(l => l.CustomId).ToList();
            if (ids.Count == 0) return true;

            var before = await ReadLinesAsync(key, ids, ct);
            var error = await orders.SyncThenAsync(account, async () =>
            {
                var after = await ReadLinesAsync(key, ids, ct);
                using var ctx = factory.CreateDbContext();
                foreach (var item in Load(ctx, ctx.CardNexusListings.Where(l => l.SettingsId == account.Id && l.NeedsCheck)))
                {
                    if (!ids.Contains(item.Row.CustomId)) continue;
                    var line = after.GetValueOrDefault(item.Row.CustomId);
                    var earlier = before.GetValueOrDefault(item.Row.CustomId);
                    if (line?.Id == earlier?.Id && line?.Quantity == earlier?.Quantity) Adopt(item, line);
                }
                ctx.SaveChanges();
            }, ct);
            if (error is not null) throw new BlockedException(error, TimeSpan.FromMinutes(1));
        }
        using var left = factory.CreateDbContext();
        return !left.CardNexusListings.Any(l => l.SettingsId == account.Id && l.NeedsCheck);
    }

    private void Adopt(Item item, CardNexusLine? line)
    {
        var row = item.Row;
        var quantity = line?.Quantity ?? 0;
        if (quantity < row.LastSyncedQuantity) row.SettleUntil = Now + SettleTime;
        row.LastSyncedQuantity = quantity;
        row.NeedsCheck = false;
        row.InventoryLineId = line?.Id;
        row.ListedPrice = line?.Listing?.Price.Amount;
        row.ListedCurrency = line?.Listing?.Price.Currency;
        if (line is null)
        {
            row.Identity = null;
            return;
        }
        // Same customId, same copies: what the line says it is wins over OmniCard's idea of it.
        row.Identity ??= item.Identity;
        row.CardNexusProductId = line.ProductId ?? row.CardNexusProductId;
        row.Finish = line.Finish ?? row.Finish;
        row.Language = line.Language ?? row.Language;
    }

    private async Task<Dictionary<string, CardNexusLine>> ReadLinesAsync(string key, IReadOnlyCollection<string> customIds, CancellationToken ct)
    {
        var lines = new List<CardNexusLine>();
        if (customIds.Count > MaxSingleReads) lines.AddRange(await api.GetLinesAsync(key, ct: ct));
        else
            foreach (var id in customIds)
                lines.AddRange(await api.GetLinesAsync(key, id, ct));
        return lines.Where(l => l.CustomId is not null).GroupBy(l => l.CustomId!).ToDictionary(g => g.Key, g => g.First());
    }

    // ── Which product ──

    /// <summary>Finds the CardNexus product, finish and language of the lots about to be listed. With
    /// <paramref name="forFile"/> also of those listed already, whose line didn't tell. True when some are left.</summary>
    private async Task<bool> MapAsync(CardNexusSettings account, IReadOnlyList<CardNexusSettings> accounts, string key, bool forFile, CancellationToken ct)
    {
        using var ctx = factory.CreateDbContext();
        var now = Now;
        var open = Load(ctx, ctx.CardNexusListings.Where(l => l.SettingsId == account.Id && l.IsListed && !l.NeedsCheck))
            .Where(i => i.Lot is not null && AccountOf(accounts, i.SiteId)?.Id == account.Id
                && (HasLine(i.Row) ? forFile && i.Row.CardNexusProductId is null && !(i.Row.NextAttemptAt > now)
                    : i.Row.Identity != i.Identity || (i.Row.CardNexusProductId is null && !(i.Row.NextAttemptAt > now))))
            .ToList();
        var lookups = new List<(Item Item, int TcgplayerId)>();
        foreach (var item in open.Take(MaxLookups))
        {
            var row = item.Row;
            row.Identity = item.Identity;
            row.CardNexusProductId = null;
            ClearError(row);
            if (item.Lot!.IsSlab() && (CardNexusStockMapping.GradingService(item.Lot!.GradingCompany) is null || string.IsNullOrWhiteSpace(item.Lot.Grade)))
                Fail(row, CardNexusListingError.Grade, "CardNexus doesn't take slabs of this grading company, or the grade is missing.", TimeSpan.FromDays(1));
            else if (TcgplayerId(item.Product!) is int id) lookups.Add((item, id));
            else Fail(row, CardNexusListingError.NoProductId, "OmniCard doesn't know this product's TCGplayer id.", TimeSpan.FromDays(1));
        }
        if (lookups.Count > 0)
        {
            var products = await api.FindProductsAsync(key, lookups.Select(l => l.TcgplayerId).Distinct().ToList(), ct);
            var byId = products.SelectMany(p => (p.ExternalIds?.Tcgplayer ?? []).Select(x => (x.Id, Product: p, x.Finish))).ToLookup(x => x.Id);
            foreach (var (item, id) in lookups)
            {
                var found = byId[id].ToList();
                if (found.Count == 0)
                {
                    Fail(item.Row, CardNexusListingError.UnknownProduct, "CardNexus doesn't have this product.", TimeSpan.FromDays(1));
                    continue;
                }
                // The same id on two products (a card and its foil-only twin, say): the one that comes in the finish.
                var single = item.Product!.Category == ProductCategory.Single;
                foreach (var product in found.Select(f => f.Product).DistinctBy(p => p.Id))
                {
                    var sold = found.Where(f => f.Product.Id == product.Id && f.Finish is not null).Select(f => f.Finish!).ToList();
                    var finish = single ? CardNexusStockMapping.Finish(product.Finishes, sold, item.Product.Foil, item.Product.FoilType)
                        : product.Finishes.FirstOrDefault() ?? "Standard";
                    if (finish is null) continue;
                    item.Row.CardNexusProductId = product.Id;
                    item.Row.Finish = finish;
                    item.Row.Language = CardNexusStockMapping.Language(single ? item.Lot!.Language : null, product.Languages);
                    break;
                }
                if (item.Row.CardNexusProductId is null)
                    Fail(item.Row, CardNexusListingError.NoFinish, "CardNexus's product doesn't come in this finish.", TimeSpan.FromDays(1));
            }
        }
        ctx.SaveChanges();
        return open.Count > MaxLookups;
    }

    /// <summary>The TCGplayer id a product is found by there.</summary>
    private int? TcgplayerId(Product p)
    {
        if (p.Category != ProductCategory.Single) return p.TcgplayerProductId;
        if (p.Game is not { } game || string.IsNullOrEmpty(p.GameCardId)) return null;
        var etched = p.Foil && p.FoilType?.Contains("Etched", StringComparison.OrdinalIgnoreCase) == true;
        try
        {
            var card = games.FirstOrDefault(g => g.Game == game)?.FindCardById(p.GameCardId);
            if (TcgPlayerLink.ProductIdOf(card, etched) is int id) return id;
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
        {
            logger.LogWarning(ex, "The {Game} catalog can't be read", game);
        }
        return int.TryParse(p.GameCardId, out var number) ? number : null;
    }

    private static bool HasLine(CardNexusListing row) => row.InventoryLineId is not null || row.LastSyncedQuantity != 0;

    // ── Prices ──

    /// <summary>Works out what the listed copies cost: now and then all of them (market prices and exchange rates move), new
    /// ones at once. OmniCard's prices are converted at today's rate; one typed for CardNexus is in its currency already. False
    /// when a copy has no price only because there is no rate.</summary>
    private async Task<bool> RefreshPricesAsync(CardNexusSettings account, CancellationToken ct)
    {
        var currency = account.SellerCurrency!;
        var rate = await exchange.TodayAsync(currency, ct);
        var all = !_pricedAt.TryGetValue(account.Id, out var last) || Now - last >= PriceInterval;
        using var ctx = factory.CreateDbContext();
        var rows = ctx.CardNexusListings.Where(l => l.SettingsId == account.Id && l.IsListed && (all || l.TargetPrice == null || l.TargetCurrency != currency)).ToList();
        var percent = counter.Get();
        foreach (var row in rows.Where(r => r.TargetCurrency != currency)) (row.TargetPrice, row.TargetCurrency) = (null, currency);
        // Without a rate the last price stays too.
        foreach (var chunk in rate is null ? [] : rows.Where(r => r.Price is null).Chunk(500))
        {
            var found = stock.FindMany(chunk.Select(r => r.LotId).ToList(), percent.ConditionPercent);
            foreach (var row in chunk)
                // Without a price now (a catalog being refreshed) the last one stays.
                if (found.GetValueOrDefault(row.LotId) is { Price: > 0m } copy) row.TargetPrice = CardNexusExchange.FromStore(copy.Price, rate!.Value);
        }
        foreach (var row in rows.Where(r => r.Price is not null)) row.TargetPrice = row.Price;
        // A line that is there goes on following stock, at the price it has.
        if (rate is null)
            foreach (var row in rows.Where(r => r.TargetPrice is null && !HasLine(r) && !(r.NextAttemptAt > Now)))
                Fail(row, CardNexusListingError.NoRate, $"OmniCard can't look up the exchange rate for {currency} now. It tries again.", TimeSpan.FromMinutes(5));
        else
            foreach (var row in rows.Where(r => r.ErrorCode == CardNexusListingError.NoRate)) ClearError(row);
        ctx.SaveChanges();
        if (all && rate is not null) _pricedAt[account.Id] = Now;
        return rate is not null || rows.All(r => r.TargetPrice is not null);
    }

    // ── What to send ──

    /// <summary>Writes down the calls that make CardNexus's lines what they should be. True when there is anything to
    /// send.</summary>
    private Task<bool> PlanAsync(CardNexusSettings account, IReadOnlyList<CardNexusSettings> accounts, CancellationToken ct) => orders.ExclusiveAsync(() =>
    {
        using var ctx = factory.CreateDbContext();
        var now = Now;
        var reserved = stock.ReservedCopies(ctx);
        List<JsonObject> deletes = [], adjusts = [], creates = [], prices = [];
        foreach (var item in Load(ctx, ctx.CardNexusListings.Where(l => l.SettingsId == account.Id && !l.NeedsCheck)))
        {
            var row = item.Row;
            var known = row.LastSyncedQuantity;
            var free = Free(item, reserved);
            var elsewhere = AccountOf(accounts, item.SiteId)?.Id != account.Id;
            if (item.Lot is null || !row.IsListed || elsewhere)
            {
                if (HasLine(row))
                {
                    if (!(row.NextAttemptAt > now)) deletes.Add(Line(row));
                }
                else if (item.Lot is null || !row.IsListed) ctx.CardNexusListings.Remove(row);
                else
                {
                    row.SettingsId = null;
                    row.Identity = null;
                }
                continue;
            }
            if (row.NextAttemptAt > now) continue;
            var settling = row.SettleUntil > now;
            if (HasLine(row))
            {
                if (row.Identity != item.Identity || (free == 0 && known > 0))
                {
                    deletes.Add(Line(row));
                    continue;
                }
                // A line can't be lowered to nothing, only removed; one that sold out there may stay.
                if (free == 0) continue;
                if (free != known && !(settling && free > known))
                    adjusts.Add(Line(row, ("quantity", new JsonObject { ["adjust"] = free - known })));
                if (row.TargetPrice is decimal price && (row.ListedPrice != price || row.ListedCurrency != account.SellerCurrency))
                    prices.Add(Line(row, ("listing", Listing(price, account))));
                continue;
            }
            if (free == 0 || settling || row.CardNexusProductId is null) continue;
            if (row.TargetPrice is not decimal asked)
            {
                Fail(row, CardNexusListingError.NoPrice, "There is no price for this copy. Set one.", TimeSpan.FromHours(1));
                continue;
            }
            creates.Add(Describe(item, Line(row, ("quantity", free), ("listing", Listing(asked, account)))));
        }

        // Copies that are gone come off first; a refused price must not hold back a quantity, so they go apart.
        var calls = Batches(deletes, CardNexusApiClient.MaxLines).Select(b => (CardNexusPushKind.Delete, b))
            .Concat(Batches(adjusts, CardNexusApiClient.MaxAdjustments).Select(b => (CardNexusPushKind.Update, b)))
            .Concat(Batches(creates, CardNexusApiClient.MaxLines).Select(b => (CardNexusPushKind.Create, b)))
            .Concat(Batches(prices, CardNexusApiClient.MaxLines).Select(b => (CardNexusPushKind.Update, b))).ToList();
        foreach (var (kind, lines) in calls.Take(MaxCalls))
            ctx.CardNexusPushes.Add(new CardNexusPush
            {
                SettingsId = account.Id, Kind = kind, IdempotencyKey = Guid.NewGuid().ToString("N"), CreatedAt = now,
                Body = new JsonObject { [kind == CardNexusPushKind.Create ? "lines" : "items"] = new JsonArray([.. lines]) }.ToJsonString(),
            });
        ctx.SaveChanges();
        // What comes back may ask for more: a line to read again, one to make anew.
        return calls.Count > 0;
    }, ct);

    private static JsonObject Line(CardNexusListing row, params (string Name, JsonNode? Value)[] more)
    {
        var line = new JsonObject { ["customId"] = row.CustomId };
        foreach (var (name, value) in more) line[name] = value;
        return line;
    }

    private static JsonObject Listing(decimal price, CardNexusSettings account) =>
        new() { ["price"] = new JsonObject { ["amount"] = price, ["currency"] = account.SellerCurrency } };

    /// <summary>Adds what the line is of.</summary>
    private static JsonObject Describe(Item item, JsonObject line)
    {
        line["productId"] = item.Row.CardNexusProductId;
        line["finish"] = item.Row.Finish;
        line["language"] = item.Row.Language;
        if (item.Lot!.IsSlab())
        {
            var graded = new JsonObject
            {
                ["grade"] = item.Lot!.Grade!.Trim(), ["gradingService"] = CardNexusStockMapping.GradingService(item.Lot.GradingCompany),
            };
            if (!string.IsNullOrWhiteSpace(item.Lot.CertNumber)) graded["certification"] = item.Lot.CertNumber.Trim();
            line["graded"] = graded;
        }
        else line["condition"] = item.Product!.Category == ProductCategory.Single ? CardNexusStockMapping.Condition(item.Lot!.Condition) : "NM";
        return line;
    }

    private IEnumerable<JsonObject[]> Batches(List<JsonObject> lines, int size)
    {
        var alone = lines.Where(l => _alone.Contains((string)l["customId"]!)).ToList();
        return lines.Except(alone).Chunk(size).Concat(alone.Select(l => new[] { l }));
    }

    // ── Sending ──

    /// <summary>Makes the calls written down, oldest first. Stops at one whose outcome stays open.</summary>
    private async Task FlushAsync(CardNexusSettings account, string key, CancellationToken ct)
    {
        List<CardNexusPush> pushes;
        using (var ctx = factory.CreateDbContext())
            pushes = ctx.CardNexusPushes.AsNoTracking().Where(p => p.SettingsId == account.Id).OrderBy(p => p.Id).ToList();
        foreach (var push in pushes)
        {
            var body = JsonNode.Parse(push.Body)!;
            var lines = (body["lines"] ?? body["items"])!.AsArray().Select(l => l!.AsObject()).ToList();
            if (Now - push.CreatedAt > PushLife)
            {
                Finish(push, ctx => NeedCheck(ctx, lines));
                continue;
            }
            try
            {
                await SendAsync(account, key, push, body, lines, ct);
            }
            // Nothing was carried out, and trying the same again won't help.
            catch (CardNexusApiException ex) when (IsAccountRefusal(ex))
            {
                Finish(push, _ => { });
                throw;
            }
            catch (CardNexusApiException ex) when (ex.Status is { } status && (int)status is >= 400 and < 500
                && status is not (HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout)
                && ex.Code is not ("INVENTORY_BUSY" or "IDEMPOTENCY_IN_PROGRESS" or CardNexusApiException.BadResponse))
            {
                await RefusedAsync(account, push, lines, ex, ct);
            }
        }
    }

    private async Task SendAsync(CardNexusSettings account, string key, CardNexusPush push, JsonNode body, List<JsonObject> lines, CancellationToken ct)
    {
        if (push.Kind == CardNexusPushKind.Create)
        {
            var result = await api.CreateLinesAsync(key, body, push.IdempotencyKey, ct);
            Finish(push, ctx =>
            {
                var created = result.Created.Where(l => l.CustomId is not null).ToLookup(l => l.CustomId!);
                var refused = result.Errors.ToLookup(e => e.Index);
                for (var i = 0; i < lines.Count; i++)
                {
                    if (created[CustomId(lines[i])].FirstOrDefault() is { } line)
                        Done(ctx, lines[i], (int)lines[i]["quantity"]!, line.Id);
                    else if (refused[i].FirstOrDefault() is { Code: not "CUSTOM_ID_CONFLICT" } error)
                        Refused(ctx, lines[i], error.Code, error.Data, TimeSpan.FromDays(1));
                    else NeedCheck(ctx, [lines[i]]);
                }
            });
            return;
        }
        var results = push.Kind == CardNexusPushKind.Update
            ? await api.UpdateLinesAsync(key, body, push.IdempotencyKey, ct)
            : await api.DeleteLinesAsync(key, body, push.IdempotencyKey, ct);
        Finish(push, ctx =>
        {
            var byIndex = results.Results.ToLookup(r => r.Index);
            for (var i = 0; i < lines.Count; i++)
            {
                var result = byIndex[i].FirstOrDefault();
                if (result is null) NeedCheck(ctx, [lines[i]]);
                else if (result.Status != "error")
                {
                    if (push.Kind == CardNexusPushKind.Delete) Gone(ctx, lines[i]);
                    else Done(ctx, lines[i], (int?)lines[i]["quantity"]?["adjust"] ?? 0, result.InventoryId);
                }
                // CardNexus has fewer copies than thought: it sold some, or somebody changed the line there.
                else if (result.Code is "INSUFFICIENT_QUANTITY" or "NOT_FOUND") NeedCheck(ctx, [lines[i]]);
                else Refused(ctx, lines[i], result.Code, result.Data, lines[i]["listing"] is null ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(1));
            }
        });
        _alone.ExceptWith(lines.Select(CustomId));
    }

    /// <summary>The whole call was refused, so none of it was carried out.</summary>
    private async Task RefusedAsync(CardNexusSettings account, CardNexusPush push, List<JsonObject> lines, CardNexusApiException ex, CancellationToken ct)
    {
        if (ex.Code == "CLIENT_REQUEST_ID_REUSED")
        {
            Finish(push, ctx => NeedCheck(ctx, lines));
            return;
        }
        // One line spoils it for the others: find out which.
        if (lines.Count > 1 && ex.Code != CurrencyMismatch)
        {
            _alone.UnionWith(lines.Select(CustomId));
            Finish(push, _ => { });
            return;
        }
        Finish(push, ctx =>
        {
            foreach (var line in lines)
                Refused(ctx, line, ex.Code, ex.Details, line["listing"] is null ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(1), ex.Message);
        });
        if (ex.Code != CurrencyMismatch) return;
        // The account sells in another currency by now.
        var tested = await settings.TestAsync(account.SiteId, ct);
        if (tested.SellerCurrency is null || tested.SellerCurrency == account.SellerCurrency) return;
        using var db = factory.CreateDbContext();
        db.CardNexusListings.Where(l => l.SettingsId == account.Id && l.ErrorCode == CurrencyMismatch)
            .ExecuteUpdate(s => s.SetProperty(l => l.NextAttemptAt, (DateTime?)null));
    }

    /// <summary>Records a call's outcome and forgets the call, both or neither. Nothing when the call was dropped meanwhile
    /// (the API key was changed).</summary>
    private void Finish(CardNexusPush push, Action<OmniCardDbContext> record)
    {
        using var ctx = factory.CreateDbContext();
        using var tx = ctx.Database.BeginTransaction();
        if (ctx.CardNexusPushes.Where(p => p.Id == push.Id).ExecuteDelete() > 0) record(ctx);
        tx.Commit();
    }

    private static string CustomId(JsonObject line) => (string)line["customId"]!;

    private static IQueryable<CardNexusListing> RowOf(OmniCardDbContext ctx, JsonObject line)
    {
        var id = CustomId(line);
        return ctx.CardNexusListings.Where(l => l.CustomId == id);
    }

    private void Done(OmniCardDbContext ctx, JsonObject line, int copies, string? lineId)
    {
        var now = Now;
        var price = line["listing"]?["price"];
        var (amount, currency) = ((decimal?)price?["amount"], (string?)price?["currency"]);
        RowOf(ctx, line).ExecuteUpdate(s => s
            .SetProperty(l => l.LastSyncedQuantity, l => l.LastSyncedQuantity + copies)
            .SetProperty(l => l.InventoryLineId, l => lineId ?? l.InventoryLineId)
            .SetProperty(l => l.ListedPrice, l => amount ?? l.ListedPrice)
            .SetProperty(l => l.ListedCurrency, l => currency ?? l.ListedCurrency)
            .SetProperty(l => l.LastSyncedAt, now)
            .SetProperty(l => l.ErrorCode, (string?)null).SetProperty(l => l.Error, (string?)null)
            .SetProperty(l => l.NextAttemptAt, (DateTime?)null));
    }

    private void Gone(OmniCardDbContext ctx, JsonObject line)
    {
        var now = Now;
        RowOf(ctx, line).ExecuteUpdate(s => s
            .SetProperty(l => l.LastSyncedQuantity, 0).SetProperty(l => l.InventoryLineId, (string?)null)
            .SetProperty(l => l.ListedPrice, (decimal?)null).SetProperty(l => l.ListedCurrency, (string?)null)
            .SetProperty(l => l.Identity, (string?)null).SetProperty(l => l.CardNexusProductId, (long?)null)
            .SetProperty(l => l.LastSyncedAt, now)
            .SetProperty(l => l.ErrorCode, (string?)null).SetProperty(l => l.Error, (string?)null)
            .SetProperty(l => l.NextAttemptAt, (DateTime?)null));
    }

    private static void NeedCheck(OmniCardDbContext ctx, List<JsonObject> lines)
    {
        var ids = lines.Select(CustomId).ToList();
        ctx.CardNexusListings.Where(l => ids.Contains(l.CustomId)).ExecuteUpdate(s => s.SetProperty(l => l.NeedsCheck, true));
    }

    private void Refused(OmniCardDbContext ctx, JsonObject line, string? code, JsonElement? details, TimeSpan wait, string? message = null)
    {
        var until = Now + wait;
        code ??= "UNKNOWN";
        var text = Cut(code switch
        {
            CurrencyMismatch when Text(details, "expected") is { } expected => $"The CardNexus account sells in {expected}, but the price was sent in {Text(details, "provided")}.",
            UnreleasedSealed => "Only CardNexus Pro sellers may list sealed products before their release.",
            _ => message ?? $"CardNexus refused it ({code}).",
        }, CardNexusListing.MaxErrorLength);
        code = Cut(code, 64);
        RowOf(ctx, line).ExecuteUpdate(s => s.SetProperty(l => l.ErrorCode, code).SetProperty(l => l.Error, text).SetProperty(l => l.NextAttemptAt, until));
    }

    private static string? Text(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private void Fail(CardNexusListing row, string code, string message, TimeSpan wait)
    {
        row.ErrorCode = code;
        row.Error = message;
        row.NextAttemptAt = Now + wait;
    }

    private static void ClearError(CardNexusListing row)
    {
        row.ErrorCode = row.Error = null;
        row.NextAttemptAt = null;
    }

    private static string? Cut(string? s, int length) => s?.Length > length ? s[..length] : s;

    // ── Reconciliation ──

    private CardNexusBulkJob? OpenJob(int settingsId)
    {
        using var ctx = factory.CreateDbContext();
        return ctx.CardNexusBulkJobs.AsNoTracking()
            .Where(j => j.SettingsId == settingsId && (j.Status == CardNexusBulkJobStatus.Pending || j.Status == CardNexusBulkJobStatus.Processing))
            .OrderBy(j => j.Id).FirstOrDefault();
    }

    /// <summary>Asks for a full reconciliation of an account; the one already under way when there is one.</summary>
    public CardNexusBulkJob RequestReconcile(CardNexusSettings account, string? startedBy, bool nightly = false)
    {
        lock (_pricedAt)
        {
            if (OpenJob(account.Id) is { } open) return open;
            using var ctx = factory.CreateDbContext();
            var job = new CardNexusBulkJob { SettingsId = account.Id, StartedAt = Now, StartedBy = startedBy, IsNightly = nightly };
            ctx.CardNexusBulkJobs.Add(job);
            var old = ctx.CardNexusBulkJobs.Where(j => j.SettingsId == account.Id).OrderByDescending(j => j.Id).Skip(KeepJobs - 1).ToList();
            ctx.CardNexusBulkJobs.RemoveRange(old);
            ctx.SaveChanges();
            if (!nightly)
            {
                _notBefore.TryRemove(account.Id, out _);
                signal.Wake();
            }
            return job;
        }
    }

    private void AddNightly(CardNexusSettings account)
    {
        if (!account.NightlyReconcile) return;
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), clock.LocalTimeZone);
        var now = Now;
        if (Local(now).Hour is < NightFrom or >= NightTo) return;
        if (account.LastNightlyReconcileAt is DateTime last && Local(last).Date == Local(now).Date) return;
        using (var ctx = factory.CreateDbContext())
        {
            if (!ctx.CardNexusListings.Any(l => l.SettingsId == account.Id && l.IsListed)) return;
            ctx.CardNexusSettings.Where(s => s.Id == account.Id).ExecuteUpdate(s => s.SetProperty(x => x.LastNightlyReconcileAt, now));
        }
        RequestReconcile(account, null, nightly: true);
    }

    /// <summary>Sends the whole stock as one file. True when it has to be looked at again soon.</summary>
    private async Task<bool> StartJobAsync(CardNexusSettings account, IReadOnlyList<CardNexusSettings> accounts, string key, CardNexusBulkJob job,
        bool settled, CancellationToken ct)
    {
        if (Now - job.StartedAt > JobLife)
        {
            EndJob(job, CardNexusBulkJobStatus.Failed, "It couldn't be started.");
            return true;
        }
        // Every line is read first, so that copies sold there unknown to OmniCard aren't put up again.
        if (job.Total == 0)
        {
            using var ctx = factory.CreateDbContext();
            ctx.CardNexusListings.Where(l => l.SettingsId == account.Id).ExecuteUpdate(s => s.SetProperty(l => l.NeedsCheck, true));
            settled = await CheckAsync(account, key, ct);
        }
        // A line left out of the file goes to 0: all must be known.
        if (!settled) return true;
        while (await MapAsync(account, accounts, key, forFile: true, ct)) { }
        _pricedAt.Remove(account.Id);
        if (!await RefreshPricesAsync(account, ct))
        {
            // Copies without a price would go to 0.
            EndJob(job, CardNexusBulkJobStatus.Failed, $"The exchange rate for {account.SellerCurrency} can't be looked up now. Try again later.");
            return true;
        }

        string? failure = null;
        var blocked = await orders.SyncThenAsync(account, async () =>
        {
            var rows = new JsonArray();
            var lots = new List<int>();
            using (var ctx = factory.CreateDbContext())
            {
                using var tx = ctx.Database.BeginTransaction();
                if (ctx.CardNexusListings.Any(l => l.SettingsId == account.Id && l.NeedsCheck)) return;
                var reserved = stock.ReservedCopies(ctx);
                var sent = new List<(int Id, int Copies)>();
                foreach (var item in Load(ctx, ctx.CardNexusListings.AsNoTracking().Where(l => l.SettingsId == account.Id && l.IsListed)))
                {
                    var row = item.Row;
                    var copies = Free(item, reserved);
                    if (row.SettleUntil > Now) copies = Math.Min(copies, row.LastSyncedQuantity);
                    if (copies <= 0 || row.CardNexusProductId is null || row.TargetPrice is not decimal price
                        || row.Identity != item.Identity || AccountOf(accounts, item.SiteId)?.Id != account.Id) continue;
                    rows.Add((JsonNode)Describe(item, Line(row, ("quantity", copies), ("listingPrice", price), ("listingCurrency", account.SellerCurrency))));
                    lots.Add(row.LotId);
                    sent.Add((row.Id, copies));
                }
                if (rows.Count == 0)
                {
                    failure = "OmniCard has nothing to sell on CardNexus: sending that would empty the account.";
                    return;
                }
                // From here on the file's quantities count, less what sells while it runs.
                ctx.CardNexusListings.Where(l => l.SettingsId == account.Id).ExecuteUpdate(s => s.SetProperty(l => l.LastSyncedQuantity, 0));
                foreach (var same in sent.GroupBy(s => s.Copies, s => s.Id))
                    foreach (var ids in same.Chunk(1000))
                    {
                        var copies = same.Key;
                        ctx.CardNexusListings.Where(l => ids.Contains(l.Id)).ExecuteUpdate(s => s.SetProperty(l => l.LastSyncedQuantity, copies));
                    }
                var json = JsonSerializer.Serialize(lots);
                var count = lots.Count;
                ctx.CardNexusBulkJobs.Where(j => j.Id == job.Id).ExecuteUpdate(s => s.SetProperty(j => j.RowsJson, json).SetProperty(j => j.Total, count));
                tx.Commit();
            }
            try
            {
                var started = await api.StartReplaceImportAsync(key, rows, Guid.NewGuid().ToString("N"), ct);
                using var ctx = factory.CreateDbContext();
                ctx.CardNexusBulkJobs.Where(j => j.Id == job.Id).ExecuteUpdate(s => s
                    .SetProperty(j => j.JobId, started.Id).SetProperty(j => j.Status, CardNexusBulkJobStatus.Processing));
            }
            catch (CardNexusApiException ex) when (ex.Status is HttpStatusCode.TooManyRequests || ex.Code == "INVENTORY_BUSY")
            {
                // Not started. All is read again before the next try.
                using (var ctx = factory.CreateDbContext())
                    ctx.CardNexusBulkJobs.Where(j => j.Id == job.Id).ExecuteUpdate(s => s.SetProperty(j => j.RowsJson, (string?)null).SetProperty(j => j.Total, 0));
                Forget(account.Id);
                throw;
            }
            catch (CardNexusApiException ex)
            {
                failure = CardNexusSettingsService.Describe(ex);
                // It may run all the same: leave the lines alone until it would be through.
                if (ex.Status is null || (int)ex.Status >= 500) _notBefore[account.Id] = Now + TimeSpan.FromMinutes(10);
            }
        }, ct);
        if (blocked is not null) throw new BlockedException(blocked, TimeSpan.FromMinutes(1));
        if (failure is not null)
        {
            Forget(account.Id);
            EndJob(job, CardNexusBulkJobStatus.Failed, failure);
        }
        return true;
    }

    /// <summary>What the lines are isn't known any more, nor what they should have been.</summary>
    private void Forget(int settingsId, IReadOnlyCollection<int>? lotIds = null)
    {
        using var ctx = factory.CreateDbContext();
        var rows = ctx.CardNexusListings.Where(l => l.SettingsId == settingsId);
        if (lotIds is not null) rows = rows.Where(l => lotIds.Contains(l.LotId));
        rows.ExecuteUpdate(s => s.SetProperty(l => l.NeedsCheck, true).SetProperty(l => l.LastSyncedQuantity, 0));
    }

    /// <summary>Looks how a running reconciliation is doing. True once it is over.</summary>
    private async Task<bool> PollJobAsync(CardNexusSettings account, string key, CardNexusBulkJob job, CancellationToken ct)
    {
        CardNexusJob? state = null;
        // Without an id the server stopped before CardNexus answered.
        if (job.JobId is not null && Now - job.StartedAt <= JobLife)
            try
            {
                state = await api.GetJobAsync(key, job.JobId, ct);
            }
            catch (CardNexusApiException ex) when (ex.Status == HttpStatusCode.NotFound)
            {
            }
        if (state is null || state.Status == "failed")
        {
            Forget(account.Id);
            EndJob(job, CardNexusBulkJobStatus.Failed, state is null ? "CardNexus never said how it ended." : state.ErrorMessage ?? "CardNexus gave no reason.", state?.Counts);
            return true;
        }
        if (state.Status != "completed")
        {
            using var ctx = factory.CreateDbContext();
            ctx.CardNexusBulkJobs.Where(j => j.Id == job.Id).ExecuteUpdate(s => s
                .SetProperty(j => j.Succeeded, state.Counts == null ? 0 : state.Counts.Succeeded).SetProperty(j => j.Failed, state.Counts == null ? 0 : state.Counts.Failed));
            return false;
        }

        var errors = new List<CardNexusJobRowError>();
        string? unread = null;
        if (state.ErrorReportUrl is { } url && state.Counts is not { Failed: 0 })
            try
            {
                var lots = JsonSerializer.Deserialize<List<int>>(job.RowsJson!)!;
                errors = (await api.GetErrorReportAsync(url, ct))
                    .Select(e => new CardNexusJobRowError(e.Row >= 0 && e.Row < lots.Count ? lots[e.Row] : null, e.Code, e.Message)).ToList();
            }
            catch (CardNexusApiException ex)
            {
                unread = ex.Message;
            }
        using (var ctx = factory.CreateDbContext())
        {
            // The lines have ids now, and may have sold while the file was read.
            ctx.CardNexusListings.Where(l => l.SettingsId == account.Id).ExecuteUpdate(s => s.SetProperty(l => l.NeedsCheck, true));
            var until = Now + TimeSpan.FromHours(1);
            foreach (var same in errors.Where(e => e.LotId is not null).GroupBy(e => (e.Code, e.Message), e => e.LotId!.Value))
                foreach (var ids in same.Chunk(1000))
                {
                    var (code, text) = (Cut(same.Key.Code, 64), Cut(same.Key.Message ?? $"CardNexus refused it ({same.Key.Code}).", CardNexusListing.MaxErrorLength));
                    ctx.CardNexusListings.Where(l => ids.Contains(l.LotId)).ExecuteUpdate(s => s
                        .SetProperty(l => l.LastSyncedQuantity, 0).SetProperty(l => l.ErrorCode, code).SetProperty(l => l.Error, text)
                        .SetProperty(l => l.NextAttemptAt, until));
                }
        }
        EndJob(job, CardNexusBulkJobStatus.Completed, unread, state.Counts, errors);
        return true;
    }

    private void EndJob(CardNexusBulkJob job, CardNexusBulkJobStatus status, string? error, CardNexusJobCounts? counts = null, List<CardNexusJobRowError>? errors = null)
    {
        using var ctx = factory.CreateDbContext();
        if (ctx.CardNexusBulkJobs.FirstOrDefault(j => j.Id == job.Id) is not { } row) return;
        row.Status = status;
        row.Error = Cut(error, CardNexusSettings.MaxErrorLength);
        row.CompletedAt = Now;
        row.RowsJson = null;
        if (counts is not null) (row.Total, row.Succeeded, row.Failed) = (counts.Total, counts.Succeeded, counts.Failed);
        if (errors is { Count: > 0 }) row.ErrorsJson = JsonSerializer.Serialize(errors);
        // Whoever started one by hand is watching it.
        if (row.IsNightly && (status == CardNexusBulkJobStatus.Failed || row.Failed > 0))
            Notifier.Add(ctx, NotificationKinds.CardNexusReconcileFailed, new { failed = row.Failed, error = row.Error ?? "" }, "/sales/cardnexus",
                Permissions.SalesListingsView, ctx.CardNexusSettings.Where(s => s.Id == row.SettingsId).Select(s => s.SiteId).FirstOrDefault(), warning: true, at: Now);
        ctx.SaveChanges();
        logger.LogInformation("CardNexus reconciliation {Id}: {Status}, {Succeeded} of {Total} lines, {Failed} refused {Error}",
            row.Id, status, row.Succeeded, row.Total, row.Failed, error);
    }

    // ── Linking ──

    /// <summary>Takes over the lines for sale that carry a <c>customId</c> of OmniCard's for a lot that isn't listed here (made
    /// by another tool, or before the connection was removed). They keep their price. Returns how many, and how many name no
    /// lot OmniCard has in this account's sites.</summary>
    public async Task<(int Linked, int Unknown)> LinkAsync(CardNexusSettings account, CancellationToken ct = default)
    {
        var key = settings.ApiKey(account) ?? throw new CardNexusSettingsException(CardNexusOrderSync.KeyUnreadable);
        var accounts = settings.Active();
        await _gate.WaitAsync(ct);
        try
        {
            var lines = await api.GetListingsAsync(key, ct);
            using var ctx = factory.CreateDbContext();
            var listed = ctx.CardNexusListings.Select(l => l.LotId).ToHashSet();
            int linked = 0, unknown = 0;
            foreach (var chunk in lines.Select(l => (Line: l, LotId: CardNexusCustomId.LotId(l.CustomId))).Where(l => l.LotId is not int id || !listed.Contains(id)).Chunk(500))
            {
                var ids = chunk.Where(l => l.LotId is not null).Select(l => l.LotId!.Value).ToList();
                var lots = (from lot in ctx.Lots.AsNoTracking().Where(l => ids.Contains(l.Id))
                            join product in ctx.Products.AsNoTracking() on lot.ProductId equals product.Id
                            join place in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)place.Id into places
                            from place in places.DefaultIfEmpty()
                            select new { lot.Id, Single = product.Category == ProductCategory.Single, SiteId = (int?)place.SiteId })
                    .ToDictionary(l => l.Id);
                foreach (var (line, lotId) in chunk)
                {
                    // The other prefix would be another line: one OmniCard could never find again.
                    if (lotId is not int id || !lots.TryGetValue(id, out var lot) || line.CustomId != CardNexusCustomId.For(id, lot.Single)
                        || AccountOf(accounts, lot.SiteId ?? Site.DefaultSiteId)?.Id != account.Id || !listed.Add(id))
                    {
                        unknown++;
                        continue;
                    }
                    ctx.CardNexusListings.Add(new CardNexusListing
                    {
                        LotId = id, CustomId = line.CustomId!, SettingsId = account.Id, NeedsCheck = true, CreatedAt = Now,
                        Price = line.Listing?.Price.Amount, TargetPrice = line.Listing?.Price.Amount,
                    });
                    linked++;
                }
            }
            ctx.SaveChanges();
            if (linked > 0) signal.Wake();
            return (linked, unknown);
        }
        finally
        {
            _gate.Release();
        }
    }
}
