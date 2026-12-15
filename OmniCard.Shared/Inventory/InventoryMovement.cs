namespace OmniCard.Shared.Inventory;

public class InventoryMovement
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int? LotId { get; set; }
    public MovementType Type { get; set; }
    public int Quantity { get; set; }
    public decimal? UnitValue { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string? Note { get; set; }
    public int? RelatedMovementId { get; set; }

    /// <summary>Order line this Sell movement fulfilled (populated going forward only — ship time
    /// and completed-order edits). Lets a correction find and fix the exact linked entry instead
    /// of guessing by LotId, which is ambiguous once a lot has been partially sold across orders.</summary>
    public int? OrderLineId { get; set; }

    /// <summary>The <see cref="ProductOpening"/> this movement belongs to: the Open of the opened copies, or the
    /// Acquire of a lot that came out of them. An Acquire with an opening is a cost moved from one product to
    /// another, not a purchase.</summary>
    public int? OpeningId { get; set; }

    /// <summary>The <see cref="InventoryWriteOff"/> a WriteOff movement records.</summary>
    public int? WriteOffId { get; set; }
}
