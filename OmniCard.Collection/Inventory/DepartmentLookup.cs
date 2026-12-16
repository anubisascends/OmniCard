using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Inventory;

/// <summary>
/// Which department products and sold lines belong to. A product's own <see cref="Product.DepartmentId"/>, else its
/// category's default (<see cref="Departments.DefaultIdFor"/>); a recorded line's <see cref="OrderLine.DepartmentId"/>
/// wins over its product's current department.
/// </summary>
public static class DepartmentLookup
{
    /// <summary>Every department by id (archived ones included: past sales and products still name them).</summary>
    public static Dictionary<int, Department> All(OmniCardDbContext ctx) =>
        ctx.Departments.AsNoTracking().ToDictionary(d => d.Id);

    /// <summary>The department of each of <paramref name="productIds"/> that exists.</summary>
    public static Dictionary<int, Department> ForProducts(OmniCardDbContext ctx, IEnumerable<int> productIds)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var departments = All(ctx);
        return ctx.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.DepartmentId, p.Category }).ToList()
            .Select(p => (p.Id, Department: departments.GetValueOrDefault(p.DepartmentId ?? Departments.DefaultIdFor(p.Category))))
            .Where(x => x.Department is not null)
            .ToDictionary(x => x.Id, x => x.Department!);
    }

    /// <summary>Writes each line's department (when it has none yet) from its product, so later renames and moves
    /// don't change what it sold under. Gift card lines have none.</summary>
    public static void Snapshot(OmniCardDbContext ctx, IReadOnlyList<OrderLine> lines)
    {
        var open = lines.Where(l => l.DepartmentId is null && l.GiftCardId is null && l.ProductId is not null).ToList();
        if (open.Count == 0) return;
        var byProduct = ForProducts(ctx, open.Select(l => l.ProductId!.Value));
        foreach (var line in open)
            if (byProduct.TryGetValue(line.ProductId!.Value, out var department))
            {
                line.DepartmentId = department.Id;
                line.DepartmentNameSnapshot = department.Name;
            }
    }
}
