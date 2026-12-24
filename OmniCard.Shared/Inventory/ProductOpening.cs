namespace OmniCard.Shared.Inventory;

/// <summary>What one row of an opening (or of a product's saved contents) is.</summary>
public enum OpeningOutputKind
{
    /// <summary>Copies of another inventory product (booster packs out of a display): they become a new lot.</summary>
    Product,

    /// <summary>Loose cards to scan later (the cards in a booster pack): no lot is made, the opening only works out
    /// what each card cost.</summary>
    Cards,
}

/// <summary>How an opening shares the opened copies' cost among what came out.</summary>
public enum OpeningSplit
{
    /// <summary>Every item that came out costs the same.</summary>
    Even,

    /// <summary>In proportion to each item's value (its market price, or a value typed in).</summary>
    ByValue,
}

/// <summary>
/// One row of what a sealed product holds, kept so the next opening of the same product is filled in: a Play Booster
/// display holds 36 × Play Booster Pack, a pack holds 14 cards. <see cref="Quantity"/> is per opened copy.
/// <see cref="ChildProductId"/> has no foreign key: a deleted child product just drops out of the list.
/// </summary>
public class ProductContentsItem
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int Position { get; set; }
    public OpeningOutputKind Kind { get; set; }
    public int? ChildProductId { get; set; }
    public int Quantity { get; set; }
}

/// <summary>
/// Copies of a sealed product opened into what was inside (Inventory ▸ Open product). The opened copies leave their
/// lot with an <see cref="MovementType.Open"/> movement at their cost; each <see cref="ProductOpeningOutput"/> takes
/// its share of that cost, product rows as a new lot with an Acquire movement carrying <see cref="InventoryMovement.OpeningId"/>
/// (so a P&amp;L can tell a cost moved from a box to its packs from a purchase). Nothing here has a foreign key: the
/// source lot and products may be gone later, so names are kept.
/// </summary>
public class ProductOpening
{
    public const int MaxNoteLength = 500;

    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    /// <summary>The lot the copies came out of (gone once it was emptied).</summary>
    public int? SourceLotId { get; set; }
    /// <summary>Where the opened copies were, so an undo can put them back after their lot was emptied.</summary>
    public int? SourceLocationId { get; set; }
    public string? SourceSection { get; set; }
    public int Quantity { get; set; }
    /// <summary>The cost of one opened copy.</summary>
    public decimal UnitCost { get; set; }
    /// <summary>The opened copies' cost: <see cref="Quantity"/> × <see cref="UnitCost"/>.</summary>
    public decimal TotalCost { get; set; }
    public OpeningSplit Split { get; set; }
    public int SiteId { get; set; }
    public DateTime OpenedAt { get; set; }
    public int? OpenedByUserId { get; set; }
    public string OpenedByName { get; set; } = "";
    public string? Note { get; set; }
    /// <summary>When the opening was undone (the copies went back, the new lots were removed); null = it stands.</summary>
    public DateTime? UndoneAt { get; set; }
    public string? UndoneByName { get; set; }
    public List<ProductOpeningOutput> Outputs { get; set; } = [];
}

/// <summary>One row of what came out of a <see cref="ProductOpening"/>, with its share of the cost per item.</summary>
public class ProductOpeningOutput
{
    public int Id { get; set; }
    public int OpeningId { get; set; }
    public int Position { get; set; }
    public OpeningOutputKind Kind { get; set; }
    public int? ProductId { get; set; }
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    /// <summary>The cost of one item (four places: a box rarely divides into whole cents).</summary>
    public decimal UnitCost { get; set; }
    /// <summary>The lot this row made (product rows).</summary>
    public int? LotId { get; set; }
}

/// <summary>Why copies left inventory without being sold.</summary>
public enum WriteOffReason
{
    Gift,
    Giveaway,
    Damaged,
    Lost,
    PersonalUse,
    OpenedNotKept,
    Other,
    /// <summary>Taken by someone (shrinkage). Older write-offs filed theft under <see cref="Lost"/>.</summary>
    Stolen,
}

