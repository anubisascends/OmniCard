using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Pricing;

/// <summary>
/// Price history of what the store holds. After each catalog price refresh it writes a <see cref="PriceSnapshot"/>
/// for every held item whose market or low price moved since its last row (one row per item per day), so the table
/// grows with the inventory, not with the catalog. Reads give a series per item and the "movers": held items whose
/// market moved most over a window.
/// </summary>
public sealed class PriceHistoryService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IEnumerable<ICardGameService> gameServices,
    ISealedCatalogService? sealedCatalog = null,
    TimeProvider? clock = null)
{
    private readonly Dictionary<CardGame, ICardGameService> _games = gameServices.ToDictionary(g => g.Game);
    private TimeProvider Clock => clock ?? TimeProvider.System;
    private DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    /// <summary>Records today's prices of <paramref name="game"/>'s held singles (after a <c>prices</c> job).
    /// Returns how many rows were written or updated.</summary>
    public int Record(CardGame game)
    {
        if (!_games.TryGetValue(game, out var service)) return 0;
        using var ctx = dbFactory.CreateDbContext();
        var held = Held(ctx)
            .Where(l => l.Product.Category == ProductCategory.Single && l.Product.Game == game && l.Product.GameCardId != null)
            .Select(l => new { l.Product.GameCardId, l.Product.Foil })
            .Distinct()
            .ToList();

        var prices = new Dictionary<PriceItemKey, (decimal? Market, decimal? Low)>();
        foreach (var finish in held.GroupBy(h => h.Foil))
        {
            var ids = finish.Select(h => h.GameCardId!).Where(id => id.Length > 0).Distinct().ToList();
            var market = service.GetCurrentPrices(ids, finish.Key);
            var low = (service as ILowPriceSource)?.GetLowPrices(ids, finish.Key) ?? new Dictionary<string, decimal>();
            foreach (var id in ids)
            {
                decimal? m = market.TryGetValue(id, out var mv) ? mv : null;
                decimal? l = low.TryGetValue(id, out var lv) ? lv : null;
                if (m is null && l is null) continue;
                prices[new PriceItemKey(PriceItemKind.Single, game, id, finish.Key)] = (m, l);
            }
        }
        return Write(ctx, PriceItemKind.Single, game, prices);
    }

    /// <summary>Records today's catalog prices of <paramref name="game"/>'s held, linked sealed products (after a
    /// <c>sealed</c> job).</summary>
    public int RecordSealed(CardGame game)
    {
        if (sealedCatalog is null) return 0;
        using var ctx = dbFactory.CreateDbContext();
        var held = Held(ctx)
            .Where(l => l.Product.Category != ProductCategory.Single && l.Product.Game == game && l.Product.TcgplayerProductId != null)
            .Select(l => l.Product.TcgplayerProductId!.Value)
            .Distinct()
            .ToList();
        if (held.Count == 0) return 0;

        var prices = new Dictionary<PriceItemKey, (decimal? Market, decimal? Low)>();
        foreach (var (id, row) in sealedCatalog.GetMany(held))
        {
            if (row.MarketPrice is null && row.LowPrice is null) continue;
            prices[SealedKey(game, id)] = (row.MarketPrice, row.LowPrice);
        }
        return Write(ctx, PriceItemKind.Sealed, game, prices);
    }

    /// <summary>The key a store product's price lives under: a single by card id + finish, a sealed product by its
    /// TCGplayer link. Null for an unlinked sealed product or a single without a catalog id.</summary>
    public static PriceItemKey? KeyOf(Product product) => product.Category == ProductCategory.Single
        ? string.IsNullOrEmpty(product.GameCardId) ? null : new PriceItemKey(PriceItemKind.Single, product.RequiredGame(), product.GameCardId, product.Foil)
        : product.TcgplayerProductId is int id && product.Game is { } game ? SealedKey(game, id) : null;

    public PriceItemKey? KeyOfProduct(int productId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == productId);
        return product is null ? null : KeyOf(product);
    }

    /// <summary>The stored series of one item, oldest first.</summary>
    public IReadOnlyList<PricePoint> History(PriceItemKey key)
    {
        using var ctx = dbFactory.CreateDbContext();
        return Series(ctx, key.Kind, key.Game)
            .Where(p => p.ItemId == key.ItemId && p.Foil == key.Foil)
            .OrderBy(p => p.Date)
            .Select(p => new PricePoint(p.Date, p.Market, p.Low))
            .ToList();
    }

    /// <summary>The item's price in the catalog right now (null when the catalog has none).</summary>
    public PricePoint? Current(PriceItemKey key)
    {
        decimal? market = null, low = null;
        if (key.Kind == PriceItemKind.Single)
        {
            if (!_games.TryGetValue(key.Game, out var service)) return null;
            if (service.GetCurrentPrices([key.ItemId], key.Foil).TryGetValue(key.ItemId, out var m)) market = m;
            if (service is ILowPriceSource lows && lows.GetLowPrices([key.ItemId], key.Foil).TryGetValue(key.ItemId, out var l)) low = l;
        }
        else if (sealedCatalog is not null && int.TryParse(key.ItemId, out var id)
                 && sealedCatalog.GetMany([id]).TryGetValue(id, out var row))
        {
            market = row.MarketPrice;
            low = row.LowPrice;
        }
        return market is null && low is null ? null : new PricePoint(Today, market, low);
    }

    /// <summary>Held items (in <paramref name="siteIds"/>; every site when null) whose market price moved at least
    /// <see cref="PriceMoversQuery.MinPercent"/> between the price on or before the window's start and the latest
    /// one. Items with no price from before the window are left out (nothing to compare with).</summary>
    /// <para><paramref name="bulkRules"/> decide <see cref="PriceMoversQuery.Bulk"/> (none = nothing is bulk); an item
    /// is judged by the finish of the first copy held.</para>
    public IReadOnlyList<PriceMover> Movers(PriceMoversQuery query, IReadOnlyCollection<int>? siteIds = null,
        BulkRules? bulkRules = null)
    {
        bulkRules ??= BulkRules.None;
        using var ctx = dbFactory.CreateDbContext();
        var lots = LotSiteScope.Apply(Held(ctx), ctx, siteIds);
        if (query.Game is CardGame g) lots = lots.Where(l => l.Product.Game == g);
        var rows = lots.Select(l => new
            {
                LotId = l.Id,
                l.Quantity,
                Product = l.Product,
            })
            .ToList();

        var byKey = rows
            .Select(r => (Key: KeyOf(r.Product), Row: r))
            .Where(x => x.Key is not null)
            .GroupBy(x => x.Key!)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Row).ToList());
        if (byKey.Count == 0) return [];

        var cutoff = Today.AddDays(-Math.Max(1, query.Days));
        var baseline = new Dictionary<PriceItemKey, PriceSnapshot>();
        var latest = new Dictionary<PriceItemKey, PriceSnapshot>();
        foreach (var group in byKey.Keys.GroupBy(k => (k.Kind, k.Game)))
        {
            var ids = group.Select(k => k.ItemId).Distinct().ToList();
            var series = Series(ctx, group.Key.Kind, group.Key.Game).Where(p => ids.Contains(p.ItemId));
            foreach (var p in LatestPerItem(series.Where(p => p.Date <= cutoff)))
                baseline[new PriceItemKey(p.Kind, p.Game, p.ItemId, p.Foil)] = p;
            foreach (var p in LatestPerItem(series))
                latest[new PriceItemKey(p.Kind, p.Game, p.ItemId, p.Foil)] = p;
        }

        var lotIds = rows.Select(r => r.LotId).ToList();
        var listings = ctx.Listings.AsNoTracking()
            .Where(l => lotIds.Contains(l.LotId) && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
            .Select(l => new { l.LotId, l.Quantity, l.ListedPrice })
            .ToList()
            .ToLookup(l => l.LotId);

        var movers = new List<PriceMover>();
        foreach (var (key, held) in byKey)
        {
            if (!baseline.TryGetValue(key, out var from) || !latest.TryGetValue(key, out var to)) continue;
            if (to.Date <= from.Date || from.Market is not decimal old || to.Market is not decimal now || old <= 0m) continue;
            var change = Math.Round((now - old) / old * 100m, 1, MidpointRounding.AwayFromZero);
            var product = held[0].Product;
            if (query.Bulk != PriceMoversBulk.All)
            {
                var rule = key.Kind == PriceItemKind.Single ? bulkRules.RuleFor(key.Game, key.Foil, product.FoilType) : null;
                var wasBulk = rule is not null && BulkRules.IsBulk(rule, old);
                var isBulk = rule is not null && BulkRules.IsBulk(rule, now);
                if (query.Bulk == PriceMoversBulk.Hide && wasBulk && isBulk) continue;
                if (query.Bulk == PriceMoversBulk.Left && !(wasBulk && !isBulk)) continue;
            }
            if (query.Bulk != PriceMoversBulk.Left
                && (Math.Abs(change) < query.MinPercent || Math.Max(old, now) < query.MinPrice)) continue;
            if (query.Direction == PriceMoveDirection.Up && change <= 0m) continue;
            if (query.Direction == PriceMoveDirection.Down && change >= 0m) continue;

            var listed = held.SelectMany(h => listings[h.LotId]).ToList();
            movers.Add(new PriceMover
            {
                Key = key,
                ProductId = product.Id,
                Name = product.Name,
                SetCode = product.SetCode,
                SetName = product.SetName,
                CollectorNumber = product.CollectorNumber,
                ImageUri = product.ImageUri,
                OldPrice = old,
                OldDate = from.Date,
                NewPrice = now,
                NewDate = to.Date,
                ChangePercent = change,
                Copies = held.Sum(h => h.Quantity),
                ListedCopies = listed.Sum(l => l.Quantity),
                ListedPrice = listed.Count == 0 ? null : listed.Min(l => l.ListedPrice),
            });
        }
        return movers
            .OrderByDescending(m => Math.Abs(m.ChangePercent))
            .ThenByDescending(m => Math.Abs(m.NewPrice - m.OldPrice))
            .Take(Math.Clamp(query.Limit, 1, 1000))
            .ToList();
    }

    // ── internals ──────────────────────────────────────────────────────────────────────────────────

    private static PriceItemKey SealedKey(CardGame game, int tcgplayerProductId) =>
        new(PriceItemKind.Sealed, game, tcgplayerProductId.ToString(System.Globalization.CultureInfo.InvariantCulture), false);

    /// <summary>Lots that hold copies the store still has (not traded away).</summary>
    private static IQueryable<InventoryLot> Held(OmniCardDbContext ctx) =>
        ctx.Lots.AsNoTracking().Where(l => l.Quantity > 0 && !l.IsTraded);

    private static IQueryable<PriceSnapshot> Series(OmniCardDbContext ctx, PriceItemKind kind, CardGame game) =>
        ctx.PriceSnapshots.AsNoTracking().Where(p => p.Kind == kind && p.Game == game);

    /// <summary>The newest row of each item in <paramref name="rows"/>.</summary>
    private static List<PriceSnapshot> LatestPerItem(IQueryable<PriceSnapshot> rows) =>
        rows.GroupBy(p => new { p.ItemId, p.Foil })
            .Select(g => g.OrderByDescending(p => p.Date).First())
            .ToList();

    private int Write(OmniCardDbContext ctx, PriceItemKind kind, CardGame game, Dictionary<PriceItemKey, (decimal? Market, decimal? Low)> prices)
    {
        if (prices.Count == 0) return 0;
        var today = Today;
        var ids = prices.Keys.Select(k => k.ItemId).Distinct().ToList();
        var last = LatestPerItem(Series(ctx, kind, game).Where(p => ids.Contains(p.ItemId)))
            .ToDictionary(p => new PriceItemKey(kind, game, p.ItemId, p.Foil));

        var written = 0;
        foreach (var (key, (market, low)) in prices)
        {
            if (key.ItemId.Length > PriceSnapshot.MaxItemIdLength) continue;
            var m = Round(market);
            var l = Round(low);
            if (last.TryGetValue(key, out var prev))
            {
                if (prev.Market == m && prev.Low == l) continue; // unchanged: the series already says so
                if (prev.Date == today)
                {
                    ctx.PriceSnapshots.Attach(prev);
                    prev.Market = m;
                    prev.Low = l;
                    written++;
                    continue;
                }
            }
            ctx.PriceSnapshots.Add(new PriceSnapshot
            {
                Kind = kind, Game = game, ItemId = key.ItemId, Foil = key.Foil, Date = today, Market = m, Low = l,
            });
            written++;
        }
        ctx.SaveChanges();
        return written;
    }

    private static decimal? Round(decimal? price) =>
        price is decimal p ? Math.Round(p, 2, MidpointRounding.AwayFromZero) : null;
}
