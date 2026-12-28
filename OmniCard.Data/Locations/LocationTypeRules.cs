using Microsoft.EntityFrameworkCore;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Storage;

namespace OmniCard.Data.Locations;

/// <summary>Which departments each location type refuses (<see cref="LocationTypeDepartmentRule"/>), read once per
/// operation.</summary>
public sealed class LocationTypeRules
{
    private readonly ILookup<int, LocationDepartment> _refused;

    private LocationTypeRules(ILookup<int, LocationDepartment> refused) => _refused = refused;

    public static LocationTypeRules Load(OmniCardDbContext context) =>
        new(context.LocationTypeDepartmentRules.AsNoTracking().ToList().ToLookup(r => r.LocationTypeId, r => r.Department));

    /// <summary>No type refuses anything (the usual case).</summary>
    public bool IsEmpty => _refused.Count == 0;

    public IReadOnlyList<LocationDepartment> RefusedBy(int typeId) => _refused[typeId].OrderBy(d => d).ToList();

    /// <summary>The error for putting <paramref name="departments"/> into a location, or null when it takes them all
    /// (or doesn't exist).</summary>
    public LocationDepartmentException? Refused(OmniCardDbContext context, int locationId, IEnumerable<LocationDepartment> departments)
    {
        if (IsEmpty) return null;
        var place = context.StorageContainers.AsNoTracking().Where(c => c.Id == locationId)
            .Select(c => new { c.Name, c.ContainerType, c.LocationTypeId }).FirstOrDefault();
        if (place is null) return null;
        var typeId = place.LocationTypeId ?? LocationTypes.IdOf(place.ContainerType);
        var refused = departments.Distinct().Where(d => _refused[typeId].Contains(d)).ToList();
        if (refused.Count == 0) return null;
        var typeName = context.LocationTypeDefinitions.AsNoTracking().Where(t => t.Id == typeId).Select(t => t.Name).FirstOrDefault();
        return new LocationDepartmentException(place.Name, typeName ?? "these", refused);
    }
}
