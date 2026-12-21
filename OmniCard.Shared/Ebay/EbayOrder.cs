namespace OmniCard.Shared.Ebay;

/// <summary>
/// An eBay order as eBay's Fulfillment API last described it, plus what its finances said: kept beside the OmniCard
/// <see cref="Sales.Order"/> it became (<see cref="OrderId"/>, no FK: deleting that order leaves this row, so a later sync
/// never makes the order again). One row per eBay order id (unique), so webhook retries and overlapping polls update it
/// instead of adding another.
/// </summary>
public class EbayOrder
{
    public const int MaxIdLength = 64;

    public int Id { get; set; }
    /// <summary>eBay's order id (e.g. <c>12-34567-89012</c>).</summary>
    public string EbayOrderId { get; set; } = "";
    /// <summary>The OmniCard order made from it (null when none was made, e.g. it was cancelled before we saw it).</summary>
    public int? OrderId { get; set; }
    /// <summary>When the OmniCard order was made (set once, so the order is never made twice).</summary>
    public DateTime? OrderCreatedAt { get; set; }

    public string? BuyerUsername { get; set; }
    public DateTime CreationDate { get; set; }
    public DateTime LastModifiedDate { get; set; }
    /// <summary>eBay's <c>orderFulfillmentStatus</c>: NOT_STARTED, IN_PROGRESS, FULFILLED.</summary>
    public string? FulfillmentStatus { get; set; }
    /// <summary>eBay's <c>orderPaymentStatus</c>: PAID, PENDING, FULLY_REFUNDED, PARTIALLY_REFUNDED, FAILED.</summary>
    public string? PaymentStatus { get; set; }
    /// <summary>eBay's <c>cancelStatus.cancelState</c>: NONE_REQUESTED, IN_PROGRESS, CANCELED.</summary>
    public string? CancelState { get; set; }
    public string Currency { get; set; } = "USD";

    // pricingSummary
    public decimal PriceSubtotal { get; set; }
    public decimal DeliveryCost { get; set; }
    public decimal PriceDiscount { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    /// <summary>Tax eBay collected and paid over itself (the seller never holds it).</summary>
    public decimal CollectAndRemitTax { get; set; }
    public decimal TotalFeeBasisAmount { get; set; }
    public decimal TotalMarketplaceFee { get; set; }
    /// <summary><c>paymentSummary.totalDueSeller</c>.</summary>
    public decimal TotalDueSeller { get; set; }
    /// <summary>Money eBay gave back to the buyer (<c>paymentSummary.refunds</c>).</summary>
    public decimal RefundTotal { get; set; }
    /// <summary><c>paymentSummary.payments</c> as JSON: method, reference id, date, amount, status.</summary>
    public string? PaymentsJson { get; set; }

    // fulfillmentStartInstructions
    public string? FulfillmentInstructionsType { get; set; }
    public DateTime? ShipByDate { get; set; }
    public DateTime? MaxEstimatedDeliveryDate { get; set; }
    public string? ShipToName { get; set; }
    /// <summary>The final destination address on one line per part (newline-separated).</summary>
    public string? ShipToAddress { get; set; }

    public bool FromBestOffer { get; set; }
    public bool SoldViaAdCampaign { get; set; }

    // Finances (Phase 3): filled from the order's finance transactions.
    /// <summary>What eBay's transactions for the order came to (credits − debits), null until they're seen.</summary>
    public decimal? NetProceeds { get; set; }
    /// <summary>Fees eBay charged for the order per its transactions (sale fees, ad fees, less credits).</summary>
    public decimal? FinanceFees { get; set; }
    /// <summary>Shipping labels bought on eBay for the order.</summary>
    public decimal? ShippingLabelCost { get; set; }
    /// <summary>The payout the order's sale was paid out in, once eBay assigned one.</summary>
    public string? PayoutId { get; set; }
    /// <summary>The fees last written to the OmniCard order's <c>MarketplaceFees</c>, so a hand-typed value is kept.</summary>
    public decimal? FeesApplied { get; set; }
    /// <summary>The label cost last written to the OmniCard order's <c>ShippingCost</c>.</summary>
    public decimal? ShippingCostApplied { get; set; }

    // Tracking push (Phase 5)
    public DateTime? TrackingPushedAt { get; set; }
    /// <summary>The tracking number pushed, so a changed one is pushed again.</summary>
    public string? TrackingPushedNumber { get; set; }
    public string? TrackingPushError { get; set; }
    public int TrackingPushAttempts { get; set; }

    /// <summary>The refund total a notification was last raised for.</summary>
    public decimal RefundNotified { get; set; }
    /// <summary>A cancellation was noticed (and dealt with or flagged) once.</summary>
    public bool CancelHandled { get; set; }

    public DateTime FirstSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSyncedAt { get; set; } = DateTime.UtcNow;

    public List<EbayOrderLine> Lines { get; set; } = [];
}

/// <summary>One line item of an <see cref="EbayOrder"/> (unique eBay <see cref="LineItemId"/>).</summary>
public class EbayOrderLine
{
    public int Id { get; set; }
    public int EbayOrderRowId { get; set; }
    public string LineItemId { get; set; } = "";
    public string? LegacyItemId { get; set; }
    public string? Sku { get; set; }
    public string Title { get; set; } = "";
    public int Quantity { get; set; }
    /// <summary>What the line sold for before tax (after its discounts), for every copy.</summary>
    public decimal LineItemCost { get; set; }
    public decimal Total { get; set; }
    public decimal Tax { get; set; }
    public decimal CollectAndRemitTax { get; set; }
    public DateTime? ShipByDate { get; set; }
    public bool FromBestOffer { get; set; }
    public bool SoldViaAdCampaign { get; set; }
    /// <summary>The lot the copies came from (no FK: the lot goes once they ship).</summary>
    public int? LotId { get; set; }
    /// <summary>The OmniCard order line made for it.</summary>
    public int? OrderLineId { get; set; }
    /// <summary>Copies eBay sold that OmniCard had no copy for (no lot found, or the lot held fewer).</summary>
    public int UnmatchedQuantity { get; set; }
}
