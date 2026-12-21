using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales.Ebay;

/// <summary>What an engagement sync changed.</summary>
public sealed record EbayEngagementResult(int Updated, int Relisted, IReadOnlyList<int> EndedLotIds)
{
    /// <summary>Listings lowered or ended because the lot no longer had the copies eBay offered.</summary>
    public int Lowered { get; init; }
}

/// <summary>A live eBay listing offering <see cref="OnEbay"/> copies when the lot has <see cref="Left"/> for it.</summary>
public sealed record EbayOversold(int LotId, string ItemId, int OnEbay, int Left);

/// <summary>
/// Writes eBay's watcher counts and traffic onto <see cref="EbayListing"/>s, and lines OmniCard's eBay listings up with
/// eBay's live list: a listing OmniCard marked Sold that eBay still offers (the order was cancelled) is live again, and
/// a live one eBay no longer has (ended on eBay) is Ended, unless an open order is still waiting on it.
/// </summary>
public static class EbayEngagementUpdater
{
    /// <summary>A listing this young may not be in eBay's list yet: it is never taken as ended.</summary>
    public static readonly TimeSpan NewListingGrace = TimeSpan.FromHours(2);

    /// <summary>Applies the full live list (<paramref name="active"/> must be every page, or nothing is ended).</summary>
    public static EbayEngagementResult ApplyActive(OmniCardDbContext ctx, IReadOnlyList<EbayActiveItem> active, DateTime now)
    {
        var byItem = active.GroupBy(a => a.ItemId).ToDictionary(g => g.Key, g => g.First());
        var listings = ctx.EbayListings
            .Where(e => e.EbayItemId != "" && (e.Status == EbayListingStatus.Active || e.Status == EbayListingStatus.Sold))
            .ToList();
        var lotsOnOpenEbayOrders =
            (from line in StockAvailability.OpenLines(ctx)
             join order in ctx.Orders on line.OrderId equals order.Id
             where order.Channel == SalesChannel.Ebay
             select line.LotId!.Value).Distinct().ToHashSet();

        int updated = 0, relisted = 0;
        var ended = new List<int>();
        foreach (var listing in listings)
        {
            if (byItem.TryGetValue(listing.EbayItemId, out var item))
            {
                listing.WatchCount = item.WatchCount;
                listing.EngagementSyncedAt = now;
                if (listing.Status == EbayListingStatus.Sold && item.QuantityAvailable > 0 && !lotsOnOpenEbayOrders.Contains(listing.LotId))
                {
                    listing.Status = EbayListingStatus.Active;
                    listing.EndTime = null;
                    relisted++;
                }
                updated++;
            }
            else if (listing.Status == EbayListingStatus.Active
                     && !lotsOnOpenEbayOrders.Contains(listing.LotId)
                     && (listing.StartTime ?? listing.CreatedAt) < now - NewListingGrace)
            {
                listing.Status = EbayListingStatus.Ended;
                listing.EndTime = now;
                listing.WatchCount = null;
                ended.Add(listing.LotId);
            }
        }
        ctx.SaveChanges();
        return new EbayEngagementResult(updated, relisted, ended);
    }

    /// <summary>
    /// Live eBay listings offering more copies than the lot still has for eBay: copies gone some other way (a location
    /// audit's cards not found, a hand edit, a deleted lot) since the listing was made. A lot's copies for eBay are its
    /// quantity less <paramref name="reserved"/> (every open order, eBay's included, since eBay's own count already
    /// dropped what it sold, plus holds); a missing, traded or deleted lot has none. Copies sold in-store are lowered
    /// at once by <c>SaleRecorder</c>; this catches the rest on the next sync.
    /// </summary>
    public static IReadOnlyList<EbayOversold> Oversold(
        OmniCardDbContext ctx, IReadOnlyList<EbayActiveItem> active, IReadOnlyDictionary<int, int> reserved)
    {
        var onEbay = active.Where(a => a.QuantityAvailable > 0)
            .GroupBy(a => a.ItemId).ToDictionary(g => g.Key, g => g.First().QuantityAvailable);
        if (onEbay.Count == 0) return [];
        var listings = ctx.EbayListings.AsNoTracking()
            .Where(e => e.Status == EbayListingStatus.Active && e.EbayItemId != "")
            .Select(e => new { e.LotId, e.EbayItemId })
            .ToList()
            .Where(e => onEbay.ContainsKey(e.EbayItemId))
            .ToList();
        var lotIds = listings.Select(l => l.LotId).ToList();
        var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id))
            .Select(l => new { l.Id, l.Quantity, l.IsMissing, l.IsTraded })
            .ToDictionary(l => l.Id);

        var result = new List<EbayOversold>();
        foreach (var listing in listings)
        {
            var left = lots.TryGetValue(listing.LotId, out var lot) && !lot.IsMissing && !lot.IsTraded
                ? Math.Max(0, lot.Quantity - reserved.GetValueOrDefault(listing.LotId))
                : 0;
            var offered = onEbay[listing.EbayItemId];
            if (offered > left)
                result.Add(new EbayOversold(listing.LotId, listing.EbayItemId, offered, left));
        }
        return result;
    }

    public static int ApplyTraffic(OmniCardDbContext ctx, IReadOnlyList<EbayTrafficSnapshot> traffic, DateTime now)
    {
        var byItem = traffic.GroupBy(t => t.ItemId).ToDictionary(g => g.Key, g => g.Last());
        var ids = byItem.Keys.ToList();
        var listings = ctx.EbayListings.Where(e => ids.Contains(e.EbayItemId)).ToList();
        foreach (var listing in listings)
        {
            var t = byItem[listing.EbayItemId];
            listing.ViewCount = t.Views;
            listing.ImpressionCount = t.Impressions;
            listing.ConversionRate = t.ConversionRate;
            listing.ViewSourcesJson = JsonSerializer.Serialize(new
            {
                search = t.ViewsSearch,
                direct = t.ViewsDirect,
                store = t.ViewsStore,
                offEbay = t.ViewsOffEbay,
                otherEbay = t.ViewsOtherEbay,
            });
            listing.EngagementSyncedAt = now;
        }
        ctx.SaveChanges();
        return listings.Count;
    }

    public static int ApplyOfferEligibility(OmniCardDbContext ctx, IReadOnlyCollection<string> eligibleItemIds)
    {
        var eligible = eligibleItemIds.ToHashSet(StringComparer.Ordinal);
        var listings = ctx.EbayListings.Where(e => e.Status == EbayListingStatus.Active || e.OfferEligible).ToList();
        var changed = 0;
        foreach (var listing in listings)
        {
            var now = listing.Status == EbayListingStatus.Active && eligible.Contains(listing.EbayItemId);
            if (listing.OfferEligible == now) continue;
            listing.OfferEligible = now;
            changed++;
        }
        ctx.SaveChanges();
        return changed;
    }
}
