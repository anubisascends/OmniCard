namespace OmniCard.Shared.Inventory;

/// <summary>What an <see cref="InventoryMovement"/> records. <see cref="Return"/> and <see cref="Refund"/> sit on
/// the lot a sale came from (with the order line) and take money back off its proceeds: a Return also takes the
/// copies off the sold count (they came back into stock), a Refund doesn't (the copies stayed gone, so their cost
/// is still counted). <see cref="Open"/> takes opened copies out at their cost (what came out carries it on, see
/// <see cref="ProductOpening"/>); <see cref="WriteOff"/> takes copies out without a sale (see <see cref="InventoryWriteOff"/>); <see cref="Restore"/> brings
/// them back when the write-off is voided (not a purchase).</summary>
public enum MovementType { Acquire, Sell, Open, Adjust, Move, Trade, Return, Refund, WriteOff, Restore }
