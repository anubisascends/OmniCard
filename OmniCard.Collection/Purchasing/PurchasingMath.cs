using OmniCard.Collection.Sales;
using OmniCard.Shared.Purchasing;

namespace OmniCard.Collection.Purchasing;

/// <summary>Money rules of a purchase order.</summary>
public static class PurchasingMath
{
    /// <summary>What the lines come to before shipping and fees (by quantity ordered).</summary>
    public static decimal Subtotal(IEnumerable<PurchaseOrderLine> lines) =>
        lines.Sum(l => l.QuantityOrdered * l.UnitCost);

    /// <summary>One copy's cost with its share of the order's shipping and fees, shared by ordered value: every
    /// line pays the same percentage on top, so a copy costs the same whenever it arrives. With no value to share
    /// by (everything free), the extras go on the copies equally.</summary>
    public static decimal LandedUnitCost(PurchaseOrderLine line, IReadOnlyCollection<PurchaseOrderLine> lines, decimal shipping, decimal fees)
    {
        var extras = shipping + fees;
        if (extras == 0m) return CheckoutMath.Round(line.UnitCost);
        var subtotal = Subtotal(lines);
        if (subtotal > 0m)
            return CheckoutMath.Round(line.UnitCost * (1m + extras / subtotal));
        var copies = lines.Sum(l => l.QuantityOrdered);
        return copies > 0 ? CheckoutMath.Round(line.UnitCost + extras / copies) : CheckoutMath.Round(line.UnitCost);
    }

    /// <summary>The status a purchase order that isn't Draft or Cancelled has from what's arrived.</summary>
    public static PurchaseOrderStatus StatusFromReceipts(IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        if (lines.Count > 0 && lines.All(l => l.QuantityReceived >= l.QuantityOrdered))
            return PurchaseOrderStatus.Received;
        return lines.Any(l => l.QuantityReceived > 0) ? PurchaseOrderStatus.PartlyReceived : PurchaseOrderStatus.Ordered;
    }

    /// <summary>How many to order to bring a product back up to <paramref name="orderUpTo"/>.</summary>
    public static int Suggested(int onHand, int onOrder, int orderUpTo) => Math.Max(0, orderUpTo - onHand - onOrder);
}
