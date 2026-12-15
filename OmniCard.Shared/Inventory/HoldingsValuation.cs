namespace OmniCard.Shared.Inventory;

/// <summary>The value of copies held. Market totals count bulk singles at the bulk rate
/// (<see cref="Pricing.BulkRules"/>): <see cref="BulkUnits"/> copies worth <see cref="BulkValue"/> in all, of
/// which <see cref="UnpricedBulkUnits"/> had no market price.</summary>
public record HoldingsValuation(
    int TotalUnits,
    decimal TotalCost,
    decimal TotalMarket,
    IReadOnlyList<ValuationLine> ByGame,
    IReadOnlyList<ValuationLine> ByCategory,
    IReadOnlyList<ValuationLine> ByLocation,
    IReadOnlyList<ValuationLine>? BySite = null,
    int BulkUnits = 0,
    decimal BulkValue = 0m,
    int UnpricedBulkUnits = 0);
