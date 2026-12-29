using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Data.Locations;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Storage;

namespace OmniCard.Web.Services.Locations;

/// <summary>A location type or movement request that can't be done: <see cref="StatusCode"/> is the HTTP status to answer
/// with; <see cref="Conflicts"/> the locations in the way, if that's why.</summary>
public sealed class LocationAdminException(int statusCode, string message, IReadOnlyList<LocationTypeConflictDto>? conflicts = null)
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public IReadOnlyList<LocationTypeConflictDto> Conflicts { get; } = conflicts ?? [];
}

/// <summary>
/// Location types (<see cref="LocationTypeDefinition"/>): naming them, saying which departments they take, and giving a
/// location another type. Nothing may leave a location holding what its type refuses: a department can't be
/// disallowed while a location of the type holds it, and a location can't get a type that refuses what's in it.
/// (Putting refused items <i>into</i> a location is stopped by <c>LanePlacer</c> and by the store's own save check.)
/// </summary>
public sealed class LocationTypeService(IDbContextFactory<OmniCardDbContext> dbFactory)
{
    /// <summary>One writer at a time, so two edits can't each pass the check and together break the rule.</summary>
    private readonly object _lock = new();

    // ── The types ────────────────────────────────────────────────────────────────────────────────────

    public IReadOnlyList<LocationTypeDto> List()
    {
        using var ctx = dbFactory.CreateDbContext();
        var rules = LocationTypeRules.Load(ctx);
        var counts = ctx.StorageContainers.AsNoTracking().Where(c => c.LocationTypeId != null)
            .GroupBy(c => c.LocationTypeId!.Value).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionary(g => g.Key, g => g.Count);
        return ctx.LocationTypeDefinitions.AsNoTracking().OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToList()
            .Select(t => ToDto(t, rules.RefusedBy(t.Id), counts.GetValueOrDefault(t.Id))).ToList();
    }

