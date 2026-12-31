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

    public string WebhookUrl { get; init; } = "";
}

/// <summary>A null, blank or masked secret keeps the one saved.</summary>
public sealed record UpdateCardNexusSettingsRequest(string? ApiKey, string? WebhookSecret, bool IsEnabled, int PollingIntervalMinutes);

public sealed record CardNexusConnectionTestResultDto(bool Success, string Status, string? Error, CardNexusSettingsDto Settings);
