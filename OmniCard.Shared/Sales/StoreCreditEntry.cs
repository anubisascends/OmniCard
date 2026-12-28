namespace OmniCard.Shared.Sales;

/// <summary>Why store credit moved.</summary>
public enum StoreCreditType
{
    /// <summary>Changed by hand, with a reason.</summary>
    ManualAdjustment,
    /// <summary>Cards traded in (an intake), or credit for them given by hand.</summary>
    TradeInBuylist,
    /// <summary>Money back on a return, a cancelled pre-order or an overpaid ticket, given as credit.</summary>
    ReturnRefund,
    /// <summary>Spent on an order.</summary>
    OrderRedemption,
    /// <summary>Put back because the payment or the sale it was spent on was voided.</summary>
    OrderVoidReversal,
    /// <summary>Won at a store event.</summary>
    EventPrize,
}

/// <summary>
/// One movement on a customer's store-credit ledger: credit issued (positive — e.g. trading in cards at
/// intake) or spent / taken back (negative). Entries are never edited or deleted (a mistake
/// is put right by another entry), so the ledger doubles as the audit trail. <see cref="Customer.StoreCreditBalance"/> is
/// their sum, kept in step in the same save (<c>StoreCreditService</c> is the only writer).
/// </summary>
public class StoreCreditEntry
{
    public const int MaxReasonLength = 300;

    public int Id { get; set; }
    public int CustomerId { get; set; }
    public StoreCreditType Type { get; set; }
    public decimal Amount { get; set; }
    /// <summary>The customer's balance once this entry was made.</summary>
    public decimal BalanceAfter { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>The intake that issued this credit, if any.</summary>
    public int? IntakeId { get; set; }
    /// <summary>The sale this credit was spent on (or refunded from), if any.</summary>
    public int? OrderId { get; set; }
}
