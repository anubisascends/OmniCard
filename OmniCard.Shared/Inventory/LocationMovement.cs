namespace OmniCard.Shared.Inventory;

/// <summary>What moved the copies (stored as its name; the SPA translates it).</summary>
public enum LocationMoveSource
{
    Other,
    ManualMove,
    ScanCommit,
    Import,
    ListMove,
    DeckBoxMove,
    BinderEdit,
    Intake,
    Inventory,
    Receiving,
    Listing,
    PickReport,
    Audit,
    CustomerHold,
    Return,
    LocationMerged,
    LocationDeleted,
    LaneSplit,
    Trade,
    SiteTransfer,
}

/// <summary>
/// One recorded transfer of copies between two locations: who, when, from where to where, and what
/// (<see cref="Items"/>). Written by <c>OmniCardDbContext</c> itself when lots are saved, so no path that moves
/// stock can miss it. Beside the per-product <see cref="InventoryMovement"/> ledger, which keeps money and stock
/// history but neither the user nor the places. Locations are kept by id and name without foreign keys: either may
/// be deleted later.
/// </summary>
public class LocationMovement
{
    public const int MaxNameLength = 256;
    public const int MaxReasonLength = 500;

    public int Id { get; set; }

    /// <summary>Null = the copies had no location (<see cref="IsNewStock"/> false) or weren't in stock before.</summary>
    public int? FromLocationId { get; set; }
    public string? FromLocationName { get; set; }

    /// <summary>Null = the copies were taken out of their location without getting another.</summary>
    public int? ToLocationId { get; set; }
    public string? ToLocationName { get; set; }

    /// <summary>The copies were new (scanned, bought or received straight into the location), not moved from
    /// anywhere. Such a record can't be edited: there is no place to take copies back to.</summary>
    public bool IsNewStock { get; set; }

    /// <summary>Null for work the server did by itself.</summary>
    public int? MovedByUserId { get; set; }
    public string MovedByUserName { get; set; } = "";
    public DateTime MovedAt { get; set; }
    public LocationMoveSource SourceAction { get; set; }
    public string? Notes { get; set; }

    public int? LastEditedByUserId { get; set; }
    public string? LastEditedByUserName { get; set; }
    public DateTime? LastEditedAt { get; set; }
    public string? LastEditReason { get; set; }

    public List<LocationMovementItem> Items { get; set; } = [];
    public List<LocationMovementEdit> Edits { get; set; } = [];
}

/// <summary>What moved: copies of one lot. The name and details are snapshots.</summary>
public class LocationMovementItem
{
    public const int MaxNameLength = 300;
    public const int MaxDetailLength = 200;

    public int Id { get; set; }
    public int LocationMovementId { get; set; }

    /// <summary>The lot the copies arrived in; null once that lot is gone (sold out, deleted, merged away).</summary>
    public int? LotId { get; set; }
    public InventoryLot? Lot { get; set; }

    /// <summary>The product, or null when it was made in the same save.</summary>
    public int? ProductId { get; set; }

    public string ItemNameSnapshot { get; set; } = "";
    /// <summary>Set, number, finish, condition… for telling printings apart.</summary>
    public string? DetailSnapshot { get; set; }
    public LocationDepartment Department { get; set; }
    public int Quantity { get; set; }

    /// <summary>An admin took this item off the movement; kept, with its last quantity, for the record.</summary>
    public bool IsRemoved { get; set; }

    /// <summary>Singles are cards; everything else is an inventory product. Not stored.</summary>
    public bool IsCard => Department == LocationDepartment.Singles;
}

/// <summary>One admin edit of a movement: never changed or deleted.</summary>
public class LocationMovementEdit
{
    public int Id { get; set; }
    public int LocationMovementId { get; set; }
    public DateTime EditedAt { get; set; }
    public int? EditedByUserId { get; set; }
    public string EditedByUserName { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>What changed, as JSON (a list of <see cref="LocationMovementChange"/>).</summary>
    public string ChangesJson { get; set; } = "[]";
}

/// <summary>One line of an edit. <paramref name="Kind"/>: <c>quantity</c>, <c>removed</c>, <c>added</c> (with the copies
/// before and after) or <c>destination</c> (with the location names in <paramref name="From"/>/<paramref name="To"/>).</summary>
public sealed record LocationMovementChange(string Kind, string? Item, int? Before, int? After, string? From = null, string? To = null);
