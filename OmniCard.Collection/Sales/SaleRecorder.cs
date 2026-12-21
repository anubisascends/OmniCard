using OmniCard.Collection.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales;

/// <summary>Lines whose stock <see cref="SaleRecorder.TakeOut"/> took out, and what to do to the live eBay listings of
/// their lots once the caller has saved.</summary>
public sealed record RecordedSale(IReadOnlyList<OrderLine> Lines, IReadOnlyList<EbayListingFollowUp> Ebay)
{
    /// <summary>The order came from eBay: its copies sold through the eBay listing itself.</summary>
    public bool SoldOnEbay { get; init; }
}

/// <summary>A live eBay listing of a lot that just sold copies: eBay should offer <see cref="CopiesLeft"/> (0 = end it),
/// unless the sale was eBay's own (<see cref="Leave"/>: eBay already took the copies off).</summary>
public sealed record EbayListingFollowUp(EbayListing Listing, int CopiesLeft, int CopiesBefore, bool Leave)
{
    /// <summary>The listings the sale ends (kept for callers that only end).</summary>
    public bool Ends => !Leave && CopiesLeft <= 0;
}

/// <summary>
/// The one way a sale takes its copies out of stock, shared by shipping an order and completing a counter sale so
/// both end the same way: each line not yet recorded writes a Sell movement (at the line's net price per copy,
/// after discounts), takes its copies off the lot (removing an emptied lot) and gets
/// <see cref="OrderLine.StockRecordedAt"/>; after the caller saves, <see cref="FinishAsync"/> marks listings
/// sold (or shrinks them) and ends live eBay listings.
/// </summary>
public sealed class SaleRecorder(IListingService listingService, IEbayListingService ebayListingService, ILogger logger)
{
    /// <summary>Takes out the stock of <paramref name="lines"/> (tracked in <paramref name="ctx"/>) that hasn't gone
    /// out yet. Nothing is saved: the caller saves (in its own transaction) and then calls
    /// <see cref="FinishAsync"/>.</summary>
    public RecordedSale TakeOut(OmniCardDbContext ctx, Order order, IEnumerable<OrderLine> lines, DateTime now)
    {
        var pending = lines.Where(l => l.StockRecordedAt is null && l.LotId is not null).ToList();
        var lotIds = pending.Select(l => l.LotId!.Value).Distinct().ToList();
        if (lotIds.Count == 0) return new RecordedSale([], []) { SoldOnEbay = order.Channel == SalesChannel.Ebay };

        // Capture active eBay listings BEFORE the lots are removed: removing a lot cascade-deletes its
        // EbayListing row.
        var ebayToEnd = ctx.EbayListings.AsNoTracking()
            .Where(e => lotIds.Contains(e.LotId) && e.Status == EbayListingStatus.Active)
            .ToList();
        var lots = ctx.Lots.Where(l => lotIds.Contains(l.Id)).ToDictionary(l => l.Id);
        // The department each line sells under, kept as it is now (renames and moves later don't change it).
        DepartmentLookup.Snapshot(ctx, pending);

        var recorded = new List<OrderLine>();
        foreach (var line in pending)
        {
            if (!lots.TryGetValue(line.LotId!.Value, out var lot) || ctx.Entry(lot).State == EntityState.Deleted)
                continue;

            // Record the sale first (scalar values survive the lot removal below).
            line.StockRecordedAt = now;
            line.LocationIdSnapshot = lot.LocationId;
            line.SectionSnapshot = lot.Section;
            line.PageSnapshot = lot.Page;
            line.SlotSnapshot = lot.Page is null ? null : lot.Slot;
            // Realized profit reads this line's cost: take the lot's as it is when the copies go out.
            line.UnitCostSnapshot = lot.UnitCost ?? line.UnitCostSnapshot;
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = lot.ProductId,
                LotId = lot.Id,
                OrderLineId = line.Id,
                Type = MovementType.Sell,
                Quantity = line.Quantity,
                UnitValue = Math.Round(line.NetUnitPrice, 4, MidpointRounding.AwayFromZero),
                Timestamp = now,
                Note = order.OrderNumber ?? $"Order {order.Id}",
            });

            lot.Quantity -= line.Quantity;
            if (lot.Quantity <= 0)
                ctx.Lots.Remove(lot);
            recorded.Add(line);
        }

        // What each live eBay listing should offer now: the copies its lot has left, never more than were listed on
        // eBay (the lot's unlisted copies sell first). An eBay order's own listing is eBay's to change.
        var soldOnEbay = order.Channel == SalesChannel.Ebay;
        var listedOnEbay = ebayToEnd.Count == 0
            ? []
            : ctx.Listings.AsNoTracking()
                .Where(l => lotIds.Contains(l.LotId) && l.Channel == SalesChannel.Ebay
                            && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
                .GroupBy(l => l.LotId).Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity) })
                .ToDictionary(x => x.Key, x => x.Quantity);
        var followUps = ebayToEnd.Select(e =>
        {
            var lot = lots.GetValueOrDefault(e.LotId);
            var left = lot is null || ctx.Entry(lot).State == EntityState.Deleted ? 0 : lot.Quantity;
            var before = listedOnEbay.TryGetValue(e.LotId, out var q) ? q : left;
            return new EbayListingFollowUp(e, Math.Min(left, before), before, soldOnEbay);
        }).ToList();
        return new RecordedSale(recorded, followUps) { SoldOnEbay = soldOnEbay };
    }

    /// <summary>After the sale is saved: each sold lot's active listing is marked Sold (or shrunk to the copies
    /// left), and live eBay listings are ended. Best-effort: a failure is logged, never thrown.</summary>
    public async Task FinishAsync(RecordedSale sale)
    {
        foreach (var line in sale.Lines)
        {
            try
            {
                // An eBay order sold the eBay-listed copies themselves; any other sale takes unlisted copies first.
                if (sale.SoldOnEbay)
                    listingService.MarkSold(line.LotId!.Value, line.Id, line.Quantity);
                else
                    listingService.MarkSold(line.LotId!.Value, line.Id);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Marking the listing of lot {LotId} sold (order line {LineId}) failed.", line.LotId, line.Id);
            }
        }

        // Keep eBay from selling copies that are gone: end a listing with none left, else lower its quantity. A failure
        // never blocks the sale: it's logged with the item id so the listing can be fixed by hand on eBay.
        foreach (var followUp in sale.Ebay.Where(f => !f.Leave))
        {
            var listing = followUp.Listing;
            if (followUp.CopiesLeft > 0)
            {
                if (followUp.CopiesLeft >= followUp.CopiesBefore) continue; // unlisted copies sold: eBay's stay right
                try
                {
                    var error = await ebayListingService.SetQuantityAsync(listing.LotId, followUp.CopiesLeft);
                    if (error is not null)
                        logger.LogError("Lowering eBay listing {ItemId} (lot {LotId}) to {Copies} after a sale FAILED ({Error}) — change it on eBay.",
                            listing.EbayItemId, listing.LotId, followUp.CopiesLeft, error);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Lowering eBay listing {ItemId} (lot {LotId}) after a sale threw — change it on eBay.", listing.EbayItemId, listing.LotId);
                }
                continue;
            }
            try
            {
                var ended = await ebayListingService.EndListingAsync(listing);
                if (!ended)
                    logger.LogError("Auto-end of eBay listing {ItemId} (lot {LotId}) after sale FAILED — end it manually on eBay.", listing.EbayItemId, listing.LotId);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Auto-end of eBay listing {ItemId} (lot {LotId}) after sale threw — end it manually on eBay.", listing.EbayItemId, listing.LotId);
            }
        }
    }
}
