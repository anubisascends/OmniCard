using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Inventory;

namespace OmniCard.Web.Services.Inventory;

/// <summary>A department change that can't be made; <see cref="StatusCode"/> is the HTTP answer.</summary>
public sealed class DepartmentException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// Settings ▸ Departments. Every department can be renamed and given its own tax rate (null = the site's rate,
/// 0 = tax-exempt); seeded ones keep their <see cref="Department.SystemKey"/>. Names are unique (ignoring case)
/// among active departments. A department that products or past sales use is archived, never deleted; seeded
/// ones are never deleted, and TCG Singles / TCG Sealed (the fallbacks of products without a department) can't
/// be archived either. One lock keeps the name check and the write together.
/// </summary>
public sealed class DepartmentService(IDbContextFactory<OmniCardDbContext> dbFactory, TimeProvider? clock = null)
{
    private readonly object _lock = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public IReadOnlyList<DepartmentDto> List(bool includeArchived = true)
    {
        using var ctx = dbFactory.CreateDbContext();
        var departments = ctx.Departments.AsNoTracking().ToList()
            .Where(d => includeArchived || d.IsActive)
            .OrderBy(d => d.IsActive ? 0 : 1).ThenBy(d => d.SortOrder).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var (products, sold) = Usage(ctx);
        return departments.Select(d => ToDto(d, products.GetValueOrDefault(d.Id), sold.Contains(d.Id))).ToList();
    }

    public DepartmentDto Get(int id)
    {
        using var ctx = dbFactory.CreateDbContext();
        var department = ctx.Departments.AsNoTracking().FirstOrDefault(d => d.Id == id)
                         ?? throw new DepartmentException(404, "Department not found.");
        var (products, sold) = Usage(ctx);
        return ToDto(department, products.GetValueOrDefault(id), sold.Contains(id));
    }

