namespace OmniCard.Api.Contracts;

/// <summary>A site one end of a stock transfer can be. <see cref="CanRead"/>/<see cref="CanWrite"/> are the caller's
/// rights there; stock can be sent to a site the caller can't look into.</summary>
public sealed record TransferSiteDto(int Id, string Name, bool CanRead, bool CanWrite);

/// <summary>One row of the transfers list. Statuses: Draft, Requested, InTransit, Received, ReceivedWithDiscrepancy,
/// Cancelled.</summary>
public record StockTransferSummaryDto
{
    public int Id { get; init; }
    public string TransferNumber { get; init; } = "";
    public int FromSiteId { get; init; }
    public string FromSiteName { get; init; } = "";
    public int ToSiteId { get; init; }
    public string ToSiteName { get; init; } = "";
    public string Status { get; init; } = "";
    /// <summary>The receiving site asked for it.</summary>
    public bool IsRequest { get; init; }
    public string? CarrierOrCourier { get; init; }
    public string? TrackingNumber { get; init; }
    public DateTime CreatedAt { get; init; }
    public string CreatedByName { get; init; } = "";
    public DateTime? DispatchedAt { get; init; }
    public string? DispatchedByName { get; init; }
    public DateTime? ReceivedAt { get; init; }
    public string? ReceivedByName { get; init; }
    public DateTime? CancelledAt { get; init; }
    public string? CancelledByName { get; init; }
    public int Lines { get; init; }
    /// <summary>Copies dispatched, or asked for while nothing has been.</summary>
    public int Copies { get; init; }
}

/// <summary>A transfer with its items and what the caller's sites let them do (their permissions still apply).</summary>
public sealed record StockTransferDto : StockTransferSummaryDto
{
    public string? Notes { get; init; }
    public string? CancelReason { get; init; }
    /// <summary>Send it back with a change; a stale one is refused (409).</summary>
    public int Revision { get; init; }
    public bool CanEdit { get; init; }
    public bool CanDispatch { get; init; }
    public bool CanReceive { get; init; }
    public bool CanCancel { get; init; }
    public IReadOnlyList<StockTransferItemDto> Items { get; init; } = [];
    /// <summary>Copies of a cancelled transfer that came back without a location: theirs is gone.</summary>
    public int Unplaced { get; init; }
    /// <summary>Copies held for customers by receiving this transfer.</summary>
    public IReadOnlyList<CustomerHoldDto>? CustomerHolds { get; init; }
    /// <summary>Pre-orders the received copies were set aside for.</summary>
    public IReadOnlyList<PreOrderAllocationDto>? PreOrders { get; init; }
}

/// <summary>Copies of one lot on a transfer. <see cref="ItemType"/>: Card or InventoryProduct.</summary>
public sealed record StockTransferItemDto
{
    public int Id { get; init; }
    public string ItemType { get; init; } = "";
    public int ProductId { get; init; }
    public string ProductName { get; init; } = "";
    public string Category { get; init; } = "";
    public string? Game { get; init; }
    public string? SetCode { get; init; }
    public string? CollectorNumber { get; init; }
    public bool Foil { get; init; }
    public string? Condition { get; init; }
    public string? Language { get; init; }
    public string? SlabLabel { get; init; }
    public string? Code { get; init; }
    /// <summary>What a location must take to receive it (Singles, SealedTcg, Supplies…).</summary>
    public string Department { get; init; } = "";
    public int SourceLotId { get; init; }
    public string? FromLocation { get; init; }
    public int QuantityRequested { get; init; }
    public int QuantityDispatched { get; init; }
    public int QuantityReceived { get; init; }
    /// <summary>Copies that could be sent now, listed ones included; null once dispatched.</summary>
    public int? Available { get; init; }
    /// <summary>How many of the lot's copies are listed for sale; null once dispatched.</summary>
    public int? Listed { get; init; }
    public decimal? UnitCost { get; init; }
    public DateTime? AcquiredDate { get; init; }
    public int? ToLocationId { get; init; }
    public string? ToLocationName { get; init; }
    public string? ToSection { get; init; }
    public int? DestinationLotId { get; init; }
    /// <summary>None, ShortShipped, DamagedInTransit or FoundExtra.</summary>
    public string DiscrepancyReason { get; init; } = "";
    public string? DiscrepancyNotes { get; init; }
    public int? WriteOffId { get; init; }
}

/// <summary>Stock that can go on a transfer. <see cref="Available"/> leaves out copies on orders and holds but counts
/// the <see cref="Listed"/> ones.</summary>
public sealed record TransferStockDto(
    int LotId, int ProductId, string Name, string? SetCode, string? CollectorNumber, bool Foil, string? Condition, string? Language,
    string? SlabLabel, string Category, string? Game, int SiteId, string? Location, int Quantity, int Available, int Listed,
    decimal? UnitCost);

public sealed record StockTransferItemRequest(int LotId, int Quantity);

/// <summary>A new transfer. <see cref="IsRequest"/>: the receiving site asks for the stock.</summary>
public sealed record StockTransferCreateRequest(
    int FromSiteId, int ToSiteId, bool IsRequest = false, string? CarrierOrCourier = null, string? TrackingNumber = null,
    string? Notes = null, IReadOnlyList<StockTransferItemRequest>? Items = null);

/// <summary>Changes a transfer that hasn't been dispatched: its details and all its items.</summary>
public sealed record StockTransferUpdateRequest(
    int Revision, string? CarrierOrCourier, string? TrackingNumber, string? Notes, IReadOnlyList<StockTransferItemRequest> Items);

public sealed record StockTransferDispatchLine(int ItemId, int Quantity);

/// <summary>Sends the copies off. <see cref="Lines"/> says how many of each item really go (default: as asked; 0 =
/// none). <see cref="EndListings"/>: end the for-sale listings of the copies that go; without it a transfer needing
/// listed copies is refused with code <c>listed</c>.</summary>
public sealed record StockTransferDispatchRequest(
    int Revision, IReadOnlyList<StockTransferDispatchLine>? Lines = null, string? CarrierOrCourier = null, string? TrackingNumber = null,
    bool EndListings = false);

public sealed record StockTransferRevisionRequest(int Revision);

public sealed record StockTransferCancelRequest(int Revision, string? Reason = null);

/// <summary>What arrived of one item. A quantity other than the one dispatched needs a <see cref="Reason"/>
/// (ShortShipped, DamagedInTransit; FoundExtra for more) and <see cref="Notes"/> to complete.</summary>
public sealed record StockTransferReceiveLine(
    int ItemId, int Quantity, int? LocationId = null, string? Section = null, string? Reason = null, string? Notes = null);

/// <summary>Receiving: <see cref="Complete"/> puts everything into stock in one go; without it the counts are only
/// saved, to go on later.</summary>
public sealed record StockTransferReceiveRequest(int Revision, IReadOnlyList<StockTransferReceiveLine> Lines, bool Complete);

/// <summary>Copies on their way between two sites, for the indicators on Inventory and Collection.</summary>
public sealed record InTransitItemDto(
    int TransferId, string TransferNumber, int ProductId, string Name, bool IsCard, string? Game, int Quantity,
    string FromSiteName, string ToSiteName);
