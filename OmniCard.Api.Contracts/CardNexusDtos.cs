namespace OmniCard.Api.Contracts;

/// <summary>Settings ▸ CardNexus for the whole store (<paramref name="SiteId"/> null) or one site. The secrets are only ever
/// shown masked.</summary>
public sealed record CardNexusSettingsDto(int? SiteId)
{
    /// <summary>A site without its own settings, while the store has some: those are used.</summary>
    public bool UsesStoreSettings { get; init; }
    public bool HasApiKey { get; init; }
    public string? MaskedApiKey { get; init; }
    public bool HasWebhookSecret { get; init; }
    public string? MaskedWebhookSecret { get; init; }
    public bool IsEnabled { get; init; } = true;
    public int PollingIntervalMinutes { get; init; } = 5;

    /// <summary>"connected", "disconnected" (no key, or not tested yet) or "error".</summary>
    public string Connection { get; init; } = "disconnected";
    public string? SellerAccountId { get; init; }
    public string? SellerUsername { get; init; }
    /// <summary>Null when the account can't sell yet.</summary>
    public string? SellerCurrency { get; init; }
    public bool ShippingManagedByCardNexus { get; init; }
    public IReadOnlyList<string> GrantedScopes { get; init; } = [];
    /// <summary>Scopes the integration needs that the key lacks.</summary>
    public IReadOnlyList<string> MissingScopes { get; init; } = [];
    public DateTime? LastTestedAt { get; init; }
    /// <summary>"ok", "unauthorized", "missingScope", "forbidden", "rateLimited", "unreachable", "failed" or "keyUnreadable".</summary>
    public string? LastTestStatus { get; init; }
    public string? LastTestError { get; init; }
    public DateTime? LastOrderSyncAt { get; init; }
    public string? LastOrderSyncError { get; init; }
    public DateTime? LastWebhookAt { get; init; }

    /// <summary>Replaces the account's whole CardNexus stock by OmniCard's every night.</summary>
    public bool NightlyReconcile { get; init; }

    public string WebhookUrl { get; init; } = "";
}

/// <summary>A null, blank or masked secret keeps the one saved, and so does a null nightly switch.</summary>
public sealed record UpdateCardNexusSettingsRequest(string? ApiKey, string? WebhookSecret, bool IsEnabled, int PollingIntervalMinutes,
    bool? NightlyReconcile = null);

public sealed record CardNexusConnectionTestResultDto(bool Success, string Status, string? Error, CardNexusSettingsDto Settings);

/// <summary>The order sync of the account(s) used at a site, for Sales ▸ Orders. <paramref name="Connected"/> is false when
/// none is set up and turned on.</summary>
public sealed record CardNexusSyncStatusDto(bool Connected, DateTime? LastSyncAt, string? LastError, DateTime? LastWebhookAt);

public sealed record CardNexusSyncResultDto(int Created, int Updated, int Cancelled, int UnlinkedCopies, IReadOnlyList<string> Errors);

/// <summary>What CardNexus says about an order. Amounts are in <see cref="Currency"/>.</summary>
public sealed record CardNexusOrderDto
{
    public string OrderNumber { get; init; } = "";
    /// <summary>CardNexus's own status, e.g. "pending_shipment".</summary>
    public string Status { get; init; } = "";
    public string? WebUrl { get; init; }
    public DateTime PlacedAt { get; init; }
    public DateTime? ShipBy { get; init; }
    /// <summary>Pre-orders only: the day it ships from.</summary>
    public DateOnly? ShipsOn { get; init; }
    public bool ShippingManagedByCardNexus { get; init; }
    /// <summary>"tracked" or "untracked".</summary>
    public string? ShippingService { get; init; }
    public DateTime? UntrackedCloseAt { get; init; }

    public DateTime? ShippedAt { get; init; }
    public string? TrackingNumber { get; init; }
    public string? Carrier { get; init; }
    public string? TrackingUrl { get; init; }
    /// <summary>The carrier's own word for where the parcel is.</summary>
    public string? TrackingStatus { get; init; }
    /// <summary>"none" or "created" when CardNexus manages the shipping.</summary>
    public string? LabelState { get; init; }
    public string? LabelService { get; init; }
    /// <summary>"label", "qr" or "external"; null when the label was made on CardNexus itself.</summary>
    public string? LabelDocumentKind { get; init; }
    public bool? LabelHasCustoms { get; init; }
    /// <summary>CardNexus is marking it shipped right now.</summary>
    public bool Shipping { get; init; }
    /// <summary>Why CardNexus wasn't told that it shipped.</summary>
    public string? ShipError { get; init; }

