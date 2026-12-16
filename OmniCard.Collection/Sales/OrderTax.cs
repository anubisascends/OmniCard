using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales;

/// <summary>
/// How a recorded sale's tax splits over its lines. A sale completed with departments stores each line's tax
/// (<see cref="OrderLine.TaxAmount"/>) and rate (<see cref="OrderLine.TaxRatePercent"/>); an older one has only the
/// order's <see cref="Order.TaxTotal"/> at <see cref="Order.TaxRate"/>, shared over its taxable lines by net value
/// (as the receipt always did). Returns, reports and receipts read the split here so they agree.
/// </summary>
public static class OrderTax
{
    /// <summary>Each line's share of the order's tax (lines with none are left out).</summary>
    public static Dictionary<int, decimal> LineShares(Order order, IReadOnlyList<OrderLine> lines)
    {
        if (lines.Any(l => l.TaxAmount is not null))
            return lines.Where(l => l.TaxAmount is decimal t && t != 0m).ToDictionary(l => l.Id, l => l.TaxAmount!.Value);
        var taxed = lines.Where(l => l.Taxable && l.GiftCardId is null).ToList();
        if (order.TaxTotal == 0m || taxed.Count == 0) return [];
        var shares = CheckoutMath.Share(order.TaxTotal, taxed.Select(l => Math.Max(0m, l.NetTotal)).ToList());
        return taxed.Select((l, i) => (l.Id, shares[i])).ToDictionary(x => x.Id, x => x.Item2);
    }

    /// <summary>The order's tax per rate, lowest first: one group at <see cref="Order.TaxRate"/> for a sale recorded
    /// before departments (or with one rate).</summary>
    public static IReadOnlyList<CheckoutTaxGroup> Groups(Order order, IReadOnlyList<OrderLine> lines)
    {
        var recorded = lines.Where(l => l.TaxAmount is decimal t && t != 0m && l.TaxRatePercent is not null).ToList();
        if (recorded.Count == 0 || recorded.Sum(l => l.TaxAmount!.Value) != order.TaxTotal)
            return order.TaxTotal == 0m ? [] : [new CheckoutTaxGroup(order.TaxRate, lines.Where(l => l.Taxable && l.GiftCardId is null).Sum(l => l.NetTotal), order.TaxTotal)];
        return recorded.GroupBy(l => l.TaxRatePercent!.Value).OrderBy(g => g.Key)
            .Select(g => new CheckoutTaxGroup(g.Key, g.Sum(l => l.NetTotal), g.Sum(l => l.TaxAmount!.Value)))
            .ToList();
    }
}
