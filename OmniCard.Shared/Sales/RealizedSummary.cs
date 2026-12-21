namespace OmniCard.Shared.Sales;

/// <summary>Realized P&amp;L. <see cref="TotalShrinkage"/> is what stolen, lost and damaged copies cost (non-voided
/// shrinkage write-offs that occurred in the period, <see cref="ShrinkageUnits"/> copies): an expense line of its own, so
/// <see cref="NetProfit"/> = proceeds − cost − fees − shrinkage.</summary>
public record RealizedSummary(
    int TotalSold,
    decimal TotalProceeds,
    decimal TotalCost,
    IReadOnlyList<RealizedLine> ByGame,
    decimal TotalFees = 0m,
    decimal TotalShippingCost = 0m,
    decimal TotalShippingCharged = 0m,
    IReadOnlyList<RealizedLine>? BySite = null,
    decimal TotalShrinkage = 0m,
    int ShrinkageUnits = 0)
{
    /// <summary>What the sales made after cost and fees, before shrinkage.</summary>
    public decimal GrossProfit => TotalProceeds - TotalCost - TotalFees;

    /// <summary>The realized P&amp;L's bottom line: proceeds − cost of goods − fees − shrinkage.</summary>
    public decimal NetProfit => GrossProfit - TotalShrinkage;
}
