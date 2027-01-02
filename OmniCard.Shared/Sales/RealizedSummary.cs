namespace OmniCard.Shared.Sales;

/// <summary>Realized P&amp;L. <see cref="TotalShrinkage"/> is what stolen, lost and damaged copies cost (non-voided
/// shrinkage write-offs that occurred in the period, <see cref="ShrinkageUnits"/> copies): an expense line of its own, so
/// <see cref="NetProfit"/> = proceeds − cost − fees − marketplace refunds − shrinkage. <see cref="TotalMarketplaceRefunds"/> is what
/// CardNexus gave back to buyers for items without a return in OmniCard (those are off <see cref="TotalProceeds"/> already).</summary>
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
    int ShrinkageUnits = 0,
    decimal TotalMarketplaceRefunds = 0m)
{
    /// <summary>What the sales made after cost and fees, before marketplace refunds and shrinkage.</summary>
    public decimal GrossProfit => TotalProceeds - TotalCost - TotalFees;

    /// <summary>The realized P&amp;L's bottom line: proceeds − cost of goods − fees − marketplace refunds − shrinkage.</summary>
    public decimal NetProfit => GrossProfit - TotalMarketplaceRefunds - TotalShrinkage;
}
