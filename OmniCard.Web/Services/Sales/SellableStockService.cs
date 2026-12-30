using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Sales;
using OmniCard.CardMatching.Sealed;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Web.Helpers;
using OmniCard.Web.Services.Kiosk;
using OmniCard.Shared.Slabs;

namespace OmniCard.Web.Services.Sales;

/// <summary>What a search for stock to sell asks for.</summary>
/// <param name="Query">Words matched against name, set code and set name (every word must match); a word may
/// also be a collector number, a UPC (8+ digits, leading zeros ignored) or a card label's link
/// (<c>…/card/123</c>), which finds that copy alone.</param>
/// <param name="SiteIds">Sites whose copies may be offered (null = every site).</param>
/// <param name="PreferredSiteId">The sale's site: its copies come first and the others carry their site's name.</param>
/// <param name="ListedOnly">Only copies listed for sale (the order editor's default); else every copy in stock.</param>
/// <param name="ConditionPercent">The counter's shelf price of an unlisted single: the price the pricing rules give
/// it, else this percentage (by condition) of its market price. Null = the market price (no rules).</param>
public sealed record SellableStockQuery(
    string? Query,
    CardGame? Game,
    IReadOnlyCollection<int>? SiteIds,
    int? PreferredSiteId = null,
    bool ListedOnly = true,
    int Take = 20,
    Func<string?, decimal>? ConditionPercent = null);

/// <summary>A lot with copies free to sell. <see cref="Available"/> already leaves out copies on open orders
/// and kiosk holds (and, for a listed-only search, copies beyond the listing). <see cref="Price"/> is the
/// suggested unit price: the listing's price when listed, else a sealed product's shelf price, else the market
/// price (for a single, the pricing rules' price or the market adjusted by its condition when the query says how). <see cref="LocationName"/>,
/// <see cref="Section"/>, <see cref="Page"/> and <see cref="Slot"/> say where to find the copy.</summary>
public sealed record SellableStock(
    int LotId,
    ProductCategory Category,
    string Name,
    string SetName,
    string SetCode,
    string? CollectorNumber,
    string? Condition,
    bool IsFoil,
    int SiteId,
    int Available,
    decimal Price,
    decimal? MarketPrice,
    Listing? Listing,
    string? Language = null,
    string? FoilType = null,
    string? LocationName = null,
    string? Section = null,
    int? Page = null,
    int? Slot = null);

