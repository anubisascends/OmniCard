namespace OmniCard.Api.Contracts;

/// <summary>Settings ▸ CardNexus for the whole store (<paramref name="SiteId"/> null) or one site. The secrets are only ever
/// shown masked.</summary>
public sealed record CardNexusSettingsDto(int? SiteId)
{
    /// <summary>A site without its own settings, while the store has some: those are used.</summary>
    public bool UsesStoreSettings { get; init; }
    public bool HasApiKey { get; init; }
    public string? MaskedApiKey { get; init; }
    public bool HasWebhookSecret { get; init; }
    public string? MaskedWebhookSecret { get; init; }
    public bool IsEnabled { get; init; } = true;
    public int PollingIntervalMinutes { get; init; } = 5;

    /// <summary>"connected", "disconnected" (no key, or not tested yet) or "error".</summary>
    public string Connection { get; init; } = "disconnected";
    public string? SellerAccountId { get; init; }
    public string? SellerUsername { get; init; }
    /// <summary>Null when the account can't sell yet.</summary>
    public string? SellerCurrency { get; init; }
    public bool ShippingManagedByCardNexus { get; init; }
    public IReadOnlyList<string> GrantedScopes { get; init; } = [];
    /// <summary>Scopes the integration needs that the key lacks.</summary>
    public IReadOnlyList<string> MissingScopes { get; init; } = [];
    public DateTime? LastTestedAt { get; init; }
    /// <summary>"ok", "unauthorized", "missingScope", "forbidden", "rateLimited", "unreachable", "failed" or "keyUnreadable".</summary>
    public string? LastTestStatus { get; init; }
    public string? LastTestError { get; init; }
    public DateTime? LastOrderSyncAt { get; init; }
    public string? LastOrderSyncError { get; init; }
    public DateTime? LastWebhookAt { get; init; }

    public string WebhookUrl { get; init; } = "";
}

/// <summary>A null, blank or masked secret keeps the one saved.</summary>
public sealed record UpdateCardNexusSettingsRequest(string? ApiKey, string? WebhookSecret, bool IsEnabled, int PollingIntervalMinutes);

public sealed record CardNexusConnectionTestResultDto(bool Success, string Status, string? Error, CardNexusSettingsDto Settings);

/// <summary>The order sync of the account(s) used at a site, for Sales ▸ Orders. <paramref name="Connected"/> is false when
/// none is set up and turned on.</summary>
public sealed record CardNexusSyncStatusDto(bool Connected, DateTime? LastSyncAt, string? LastError, DateTime? LastWebhookAt);

public sealed record CardNexusSyncResultDto(int Created, int Updated, int Cancelled, int UnlinkedCopies, IReadOnlyList<string> Errors);

/// <summary>What CardNexus says about an order. Amounts are in <see cref="Currency"/>.</summary>
public sealed record CardNexusOrderDto
{
    public string OrderNumber { get; init; } = "";
    /// <summary>CardNexus's own status, e.g. "pending_shipment".</summary>
    public string Status { get; init; } = "";
    public string? WebUrl { get; init; }
    public DateTime PlacedAt { get; init; }
    public DateTime? ShipBy { get; init; }
    /// <summary>Pre-orders only: the day it ships from.</summary>
    public DateOnly? ShipsOn { get; init; }
    public bool ShippingManagedByCardNexus { get; init; }
    /// <summary>"tracked" or "untracked".</summary>
    public string? ShippingService { get; init; }
    public DateTime? UntrackedCloseAt { get; init; }

    public string BuyerUsername { get; init; } = "";
    public string? BuyerContactEmail { get; init; }
    public string? ShipToName { get; init; }
    public string? ShipToAddress { get; init; }
    /// <summary>"ioss" or "uk_omp".</summary>
    public string? ImportVatScheme { get; init; }
    public string? ImportVatNumber { get; init; }

    public string Currency { get; init; } = "";
    public decimal Subtotal { get; init; }
    public decimal ShippingAmount { get; init; }
    public decimal SellerFeePercent { get; init; }
    public decimal SellerFee { get; init; }
    public decimal Refunded { get; init; }
    /// <summary>Null until CardNexus has worked it out.</summary>
    public decimal? PayoutAmount { get; init; }
    public DateTime? PayoutEligibleAt { get; init; }
    public DateTime? PaidOutAt { get; init; }

    public string? CancelReason { get; init; }
    public DateTime? CancelAutoAcceptAt { get; init; }
    /// <summary>Why OmniCard's order number couldn't be written onto the sale.</summary>
    public string? StampError { get; init; }
    public IReadOnlyList<CardNexusOrderLineDto> Lines { get; init; } = [];
    public DateTime LastSyncedAt { get; init; }
}

/// <summary><paramref name="UnlinkedQuantity"/>: copies OmniCard found no copy of its own for.</summary>
public sealed record CardNexusOrderLineDto(string ProductName, string? Condition, string? Language, string? Finish, int Quantity,
    decimal UnitPrice, string? CustomId, int? LotId, int UnlinkedQuantity);
