using OmniCard.Collection.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales;

/// <summary>Lines whose stock <see cref="SaleRecorder.TakeOut"/> took out, and the eBay listings to end once the
/// caller has saved.</summary>
public sealed record RecordedSale(IReadOnlyList<OrderLine> Lines, IReadOnlyList<EbayListing> EbayToEnd);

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
        if (lotIds.Count == 0) return new RecordedSale([], []);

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
        return new RecordedSale(recorded, ebayToEnd);
    }

    /// <summary>After the sale is saved: each sold lot's active listing is marked Sold (or shrunk to the copies
    /// left), and live eBay listings are ended. Best-effort: a failure is logged, never thrown.</summary>
    public async Task FinishAsync(RecordedSale sale)
    {
        foreach (var line in sale.Lines)
        {
            try
            {
                listingService.MarkSold(line.LotId!.Value, line.Id);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Marking the listing of lot {LotId} sold (order line {LineId}) failed.", line.LotId, line.Id);
            }
        }

        // Auto-end any active eBay listing for the sold lots so it can't double-sell. A failure never blocks the
        // sale: it's logged with the item id so the still-live listing can be ended by hand on eBay.
        foreach (var listing in sale.EbayToEnd)
        {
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
