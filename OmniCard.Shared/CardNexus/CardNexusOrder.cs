namespace OmniCard.Shared.CardNexus;

/// <summary>
/// A CardNexus sale as CardNexus last described it, kept beside the OmniCard <see cref="Sales.Order"/> it became
/// (<see cref="OrderId"/>, no FK: deleting that order leaves this row, so a later sync never makes the order again).
/// One row per order number (unique), so webhooks and polls that overlap update it instead of adding another.
/// </summary>
public class CardNexusOrder
{
    public int Id { get; set; }
    /// <summary>CardNexus's order number (e.g. <c>OR-ASNBC-1</c>).</summary>
    public string OrderNumber { get; set; } = "";
    /// <summary>The OmniCard order made from it (null when none was made: it was cancelled before we saw it).</summary>
    public int? OrderId { get; set; }
    /// <summary>When the OmniCard order was made (set once, so it is never made twice).</summary>
    public DateTime? OrderCreatedAt { get; set; }
    /// <summary>Whose <see cref="CardNexusSettings"/> it came through: that row's <c>SiteId</c> (null = the store's).</summary>
    public int? AccountSiteId { get; set; }

    /// <summary>See <see cref="CardNexusSaleStatus"/>.</summary>
    public string Status { get; set; } = "";
    public DateTime PlacedAt { get; set; }
    /// <summary>CardNexus's own "last changed": an older copy never overwrites a newer one.</summary>
    public DateTime UpdatedAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>The deadline to ship; past it CardNexus cancels the order.</summary>
    public DateTime? ShipBy { get; set; }
    public DateOnly? ShipsOn { get; set; }
    public bool ShippingManagedByCardNexus { get; set; }
    /// <summary>"tracked" or "untracked".</summary>
    public string? ShippingService { get; set; }
    public DateTime? UntrackedCloseAt { get; set; }

    /// <summary>The parcel's number, carrier and tracking page as CardNexus knows them (null until it ships or has a label).</summary>
    public string? TrackingNumber { get; set; }
    public string? Carrier { get; set; }
    public string? TrackingUrl { get; set; }
    /// <summary>The carrier's latest status, in its own words.</summary>
    public string? TrackingStatus { get; set; }

    /// <summary>"none" or "created" while <see cref="ShippingManagedByCardNexus"/>, else null.</summary>
    public string? LabelState { get; set; }
    /// <summary>The label made from OmniCard: its service, what to print ("label", "qr", "external") and whether a customs
    /// form comes with it. Null for a label made on CardNexus itself.</summary>
    public string? LabelService { get; set; }
    public string? LabelDocumentKind { get; set; }
    public bool? LabelHasCustoms { get; set; }
    /// <summary>A label request that may have gone through without an answer: asking for the same service again repeats
    /// this key, so CardNexus never makes a second label.</summary>
    public string? LabelRequestKey { get; set; }
    public string? LabelRequestMethodId { get; set; }
    public DateTime? LabelRequestedAt { get; set; }

    /// <summary>The CardNexus ship batch it is in, until that has an outcome for it.</summary>
    public string? ShipBatchId { get; set; }
    /// <summary>Why CardNexus wasn't told that it shipped.</summary>
    public string? ShipError { get; set; }
    /// <summary>Tries at telling it by itself; <see cref="MaxShipAttempts"/> = not tried again.</summary>
    public int ShipAttempts { get; set; }
    public DateTime? ShipNextAttemptAt { get; set; }
    /// <summary>The OmniCard order was moved to Shipped (or left alone, once) because CardNexus says it shipped.</summary>
    public DateTime? ShipHandledAt { get; set; }
    public const int MaxShipAttempts = 5;

    public string BuyerUsername { get; set; } = "";
    public string? BuyerCountry { get; set; }
    /// <summary>Reaches the buyer about this sale (for the carrier); not the buyer's own address.</summary>
    public string? BuyerContactEmail { get; set; }
    public string? ShipToName { get; set; }
    /// <summary>One line per part.</summary>
    public string? ShipToAddress { get; set; }
    /// <summary>"ioss" or "uk_omp": under which scheme CardNexus collected import VAT.</summary>
    public string? ImportVatScheme { get; set; }
    /// <summary>The number to declare to the carrier.</summary>
    public string? ImportVatNumber { get; set; }

