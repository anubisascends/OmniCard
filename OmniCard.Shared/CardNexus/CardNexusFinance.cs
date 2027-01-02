namespace OmniCard.Shared.CardNexus;

/// <summary>The money an account has with CardNexus, as CardNexus last said (one row per <see cref="CardNexusSettings"/>,
/// no FK). The balance also comes with <c>balance.updated</c> webhooks.</summary>
public class CardNexusBalance
{
    public int Id { get; set; }
    public int SettingsId { get; set; }

    /// <summary>Ready to be paid out; null until CardNexus said so.</summary>
    public decimal? Available { get; set; }
    /// <summary>On its way to being available.</summary>
    public decimal? Pending { get; set; }
    /// <summary>ISO 4217, of the two above.</summary>
    public string? Currency { get; set; }
    /// <summary>CardNexus's own time of the balance: an older one never overwrites a newer one.</summary>
    public DateTime? UpdatedAt { get; set; }

    // GET /sales/stats: the sales still under way.
    public int AwaitingShipmentCount { get; set; }
    public decimal AwaitingShipmentValue { get; set; }
    public int ShippedCount { get; set; }
    public decimal ShippedValue { get; set; }
    /// <summary>The payout of completed sales that wasn't sent yet.</summary>
    public decimal PendingFunds { get; set; }
    public string? StatsCurrency { get; set; }
    public DateTime? StatsAt { get; set; }
}

/// <summary>A month's statement. CardNexus dates it by when it paid out, not by when the orders were placed. Its files are
/// read from CardNexus each time; no link to them is kept.</summary>
public class CardNexusMonthlyReport
{
    public const string Pending = "pending", Generating = "generating", Completed = "completed", Failed = "failed";

    public int Id { get; set; }
    public int SettingsId { get; set; }
    /// <summary>CardNexus's id.</summary>
    public string ReportId { get; set; } = "";
    public int Year { get; set; }
    public int Month { get; set; }
    public string Status { get; set; } = "";
    public decimal SellerFees { get; set; }
    public string Currency { get; set; } = "";
    public int OrderCount { get; set; }
    public int PurchaseCount { get; set; }
    public bool HasInvoice { get; set; }
    public bool HasCsv { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime SyncedAt { get; set; }
}

/// <summary>
/// Money CardNexus gave back to a buyer that no return in OmniCard accounts for, as the reports and the realized P&amp;L
/// count it. Append-only, so a period that was reported stays as it was: when a return recorded later covers the same
/// money, a negative entry takes it back. Only <c>CardNexusRefundLedger</c> writes them.
/// </summary>
public class CardNexusRefundEntry
{
    public int Id { get; set; }
    public int CardNexusOrderId { get; set; }
    /// <summary>The OmniCard order (no FK).</summary>
    public int OrderId { get; set; }
    /// <summary>For the items.</summary>
    public decimal Goods { get; set; }
    /// <summary>For shipping the seller was paid for.</summary>
    public decimal Shipping { get; set; }
    public DateTime CreatedAt { get; set; }
}
