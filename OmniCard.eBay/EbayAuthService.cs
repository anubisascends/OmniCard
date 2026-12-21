using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Settings;

namespace OmniCard.eBay;

public partial class EbayAuthService : ObservableObject, IEbayAuthService
{
    private const string CredentialPrefix = "OmniCard:eBay:";
    private const string AccessTokenKey = CredentialPrefix + "AccessToken";
    private const string RefreshTokenKey = CredentialPrefix + "RefreshToken";
    private const string TokenExpiryKey = CredentialPrefix + "TokenExpiry";
    private const string RefreshTokenExpiryKey = CredentialPrefix + "RefreshTokenExpiry";
    /// <summary>The scopes the seller consented to at connect (space-separated). Missing on connections made before it
    /// was kept: those have <see cref="EbayScopes.Legacy"/>.</summary>
    private const string GrantedScopesKey = CredentialPrefix + "GrantedScopes";

    /// <summary>The scopes asked for at connect: the configured list (<see cref="EbaySettings.Scopes"/>), else all.</summary>
    private string[] OAuthScopes => _settings.Scopes is { Length: > 0 } configured
        ? configured.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().ToArray()
        : EbayScopes.All;

    private readonly Lock _appTokenLock = new();
    private (string Token, DateTime Expires)? _appToken;

    private readonly EbaySettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ICredentialStore _credentialStore;
    private readonly ILogger<EbayAuthService> _logger;

    public EbayAuthService(
        IOptions<EbaySettings> settings,
        IHttpClientFactory httpClientFactory,
        ICredentialStore credentialStore,
        ILogger<EbayAuthService> logger)
    {
        _settings = settings.Value;
        _httpClientFactory = httpClientFactory;
        _credentialStore = credentialStore;
        _logger = logger;
    }

    public bool IsConnected
    {
        get
        {
            var refreshToken = _credentialStore.Get(RefreshTokenKey);
            if (string.IsNullOrEmpty(refreshToken))
                return false;

            var expiryStr = _credentialStore.Get(RefreshTokenExpiryKey);
            if (expiryStr is null || !DateTime.TryParse(expiryStr, null, System.Globalization.DateTimeStyles.RoundtripKind, out var expiry))
                return false;

            return expiry > DateTime.UtcNow;
        }
    }

