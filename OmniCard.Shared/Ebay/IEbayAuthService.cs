using System.ComponentModel;

namespace OmniCard.Shared.Ebay;

public interface IEbayAuthService : INotifyPropertyChanged
{
    bool IsConnected { get; }
    Task<string?> GetAccessTokenAsync();
    Task<bool> ExchangeCodeForTokensAsync(string authCode);
    void Disconnect();
    /// <summary>eBay's consent-page URL. <paramref name="state"/> is echoed back on the redirect (the
    /// broker reads the return address from it; the callback checks its nonce).</summary>
    string GetAuthorizationUrl(string? state = null);

    /// <summary>
    /// Returns the names of required eBay settings that are missing or blank.
    /// An empty list means the app is configured well enough to attempt an OAuth connection.
    /// </summary>
    IReadOnlyList<string> GetMissingConfiguration();

    /// <summary>The scopes the connection has (what the seller consented to).</summary>
    IReadOnlyList<string> GrantedScopes => IsConnected ? EbayScopes.All : [];
    /// <summary>Scopes this version asks for that the connection lacks: connect again to grant them.</summary>
    IReadOnlyList<string> MissingScopes => [];
    /// <summary>Whether the connection has <paramref name="scope"/>.</summary>
    bool HasScope(string scope) => IsConnected;
    /// <summary>An application (client-credentials) token, or null when none can be had.</summary>
    Task<string?> GetApplicationTokenAsync() => Task.FromResult<string?>(null);
}

/// <summary>The OAuth scopes OmniCard uses (always written with the production host, in every environment).</summary>
public static class EbayScopes
{
    public const string Base = "https://api.ebay.com/oauth/api_scope";
    public const string Inventory = "https://api.ebay.com/oauth/api_scope/sell.inventory";
    public const string Account = "https://api.ebay.com/oauth/api_scope/sell.account";
    public const string Fulfillment = "https://api.ebay.com/oauth/api_scope/sell.fulfillment";
    public const string Finances = "https://api.ebay.com/oauth/api_scope/sell.finances";
    public const string Analytics = "https://api.ebay.com/oauth/api_scope/sell.analytics.readonly";
    public const string Notifications = "https://api.ebay.com/oauth/api_scope/commerce.notification.subscription";

    /// <summary>Everything this version asks for.</summary>
    public static readonly string[] All = [Base, Inventory, Account, Fulfillment, Finances, Analytics, Notifications];
    /// <summary>What connections made before order sync have.</summary>
    public static readonly string[] Legacy = [Base, Inventory, Account, Fulfillment];
}
