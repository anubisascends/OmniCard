namespace OmniCard.Shared.Inventory;

/// <summary>What the stock in view is worth. The totals include <paramref name="InTransitUnits"/>: copies on their way
/// between two sites in view.</summary>
public record InventoryValuation(int TotalUnits, decimal TotalCost, decimal TotalMarket, int InTransitUnits = 0);
