namespace OmniCard.Api.Contracts;

/// <summary>A location type the user can name. <see cref="Kind"/> (Bulk, Binder, Box, DeckBox, DisplayCase) is how its
/// locations behave; <see cref="Departments"/> lists every department with whether the type takes it.</summary>
public sealed record LocationTypeDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    /// <summary>One of the five built-in types (renamed or not): it can't be deleted.</summary>
    public bool IsBuiltIn { get; init; }
    public bool SupportsBinderLayout { get; init; }
    public bool IsActive { get; init; }
    public int SortOrder { get; init; }
    public IReadOnlyList<string> AllowedDepartments { get; init; } = [];
    public IReadOnlyList<string> DisallowedDepartments { get; init; } = [];
    public int LocationCount { get; init; }
}

/// <summary>Create or change a location type. <see cref="Kind"/> only counts when creating (default Box).
/// <see cref="DisallowedDepartments"/> null = leave as is (none when creating).</summary>
public sealed record LocationTypeSaveRequest
{
    public string Name { get; init; } = "";
    public string? Kind { get; init; }
    public IReadOnlyList<string>? DisallowedDepartments { get; init; }
    public bool? IsActive { get; init; }
}

/// <summary>A location that holds what a type is being told to refuse.</summary>
public sealed record LocationTypeConflictDto(int LocationId, string LocationName, IReadOnlyList<string> Departments);

/// <summary>One type a location could be given.</summary>
public sealed record AvailableLocationTypeDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public bool IsCurrent { get; init; }
    public bool IsCompatible { get; init; }
    /// <summary>Departments in the location now that the type doesn't take.</summary>
    public IReadOnlyList<string> ConflictingDepartments { get; init; } = [];
    public string? DisabledReason { get; init; }
    /// <summary>What the change would clear, for the user to confirm: <c>binderLayout</c> (cards lose their page and
    /// pocket, dividers go) and <c>deckDetails</c> (deck type, linked decklist, missing cards).</summary>
    public IReadOnlyList<string> Clears { get; init; } = [];
}

/// <summary><see cref="ConfirmClear"/> must be true when the change clears something
/// (<see cref="AvailableLocationTypeDto.Clears"/>).</summary>
public sealed record SetLocationTypeRequest(int TypeId, bool ConfirmClear = false);

/// <summary>A recorded transfer of copies. <see cref="Items"/> and <see cref="Edits"/> are only filled when one
/// movement is read.</summary>
public sealed record LocationMovementDto
{
    public int Id { get; init; }
    public int? FromLocationId { get; init; }
    public string? FromLocationName { get; init; }
    public int? ToLocationId { get; init; }
    public string? ToLocationName { get; init; }
    public bool IsNewStock { get; init; }
    public int? MovedByUserId { get; init; }
    public string MovedByUserName { get; init; } = "";
    public DateTime MovedAt { get; init; }
    public string SourceAction { get; init; } = "";
    public string? Notes { get; init; }
    public string? LastEditedByUserName { get; init; }
    public DateTime? LastEditedAt { get; init; }
    public string? LastEditReason { get; init; }
    /// <summary>How many times it was edited; sent back with an edit so two admins can't overwrite each other.</summary>
    public int Revision { get; init; }
    public int ItemCount { get; init; }
    public int TotalQuantity { get; init; }
    public IReadOnlyList<string> Departments { get; init; } = [];
    /// <summary>The first few item names, for the list.</summary>
    public IReadOnlyList<string> Preview { get; init; } = [];
    public bool CanEdit { get; init; }
    /// <summary>Why it can't be edited: <c>newStock</c>, <c>edition</c>, <c>fromGone</c> or <c>toGone</c>.</summary>
    public string? NoEditReason { get; init; }
    public IReadOnlyList<LocationMovementItemDto> Items { get; init; } = [];
    public IReadOnlyList<LocationMovementEditDto> Edits { get; init; } = [];
}

/// <summary><see cref="ItemType"/> is <c>Card</c> or <c>InventoryProduct</c>.</summary>
public sealed record LocationMovementItemDto(int Id, string ItemType, int? LotId, int? ProductId, string Name, string? Detail,
    string Department, int Quantity, bool IsRemoved);

public sealed record LocationMovementEditDto(int Id, DateTime EditedAt, string EditedByUserName, string Reason,
    IReadOnlyList<LocationMovementChangeDto> Changes);

/// <summary><see cref="Kind"/>: <c>quantity</c>, <c>removed</c>, <c>added</c>, <c>destination</c>.</summary>
public sealed record LocationMovementChangeDto(string Kind, string? Item, int? Before, int? After, string? From, string? To);

public sealed record LocationMovementPageDto(IReadOnlyList<LocationMovementDto> Items, int Total, int Page, int PageSize);

public sealed record LocationMovementUserDto(int? Id, string Name);

/// <summary>An item a movement missed: copies of a lot in the From location.</summary>
public sealed record LocationMovementCandidateDto(int LotId, string ItemType, string Name, string? Detail, string Department, int Available);

public sealed record LocationMovementItemEdit(int ItemId, int Quantity);
public sealed record LocationMovementItemAdd(int LotId, int Quantity);

/// <summary>Correct a movement: new quantities (0 takes an item off it), items it missed, another destination. Stock is
/// moved to match, all or nothing.</summary>
public sealed record EditLocationMovementRequest
{
    public string Reason { get; init; } = "";
    public int Revision { get; init; }
    public int? ToLocationId { get; init; }
    public IReadOnlyList<LocationMovementItemEdit>? Items { get; init; }
    public IReadOnlyList<LocationMovementItemAdd>? Add { get; init; }
}
