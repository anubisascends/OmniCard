using OmniCard.Shared.Inventory;
using OmniCard.Shared.Slabs;

namespace OmniCard.Data.Locations;

/// <summary>How a movement's item describes its copies (<see cref="LocationMovementItem.DetailSnapshot"/>); two lots of
/// one product with the same text are interchangeable copies.</summary>
public static class LocationMoveDetails
{
    /// <summary>What tells this copy apart: set, number, finish, condition, language, grade.</summary>
    public static string? Of(Product? product, InventoryLot lot)
    {
        var parts = new List<string>();
        if (product?.Category == ProductCategory.Single)
        {
            if (!string.IsNullOrWhiteSpace(product.SetCode))
                parts.Add($"{product.SetCode.ToUpperInvariant()} {product.CollectorNumber}".Trim());
            if (product.Foil) parts.Add(product.FoilType ?? "Foil");
            if (lot.IsSlab()) parts.Add($"{lot.GradingCompany} {lot.Grade}".Trim());
            else if (!string.IsNullOrWhiteSpace(lot.Condition)) parts.Add(lot.Condition);
            if (!string.IsNullOrWhiteSpace(lot.Language)) parts.Add(lot.Language.ToUpperInvariant());
        }
        else if (!string.IsNullOrWhiteSpace(product?.Brand))
            parts.Add(product.Brand);
        if (parts.Count == 0) return null;
        var text = string.Join(" · ", parts);
        return text.Length <= LocationMovementItem.MaxDetailLength ? text : text[..LocationMovementItem.MaxDetailLength];
    }
}
