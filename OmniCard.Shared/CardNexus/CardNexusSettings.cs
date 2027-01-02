namespace OmniCard.Shared.CardNexus;

/// <summary>
/// A store's CardNexus connection (Settings ▸ CardNexus). The row without a site is the whole store's; a site that sells
/// on its own CardNexus account has a row of its own, used instead.
/// <para>Both secrets are encrypted with the server's DataProtection keys. Even so, SQL widgets and reports may not read
/// this table (<c>DashboardSqlValidator.DeniedTables</c>).</para>
/// </summary>
public class CardNexusSettings
{
    public const int DefaultPollingMinutes = 5;
    public const int MaxPollingMinutes = 240;
    public const int MaxErrorLength = 1000;

    public int Id { get; set; }

    /// <summary>The site this account belongs to; null = every site without its own.</summary>
    public int? SiteId { get; set; }

    public string? EncryptedApiKey { get; set; }

    /// <summary>The Svix signing secret of the webhook endpoint made in CardNexus.</summary>
    public string? EncryptedWebhookSecret { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>Minutes between looks for changes; 0 = never.</summary>
    public int PollingIntervalMinutes { get; set; } = DefaultPollingMinutes;

    // What the last connection test that worked said. Cleared when the API key changes: it may be another account's.
    public string? SellerAccountId { get; set; }
    public string? SellerUsername { get; set; }

    /// <summary>ISO 4217. Null on an account that has no seller profile yet.</summary>
    public string? SellerCurrency { get; set; }

    /// <summary>On new sales the buyer pays CardNexus for shipping, and the seller uses its labels.</summary>
    public bool ShippingManagedByCardNexus { get; set; }

    /// <summary>What the API key may do, separated by spaces.</summary>
    public string? GrantedScopes { get; set; }

    public DateTime? LastTestedAt { get; set; }
    public CardNexusTestStatus? LastTestStatus { get; set; }
    public string? LastTestError { get; set; }

    // Order sync.
    /// <summary>Orders placed up to here have been read. Null = never synced: only orders still to ship come in then.</summary>
    public DateTime? OrdersPlacedThrough { get; set; }
    /// <summary>When a sync last ran, whether it worked or not.</summary>
    public DateTime? LastOrderSyncAt { get; set; }
    /// <summary>Why the last sync failed; null when it worked.</summary>
    public string? LastOrderSyncError { get; set; }
    public DateTime? LastWebhookAt { get; set; }

    // Stock sync.
    /// <summary>Replaces the account's whole CardNexus stock by OmniCard's every night.</summary>
    public bool NightlyReconcile { get; set; }
    public DateTime? LastNightlyReconcileAt { get; set; }
    /// <summary>When stock changes last reached CardNexus, or it was found to be up to date.</summary>
    public DateTime? LastStockSyncAt { get; set; }
    /// <summary>Why the account's stock can't be sent now (a refused key, say); null when it can.</summary>
    public string? LastStockSyncError { get; set; }

    // Money (balance, statements) and offers. What the key may not read stops only that part.
    public DateTime? LastFinanceSyncAt { get; set; }
    public string? LastFinanceSyncError { get; set; }
    /// <summary>The scopes CardNexus refused the money for, separated by spaces; null when it refused none.</summary>
    public string? FinanceMissingScopes { get; set; }
    public DateTime? LastOfferSyncAt { get; set; }
    public string? LastOfferSyncError { get; set; }
    public string? OfferMissingScopes { get; set; }
    /// <summary>A webhook said an offer changed; null once the offers were read since.</summary>
    public DateTime? OfferSyncRequestedAt { get; set; }
}

/// <summary>How a connection test went.</summary>
public enum CardNexusTestStatus
{
    Ok,
    /// <summary>The key is wrong or revoked.</summary>
    Unauthorized,
    /// <summary>The key works but may not read the account.</summary>
    MissingScope,
    /// <summary>CardNexus refuses the account itself (API access isn't on for it).</summary>
    Forbidden,
    RateLimited,
    Unreachable,
    /// <summary>Any other refusal.</summary>
    Failed,
    /// <summary>The saved key can't be decrypted (the server's DataProtection keys were lost).</summary>
    KeyUnreadable,
}