    public DepartmentDto Create(DepartmentSaveRequest request)
    {
        var (name, description, rate) = Validate(request);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            EnsureNameFree(ctx, name, exceptId: null);
            var now = Now;
            var department = new Department
            {
                Name = name, Description = description, TaxRatePercent = rate, IsActive = true,
                SortOrder = (ctx.Departments.Max(d => (int?)d.SortOrder) ?? -1) + 1, CreatedAt = now, UpdatedAt = now,
            };
            ctx.Departments.Add(department);
            ctx.SaveChanges();
            return Get(department.Id);
        }
    }

    /// <summary>Renames a department, changes its description and its tax rate. Its system key never changes.</summary>
    public DepartmentDto Update(int id, DepartmentSaveRequest request)
    {
        var (name, description, rate) = Validate(request);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var department = ctx.Departments.FirstOrDefault(d => d.Id == id)
                             ?? throw new DepartmentException(404, "Department not found.");
            if (department.IsActive)
                EnsureNameFree(ctx, name, exceptId: id);
            department.Name = name;
            department.Description = description;
            department.TaxRatePercent = rate;
            department.UpdatedAt = Now;
            ctx.SaveChanges();
            return Get(id);
        }
    }

    /// <summary>Archives (<paramref name="active"/> false) or restores a department. An archived department is
    /// left out of the pickers but keeps its products and past sales.</summary>
    public DepartmentDto SetActive(int id, bool active)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var department = ctx.Departments.FirstOrDefault(d => d.Id == id)
                             ?? throw new DepartmentException(404, "Department not found.");
            if (department.IsActive == active) return Get(id);
            if (!active && department.SystemKey is string key && Departments.Fallbacks.Contains(key))
                throw new DepartmentException(409, $"{department.Name} can't be archived: products without a department belong to it.");
            if (active)
                EnsureNameFree(ctx, department.Name, exceptId: id);
            department.IsActive = active;
            department.UpdatedAt = Now;
            ctx.SaveChanges();
            return Get(id);
        }
    }

    /// <summary>Deletes a department you made that no product and no past sale uses; anything else is archived instead.</summary>
    public void Delete(int id)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var department = ctx.Departments.FirstOrDefault(d => d.Id == id)
                             ?? throw new DepartmentException(404, "Department not found.");
            if (department.SystemKey is not null)
                throw new DepartmentException(409, $"{department.Name} is one of the standard departments: archive it instead.");
            if (ctx.Products.Any(p => p.DepartmentId == id) || ctx.OrderLines.Any(l => l.DepartmentId == id))
                throw new DepartmentException(409, $"{department.Name} has products or past sales: archive it instead.");
            ctx.Departments.Remove(department);
            ctx.SaveChanges();
        }
    }

    /// <summary>Puts the departments in the order given (ids left out keep their place after them).</summary>
    public IReadOnlyList<DepartmentDto> Reorder(IReadOnlyList<int> ids)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var all = ctx.Departments.ToList();
            var position = ids.Distinct().Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            var ordered = all.OrderBy(d => position.TryGetValue(d.Id, out var p) ? p : int.MaxValue)
                .ThenBy(d => d.SortOrder).ThenBy(d => d.Id).ToList();
            for (var i = 0; i < ordered.Count; i++)
                ordered[i].SortOrder = i;
            ctx.SaveChanges();
        }
        return List();
    }

    /// <summary>Checks a department a product is being put in: it must exist and be active, unless the product is
    /// in it already (an archived department stays on the products that have it).</summary>
    public static string? CheckForProduct(OmniCardDbContext ctx, int? departmentId, int? currentId)
    {
        if (departmentId is not int id || id == currentId) return null;
        var department = ctx.Departments.AsNoTracking().FirstOrDefault(d => d.Id == id);
        return department is null ? "That department doesn't exist."
            : !department.IsActive ? $"{department.Name} is archived."
            : null;
    }

    private static (string Name, string? Description, decimal? Rate) Validate(DepartmentSaveRequest request)
    {
        var name = (request.Name ?? "").Trim();
        if (name.Length == 0)
            throw new DepartmentException(400, "A department needs a name.");
        if (name.Length > Department.MaxNameLength)
            throw new DepartmentException(400, $"A department name is at most {Department.MaxNameLength} characters.");
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (description is { Length: > Department.MaxDescriptionLength })
            throw new DepartmentException(400, $"A description is at most {Department.MaxDescriptionLength} characters.");
        if (request.TaxRatePercent is < 0 or > Department.MaxTaxRatePercent)
            throw new DepartmentException(400, $"A tax rate is between 0 and {Department.MaxTaxRatePercent} %.");
        var rate = request.TaxRatePercent is decimal r ? Math.Round(r, 4, MidpointRounding.AwayFromZero) : (decimal?)null;
        return (name, description, rate);
    }

    private static void EnsureNameFree(OmniCardDbContext ctx, string name, int? exceptId)
    {
        var clash = ctx.Departments.AsNoTracking().Where(d => d.IsActive && d.Id != exceptId).Select(d => d.Name).ToList()
            .FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (clash is not null)
            throw new DepartmentException(409, $"There is already a department called {clash}.");
    }

    /// <summary>Products per department (counting products without one in their category's default) and the
    /// departments that past sales name.</summary>
    private static (Dictionary<int, int> Products, HashSet<int> Sold) Usage(OmniCardDbContext ctx)
    {
        var products = ctx.Products.AsNoTracking()
            .GroupBy(p => new { p.DepartmentId, Single = p.Category == ProductCategory.Single })
            .Select(g => new { g.Key.DepartmentId, g.Key.Single, Count = g.Count() })
            .ToList()
            .GroupBy(x => x.DepartmentId ?? (x.Single ? Departments.TcgSinglesId : Departments.TcgSealedId))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
        var sold = ctx.OrderLines.AsNoTracking().Where(l => l.DepartmentId != null).Select(l => l.DepartmentId!.Value)
            .Distinct().ToHashSet();
        return (products, sold);
    }

    private static DepartmentDto ToDto(Department d, int products, bool sold) => new(
        d.Id, d.SystemKey, d.Name, d.Description, d.TaxRatePercent, d.IsActive, d.SortOrder, products, sold,
        CanArchive: !(d.SystemKey is string key && Departments.Fallbacks.Contains(key)),
        CanDelete: d.SystemKey is null && products == 0 && !sold);
}
