namespace OmniCard.Shared.Ebay;

/// <summary>An eBay order as the Fulfillment API returned it, reduced to what OmniCard keeps (<c>EbayOrderParser</c>).</summary>
public sealed record EbayOrderSnapshot
{
    public string OrderId { get; init; } = "";
    public DateTime CreationDate { get; init; }
    public DateTime LastModifiedDate { get; init; }
    public string? FulfillmentStatus { get; init; }
    public string? PaymentStatus { get; init; }
    public string? CancelState { get; init; }
    public string Currency { get; init; } = "USD";

    public decimal PriceSubtotal { get; init; }
    public decimal DeliveryCost { get; init; }
    public decimal PriceDiscount { get; init; }
    public decimal Tax { get; init; }
    public decimal Total { get; init; }
    public decimal CollectAndRemitTax { get; init; }
    public decimal TotalFeeBasisAmount { get; init; }
    public decimal TotalMarketplaceFee { get; init; }
    public decimal TotalDueSeller { get; init; }
    public decimal RefundTotal { get; init; }
    public IReadOnlyList<EbayPaymentSnapshot> Payments { get; init; } = [];

    public string? FulfillmentInstructionsType { get; init; }
    public DateTime? ShipByDate { get; init; }
    public DateTime? MaxEstimatedDeliveryDate { get; init; }
    public string? ShipToName { get; init; }
    public string? ShipToAddress { get; init; }

    public EbayBuyerSnapshot Buyer { get; init; } = new();
    public IReadOnlyList<EbayLineSnapshot> Lines { get; init; } = [];

    public bool IsCancelled => string.Equals(CancelState, "CANCELED", StringComparison.OrdinalIgnoreCase);
    public bool FromBestOffer => Lines.Any(l => l.FromBestOffer);
    public bool SoldViaAdCampaign => Lines.Any(l => l.SoldViaAdCampaign);
}

public sealed record EbayPaymentSnapshot(
    string? Method, string? ReferenceId, DateTime? Date, decimal Amount, string? Status);

/// <summary>Who bought: the eBay user name (the customer key) and the contact details eBay gave. eBay masks or drops
/// the details on orders more than 90 days old.</summary>
public sealed record EbayBuyerSnapshot
{
    public string? Username { get; init; }
    public string? FullName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? AddressLine1 { get; init; }
    public string? AddressLine2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? Country { get; init; }
}

public sealed record EbayLineSnapshot
{
    public string LineItemId { get; init; } = "";
    public string? LegacyItemId { get; init; }
    public string? Sku { get; init; }
    public string Title { get; init; } = "";
    public int Quantity { get; init; } = 1;
    /// <summary>What the line sold for, for every copy, after its discounts and before tax and shipping.</summary>
    public decimal LineItemCost { get; init; }
    public decimal Total { get; init; }
    public decimal Tax { get; init; }
    public decimal CollectAndRemitTax { get; init; }
    public DateTime? ShipByDate { get; init; }
    public bool FromBestOffer { get; init; }
    public bool SoldViaAdCampaign { get; init; }
}
