using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales.CardNexus;

/// <summary>
/// Books what CardNexus gave back to buyers (<see cref="CardNexusOrder.Refunded"/>) for the reports, without saying which
/// copies it was for: CardNexus doesn't tell, and the copies can still be taken back with Return items. What such a return
/// gave back is the same money, so only the rest is booked, and a return made later takes its part out again. A refund in
/// another currency counts at the rate of its sale, so giving everything back leaves nothing.
/// </summary>
public static class CardNexusRefundLedger
{
    /// <summary>Brings the entries up to date with every refunded sale. Called by one thread (the order worker).</summary>
    public static int Settle(OmniCardDbContext ctx, DateTime now)
    {
        var rows = (from c in ctx.CardNexusOrders.AsNoTracking()
                    where c.Refunded > 0m && c.OrderId != null
                    join o in ctx.Orders.AsNoTracking() on c.OrderId equals o.Id
                    select new { Sale = c, Order = o }).ToList();
        var added = 0;
        foreach (var chunk in rows.Chunk(500))
        {
            var orderIds = chunk.Select(r => r.Order.Id).ToList();
            var lines = ctx.OrderLines.AsNoTracking().Where(l => orderIds.Contains(l.OrderId)).ToList().ToLookup(l => l.OrderId);
            var returned = ctx.OrderReturns.AsNoTracking().Where(r => orderIds.Contains(r.OrderId))
                .Select(r => new { r.OrderId, r.RefundTotal }).ToList().ToLookup(r => r.OrderId, r => r.RefundTotal);
            var booked = ctx.CardNexusRefundEntries.AsNoTracking().Where(e => orderIds.Contains(e.OrderId)).ToList().ToLookup(e => e.OrderId);
            foreach (var row in chunk)
            {
                var (goods, shipping) = Owed(row.Order, [.. lines[row.Order.Id]], row.Sale.ToStore(row.Sale.Refunded), returned[row.Order.Id].Sum(), row.Sale.ShippingManagedByCardNexus);
                goods -= booked[row.Order.Id].Sum(e => e.Goods);
                shipping -= booked[row.Order.Id].Sum(e => e.Shipping);
                if (goods == 0m && shipping == 0m) continue;
                ctx.CardNexusRefundEntries.Add(new CardNexusRefundEntry
                {
                    CardNexusOrderId = row.Sale.Id, OrderId = row.Order.Id, Goods = goods, Shipping = shipping, CreatedAt = now,
                });
                added++;
            }
        }
        if (added > 0) ctx.SaveChanges();
        return added;
    }

    /// <summary>What should be booked in all. Nothing for a sale the reports don't count (it never shipped), and never more
    /// than they count for it.</summary>
    internal static (decimal Goods, decimal Shipping) Owed(Order order, IReadOnlyList<OrderLine> lines, decimal refunded, decimal returned, bool shippingManagedByCardNexus)
    {
        var sold = order.Status is OrderStatus.Shipped or OrderStatus.Completed;
        var value = lines.Count == 0 ? (sold ? order.ImportedProductValue ?? 0m : 0m)
            : lines.Where(l => sold || l.StockRecordedAt != null).Sum(l => Math.Max(0m, l.NetTotal));
        var left = Math.Max(0m, refunded - returned);
        var goods = Math.Min(left, Math.Max(0m, value - returned));
        // Shipping the buyer paid CardNexus for was never the seller's.
        var shipping = sold && !shippingManagedByCardNexus ? Math.Min(left - goods, order.ShippingChargedToBuyer) : 0m;
        return (goods, shipping);
    }
}
