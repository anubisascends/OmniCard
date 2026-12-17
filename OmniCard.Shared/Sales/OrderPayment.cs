namespace OmniCard.Shared.Sales;

/// <summary>How part of a sale was paid. Payments are recorded, not processed: card payments run on the
/// store's own terminal and no card data reaches OmniCard.</summary>
public enum PaymentTender
{
    Cash,
    Card,
    /// <summary>Taken from the customer's store credit (a matching <see cref="StoreCreditEntry"/> points at the order).</summary>
    StoreCredit,
    Other,
    /// <summary>Taken from a store gift card (a matching <see cref="GiftCardEntry"/> points at the order).</summary>
    GiftCard,
    /// <summary>The customer's reward points, used as store credit (a matching
    /// <see cref="Rewards.RewardPointTransaction"/> points at the order).</summary>
    RewardPoints,
}

/// <summary>One tender on an order (a counter sale can be split across several). Append-only: a refund is a
/// negative payment.</summary>
public class OrderPayment
{
    public const int MaxReferenceLength = 100;

    public int Id { get; set; }
    public int OrderId { get; set; }
    public PaymentTender Tender { get; set; }
    /// <summary>What this tender paid toward the order (after change for cash); negative = a refund.</summary>
    public decimal Amount { get; set; }
    /// <summary>Cash handed over, when more than <see cref="Amount"/> (the difference was given back as change).</summary>
    public decimal? Tendered { get; set; }
    /// <summary>A card's last digits, a check number… whatever the cashier typed.</summary>
    public string? Reference { get; set; }
    /// <summary>The gift card this paid from (<see cref="PaymentTender.GiftCard"/>).</summary>
    public int? GiftCardId { get; set; }
    /// <summary>The return this refund belongs to (refunds only).</summary>
    public int? ReturnId { get; set; }
    /// <summary>The register shift that was open at the order's site when the payment was taken (null: none open).</summary>
    public int? ShiftId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";
}
