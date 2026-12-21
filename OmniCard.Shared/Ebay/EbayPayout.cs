namespace OmniCard.Shared.Ebay;

/// <summary>A payout eBay sent (or is sending) to the seller's bank (Finances API <c>getPayouts</c>), unique by
/// <see cref="PayoutId"/>.</summary>
public class EbayPayout
{
    public int Id { get; set; }
    public string PayoutId { get; set; } = "";
    public DateTime? PayoutDate { get; set; }
    /// <summary>INITIATED, SUCCEEDED, RETRYABLE_FAILED, TERMINAL_FAILED, REVERSED.</summary>
    public string Status { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public int TransactionCount { get; set; }
    public string? BankReference { get; set; }
    /// <summary>Where it went, e.g. "BankAccount · Checking ••1234".</summary>
    public string? Instrument { get; set; }
    /// <summary>The status a notification was last raised for.</summary>
    public string? NotifiedStatus { get; set; }
    public DateTime FirstSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A money movement in the seller's eBay account (Finances API <c>getTransactions</c>): a sale, refund, fee
/// charge, shipping label, payout… Unique by <see cref="TransactionId"/> + <see cref="TransactionType"/>.</summary>
public class EbayFinanceTransaction
{
    public int Id { get; set; }
    public string TransactionId { get; set; } = "";
    /// <summary>SALE, REFUND, CREDIT, DISPUTE, NON_SALE_CHARGE, SHIPPING_LABEL, TRANSFER, ADJUSTMENT, WITHDRAWAL…</summary>
    public string TransactionType { get; set; } = "";
    public string? TransactionStatus { get; set; }
    public DateTime TransactionDate { get; set; }
    /// <summary>Signed: positive for money in (CREDIT), negative for money out (DEBIT).</summary>
    public decimal Amount { get; set; }
    /// <summary>Fees eBay took from it (sales), signed like <see cref="Amount"/>'s opposite: positive = charged.</summary>
    public decimal FeeAmount { get; set; }
    public string Currency { get; set; } = "USD";
    public string? EbayOrderId { get; set; }
    public string? PayoutId { get; set; }
    /// <summary>e.g. the fee type of a non-sale charge (AD_FEE…).</summary>
    public string? Memo { get; set; }
}

/// <summary>One entry of the eBay sync log (Settings ▸ eBay): a webhook received, a poll, an error. Webhook entries
/// keep eBay's notification id (unique) so a retried notification is recognised.</summary>
public class EbaySyncLogEntry
{
    public const int MaxMessageLength = 1000;

    public int Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// <summary>webhook, orders, finances, engagement, tracking, offers, subscriptions.</summary>
    public string Kind { get; set; } = "";
    public string? Topic { get; set; }
    public string? NotificationId { get; set; }
    public bool Ok { get; set; } = true;
    public string? Message { get; set; }
}