    /// <summary>ISO 4217: the currency of every amount here.</summary>
    public string Currency { get; set; } = "";
    public decimal Subtotal { get; set; }
    /// <summary>What the buyer paid for shipping, to CardNexus when <see cref="ShippingManagedByCardNexus"/>.</summary>
    public decimal ShippingAmount { get; set; }
    public decimal SellerFeePercent { get; set; }
    public decimal SellerFee { get; set; }
    /// <summary>What the seller gets; null until CardNexus has worked it out.</summary>
    public decimal? PayoutAmount { get; set; }
    public DateTime? PayoutEligibleAt { get; set; }
    public DateTime? PaidOutAt { get; set; }
    public decimal Refunded { get; set; }
    /// <summary>What one unit of <see cref="Currency"/> was worth in <see cref="StoreCurrency"/> on the day of the sale. Null
    /// when it is the same currency, or the rate isn't known yet: amounts then count as they are.</summary>
    public decimal? ExchangeRate { get; set; }
    /// <summary>The one currency OmniCard keeps its own amounts in.</summary>
    public const string StoreCurrency = "USD";
    /// <summary>An amount of this sale as OmniCard's order, profit and reports count it.</summary>
    public decimal ToStore(decimal amount) => ExchangeRate is decimal rate ? Math.Round(amount * rate, 2, MidpointRounding.AwayFromZero) : amount;

    public string? WebUrl { get; set; }
    public string? CancelReason { get; set; }
    /// <summary>When CardNexus accepts the buyer's cancellation request by itself, while there is one.</summary>
    public DateTime? CancelAutoAcceptAt { get; set; }

    /// <summary>The fee last written to the OmniCard order, so a hand-typed value is kept.</summary>
    public decimal FeesApplied { get; set; }
    /// <summary>The refund total a notification was last raised for.</summary>
    public decimal RefundNotified { get; set; }
    /// <summary>A cancellation was dealt with (or flagged) once.</summary>
    public bool CancelHandled { get; set; }

    /// <summary>When OmniCard's order id was written onto the sale's metadata.</summary>
    public DateTime? StampedAt { get; set; }
    public int StampAttempts { get; set; }
    public string? StampError { get; set; }
    /// <summary>CardNexus said it doesn't know this order (another account's key is saved now): it isn't asked again.</summary>
    public DateTime? MissingSince { get; set; }

    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSyncedAt { get; set; }

    public List<CardNexusOrderLine> Lines { get; set; } = [];
}

/// <summary>One item of a <see cref="CardNexusOrder"/>, as sold.</summary>
public class CardNexusOrderLine
{
    public int Id { get; set; }
    public int CardNexusOrderId { get; set; }
    public string ProductName { get; set; } = "";
    public string? Condition { get; set; }
    public string? Language { get; set; }
    public string? Finish { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    /// <summary>CardNexus's id of the inventory line it sold from.</summary>
    public string? InventoryId { get; set; }
    public string? CustomId { get; set; }
    /// <summary>The lot the copies come from (no FK: the lot goes once they ship).</summary>
    public int? LotId { get; set; }
    /// <summary>The OmniCard order line made for it.</summary>
    public int? OrderLineId { get; set; }
    /// <summary>Copies sold that OmniCard had no free copy for ("Unlinked").</summary>
    public int UnlinkedQuantity { get; set; }
}

/// <summary>
/// An order webhook taken from CardNexus and not lost since: the sync works through the ones without a
/// <see cref="ProcessedAt"/>, reading each order from CardNexus itself. <see cref="EventId"/> is unique, so a delivery that
/// is sent again changes nothing.
/// </summary>
public class CardNexusWebhookEvent
{
    public const int MaxIdLength = 200;

    public int Id { get; set; }
    public string EventId { get; set; } = "";
    public string Type { get; set; } = "";
    /// <summary>The account it came for (<see cref="CardNexusSettings"/>; no FK).</summary>
    public int SettingsId { get; set; }
    public string OrderNumber { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public string? Error { get; set; }
}
