namespace OmniCard.Shared.Ebay;

/// <summary>
/// How OmniCard keeps up with eBay (Settings ▸ eBay ▸ Order sync; <c>ebay-sync-settings.json</c>). Polling always runs
/// while connected and enabled; eBay's notifications (webhooks) only make it immediate, so a server eBay can't reach
/// (no public HTTPS address) loses nothing but a few minutes.
/// </summary>
public class EbaySyncSettings
{
    public const int MinPollMinutes = 1;
    public const int MaxPollMinutes = 240;

    /// <summary>Pull orders, payouts and listing activity from eBay.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Minutes between order polls.</summary>
    public int PollMinutes { get; set; } = 5;
    /// <summary>Minutes between payout/transaction polls.</summary>
    public int FinancesMinutes { get; set; } = 60;
    /// <summary>Hours between watcher/view refreshes.</summary>
    public int EngagementHours { get; set; } = 6;
    /// <summary>Send an eBay order's carrier + tracking number to eBay once it ships here.</summary>
    public bool PushTracking { get; set; } = true;
    /// <summary>Warn about eBay listings priced more than <see cref="DriftAlertPercent"/> above or below market.</summary>
    public bool DriftAlerts { get; set; } = true;
    public decimal DriftAlertPercent { get; set; } = 25m;

    /// <summary>This server's public HTTPS address of <c>/api/ebay/notifications</c>, exactly as eBay calls it. Blank =
    /// no notifications (polling only).</summary>
    public string? NotificationEndpointUrl { get; set; }
    /// <summary>The token eBay's endpoint challenge is hashed with (32–80 of A–Z a–z 0–9 _ -), made by OmniCard.</summary>
    public string? VerificationToken { get; set; }
    /// <summary>The eBay notification destination made for <see cref="NotificationEndpointUrl"/>.</summary>
    public string? DestinationId { get; set; }
    /// <summary>Topic id → subscription id of the topics subscribed.</summary>
    public Dictionary<string, string> Subscriptions { get; set; } = [];
    /// <summary>Topics eBay refused (topic id → why), from the last subscribe.</summary>
    public Dictionary<string, string> SubscriptionErrors { get; set; } = [];

    /// <summary>The poll interval kept within bounds.</summary>
    public TimeSpan PollInterval => TimeSpan.FromMinutes(Math.Clamp(PollMinutes, MinPollMinutes, MaxPollMinutes));
    public TimeSpan FinancesInterval => TimeSpan.FromMinutes(Math.Clamp(FinancesMinutes, 15, 24 * 60));
    public TimeSpan EngagementInterval => TimeSpan.FromHours(Math.Clamp(EngagementHours, 1, 72));
}

/// <summary>What the eBay sync last did (<c>ebay-sync-state.json</c>, this machine's).</summary>
public class EbaySyncState
{
    public DateTime? LastOrderSyncAt { get; set; }
    /// <summary>The newest <c>lastModifiedDate</c> seen: the next poll asks from a little before it.</summary>
    public DateTime? OrdersModifiedThrough { get; set; }
    public DateTime? LastFinanceSyncAt { get; set; }
    public DateTime? TransactionsThrough { get; set; }
    public DateTime? LastEngagementSyncAt { get; set; }
    public DateTime? LastDriftCheckAt { get; set; }
    public DateTime? LastWebhookAt { get; set; }
    /// <summary>Kind (orders, finances, engagement, tracking) → the last error, cleared by a run that works.</summary>
    public Dictionary<string, string> Errors { get; set; } = [];
    public EbayFundsSummary? Funds { get; set; }
}

/// <summary>The seller's eBay funds (Finances API <c>seller_funds_summary</c>).</summary>
public sealed record EbayFundsSummary(
    decimal TotalFunds, decimal AvailableFunds, decimal ProcessingFunds, decimal FundsOnHold, string Currency, DateTime At);

public interface IEbaySyncSettingsService
{
    EbaySyncSettings Get();
    void Save(EbaySyncSettings settings);
    EbaySyncState GetState();
    /// <summary>Changes the state under a lock (read, change, write).</summary>
    void UpdateState(Action<EbaySyncState> change);
}