/// <summary>
/// The write-off reasons that are <b>shrinkage</b> (stock gone through theft, loss or damage, as opposed to a gift,
/// giveaway, personal use or a pack opened and not kept): the Shrinkage report and the realized P&amp;L's Shrinkage
/// line count only these.
/// </summary>
public static class WriteOffReasons
{
    public static readonly IReadOnlyList<WriteOffReason> Shrinkage = [WriteOffReason.Stolen, WriteOffReason.Lost, WriteOffReason.Damaged];

    public static bool IsShrinkage(WriteOffReason reason) => reason is WriteOffReason.Stolen or WriteOffReason.Lost or WriteOffReason.Damaged;
}

/// <summary>
/// Copies taken out of inventory without a sale (Remove from inventory): a gift, a giveaway or prize, damage, a
/// loss, personal use, a pack opened and not kept. Keeps what they cost (the future P&amp;L's expense, by
/// <see cref="Reason"/>) and what they were worth then. A gift names its recipient: a customer, or a name
/// ("Walk-in"). The lot leaves with a <see cref="MovementType.WriteOff"/> movement carrying <see cref="InventoryMovement.WriteOffId"/>.
/// No foreign keys: the product, lot and customer may be gone later, so names are kept. Theft, loss and damage are
/// shrinkage (<see cref="WriteOffReasons.Shrinkage"/>), counted by <see cref="OccurredAt"/>. A write-off made by
/// mistake is voided, never deleted: the copies come back (<see cref="MovementType.Restore"/>) and it stops counting.
/// </summary>
public class InventoryWriteOff
{
    public const int MaxNoteLength = 500;
    public const int MaxRecipientLength = 200;
    public const int MaxVoidReasonLength = 500;

    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public ProductCategory Category { get; set; }
    /// <summary>The product's game; null for a general retail product (no game).</summary>
    public Shared.Cards.CardGame? Game { get; set; }
    public int? LotId { get; set; }
    public int Quantity { get; set; }
    public WriteOffReason Reason { get; set; }
    /// <summary>The cost of one copy (null when the copy had none).</summary>
    public decimal? UnitCost { get; set; }
    /// <summary>The market price of one copy when it left (null when there was none).</summary>
    public decimal? UnitMarket { get; set; }
    public int? CustomerId { get; set; }
    /// <summary>Who got it: the customer's name when it went to one, else the name typed (e.g. "Walk-in").</summary>
    public string? RecipientName { get; set; }
    public string? Note { get; set; }
    public int SiteId { get; set; }
    /// <summary>When it was recorded.</summary>
    public DateTime CreatedAt { get; set; }
    /// <summary>When it happened (UTC): picked by the user, else <see cref="CreatedAt"/>. Reports and the P&amp;L
    /// count a write-off in the period it occurred.</summary>
    public DateTime OccurredAt { get; set; }
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";

    /// <summary>The product's set code then.</summary>
    public string? SetCode { get; set; }
    /// <summary>Where the copies were (no FK: the location may go; merges repoint it). A void puts them back there.</summary>
    public int? LocationId { get; set; }
    public string? LocationName { get; set; }
    public string? Section { get; set; }
    /// <summary>The lot's copy details when the copies left (<see cref="WriteOffLotSnapshot"/> as JSON), so a void can
    /// make the lot again when it is gone.</summary>
    public string? LotSnapshot { get; set; }

    public DateTime? VoidedAt { get; set; }
    public int? VoidedByUserId { get; set; }
    public string? VoidedByName { get; set; }
    public string? VoidReason { get; set; }
    /// <summary>The lot the copies went back into when voided.</summary>
    public int? RestoredLotId { get; set; }

    public bool IsVoided => VoidedAt != null;
}

/// <summary>What a void needs to make a written-off lot again: the copy details the lot had.</summary>
public sealed record WriteOffLotSnapshot(
    string? Condition, string? Language, string? Note, string? Source, DateTime AcquisitionDate, int? Page, int? Slot,
    IReadOnlyList<int>? TagIds = null, Slabs.SlabInfo? Slab = null);