    public LocationTypeDefinition? Find(int id)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.LocationTypeDefinitions.AsNoTracking().FirstOrDefault(t => t.Id == id);
    }

    public LocationTypeDto Create(LocationTypeSaveRequest request)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var name = CheckName(ctx, request.Name, exceptId: null);
            var kindName = string.IsNullOrWhiteSpace(request.Kind) ? nameof(ContainerType.Box) : request.Kind;
            if (!Enum.TryParse<ContainerType>(kindName, ignoreCase: true, out var kind) || !Enum.IsDefined(kind) || kind == ContainerType.Bulk)
                throw new LocationAdminException(400, $"Unknown kind of location '{request.Kind}'.");
            var refused = ParseDepartments(request.DisallowedDepartments);
            CheckTakesSomething(refused);
            var now = DateTime.UtcNow;
            var type = new LocationTypeDefinition
            {
                Name = name, Kind = kind, IsActive = request.IsActive ?? true, CreatedAt = now, UpdatedAt = now,
                SortOrder = ctx.LocationTypeDefinitions.Max(t => (int?)t.SortOrder) + 1 ?? 0,
            };
            using var tx = ctx.Database.BeginTransaction();
            ctx.LocationTypeDefinitions.Add(type);
            ctx.SaveChanges();
            ctx.LocationTypeDepartmentRules.AddRange(refused.Select(d => new LocationTypeDepartmentRule { LocationTypeId = type.Id, Department = d }));
            ctx.SaveChanges();
            tx.Commit();
            return ToDto(type, refused, 0);
        }
    }

    /// <summary>Renames a type, changes the departments it takes, or stops offering it. 409 with the locations that
    /// hold a department being disallowed.</summary>
    public LocationTypeDto Update(int id, LocationTypeSaveRequest request)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var type = ctx.LocationTypeDefinitions.FirstOrDefault(t => t.Id == id)
                       ?? throw new LocationAdminException(404, "That location type no longer exists.");
            type.Name = CheckName(ctx, request.Name, id);

            var rows = ctx.LocationTypeDepartmentRules.Where(r => r.LocationTypeId == id).ToList();
            var refused = rows.Select(r => r.Department).ToList();
            if (request.DisallowedDepartments is not null)
            {
                var wanted = ParseDepartments(request.DisallowedDepartments);
                CheckTakesSomething(wanted);
                if (type.Kind == ContainerType.Bulk && wanted.Count > 0)
                    throw new LocationAdminException(400,
                        "Bulk takes everything: it's where items go when their own location is deleted or can't take them.");
                var added = wanted.Except(refused).ToList();
                if (added.Count > 0 && Conflicts(ctx, id, added) is { Count: > 0 } conflicts)
                    throw new LocationAdminException(409,
                        $"{LocationDepartments.List(added.Where(d => conflicts.Any(c => c.Departments.Contains(d.ToString()))))} can't be disallowed yet: "
                        + $"{conflicts.Count} {(conflicts.Count == 1 ? "location holds" : "locations hold")} them. Move them out first.", conflicts);
                ctx.LocationTypeDepartmentRules.RemoveRange(rows.Where(r => !wanted.Contains(r.Department)));
                ctx.LocationTypeDepartmentRules.AddRange(added.Select(d => new LocationTypeDepartmentRule { LocationTypeId = id, Department = d }));
                refused = wanted;
            }
            if (request.IsActive is bool active)
            {
                if (type.Kind == ContainerType.Bulk && !active)
                    throw new LocationAdminException(400, "The Bulk type is always there.");
                type.IsActive = active;
            }
            type.UpdatedAt = DateTime.UtcNow;
            ctx.SaveChanges();
            tx.Commit();
            return ToDto(type, refused, ctx.StorageContainers.Count(c => c.LocationTypeId == id));
        }
    }

    public void Delete(int id)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var type = ctx.LocationTypeDefinitions.FirstOrDefault(t => t.Id == id)
                       ?? throw new LocationAdminException(404, "That location type no longer exists.");
            if (type.IsBuiltIn)
                throw new LocationAdminException(409, "A built-in location type can't be deleted. Stop offering it instead.");
            var used = ctx.StorageContainers.Count(c => c.LocationTypeId == id);
            if (used > 0)
                throw new LocationAdminException(409,
                    $"{used} {(used == 1 ? "location has" : "locations have")} this type. Give them another type first, or stop offering it.");
            ctx.LocationTypeDefinitions.Remove(type);
            ctx.SaveChanges();
        }
    }

    // ── A location's type ────────────────────────────────────────────────────────────────────────────

    /// <summary>Every type on offer, with whether the location can have it and what the change would clear.</summary>
    public IReadOnlyList<AvailableLocationTypeDto> Available(int locationId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var location = Location(ctx, locationId);
        var state = StateOf(ctx, location);
        var rules = LocationTypeRules.Load(ctx);
        return ctx.LocationTypeDefinitions.AsNoTracking().OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToList()
            .Where(t => t.Id == location.LocationTypeId || (t.IsActive && t.Kind != ContainerType.Bulk))
            .Select(t => Check(location, state, t, rules)).ToList();
    }

    /// <summary>Gives a location another type, checking it again inside the transaction. 409 when what's in it (or how
    /// it's set up) doesn't fit, or when something would be cleared and that isn't confirmed.</summary>
    public void SetType(int locationId, SetLocationTypeRequest request)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var location = Location(ctx, locationId);
            var type = ctx.LocationTypeDefinitions.AsNoTracking().FirstOrDefault(t => t.Id == request.TypeId)
                       ?? throw new LocationAdminException(400, "That location type no longer exists.");
            if (type.Id == location.LocationTypeId) return;
            if (!type.IsActive)
                throw new LocationAdminException(409, $"{type.Name} is no longer offered.");
            var check = Check(location, StateOf(ctx, location), type, LocationTypeRules.Load(ctx));
            if (!check.IsCompatible)
                throw new LocationAdminException(409, check.DisabledReason!);
            if (check.Clears.Count > 0 && !request.ConfirmClear)
                throw new LocationAdminException(409, check.Clears.Contains(ClearsBinder)
                    ? "Its cards would lose their pages and pockets. Confirm to go ahead."
                    : "Its deck type, linked decklist and missing cards would be cleared. Confirm to go ahead.");

            if (location.ContainerType != type.Kind) ChangeKind(ctx, location, type.Kind);
            location.LocationTypeId = type.Id;
            ctx.SaveChanges();
            tx.Commit();
        }
    }

    private const string ClearsBinder = "binderLayout";
    private const string ClearsDeck = "deckDetails";

    private sealed record LocationState(IReadOnlyList<LocationDepartment> Departments, bool HasLanes, bool HasPlacedCards, bool HasDeckDetails);

    private static StorageContainer Location(OmniCardDbContext ctx, int id)
    {
        var location = ctx.StorageContainers.FirstOrDefault(c => c.Id == id)
                       ?? throw new LocationAdminException(404, "That location no longer exists.");
        location.LocationTypeId ??= LocationTypes.IdOf(location.ContainerType);
        return location;
    }

    private static LocationState StateOf(OmniCardDbContext ctx, StorageContainer location)
    {
        var id = location.Id;
        return new LocationState(
            DepartmentsIn(ctx, [id]).GetValueOrDefault(id) ?? [],
            ctx.StorageLanes.Count(l => l.ContainerId == id) >= 2,
            location.ContainerType == ContainerType.Binder
                && (ctx.Lots.Any(l => l.LocationId == id && l.Page != null) || ctx.BinderDividers.Any(d => d.ContainerId == id)),
            location.ContainerType == ContainerType.DeckBox
                && (location.DeckTypeId != null || location.SourceUrl != null || ctx.DeckBoxMissingCards.Any(m => m.ContainerId == id)));
    }

    private static AvailableLocationTypeDto Check(StorageContainer location, LocationState state, LocationTypeDefinition type, LocationTypeRules rules)
    {
        var current = type.Id == location.LocationTypeId;
        var conflicts = current ? [] : state.Departments.Intersect(rules.RefusedBy(type.Id)).ToList();
        string? reason = null;
        var clears = new List<string>();
        if (!current)
        {
            if (location.IsSystem || location.ContainerType == ContainerType.Bulk)
                reason = "Bulk keeps its type.";
            else if (conflicts.Count > 0)
                reason = $"Contains {LocationDepartments.List(conflicts)}, which are not allowed in {type.Name}.";
            else if (state.HasLanes && !StorageLane.Supports(type.Kind))
                reason = $"Has lanes, which {type.Name} locations don't have. Remove the lanes first.";
            else if (type.Kind == ContainerType.DeckBox && location.Game is null)
                reason = $"{type.Name} locations hold one game. Set this location's game first.";
            else
            {
                if (state.HasPlacedCards && type.Kind != ContainerType.Binder) clears.Add(ClearsBinder);
                if (state.HasDeckDetails && type.Kind != ContainerType.DeckBox) clears.Add(ClearsDeck);
            }
        }
        return new AvailableLocationTypeDto
        {
            Id = type.Id, Name = type.Name, Kind = type.Kind.ToString(), IsCurrent = current, IsCompatible = reason is null,
            ConflictingDepartments = conflicts.Select(d => d.ToString()).ToList(), DisabledReason = reason, Clears = clears,
        };
    }

    /// <summary>Clears what only means something for the old kind and sets up the new one.</summary>
    private static void ChangeKind(OmniCardDbContext ctx, StorageContainer location, ContainerType kind)
    {
        var id = location.Id;
        if (location.ContainerType == ContainerType.Binder)
        {
            foreach (var lot in ctx.Lots.Where(l => l.LocationId == id && (l.Page != null || l.Slot != null)))
                (lot.Page, lot.Slot) = (null, null);
            ctx.BinderDividers.RemoveRange(ctx.BinderDividers.Where(d => d.ContainerId == id));
        }
        if (location.ContainerType == ContainerType.DeckBox)
        {
            location.DeckTypeId = null;
            location.SourceUrl = null;
            location.SourceSyncedAt = null;
            ctx.DeckBoxMissingCards.RemoveRange(ctx.DeckBoxMissingCards.Where(m => m.ContainerId == id));
            // Copies are no longer in a deck, so there's nowhere to return them to (the DeckOrigin rule).
            foreach (var lot in ctx.Lots.Where(l => l.LocationId == id && l.OriginLocationId != null))
                DeckOrigin.Clear(lot);
        }
        if (kind == ContainerType.Binder && string.IsNullOrEmpty(location.SheetSides))
        {
            var layout = Shared.Binder.BinderSheetLayout.NewDefault();
            location.SheetSides = layout.Serialize();
            location.TotalPages = layout.TotalPages;
        }
        location.ContainerType = kind;
    }

    // ── Shared ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>What each location holds now, by department (copies traded away don't count).</summary>
    private static Dictionary<int, List<LocationDepartment>> DepartmentsIn(OmniCardDbContext ctx, IReadOnlyCollection<int> locationIds) =>
        ctx.Lots.AsNoTracking().Where(l => l.LocationId != null && locationIds.Contains(l.LocationId.Value) && !l.IsTraded)
            .Select(l => new { l.LocationId, l.Product.Category, l.Product.RetailCategory }).Distinct().ToList()
            .GroupBy(x => x.LocationId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => LocationDepartments.Of(x.Category, x.RetailCategory)).Distinct().OrderBy(d => d).ToList());

    private static List<LocationTypeConflictDto> Conflicts(OmniCardDbContext ctx, int typeId, IReadOnlyCollection<LocationDepartment> departments)
    {
        var locations = ctx.StorageContainers.AsNoTracking().Where(c => c.LocationTypeId == typeId)
            .Select(c => new { c.Id, c.Name }).ToList();
        var held = DepartmentsIn(ctx, locations.Select(l => l.Id).ToList());
        return locations
            .Select(l => new LocationTypeConflictDto(l.Id, l.Name,
                (held.GetValueOrDefault(l.Id) ?? []).Intersect(departments).Select(d => d.ToString()).ToList()))
            .Where(c => c.Departments.Count > 0)
            .OrderBy(c => c.LocationName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string CheckName(OmniCardDbContext ctx, string? input, int? exceptId)
    {
        var name = (input ?? "").Trim();
        if (name.Length == 0) throw new LocationAdminException(400, "Name is required.");
        if (name.Length > LocationTypeDefinition.MaxNameLength)
            throw new LocationAdminException(400, $"The name is at most {LocationTypeDefinition.MaxNameLength} characters.");
        if (ctx.LocationTypeDefinitions.AsNoTracking().Where(t => t.Id != exceptId).Select(t => t.Name).ToList()
            .Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new LocationAdminException(409, $"There is already a location type called \"{name}\".");
        return name;
    }

    private static List<LocationDepartment> ParseDepartments(IReadOnlyList<string>? names) =>
        (names ?? []).Select(n => LocationDepartments.All.Any(d => string.Equals(d.ToString(), n, StringComparison.OrdinalIgnoreCase))
                ? Enum.Parse<LocationDepartment>(n, ignoreCase: true)
                : throw new LocationAdminException(400, $"Unknown department '{n}'."))
            .Distinct().OrderBy(d => d).ToList();

    private static void CheckTakesSomething(List<LocationDepartment> refused)
    {
        if (refused.Count == LocationDepartments.All.Count)
            throw new LocationAdminException(400, "Allow at least one department.");
    }

    private static LocationTypeDto ToDto(LocationTypeDefinition t, IReadOnlyList<LocationDepartment> refused, int locations) => new()
    {
        Id = t.Id, Name = t.Name, Kind = t.Kind.ToString(), IsBuiltIn = t.IsBuiltIn, SupportsBinderLayout = t.SupportsBinderLayout,
        IsActive = t.IsActive, SortOrder = t.SortOrder, LocationCount = locations,
        AllowedDepartments = LocationDepartments.All.Except(refused).Select(d => d.ToString()).ToList(),
        DisallowedDepartments = refused.Select(d => d.ToString()).ToList(),
    };
}