    public string BuyerUsername { get; init; } = "";
    public string? BuyerContactEmail { get; init; }
    public string? ShipToName { get; init; }
    public string? ShipToAddress { get; init; }
    /// <summary>"ioss" or "uk_omp".</summary>
    public string? ImportVatScheme { get; init; }
    public string? ImportVatNumber { get; init; }

    public string Currency { get; init; } = "";
    public decimal Subtotal { get; init; }
    public decimal ShippingAmount { get; init; }
    public decimal SellerFeePercent { get; init; }
    public decimal SellerFee { get; init; }
    public decimal Refunded { get; init; }
    /// <summary>Null until CardNexus has worked it out.</summary>
    public decimal? PayoutAmount { get; init; }
    public DateTime? PayoutEligibleAt { get; init; }
    public DateTime? PaidOutAt { get; init; }

    public string? CancelReason { get; init; }
    public DateTime? CancelAutoAcceptAt { get; init; }
    /// <summary>Why OmniCard's order number couldn't be written onto the sale.</summary>
    public string? StampError { get; init; }
    public IReadOnlyList<CardNexusOrderLineDto> Lines { get; init; } = [];
    public DateTime LastSyncedAt { get; init; }
}

/// <summary><paramref name="UnlinkedQuantity"/>: copies OmniCard found no copy of its own for.</summary>
public sealed record CardNexusOrderLineDto(string ProductName, string? Condition, string? Language, string? Finish, int Quantity,
    decimal UnitPrice, string? CustomId, int? LotId, int UnlinkedQuantity);

/// <summary>What the Orders board shows of an order's CardNexus side.</summary>
public sealed record CardNexusOrderSummaryDto(string Status, DateTime? ShipBy, DateOnly? ShipsOn, bool ShippingManagedByCardNexus, bool HasLabel,
    string? ShippingService, DateTime? CancelAutoAcceptAt, bool Shipping, string? ShipError);

/// <summary>The carrier services an order can get a label with. They cost the seller nothing, so there is no price.</summary>
public sealed record CardNexusShippingOptionsDto(int WeightGrams, bool CustomsRequired, IReadOnlyList<CardNexusShippingOptionDto> Options);

/// <param name="DeliveryType">"home_delivery", "service_point" or "locker".</param>
public sealed record CardNexusShippingOptionDto(string MethodId, string Carrier, string Service, string? DeliveryType, bool Labelless, bool DropOff,
    bool SignatureOnDelivery);

public sealed record CreateCardNexusLabelRequest(string MethodId);

/// <param name="Carrier">Kept on the OmniCard order; CardNexus finds the carrier from the number.</param>
public sealed record MarkCardNexusShippedRequest(string? TrackingNumber = null, string? Carrier = null, string? TrackingUrl = null, bool SignatureConfirmed = false);

public sealed record CardNexusBatchItem(int OrderId, string? TrackingNumber = null, bool SignatureConfirmed = false);
public sealed record CardNexusShipBatchRequest(IReadOnlyList<CardNexusBatchItem> Orders);

/// <param name="State">"waiting" (CardNexus is on it), "shipped" or "failed".</param>
public sealed record CardNexusShipResultDto(int OrderId, string State, string? Error);

/// <param name="Reason">"typo", "wrong_tracking_number", "new_label_issued", "combined_shipment" or "other" (needs details).</param>
public sealed record CorrectCardNexusTrackingRequest(string TrackingNumber, string Reason, string? ReasonDetails = null);

/// <param name="Restock">Puts copies that left the stock already back into it.</param>
public sealed record AcceptCardNexusCancellationRequest(bool Restock = true);

/// <param name="Warning">What is left to do by hand.</param>
public sealed record CardNexusCancellationResultDto(CardNexusOrderDto Order, string? Warning);

public sealed record PostponeCardNexusOrdersRequest(IReadOnlyList<int> OrderIds, DateOnly ShipsOn, string? Reason = null);

