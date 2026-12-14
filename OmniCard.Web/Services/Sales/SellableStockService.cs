using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection;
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

namespace OmniCard.Web.Services.Sales;

/// <summary>What a search for stock to sell asks for.</summary>
/// <param name="Query">Words matched against name, set code and set name (every word must match); a word may
/// also be a collector number, a UPC (8+ digits, leading zeros ignored) or a card label's link
/// (<c>…/card/123</c>), which finds that copy alone.</param>
/// <param name="SiteIds">Sites whose copies may be offered (null = every site).</param>
/// <param name="PreferredSiteId">The sale's site: its copies come first and the others carry their site's name.</param>
/// <param name="ListedOnly">Only copies listed for sale (the order editor's default); else every copy in stock.</param>
public sealed record SellableStockQuery(
    string? Query,
    CardGame? Game,
    IReadOnlyCollection<int>? SiteIds,
    int? PreferredSiteId = null,
    bool ListedOnly = true,
    int Take = 20);

/// <summary>A lot with copies free to sell. <see cref="Available"/> already leaves out copies on open orders
/// and kiosk holds (and, for a listed-only search, copies beyond the listing). <see cref="Price"/> is the
/// suggested unit price: the listing's price when listed, else a sealed product's shelf price, else the market
/// price.</summary>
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
    Listing? Listing);

/// <summary>The one availability rule for selling singles and sealed product (see
/// <see cref="StockAvailability"/>): a lot's free copies are its quantity − copies on open orders − copies held
/// at the kiosk. Listed copies can be sold like any other; they come back with their listing so the caller can
/// show it, and the sale marks the listing sold.</summary>
public sealed partial class SellableStockService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ICardService? cards = null,
    KioskService? kiosk = null)
{
    /// <summary>Copies per lot that can't be sold again: on open orders or held by kiosk customers.</summary>
    public Dictionary<int, int> ReservedCopies(OmniCardDbContext ctx)
    {
        var reserved = StockAvailability.CommittedCopies(ctx);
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
                   select new Row { Lot = lot, Product = p, SiteId = c == null ? Site.DefaultSiteId : c.SiteId };

        if (query.Game is CardGame game)
            lots = lots.Where(r => r.Product.Game == game);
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
                lots = lots.Where(r => EF.Functions.Like(r.Product.Name, pattern, "\\")
                    || EF.Functions.Like(r.Product.SetCode ?? "", pattern, "\\")
                    || EF.Functions.Like(r.Product.SetName ?? "", pattern, "\\")
                    || r.Product.CollectorNumber == term
                    || (upc != null && r.Product.Upc != null && EF.Functions.Like(r.Product.Upc, upc)));
            }

        // A few more rows than asked for: some may have every copy reserved.
        var rows = lots
            .OrderBy(r => r.SiteId == preferred ? 0 : 1)
            .ThenBy(r => r.Product.Name).ThenBy(r => r.Product.SetCode).ThenBy(r => r.Lot.Id)
            .Take(take * 3 + 30)
            .ToList();
        if (rows.Count == 0) return [];

        var lotIds = rows.Select(r => r.Lot.Id).ToList();
        var listings = ctx.Listings.AsNoTracking()
            .Where(l => lotIds.Contains(l.LotId) && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
            .AsEnumerable()
            .GroupBy(l => l.LotId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Id).First());
        var reserved = ReservedCopies(ctx);
        var market = SinglesMarketPrices(rows.Where(r => r.Product.Category == ProductCategory.Single).ToList());

        var result = new List<SellableStock>();
        foreach (var r in rows)
        {
            var listing = listings.GetValueOrDefault(r.Lot.Id);
            var copies = query.ListedOnly && listing is not null ? Math.Min(r.Lot.Quantity, listing.Quantity) : r.Lot.Quantity;
            var available = copies - reserved.GetValueOrDefault(r.Lot.Id);
            if (available <= 0) continue;

            var single = r.Product.Category == ProductCategory.Single;
            decimal? marketPrice = single ? market.GetValueOrDefault(r.Lot.Id) : r.Product.LastMarketPrice;
            if (marketPrice <= 0) marketPrice = null;
            var price = listing?.ListedPrice ?? (single ? null : r.Product.SellPrice) ?? marketPrice ?? 0m;

            result.Add(new SellableStock(
                r.Lot.Id, r.Product.Category, r.Product.Name, r.Product.SetName ?? "", r.Product.SetCode ?? "",
                r.Product.CollectorNumber, single ? r.Lot.Condition : null, single && r.Product.Foil,
                r.SiteId, available, price, marketPrice, listing));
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
    }
}
