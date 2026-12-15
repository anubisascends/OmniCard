namespace OmniCard.Shared.Purchasing;

/// <summary>A company the store buys sealed stock from (a distributor). Shared by every site.</summary>
public class Supplier
{
    public const int MaxNameLength = 200;
    public const int MaxNotesLength = 1000;

    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? ContactName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    /// <summary>The store's account number with the supplier.</summary>
    public string? AccountNumber { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum PurchaseOrderStatus { Draft, Ordered, PartlyReceived, Received, Cancelled }

/// <summary>
/// An order of sealed stock from a <see cref="Supplier"/> for one site. Receiving puts the copies into lots at
/// <see cref="ReceivingLocationId"/> (or a location picked then) at their landed cost: the line's unit cost plus
/// its share of <see cref="Shipping"/> and <see cref="Fees"/>, shared by ordered value
/// (see <c>PurchasingMath.LandedUnitCost</c>).
/// </summary>
public class PurchaseOrder
{
    public const int MaxReferenceLength = 100;
    public const int MaxNotesLength = 1000;

    public int Id { get; set; }
    public int SiteId { get; set; }
    public int SupplierId { get; set; }
    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;
    /// <summary>The supplier's order or invoice number.</summary>
    public string? Reference { get; set; }
    public DateTime? OrderedAt { get; set; }
    /// <summary>When the delivery is expected (a date; stored at midnight UTC).</summary>
    public DateTime? ExpectedAt { get; set; }
    /// <summary>Where received stock goes by default. Repointed by location merges; cleared when the location is deleted.</summary>
    public int? ReceivingLocationId { get; set; }
    public decimal Shipping { get; set; }
    public decimal Fees { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";
    /// <summary>When the order became Received (all of it, or closed short).</summary>
    public DateTime? ReceivedAt { get; set; }

    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

/// <summary>A product on a purchase order. The product's name, set and UPC are kept so the order still reads
/// right if the product is later deleted.</summary>
public class PurchaseOrderLine
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public int ProductId { get; set; }
    public string NameSnapshot { get; set; } = "";
    public string? SetCodeSnapshot { get; set; }
    public string? UpcSnapshot { get; set; }
    public int QuantityOrdered { get; set; }
    public int QuantityReceived { get; set; }
    /// <summary>What the supplier charges for one, before shipping and fees.</summary>
    public decimal UnitCost { get; set; }
    public int Position { get; set; }
}

/// <summary>One delivery of a line: how many came, into which lot and location, at what landed cost, and who
/// received them.</summary>
public class PurchaseReceipt
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public int PurchaseOrderLineId { get; set; }
    /// <summary>The lot the copies went into (no FK: the lot may be sold out and deleted later).</summary>
    public int? LotId { get; set; }
    public int? LocationId { get; set; }
    public int Quantity { get; set; }
    public decimal LandedUnitCost { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public int? ReceivedByUserId { get; set; }
    public string ReceivedByName { get; set; } = "";
}

/// <summary>When a product runs low at a site: at or below <see cref="ReorderAt"/> copies on hand it shows on the
/// Low stock list, and Reorder orders it back up to <see cref="OrderUpTo"/> (less what's already on order) from
/// <see cref="SupplierId"/>, else the supplier it was last ordered from.</summary>
public class ReorderPoint
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int SiteId { get; set; }
    public int ReorderAt { get; set; }
    public int OrderUpTo { get; set; }
    public int? SupplierId { get; set; }
}