/// <param name="Outcome">"postponed", "not_found", "not_preorder", "invalid_status", "date_not_after_current" or "conflict".</param>
public sealed record CardNexusPostponeResultDto(int OrderId, string Outcome, DateOnly? ShipsOn);

/// <summary>What a set of copies would cost on CardNexus, before they are listed.</summary>
public sealed record CardNexusLotsRequest(IReadOnlyList<int> LotIds);

public sealed record CardNexusPreviewItemDto(int LotId, string Name, string? SetCode, string? CollectorNumber, string? Condition,
    bool IsFoil, string? Language)
{
    /// <summary>Copies free to sell: all of them are offered, held and reserved ones are not.</summary>
    public int Free { get; init; }
    /// <summary>OmniCard's price; null when it has none.</summary>
    public decimal? OmniCardPrice { get; init; }
    /// <summary>The CardNexus price set for it already; null = OmniCard's.</summary>
    public decimal? Price { get; init; }
    public bool IsListed { get; init; }
    /// <summary>The currency it is sold in there; null when no account is connected for its site.</summary>
    public string? Currency { get; init; }
    public bool Connected { get; init; }
}

/// <summary><paramref name="Price"/> null = OmniCard's price, whatever it becomes.</summary>
public sealed record CardNexusListItem(int LotId, decimal? Price);

public sealed record ListOnCardNexusRequest(IReadOnlyList<CardNexusListItem> Items)
{
    /// <summary>Whose sites are checked.</summary>
    public IReadOnlyList<int> LotIds => Items.Select(i => i.LotId).ToList();
}

public sealed record CardNexusListingDto
{
    public int LotId { get; init; }
    /// <summary>Null when the copies are gone.</summary>
    public string? Name { get; init; }
    public string? SetCode { get; init; }
    public string? CollectorNumber { get; init; }
    public string? Condition { get; init; }
    public bool IsFoil { get; init; }
    public string? Language { get; init; }
    public string? Slab { get; init; }
    public string? ImageUri { get; init; }
    public bool IsSingle { get; init; }
    public string? LocationName { get; init; }
    public string? SiteName { get; init; }
    public string CustomId { get; init; } = "";

    /// <summary>"listed", "pending", "soldOut", "error", "removing" or "notConnected".</summary>
    public string Status { get; init; } = "";
    public int Free { get; init; }
    /// <summary>Copies for sale on CardNexus as far as OmniCard knows.</summary>
    public int OnCardNexus { get; init; }
    public decimal? Price { get; init; }
    /// <summary>What it should cost there; <see cref="ListedPrice"/> is what it costs now.</summary>
    public decimal? TargetPrice { get; init; }
    public decimal? ListedPrice { get; init; }
    public string? Currency { get; init; }
    public string? ErrorCode { get; init; }
    public string? Error { get; init; }
    /// <summary>Copies went missing there; they aren't offered again before this unless told to.</summary>
    public DateTime? SettleUntil { get; init; }
    public DateTime? LastSyncedAt { get; init; }
}

public sealed record CardNexusListingAccountDto(int SettingsId, int? SiteId, string? SiteName, string? Username, string? Currency,
    DateTime? LastSyncAt, string? LastError, bool NightlyReconcile);

public sealed record CardNexusListingPageDto(int Total, int Skip, int Take, IReadOnlyList<CardNexusListingDto> Items,
    IReadOnlyDictionary<string, int> StatusCounts, IReadOnlyList<CardNexusListingAccountDto> Accounts);

public sealed record CardNexusLinkResultDto(int Linked, int Unknown);

public sealed record CardNexusReconcileRequest(int SettingsId);

public sealed record CardNexusJobDto
{
    public int Id { get; init; }
    public int SettingsId { get; init; }
    public string? SiteName { get; init; }
    /// <summary>"pending", "processing", "completed" or "failed".</summary>
    public string Status { get; init; } = "";
    public bool IsNightly { get; init; }
    public string? StartedBy { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public int Total { get; init; }
    public int Succeeded { get; init; }
    public int Failed { get; init; }
    public string? Error { get; init; }
    public bool HasRowErrors { get; init; }
}

public sealed record CardNexusJobErrorDto(int? LotId, string? Name, string Code, string? Message);
