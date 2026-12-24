using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Slabs;

namespace OmniCard.Collection.Sales;

/// <summary>Builds an order line for copies of a lot, with the snapshots a receipt, a return and a margin report
/// need (the lot may be gone by then).</summary>
public static class OrderLineFactory
{
    public static OrderLine For(int orderId, InventoryLot lot, Product? product, int quantity, decimal unitSalePrice) => new()
    {
        OrderId = orderId,
        LotId = lot.Id,
        ProductId = lot.ProductId,
        NameSnapshot = lot.SlabLabel() is { } slab ? $"{product?.Name} ({slab})" : product?.Name ?? "",
        SlabSnapshot = lot.Slab?.ToJson(),
        SetSnapshot = product?.SetName,
        ConditionSnapshot = lot.Condition,
        IsFoilSnapshot = product?.Foil ?? false,
        FoilTypeSnapshot = product?.FoilType,
        LanguageSnapshot = lot.Language,
        UnitCostSnapshot = lot.UnitCost,
        LocationIdSnapshot = lot.LocationId,
        SectionSnapshot = lot.Section,
        PageSnapshot = lot.Page,
        SlotSnapshot = lot.Page is null ? null : lot.Slot,
        Quantity = quantity,
        UnitSalePrice = unitSalePrice,
    };
}
