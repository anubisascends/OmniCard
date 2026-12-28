using OmniCard.Shared.Inventory;

namespace OmniCard.Shared.Storage;

/// <summary>
/// A kind of location the user can name (Settings ▸ Locations ▸ Location types): "Binder", "Retail Shelf",
/// "Graded Slab Case"… What the app does with it is <see cref="Kind"/>: a binder has pages and pockets, a deck box
/// holds one game's deck, a box or display case can have lanes. <see cref="StorageContainer.ContainerType"/> is kept
/// equal to its type's kind, so code that asks how a location behaves reads that and never the name.
/// </summary>
public class LocationTypeDefinition
{
    public const int MaxNameLength = 60;

    public int Id { get; set; }

    /// <summary>What the user calls it; unique (case ignored).</summary>
    public string Name { get; set; } = "";

    /// <summary>How locations of this type behave. Never changes once the type exists.</summary>
    public ContainerType Kind { get; set; }

    /// <summary>The <see cref="ContainerType"/> name for the five built-in types (renamed or not), null for the
    /// user's own. Built-in types can't be deleted.</summary>
    public string? SystemKey { get; set; }

    public int SortOrder { get; set; }

    /// <summary>False = not offered for new locations or type changes; locations that have it keep it.</summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Locations of this type have pages and pockets (<c>/binder/:id</c>). Not stored.</summary>
    public bool SupportsBinderLayout => Kind == ContainerType.Binder;

    public bool IsBuiltIn => SystemKey is not null;
}

/// <summary>A department locations of a type may <b>not</b> hold. Only refusals are stored, so a type with no rows
/// takes everything, and so does a department added in a later version.</summary>
public class LocationTypeDepartmentRule
{
    public int LocationTypeId { get; set; }
    public LocationDepartment Department { get; set; }
}

/// <summary>The built-in types. Their ids are part of the schema contract (seeded model data): a location saved
/// without a type gets <see cref="IdOf"/> its <see cref="ContainerType"/>.</summary>
public static class LocationTypes
{
    private static readonly DateTime SeededAt = new(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);

    public static int IdOf(ContainerType kind) => (int)kind + 1;

    public static readonly IReadOnlyList<LocationTypeDefinition> Seeds =
    [
        Seed(ContainerType.Bulk, "Bulk"),
        Seed(ContainerType.Binder, "Binder"),
        Seed(ContainerType.Box, "Box"),
        Seed(ContainerType.DeckBox, "Deck Box"),
        Seed(ContainerType.DisplayCase, "Display Case"),
    ];

    private static LocationTypeDefinition Seed(ContainerType kind, string name) => new()
    {
        Id = IdOf(kind), Name = name, Kind = kind, SystemKey = kind.ToString(), SortOrder = (int)kind,
        IsActive = true, CreatedAt = SeededAt, UpdatedAt = SeededAt,
    };
}