/// <summary>The one availability rule for selling singles and sealed product (see
/// <see cref="StockAvailability"/>): a lot's free copies are its quantity − copies on open orders − copies held
/// at the kiosk. Listed copies can be sold like any other; they come back with their listing so the caller can
/// show it, and the sale marks the listing sold.</summary>
public sealed partial class SellableStockService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ICardService? cards = null,
    KioskService? kiosk = null,
    OmniCard.Web.Services.Pricing.PricingRuleService? pricing = null)
{
    /// <summary>Copies per lot that can't be sold again: on open orders, held by kiosk customers, or held for a customer
    /// (<see cref="StockAvailability.CustomerHeldCopies"/>; <paramref name="exceptCustomerId"/>'s own holds don't count,
    /// for a sale to that customer).</summary>
    public Dictionary<int, int> ReservedCopies(OmniCardDbContext ctx, int? exceptCustomerId = null)
    {
        var reserved = StockAvailability.CommittedCopies(ctx);
        StockAvailability.Add(reserved, StockAvailability.CustomerHeldCopies(ctx, exceptCustomerId: exceptCustomerId));
        return kiosk is null ? reserved : StockAvailability.Add(reserved, kiosk.HeldCopies(ctx));
    }

    /// <summary>Free copies of one lot (0 when it is gone, missing or traded away).</summary>
    public int Available(int lotId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var quantity = ctx.Lots.AsNoTracking()
            .Where(l => l.Id == lotId && !l.IsMissing && !l.IsTraded)
            .Select(l => (int?)l.Quantity)
            .FirstOrDefault();
        return quantity is int q ? Math.Max(0, q - ReservedCopies(ctx).GetValueOrDefault(lotId)) : 0;
    }

    public IReadOnlyList<SellableStock> Search(SellableStockQuery query)
    {
        using var ctx = dbFactory.CreateDbContext();
        var take = Math.Clamp(query.Take, 1, 100);
        var preferred = query.PreferredSiteId ?? 0;

        var lots = from lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, query.SiteIds)
                   where lot.Quantity > 0 && !lot.IsMissing && !lot.IsTraded
                   join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                   join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                   from c in cj.DefaultIfEmpty()
                   select new Row { Lot = lot, Product = p, SiteId = c == null ? Site.DefaultSiteId : c.SiteId, LocationName = c == null ? null : c.Name };

        // A product of no game (sleeves, board games, snacks) sells whatever game is picked.
        if (query.Game is CardGame game)
            lots = lots.Where(r => r.Product.Game == game || r.Product.Game == null);
        if (query.ListedOnly)
            lots = lots.Where(r => ctx.Listings.Any(l => l.LotId == r.Lot.Id
                && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked)));

        var text = (query.Query ?? "").Trim();
        if (LabelLotId(text) is int labelled)
            lots = lots.Where(r => r.Lot.Id == labelled);
        else
            foreach (var term in text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var pattern = $"%{EscapeLike(term)}%";
                var upc = IsUpc(term) ? $"%{SealedCatalogService.UpcKey(term)}" : null;
                var codeKey = ProductCodes.KeyOf(term);
                lots = lots.Where(r => EF.Functions.Like(r.Product.Name, pattern, "\\")
                    || EF.Functions.Like(r.Product.SetCode ?? "", pattern, "\\")
                    || EF.Functions.Like(r.Product.SetName ?? "", pattern, "\\")
                    || EF.Functions.Like(r.Product.Brand ?? "", pattern, "\\")
                    || r.Product.CollectorNumber == term
                    || r.Product.Sku == term
                    || r.Lot.CertNumber == term
                    || (upc != null && r.Product.Upc != null && EF.Functions.Like(r.Product.Upc, upc))
                    || (upc != null && ctx.ProductBarcodes.Any(b => b.ProductId == r.Product.Id && b.Key == codeKey)));
            }

        // A few more rows than asked for: some may have every copy reserved.
        var rows = lots
            .OrderBy(r => r.SiteId == preferred ? 0 : 1)
            .ThenBy(r => r.Product.Name).ThenBy(r => r.Product.SetCode).ThenBy(r => r.Lot.Id)
            .Take(take * 3 + 30)
            .ToList();
        if (rows.Count == 0) return [];
        return ToStock(ctx, rows, query.ListedOnly, query.ConditionPercent, take);
    }

    /// <summary>
    /// Sellable stock at <paramref name="siteId"/> for a scanned barcode, matched exactly: a card label link
    /// (<c>…/card/123</c>) is that lot; any other code finds every lot of the store products carrying it as their
    /// barcode (main or other, leading zeros ignored) or SKU (<see cref="ProductCodes"/>). A barcode is never a name
    /// search. Lots with every copy taken are kept (Available 0) so the caller can say so.
    /// </summary>
    public IReadOnlyList<SellableStock> ByCode(string code, int siteId, Func<string?, decimal>? conditionPercent = null)
    {
        var text = code.Trim();
        var labelled = LabelLotId(text);
        if (labelled is null && ProductCodes.KeyOf(text).Length == 0) return [];
        using var ctx = dbFactory.CreateDbContext();
        var productIds = labelled is null ? ProductCodes.FindIds(ctx, text) : [];
        if (labelled is null && productIds.Count == 0) return [];
        var lots = from lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, [siteId])
                   where lot.Quantity > 0 && !lot.IsMissing && !lot.IsTraded
                   join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                   join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                   from c in cj.DefaultIfEmpty()
                   select new Row { Lot = lot, Product = p, SiteId = c == null ? Site.DefaultSiteId : c.SiteId, LocationName = c == null ? null : c.Name };
        if (labelled is int lotId)
            lots = lots.Where(r => r.Lot.Id == lotId);
        else
            lots = lots.Where(r => productIds.Contains(r.Product.Id));
        var rows = lots.OrderBy(r => r.Lot.Id).Take(100).ToList();
        if (rows.Count == 0) return [];
        return ToStock(ctx, rows, listedOnly: false, conditionPercent, take: rows.Count, keepEmpty: true);
    }

    /// <summary>One lot as sellable stock (its listing, free copies and suggested price), or null when it is gone,
    /// missing or traded. <see cref="SellableStock.Available"/> may be 0.</summary>
    public SellableStock? Find(int lotId, Func<string?, decimal>? conditionPercent = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        var rows = (from lot in ctx.Lots.AsNoTracking()
                    where lot.Id == lotId && lot.Quantity > 0 && !lot.IsMissing && !lot.IsTraded
                    join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                    join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                    from c in cj.DefaultIfEmpty()
                    select new Row { Lot = lot, Product = p, SiteId = c == null ? Site.DefaultSiteId : c.SiteId, LocationName = c == null ? null : c.Name })
                   .ToList();
        return rows.Count == 0 ? null : ToStock(ctx, rows, listedOnly: false, conditionPercent, take: 1, keepEmpty: true).FirstOrDefault();
    }

    /// <summary>Several lots as sellable stock (see <see cref="Find"/>), keyed by lot id; lots gone, missing or traded are
    /// left out.</summary>
    public Dictionary<int, SellableStock> FindMany(IReadOnlyCollection<int> lotIds, Func<string?, decimal>? conditionPercent = null)
    {
        if (lotIds.Count == 0) return [];
        var ids = lotIds.Distinct().ToList();
        using var ctx = dbFactory.CreateDbContext();
        var rows = (from lot in ctx.Lots.AsNoTracking()
                    where ids.Contains(lot.Id) && lot.Quantity > 0 && !lot.IsMissing && !lot.IsTraded
                    join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                    join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                    from c in cj.DefaultIfEmpty()
                    select new Row { Lot = lot, Product = p, SiteId = c == null ? Site.DefaultSiteId : c.SiteId, LocationName = c == null ? null : c.Name })
                   .ToList();
        return rows.Count == 0
            ? []
            : ToStock(ctx, rows, listedOnly: false, conditionPercent, take: rows.Count, keepEmpty: true).ToDictionary(s => s.LotId);
    }

    private List<SellableStock> ToStock(OmniCardDbContext ctx, List<Row> rows, bool listedOnly,
        Func<string?, decimal>? conditionPercent, int take, bool keepEmpty = false)
    {
        var lotIds = rows.Select(r => r.Lot.Id).ToList();
        var listings = ctx.Listings.AsNoTracking()
            .Where(l => lotIds.Contains(l.LotId) && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
            .AsEnumerable()
            .GroupBy(l => l.LotId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Id).First());
        var reserved = ReservedCopies(ctx);
        var market = SinglesMarketPrices(rows.Where(r => r.Product.Category == ProductCategory.Single).ToList());
        // The counter's unlisted singles take the pricing rules' price first.
        var rulePrices = conditionPercent is not null && pricing is not null
            ? pricing.ShelfPrices(rows.Where(r => r.Product.Category == ProductCategory.Single && !listings.ContainsKey(r.Lot.Id))
                .Select(r => r.Lot.Id).ToList())
            : [];

        var result = new List<SellableStock>();
        foreach (var r in rows)
        {
            var listing = listings.GetValueOrDefault(r.Lot.Id);
            var copies = listedOnly && listing is not null ? Math.Min(r.Lot.Quantity, listing.Quantity) : r.Lot.Quantity;
            var available = Math.Max(0, copies - reserved.GetValueOrDefault(r.Lot.Id));
            if (available <= 0 && !keepEmpty) continue;

            var single = r.Product.Category == ProductCategory.Single;
            // A slab isn't worth the raw card's price: its listing's price, else the cashier types one.
            var slab = r.Lot.SlabLabel();
            decimal? marketPrice = slab is not null ? null : single ? market.GetValueOrDefault(r.Lot.Id) : r.Product.LastMarketPrice;
            if (marketPrice <= 0) marketPrice = null;
            var shelf = single && rulePrices.TryGetValue(r.Lot.Id, out var rulePrice)
                ? rulePrice
                : single && marketPrice is decimal m && conditionPercent is not null
                    ? Math.Round(m * conditionPercent(r.Lot.Condition) / 100m, 2, MidpointRounding.AwayFromZero)
                    : marketPrice;
            var price = listing?.ListedPrice ?? (single ? null : r.Product.SellPrice) ?? shelf ?? 0m;

            result.Add(new SellableStock(
                r.Lot.Id, r.Product.Category, slab is null ? r.Product.Name : $"{r.Product.Name} ({slab})", r.Product.SetName ?? "", r.Product.SetCode ?? "",
                r.Product.CollectorNumber, single ? r.Lot.Condition : null, single && r.Product.Foil,
                r.SiteId, available, price, marketPrice, listing,
                single ? r.Lot.Language : null, single ? r.Product.FoilType : null,
                r.LocationName, r.Lot.Section, r.Lot.Page, r.Lot.Slot));
            if (result.Count == take) break;
        }
        return result;
    }

    /// <summary>The catalog market price of each single's printing and finish, by lot id.</summary>
    private Dictionary<int, decimal> SinglesMarketPrices(List<Row> singles)
    {
        if (singles.Count == 0 || cards is null) return [];
        var asCards = singles.Select(r => CollectionCardMapper.ToDto(r.Lot, r.Product, 0m)).ToList();
        MarketPriceHydrator.Populate(cards, asCards);
        return asCards.ToDictionary(c => c.Id, c => c.MarketPrice);
    }

    /// <summary>What one copy of <paramref name="lot"/> (its product loaded; it needn't be saved) is worth now: a single's
    /// catalog price for its printing and finish, a store product's market price. Null for a slab or without a price.</summary>
    public decimal? MarketOf(InventoryLot lot)
    {
        if (lot.IsSlab()) return null;
        var market = lot.Product.Category == ProductCategory.Single
            ? SinglesMarketPrices([new Row { Lot = lot, Product = lot.Product }]).GetValueOrDefault(lot.Id)
            : lot.Product.LastMarketPrice;
        return market is > 0m ? market : null;
    }

    /// <summary>The lot id of a scanned card label (<c>https://…/card/123</c>), else null.</summary>
    public static int? LabelLotId(string text)
    {
        var m = LabelLink().Match(text);
        return m.Success && int.TryParse(m.Groups[1].Value, out var id) ? id : null;
    }

    private static bool IsUpc(string term) => term.Length >= 8 && term.All(char.IsAsciiDigit);

    private static string EscapeLike(string term) =>
        term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");

    [GeneratedRegex(@"/card/(\d+)/?$", RegexOptions.IgnoreCase)]
    private static partial Regex LabelLink();

    private sealed class Row
    {
        public required InventoryLot Lot { get; init; }
        public required Product Product { get; init; }
        public int SiteId { get; init; }
        public string? LocationName { get; init; }
    }
}
