using Microsoft.EntityFrameworkCore;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.eBay;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Helpers;

namespace OmniCard.Web.Services.Ebay;

/// <summary>
/// Ends a lot's for-sale listing everywhere: on eBay first (raw copies of one printing and condition share one
/// multi-quantity listing, so it's lowered while other copies stay listed and ended with the last), then here.
/// </summary>
public sealed class ListingEnder(
    IDbContextFactory<OmniCardDbContext> dbFactory, IListingService listings, IEbayListingService ebayListings, ICardService cards)
{
    /// <summary>
    /// Ends the lot's listing. Returns whether eBay took the change (true when it wasn't on eBay). With
    /// <paramref name="requireEbay"/> a refusal by eBay leaves the listing here as it was; otherwise it goes anyway.
    /// </summary>
    public async Task<bool> EndAsync(int lotId, bool requireEbay)
    {
        int? productId = null;
        string? condition = null;
        bool onEbay, slab = false;
        using (var ctx = dbFactory.CreateDbContext())
        {
            var lot = ctx.Lots.AsNoTracking().FirstOrDefault(l => l.Id == lotId);
            if (lot is not null) { productId = lot.ProductId; condition = lot.Condition; slab = lot.IsSlab(); }
            onEbay = ctx.Listings.AsNoTracking().Any(l => l.LotId == lotId
                && l.Channel == SalesChannel.Ebay
                && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked));
        }

        var ended = true;
        if (onEbay && productId is int pid)
        {
            // A slab has an eBay listing of its own; raw copies of one card share theirs.
            var backing = slab ? (BackingLotId: lotId, Price: 0m) : FindBacking(pid, condition);
            if (backing is not null)
            {
                var remaining = slab ? 0 : ActiveEbayQuantity(pid, condition, excludeLotId: lotId);
                if (remaining > 0)
                {
                    // Other identical copies remain — reduce the multi-quantity listing, don't end it.
                    var card = LoadSingle(backing.Value.BackingLotId);
                    ended = card is null
                        ? await ebayListings.SetQuantityAsync(backing.Value.BackingLotId, remaining) is null
                        : await ebayListings.UpdateQuantityAsync(card, new EbayListingOptions
                        {
                            Price = backing.Value.Price,
                            Quantity = remaining,
                            Condition = card.Condition,
                            Title = Title(card),
                            Description = Description(card),
                            EbayCategoryId = EbayListingService.SinglesCategoryId,
                        });
                }
                else
                {
                    // Last copy — end the eBay listing (removes the item from the marketplace).
                    using var ctx = dbFactory.CreateDbContext();
                    var ebay = ctx.EbayListings.AsNoTracking().FirstOrDefault(l => l.LotId == backing.Value.BackingLotId);
                    if (ebay is not null)
                        ended = await ebayListings.EndListingAsync(ebay);
                }
            }
        }

        if (ended || !requireEbay) listings.Unlist([lotId]);
        return ended;
    }

    /// <summary>Loads a single-card lot (with its product) as a <see cref="CollectionCard"/>, or null.
    /// The card's image is hydrated from the game catalog when the stored one is missing so the eBay
    /// listing always has a public photo URL (eBay rejects a publish with no photo — errorId 25002).</summary>
    public CollectionCard? LoadSingle(int lotId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var lot = ctx.Lots.AsNoTracking()
            .Include(l => l.Product)
            .FirstOrDefault(l => l.Id == lotId && l.Product.Category == ProductCategory.Single);
        if (lot is null)
            return null;

        var card = CollectionCardMapper.ToDto(lot, lot.Product, 0m);
        // Resolve a public CDN image from the catalog when the lot has none stored (scanned/imported
        // cards often do). eBay fetches listing photos from public URLs, so this is what lets a
        // relist/first-list actually publish instead of failing with "Add at least 1 photo".
        CardArtHydrator.HydrateMissingImageUris(cards, [card]);
        return card;
    }

    /// <summary>Total quantity of every lot of the same printing + condition currently listed on the
    /// eBay channel (optionally excluding one lot) — i.e. the quantity the eBay multi-quantity listing
    /// should show.</summary>
    public int ActiveEbayQuantity(int productId, string? condition, int? excludeLotId = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        return (from listing in ctx.Listings.AsNoTracking()
                where listing.Channel == SalesChannel.Ebay
                    && (listing.Status == ListingStatus.Listed || listing.Status == ListingStatus.Picked)
                join lot in ctx.Lots.AsNoTracking() on listing.LotId equals lot.Id
                where lot.ProductId == productId && lot.Condition == condition && lot.GradingCompany == null
                    && (excludeLotId == null || lot.Id != excludeLotId)
                select (int?)listing.Quantity).Sum() ?? 0;
    }

    /// <summary>The lot whose SKU backs the live eBay listing for a printing + condition (the one that
    /// owns the eBay inventory item), plus its listed price; null if none.</summary>
    public (int BackingLotId, decimal Price)? FindBacking(int productId, string? condition)
    {
        using var ctx = dbFactory.CreateDbContext();
        var match =
            (from e in LiveOnEbay(ctx)
             join l in ctx.Lots.AsNoTracking() on e.LotId equals l.Id
             where l.ProductId == productId && l.Condition == condition && l.GradingCompany == null
             select new { l.Id, e.ListedPrice }).FirstOrDefault();
        return match is null ? null : (match.Id, match.ListedPrice);
    }

    /// <summary>The eBay listings buyers can see now.</summary>
    public static IQueryable<EbayListing> LiveOnEbay(OmniCardDbContext ctx) =>
        ctx.EbayListings.AsNoTracking().Where(e => e.EbayItemId != "" && e.Status != EbayListingStatus.Ended && e.Status != EbayListingStatus.Sold);

    // eBay listing titles are capped at 80 characters.
    public static string Title(CollectionCard card)
    {
        var parts = new List<string> { card.Name };
        // The grade goes first: a long set name must not push it past the title limit.
        if (card.GradingCompany is { } company) parts.Insert(0, $"{GradingCompanies.Label(company)} {card.Grade}".Trim());
        if (!string.IsNullOrWhiteSpace(card.SetName)) parts.Add(card.SetName);
        if (!string.IsNullOrWhiteSpace(card.Number)) parts.Add($"#{card.Number}");
        if (card.IsFoil) parts.Add("Foil");
        // Buyers filter on language — call out a non-English copy in the title as well as the aspect.
        if (!CardLanguages.IsEnglish(card.Language)) parts.Add(EbayListingService.EbayLanguageAspect(card.Language));
        if (!card.IsSlab() && !string.IsNullOrWhiteSpace(card.Condition)) parts.Add(card.Condition);
        var title = string.Join(" ", parts);
        return title.Length <= 80 ? title : title[..80];
    }

    public static string Description(CollectionCard card)
    {
        var foil = card.IsFoil
            ? (string.IsNullOrWhiteSpace(card.FoilType) ? "Foil" : card.FoilType)
            : "Non-foil";
        var set = string.IsNullOrWhiteSpace(card.SetName) ? "" : $" — {card.SetName}";
        var num = string.IsNullOrWhiteSpace(card.Number) ? "" : $" (#{card.Number})";
        var rarity = string.IsNullOrWhiteSpace(card.Rarity) ? "" : $" {card.Rarity}.";
        var state = card.GradingCompany is { } company
            ? $"graded {GradingCompanies.Label(company)} {card.GradeDescription ?? card.Grade}{(card.CertNumber is null ? "" : $", certification number {card.CertNumber}")}"
            : $"condition {card.Condition}";
        return $"{card.Name}{set}{num}. {foil}, {state}.{rarity}".Trim();
    }
}
