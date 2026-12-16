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

    /// <summary>The department each of <paramref name="lines"/> sells under now: an ad-hoc line's own, a stock line's
    /// product's; gift card lines have none.</summary>
    public static LineDepartments ForLines(OmniCardDbContext ctx, IEnumerable<OrderLine> lines)
    {
        var list = lines.Where(l => l.GiftCardId is null).ToList();
        var byProduct = ForProducts(ctx, list.Where(l => !l.IsAdHoc && l.ProductId is not null).Select(l => l.ProductId!.Value));
        var adHocIds = list.Where(l => l.IsAdHoc && l.DepartmentId is not null).Select(l => l.DepartmentId!.Value).Distinct().ToList();
        var byId = adHocIds.Count == 0
            ? new Dictionary<int, Department>()
            : ctx.Departments.AsNoTracking().Where(d => adHocIds.Contains(d.Id)).ToDictionary(d => d.Id);
        return new LineDepartments(byProduct, byId);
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

/// <summary>The department each sale line sells under (see <see cref="DepartmentLookup.ForLines"/>): an ad-hoc
/// line's own department, a stock line's product's department, none for a gift card.</summary>
public sealed class LineDepartments(IReadOnlyDictionary<int, Department> byProduct, IReadOnlyDictionary<int, Department> byId)
{
    public static readonly LineDepartments None = new(new Dictionary<int, Department>(), new Dictionary<int, Department>());

    public Department? Of(OrderLine line) =>
        line.GiftCardId is not null ? null
        : line.IsAdHoc ? (line.DepartmentId is int id ? byId.GetValueOrDefault(id) : null)
        : line.ProductId is int pid ? byProduct.GetValueOrDefault(pid) : null;
}
