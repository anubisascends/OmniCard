using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Inventory;

/// <summary>Where a <see cref="StockTransfer"/> stands (stored as its name; the SPA translates it).</summary>
public enum StockTransferStatus
{
    /// <summary>Being put together at the sending site. Nothing has moved.</summary>
    Draft,

    /// <summary>The receiving site asked the sending site for the stock. Nothing has moved.</summary>
    Requested,

    /// <summary>Dispatched: the copies are out of the sending site's stock and not yet in the receiving site's.</summary>
    InTransit,

    Received,

    /// <summary>Received with more or fewer copies than were dispatched.</summary>
    ReceivedWithDiscrepancy,

    Cancelled,
}

/// <summary>A single card, or a store product (sealed, supplies, snacks…).</summary>
public enum StockTransferItemType
{
    Card,
    InventoryProduct,
}

/// <summary>Why the copies received differ from the copies dispatched.</summary>
public enum StockTransferDiscrepancy
{
    None,
    /// <summary>They weren't in the parcel: lost on the way or never packed.</summary>
    ShortShipped,
    DamagedInTransit,
    /// <summary>More copies arrived than were dispatched.</summary>
    FoundExtra,
}

/// <summary>
/// Stock sent from one site to another. While it is <see cref="StockTransferStatus.InTransit"/> the copies are in no
/// <see cref="InventoryLot"/> at all: they live on the transfer's <see cref="Items"/> (with their cost, acquired date
/// and copy details), so nothing that sells or lists stock can offer them, at either site. Receiving makes their lots
/// at the receiving site; cancelling puts them back. Holdings and valuations add them back in
/// (<c>InTransitStock</c>). No foreign keys to sites, locations, lots or products: names are kept for the record.
/// </summary>
public class StockTransfer
{
    public const string NumberPrefix = "TRF-";
    public const int MaxCarrierLength = 100;
    public const int MaxTrackingLength = 100;
    public const int MaxNotesLength = 1000;
    public const int MaxReasonLength = 500;

    public int Id { get; set; }

    /// <summary>Unique, e.g. <c>TRF-2026-0042</c>.</summary>
    public string TransferNumber { get; set; } = "";
    public int FromSiteId { get; set; }
    public int ToSiteId { get; set; }
    public StockTransferStatus Status { get; set; }

    /// <summary>The receiving site asked for it (as opposed to the sending site offering it).</summary>
    public bool IsRequest { get; set; }

    public string? CarrierOrCourier { get; set; }
    public string? TrackingNumber { get; set; }
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";

    public DateTime? DispatchedAt { get; set; }
    public int? DispatchedByUserId { get; set; }
    public string? DispatchedByName { get; set; }

    public DateTime? ReceivedAt { get; set; }
    public int? ReceivedByUserId { get; set; }
    public string? ReceivedByName { get; set; }

    public DateTime? CancelledAt { get; set; }
    public int? CancelledByUserId { get; set; }
    public string? CancelledByName { get; set; }
    public string? CancelReason { get; set; }

    /// <summary>Changes with every write, so two people working on one transfer can't overwrite each other.</summary>
    public int Revision { get; set; }

    public List<StockTransferItem> Items { get; set; } = [];
}

/// <summary>
/// Copies of one lot on a <see cref="StockTransfer"/>. Until dispatch it only points at the lot; dispatch takes the
/// copies out and snapshots what they were, so receiving (or cancelling) can make the lot again exactly.
/// </summary>
public class StockTransferItem
{
    public const int MaxNotesLength = 500;

    public int Id { get; set; }
    public int StockTransferId { get; set; }
    public int Position { get; set; }
    public StockTransferItemType ItemType { get; set; }

    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public ProductCategory Category { get; set; }
    public CardGame? Game { get; set; }
    public string? SetCode { get; set; }
    public string? CollectorNumber { get; set; }
    public bool Foil { get; set; }
    public string? Condition { get; set; }
    public string? Language { get; set; }
    /// <summary>The slab's label ("PSA 10"); null for anything else.</summary>
    public string? SlabLabel { get; set; }
    /// <summary>The barcode, else the store's SKU, printed on the packing slip.</summary>
    public string? Code { get; set; }

    /// <summary>The lot the copies come out of (gone once it was emptied).</summary>
    public int SourceLotId { get; set; }
    public int? FromLocationId { get; set; }
    public string? FromLocationName { get; set; }
    public string? FromSection { get; set; }

    public int QuantityRequested { get; set; }
    public int QuantityDispatched { get; set; }
    /// <summary>Counted so far while in transit; final once received.</summary>
    public int QuantityReceived { get; set; }

    /// <summary>The cost of one copy; null when the lot had none.</summary>
    public decimal? UnitCostSnapshot { get; set; }
    public DateTime? AcquiredDateSnapshot { get; set; }
    /// <summary>The lot's copy details at dispatch (<see cref="WriteOffLotSnapshot"/> as JSON).</summary>
    public string? LotSnapshot { get; set; }
    /// <summary>The copy's scan image, carried when the whole lot was sent.</summary>
    public string? ScanImagePath { get; set; }

    /// <summary>Where the copies go at the receiving site; picked while receiving.</summary>
    public int? ToLocationId { get; set; }
    public string? ToLocationName { get; set; }
    public string? ToSection { get; set; }
    /// <summary>The lot receiving made.</summary>
    public int? DestinationLotId { get; set; }

    public StockTransferDiscrepancy DiscrepancyReason { get; set; }
    public string? DiscrepancyNotes { get; set; }
    /// <summary>The shrinkage (<see cref="InventoryWriteOff"/>) a shortage posted.</summary>
    public int? WriteOffId { get; set; }

    /// <summary>Copies received beyond (positive) or short of (negative) what was dispatched.</summary>
    public int Difference => QuantityReceived - QuantityDispatched;
}
