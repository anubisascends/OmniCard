namespace OmniCard.Api.Contracts;

// ── In-app notifications ──

/// <summary>A notification; the SPA words it from <see cref="Kind"/> + <see cref="Args"/> (<c>notifications.kinds.*</c>).</summary>
public sealed record NotificationDto(
    int Id, string Kind, IReadOnlyDictionary<string, object?> Args, string? Link, bool Warning, DateTime CreatedAt);

/// <summary>The newest notifications the user may see, how many they haven't seen, and the newest id.</summary>
public sealed record NotificationListDto(IReadOnlyList<NotificationDto> Items, int Unseen, int SeenUpTo, int LatestId);

public sealed record MarkNotificationsSeenRequest(int UpToId);

// ── eBay sync (Settings ▸ eBay ▸ Order sync, Sales ▸ eBay) ──

public sealed record EbaySyncSettingsDto
{
    public bool Enabled { get; init; } = true;
    public int PollMinutes { get; init; } = 5;
    public bool PushTracking { get; init; } = true;
    public bool DriftAlerts { get; init; } = true;
    public decimal DriftAlertPercent { get; init; } = 25m;
    /// <summary>This server's public HTTPS address of <c>/api/ebay/notifications</c>; blank = polling only.</summary>
    public string? NotificationEndpointUrl { get; init; }
}

public sealed record EbaySubscriptionDto(string TopicId, string? SubscriptionId, string? Error);

/// <summary>Where the eBay sync stands.</summary>
public sealed record EbaySyncStatusDto
{
    public bool Connected { get; init; }
    /// <summary>Scopes this version needs that the connection lacks (connect again to grant them).</summary>
    public IReadOnlyList<string> MissingScopes { get; init; } = [];
    public EbaySyncSettingsDto Settings { get; init; } = new();
    /// <summary>The address to give eBay, as this server sees itself (a suggestion when none is saved).</summary>
    public string SuggestedEndpointUrl { get; init; } = "";
    public bool NotificationsReady { get; init; }
    public string? DestinationId { get; init; }
    public IReadOnlyList<EbaySubscriptionDto> Subscriptions { get; init; } = [];
    public DateTime? LastOrderSyncAt { get; init; }
    public DateTime? LastFinanceSyncAt { get; init; }
    public DateTime? LastEngagementSyncAt { get; init; }
    public DateTime? LastWebhookAt { get; init; }
    public IReadOnlyDictionary<string, string> Errors { get; init; } = new Dictionary<string, string>();
    public EbayFundsDto? Funds { get; init; }
    public int OrdersToShip { get; init; }
}

public sealed record EbayFundsDto(decimal Total, decimal Available, decimal Processing, decimal OnHold, string Currency, DateTime At);

public sealed record EbaySyncRunRequest
{
    /// <summary>orders, finances, engagement, tracking, drift (empty = all).</summary>
    public IReadOnlyList<string> Parts { get; init; } = [];
}

public sealed record EbaySyncRunResultDto(
    int? OrdersCreated, int? OrdersUpdated, int? OrdersCancelled, int? NewPayouts, int? NewTransactions,
    int? ListingsUpdated, int? TrackingPushed, int? Drifting, IReadOnlyDictionary<string, string> Errors);

public sealed record EbaySubscribeResultDto(bool Ok, string? Error, IReadOnlyList<EbaySubscriptionDto> Subscriptions);

public sealed record EbaySyncLogEntryDto(int Id, DateTime At, string Kind, string? Topic, bool Ok, string? Message);

public sealed record EbayPayoutDto(
    string PayoutId, DateTime? PayoutDate, string Status, decimal Amount, string Currency, int TransactionCount,
    string? BankReference, string? Instrument, int Orders);

public sealed record EbayPayoutListDto(IReadOnlyList<EbayPayoutDto> Payouts, EbayFundsDto? Funds, decimal PendingNet, int PendingOrders);

/// <summary>An OmniCard order's eBay side (the order drawer's eBay section).</summary>
public sealed record EbayOrderDto
{
    public string EbayOrderId { get; init; } = "";
    public string? BuyerUsername { get; init; }
    public DateTime CreationDate { get; init; }
    public string? FulfillmentStatus { get; init; }
    public string? PaymentStatus { get; init; }
    public string? CancelState { get; init; }
    public string Currency { get; init; } = "USD";
    public decimal PriceSubtotal { get; init; }
    public decimal DeliveryCost { get; init; }
    public decimal PriceDiscount { get; init; }
    public decimal Tax { get; init; }
    public decimal CollectAndRemitTax { get; init; }
    public decimal Total { get; init; }
    public decimal TotalFeeBasisAmount { get; init; }
    public decimal TotalMarketplaceFee { get; init; }
    public decimal TotalDueSeller { get; init; }
    public decimal RefundTotal { get; init; }
    public IReadOnlyList<EbayPaymentDto> Payments { get; init; } = [];
    public string? FulfillmentInstructionsType { get; init; }
    public DateTime? ShipByDate { get; init; }
    public DateTime? MaxEstimatedDeliveryDate { get; init; }
    public string? ShipToName { get; init; }
    public string? ShipToAddress { get; init; }
    public bool FromBestOffer { get; init; }
    public bool SoldViaAdCampaign { get; init; }
    public decimal? NetProceeds { get; init; }
    public decimal? FinanceFees { get; init; }
    public decimal? ShippingLabelCost { get; init; }
    /// <summary>"pending" (no payout yet), "initiated", "paid" or "failed".</summary>
    public string PayoutState { get; init; } = "pending";
    public string? PayoutId { get; init; }
    public DateTime? PayoutDate { get; init; }
    public string? BankReference { get; init; }
    public DateTime? TrackingPushedAt { get; init; }
    public string? TrackingPushedNumber { get; init; }
    public string? TrackingPushError { get; init; }
    public bool CanPushTracking { get; init; }
    public IReadOnlyList<EbayOrderLineDto> Lines { get; init; } = [];
    public string? ViewUrl { get; init; }
    public DateTime LastSyncedAt { get; init; }
}

public sealed record EbayPaymentDto(string? Method, string? ReferenceId, DateTime? Date, decimal Amount, string? Status);

public sealed record EbayOrderLineDto(
    string LineItemId, string? ItemId, string? Sku, string Title, int Quantity, decimal LineItemCost, decimal Tax,
    decimal CollectAndRemitTax, DateTime? ShipByDate, bool FromBestOffer, bool SoldViaAdCampaign, int? LotId, int UnmatchedQuantity);

/// <summary>Send an offer to a listing's interested buyers (watchers, cart abandoners): eBay picks them.</summary>
public sealed record EbaySendOfferRequest
{
    public int LotId { get; init; }
    public decimal DiscountPercent { get; init; } = 10;
    public int Quantity { get; init; } = 1;
    public string? Message { get; init; }
    public int DurationDays { get; init; } = 2;
}

public sealed record EbaySendOfferResultDto(int OffersSent);
