namespace OmniCard.Api.Contracts;

/// <summary>One card a customer is looking for. <see cref="HeldQuantity"/> counts copies held for them now (pending,
/// held or contacted); <see cref="Expired"/> = the request lapsed (<see cref="ExpiresAt"/> passed).
/// <see cref="MatchSpecificity"/>: <c>AnyPrinting</c> | <c>ExactPrinting</c>; <see cref="Finish"/>: <c>Any</c> |
/// <c>NonFoil</c> | <c>Foil</c>; <see cref="Status"/>: <c>Active</c> | <c>PartiallyMatched</c> | <c>Fulfilled</c> |
/// <c>Cancelled</c>.</summary>
public sealed record CustomerBuyListItemDto
{
    public int Id { get; init; }
    public int CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string Game { get; init; } = "";
    public int? SiteId { get; init; }
    public string? SiteName { get; init; }
    public string Name { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? ImageUri { get; init; }
    public string MatchSpecificity { get; init; } = "AnyPrinting";
    public string Finish { get; init; } = "Any";
    /// <summary>Graded copies (slabs) will do too.</summary>
    public bool IncludeSlabs { get; init; }
    public string? MinCondition { get; init; }
    public decimal? MaxPrice { get; init; }
    public string Priority { get; init; } = "Normal";
    public int DesiredQuantity { get; init; }
    public int FulfilledQuantity { get; init; }
    public int HeldQuantity { get; init; }
    public string Status { get; init; } = "Active";
    public string? Notes { get; init; }
    /// <summary>What the customer wrote at a kiosk.</summary>
    public string? CustomerNote { get; init; }
    /// <summary>The customer added it themselves at a kiosk.</summary>
    public bool AddedAtKiosk { get; init; }
    public DateTime? ExpiresAt { get; init; }
    public bool Expired { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? CreatedByName { get; init; }
    /// <summary>On a create: the customer already asked for this card, so the quantity went up instead.</summary>
    public bool Merged { get; init; }
}

/// <summary>Add a card to a customer's buy list. The printing fields say which card was picked.</summary>
public sealed record CustomerBuyListItemCreateRequest
{
    public int CustomerId { get; init; }
    public string Game { get; init; } = "";
    public int? SiteId { get; init; }
    public string Name { get; init; } = "";
    public string GameCardId { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? ImageUri { get; init; }
    public string MatchSpecificity { get; init; } = "AnyPrinting";
    public string Finish { get; init; } = "Any";
    /// <summary>Graded copies (slabs) will do too.</summary>
    public bool IncludeSlabs { get; init; }
    public string? MinCondition { get; init; }
    public decimal? MaxPrice { get; init; }
    public string Priority { get; init; } = "Normal";
    public int DesiredQuantity { get; init; } = 1;
    public string? Notes { get; init; }
    public DateTime? ExpiresAt { get; init; }
}

/// <summary>Edit a request. <see cref="Cancelled"/> takes it off the customer's list (holds on it are released);
/// clearing it puts the card back.</summary>
public sealed record CustomerBuyListItemUpdateRequest
{
    public int? SiteId { get; init; }
    public string MatchSpecificity { get; init; } = "AnyPrinting";
    public string Finish { get; init; } = "Any";
    /// <summary>Graded copies (slabs) will do too.</summary>
    public bool IncludeSlabs { get; init; }
    public string? MinCondition { get; init; }
    public decimal? MaxPrice { get; init; }
    public string Priority { get; init; } = "Normal";
    public int DesiredQuantity { get; init; } = 1;
    public string? Notes { get; init; }
    public DateTime? ExpiresAt { get; init; }
    public bool Cancelled { get; init; }
}

/// <summary>Paste a list of cards (one per line: <c>4 Lightning Bolt</c>, <c>1 Sol Ring (C21) 263</c>) onto a
/// customer's buy list. A line naming a set and number asks for that printing only; the rest take any printing.</summary>
public sealed record CustomerBuyListBulkRequest
{
    public int CustomerId { get; init; }
    public string Game { get; init; } = "";
    public int? SiteId { get; init; }
    public string Text { get; init; } = "";
    public string Finish { get; init; } = "Any";
    /// <summary>Graded copies (slabs) will do too.</summary>
    public bool IncludeSlabs { get; init; }
    public string Priority { get; init; } = "Normal";
}

public sealed record CustomerBuyListBulkResultDto(int Added, int Merged, IReadOnlyList<string> Unresolved);

/// <summary>Customer buy lists (one customer's, or everyone's) — open requests unless closed ones were asked for.</summary>
public sealed record CustomerBuyListPageDto(IReadOnlyList<CustomerBuyListItemDto> Items, int OpenCount, int ClosedCount);

/// <summary>Copies held (or flagged to hold) for a customer, with where to find them and how to reach the customer.
/// <see cref="Status"/>: <c>PendingHold</c> | <c>OnHold</c> | <c>Contacted</c> | <c>Fulfilled</c> | <c>Released</c> |
/// <c>Cancelled</c>; <see cref="Expired"/> / <see cref="ExpiringSoon"/> say how a held one's time stands.
/// <see cref="UnitPrice"/> is what one copy would sell for (its listing, else the market price).</summary>
public sealed record CustomerHoldDto
{
    public int Id { get; init; }
    public int ItemId { get; init; }
    public int CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string? CustomerEmail { get; init; }
    public string? CustomerPhone { get; init; }
    public string? CustomerNotes { get; init; }
    public string Game { get; init; } = "";
    public int LotId { get; init; }
    public int Quantity { get; init; }
    public string Status { get; init; } = "PendingHold";
    public bool Active { get; init; }
    public bool Expired { get; init; }
    public bool ExpiringSoon { get; init; }
    public string Name { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? Condition { get; init; }
    public string? Language { get; init; }
    public bool IsFoil { get; init; }
    public string? ImageUri { get; init; }
    public int? SiteId { get; init; }
    public string? SiteName { get; init; }
    public int? LocationId { get; init; }
    public string? LocationName { get; init; }
    public string? Section { get; init; }
    public int? Page { get; init; }
    public int? Slot { get; init; }
    public decimal? UnitPrice { get; init; }
    public string Priority { get; init; } = "Normal";
    public int DesiredQuantity { get; init; }
    public DateTime? HoldStartedAt { get; init; }
    public DateTime? HoldExpiresAt { get; init; }
    public bool ExpiresSetByHand { get; init; }
    public DateTime? ContactedAt { get; init; }
    public DateTime? LastContactedAt { get; init; }
    public int ContactCount { get; init; }
    public string? ContactNote { get; init; }
    public DateTime? ResolvedAt { get; init; }
    public string? ResolvedByName { get; init; }
    public string? ResolvedNote { get; init; }
    public int? OrderId { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>The caller may act on it (they can change stock at its site).</summary>
    public bool CanWrite { get; init; }
}

/// <summary>Holds for the sidebar badge: flagged but not confirmed, and expired (both need someone).</summary>
public sealed record CustomerHoldCountDto(int Pending, int Expired, int Active);

/// <summary>One customer's buy list and holds (active ones and the last ones resolved).</summary>
public sealed record CustomerBuyListOverviewDto(
    IReadOnlyList<CustomerBuyListItemDto> Items,
    IReadOnlyList<CustomerHoldDto> Holds,
    IReadOnlyList<CustomerHoldDto> History);

/// <summary>What a hold action did. <see cref="Holds"/> are the holds acted on, as they are now;
/// <see cref="CustomerHolds"/> are new holds it made — copies let go and flagged for the next customer waiting — which
/// the SPA shows like holds flagged when cards come in; <see cref="OrderIds"/> are orders it made.</summary>
public sealed record CustomerHoldActionResultDto(
    IReadOnlyList<CustomerHoldDto> Holds,
    IReadOnlyList<CustomerHoldDto> CustomerHolds,
    IReadOnlyList<int> OrderIds);

/// <summary>Confirm flagged holds: start their timer (or hold until <see cref="ExpiresAt"/>), and with
/// <see cref="MoveToHoldLocation"/> move the copies to their site's hold location.</summary>
public sealed record CustomerHoldConfirmRequest(IReadOnlyList<int> MatchIds, DateTime? ExpiresAt = null, bool MoveToHoldLocation = false);

/// <summary>The customer was told (with what was said or done).</summary>
public sealed record CustomerHoldContactRequest(IReadOnlyList<int> MatchIds, string? Note = null);

/// <summary>Keep holds longer: <see cref="Hours"/> more, or until <see cref="Until"/>.</summary>
public sealed record CustomerHoldExtendRequest(IReadOnlyList<int> MatchIds, int? Hours = null, DateTime? Until = null);

/// <summary>Let holds go. The copies are offered to the next customer waiting. <see cref="StopWanting"/> also takes the
/// cards off the customer's list.</summary>
public sealed record CustomerHoldReleaseRequest(IReadOnlyList<int> MatchIds, string? Note = null, bool StopWanting = false);

/// <summary>The customer has the copies. <see cref="CreateOrder"/> makes an open Manual order for them (one per site),
/// which keeps the copies reserved until it ships; otherwise the hold just ends (sold on the spot).</summary>
public sealed record CustomerHoldFulfillRequest(IReadOnlyList<int> MatchIds, bool CreateOrder = true, string? Note = null);

/// <summary>Free copies in stock a request would take, so staff can hold them at once.</summary>
public sealed record CustomerHoldStockDto(
    int LotId,
    string Name,
    string? SetCode,
    string? CollectorNumber,
    string? Condition,
    bool IsFoil,
    int FreeCopies,
    int? SiteId,
    string? SiteName,
    string? LocationName,
    decimal? Price);

/// <summary>Hold the copies of these lots (all free stock it takes when empty) for a request.</summary>
public sealed record CustomerHoldStockRequest(IReadOnlyList<int>? LotIds = null);

/// <summary>The hold settings. <see cref="DefaultHoldHours"/> null or 0 = holds don't expire;
/// <see cref="TimerStartsOn"/>: <c>OnHold</c> | <c>OnContacted</c>.</summary>
public sealed record CustomerHoldSettingsDto
{
    public int? DefaultHoldHours { get; init; }
    public string TimerStartsOn { get; init; } = "OnHold";
    public bool AutoReleaseExpired { get; init; }
    public int ExpiringSoonHours { get; init; } = 12;
    public IReadOnlyList<CustomerHoldLocationDto> HoldLocations { get; init; } = [];
}

/// <summary>A site's hold location (null = held copies stay where they are).</summary>
public sealed record CustomerHoldLocationDto(int SiteId, string? SiteName, int? LocationId, string? LocationName);