    public IReadOnlyList<string> GetMissingConfiguration()
    {
        // Only the fields the OAuth authorization-code flow actually consumes are required.
        // DevId is unused by this flow, so a blank DevId must not block connecting.
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(_settings.AppId)) missing.Add(nameof(_settings.AppId));
        // With a broker, the CertId lives in the broker instead of on this server.
        if (string.IsNullOrWhiteSpace(_settings.CertId) && !_settings.UsesBroker) missing.Add(nameof(_settings.CertId));
        if (string.IsNullOrWhiteSpace(_settings.RuName)) missing.Add(nameof(_settings.RuName));
        // The RuName's accepted URL (set in the eBay dev portal) isn't needed here: the user can paste
        // the address eBay sends them to, so no callback reachable from the browser is required.
        return missing;
    }

    public string GetAuthorizationUrl(string? state = null)
    {
        var scopes = Uri.EscapeDataString(string.Join(" ", OAuthScopes));
        return $"{_settings.AuthBaseUrl}/oauth2/authorize" +
            $"?client_id={Uri.EscapeDataString(_settings.AppId)}" +
            $"&response_type=code" +
            $"&redirect_uri={Uri.EscapeDataString(_settings.RuName)}" +
            $"&scope={scopes}" +
            (string.IsNullOrEmpty(state) ? "" : $"&state={Uri.EscapeDataString(state)}");
    }

    /// <summary>POSTs a token request: straight to eBay with this server's keyset, or to the broker,
    /// which adds the keyset credentials and redirect_uri itself (the CertId never lives here).</summary>
    private Task<HttpResponseMessage> PostTokenRequestAsync(Dictionary<string, string> form)
    {
        var client = _httpClientFactory.CreateClient();
        if (_settings.UsesBroker)
        {
            form.Remove("redirect_uri");
            return client.PostAsync($"{_settings.BrokerUrl.TrimEnd('/')}/token", new FormUrlEncodedContent(form));
        }

        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.AppId}:{_settings.CertId}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return client.PostAsync($"{_settings.ApiBaseUrl}/identity/v1/oauth2/token", new FormUrlEncodedContent(form));
    }

    public async Task<bool> ExchangeCodeForTokensAsync(string authCode)
    {
        try
        {
            _logger.LogInformation("Exchanging authorization code for tokens");
            using var response = await PostTokenRequestAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = authCode,
                ["redirect_uri"] = _settings.RuName,
            });

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                _logger.LogWarning("Token exchange failed: {Status} — {Error}", response.StatusCode, error);
                return false;
            }

            var json = await response.Content.ReadAsStringAsync();
            var tokenResponse = JsonSerializer.Deserialize<JsonElement>(json);

            var accessToken = tokenResponse.GetProperty("access_token").GetString()!;
            var refreshToken = tokenResponse.GetProperty("refresh_token").GetString()!;
            var expiresIn = tokenResponse.GetProperty("expires_in").GetInt32();
            var refreshExpiresIn = tokenResponse.GetProperty("refresh_token_expires_in").GetInt32();

            _credentialStore.Set(AccessTokenKey, accessToken);
            _credentialStore.Set(RefreshTokenKey, refreshToken);
            _credentialStore.Set(TokenExpiryKey, DateTime.UtcNow.AddSeconds(expiresIn).ToString("o"));
            _credentialStore.Set(RefreshTokenExpiryKey, DateTime.UtcNow.AddSeconds(refreshExpiresIn).ToString("o"));
            // eBay grants what the consent page asked for, which is this build's list.
            _credentialStore.Set(GrantedScopesKey, string.Join(" ", OAuthScopes));

            OnPropertyChanged(nameof(IsConnected));
            _logger.LogInformation("Successfully connected to eBay");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to exchange authorization code for tokens");
            return false;
        }
    }

    public async Task<string?> GetAccessTokenAsync()
    {
        if (!IsConnected)
            return null;

        // Check if access token is still valid (with 5-minute safety margin)
        var accessToken = _credentialStore.Get(AccessTokenKey);
        var expiryStr = _credentialStore.Get(TokenExpiryKey);

        if (accessToken is not null && expiryStr is not null
            && DateTime.TryParse(expiryStr, null, System.Globalization.DateTimeStyles.RoundtripKind, out var expiry)
            && expiry > DateTime.UtcNow.AddMinutes(5))
        {
            return accessToken;
        }

        // Try to refresh
        return await RefreshAccessTokenAsync();
    }

    private async Task<string?> RefreshAccessTokenAsync()
    {
        var refreshToken = _credentialStore.Get(RefreshTokenKey);
        if (string.IsNullOrEmpty(refreshToken))
            return null;

        try
        {
            _logger.LogInformation("Refreshing eBay access token");
            using var response = await PostTokenRequestAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                // Only what was granted: asking a refresh for more than the consent gave fails it (invalid_scope).
                ["scope"] = string.Join(" ", GrantedScopes),
            });

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Token refresh failed: {Status}", response.StatusCode);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync();
            var tokenResponse = JsonSerializer.Deserialize<JsonElement>(json);

            var newAccessToken = tokenResponse.GetProperty("access_token").GetString()!;
            var expiresIn = tokenResponse.GetProperty("expires_in").GetInt32();

            _credentialStore.Set(AccessTokenKey, newAccessToken);
            _credentialStore.Set(TokenExpiryKey, DateTime.UtcNow.AddSeconds(expiresIn).ToString("o"));

            _logger.LogInformation("eBay access token refreshed successfully");
            return newAccessToken;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh eBay access token");
            return null;
        }
    }

    public IReadOnlyList<string> GrantedScopes
    {
        get
        {
            var stored = _credentialStore.Get(GrantedScopesKey);
            return string.IsNullOrWhiteSpace(stored)
                ? EbayScopes.Legacy
                : stored.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        }
    }

    public IReadOnlyList<string> MissingScopes =>
        IsConnected ? OAuthScopes.Except(GrantedScopes, StringComparer.Ordinal).ToList() : [];

    public bool HasScope(string scope) => IsConnected && GrantedScopes.Contains(scope, StringComparer.Ordinal);

    /// <summary>An application token (client-credentials grant, base scope), for calls about the app rather than the
    /// seller, such as reading the key eBay signs notifications with. Through the broker when this server has no CertId.
    /// Cached until shortly before it expires. Null when eBay (or the broker) won't give one.</summary>
    public async Task<string?> GetApplicationTokenAsync()
    {
        lock (_appTokenLock)
            if (_appToken is { } cached && cached.Expires > DateTime.UtcNow.AddMinutes(5))
                return cached.Token;
        try
        {
            using var response = await PostTokenRequestAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["scope"] = EbayScopes.Base,
            });
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("eBay application token request failed: {Status}", response.StatusCode);
                return null;
            }
            var json = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
            var token = json.GetProperty("access_token").GetString()!;
            var expires = DateTime.UtcNow.AddSeconds(json.GetProperty("expires_in").GetInt32());
            lock (_appTokenLock)
                _appToken = (token, expires);
            return token;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get an eBay application token");
            return null;
        }
    }

    public void Disconnect()
    {
        _logger.LogInformation("Disconnecting from eBay");
        _credentialStore.Delete(AccessTokenKey);
        _credentialStore.Delete(RefreshTokenKey);
        _credentialStore.Delete(TokenExpiryKey);
        _credentialStore.Delete(RefreshTokenExpiryKey);
        _credentialStore.Delete(GrantedScopesKey);
        OnPropertyChanged(nameof(IsConnected));
    }
}
