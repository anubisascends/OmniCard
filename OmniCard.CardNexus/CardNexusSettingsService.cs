using System.Net;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;

namespace OmniCard.CardNexus;

/// <summary>Settings the store can't have; <see cref="Exception.Message"/> says why.</summary>
public sealed class CardNexusSettingsException(string message, bool notFound = false) : Exception(message)
{
    public bool NotFound { get; } = notFound;
}

/// <summary>
/// The CardNexus connection: one for the whole store (site null), and one for each site with its own account. Secrets go in
/// here and come out only for the API client.
/// </summary>
public sealed class CardNexusSettingsService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    CardNexusSecretProtector secrets,
    CardNexusApiClient api,
    TimeProvider? clock = null)
{
    private const int MaxSecretLength = 500;
    /// <summary>SQLite lets a second row without a site through its unique index, so rows are made one at a time.</summary>
    private readonly Lock _saving = new();

    /// <summary>The store's settings, or the site's own; null when there are none.</summary>
    public CardNexusSettings? Get(int? siteId)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.CardNexusSettings.AsNoTracking().FirstOrDefault(s => s.SiteId == siteId);
    }

    public string? MaskedApiKey(CardNexusSettings s) => Masked(s.EncryptedApiKey);
    public string? MaskedWebhookSecret(CardNexusSettings s) => Masked(s.EncryptedWebhookSecret);
    private string? Masked(string? encrypted) => encrypted is null ? null : CardNexusSecretProtector.Mask(secrets.Unprotect(encrypted));

    /// <summary>Every connection that is turned on and has a key.</summary>
    public IReadOnlyList<CardNexusSettings> Active()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.CardNexusSettings.AsNoTracking().Where(s => s.IsEnabled && s.EncryptedApiKey != null).OrderBy(s => s.Id).ToList();
    }

    /// <summary>The key to call CardNexus with; null when it can't be read any more.</summary>
    public string? ApiKey(CardNexusSettings s) => secrets.Unprotect(s.EncryptedApiKey);

    /// <summary>The connections with a webhook signing secret, turned off or not. All sites' webhooks come to one address:
    /// the secret that signed one tells whose it is.</summary>
    public IReadOnlyList<(CardNexusSettings Settings, string Secret)> WebhookAccounts()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.CardNexusSettings.AsNoTracking().Where(s => s.EncryptedWebhookSecret != null).OrderBy(s => s.Id).ToList()
            .Select(s => (s, Secret: secrets.Unprotect(s.EncryptedWebhookSecret)))
            .Where(x => x.Secret is not null).Select(x => (x.s, x.Secret!)).ToList();
    }

    /// <summary>Saves the settings. A blank or masked secret keeps the one saved.</summary>
    public CardNexusSettings Save(int? siteId, string? apiKey, string? webhookSecret, bool isEnabled, int pollingMinutes,
        bool? nightlyReconcile = null)
    {
        apiKey = Clean(apiKey, "API key");
        webhookSecret = Clean(webhookSecret, "webhook signing secret");
        if (webhookSecret is not null && CardNexusWebhookVerifier.KeyOf(webhookSecret) is null)
            throw new CardNexusSettingsException("That can't be the webhook signing secret. It starts with whsec_; copy it from CardNexus again.");
        if (pollingMinutes is < 0 or > CardNexusSettings.MaxPollingMinutes)
            throw new CardNexusSettingsException($"The polling interval is 0 (never) to {CardNexusSettings.MaxPollingMinutes} minutes.");

        lock (_saving)
        {
            using var ctx = dbFactory.CreateDbContext();
            if (siteId is int site && !ctx.Sites.Any(s => s.Id == site))
                throw new CardNexusSettingsException("That site doesn't exist.", notFound: true);
            var row = ctx.CardNexusSettings.FirstOrDefault(s => s.SiteId == siteId);
            if (row is null) ctx.CardNexusSettings.Add(row = new CardNexusSettings { SiteId = siteId });
            row.IsEnabled = isEnabled;
            row.PollingIntervalMinutes = pollingMinutes;
            row.NightlyReconcile = nightlyReconcile ?? row.NightlyReconcile;
            if (webhookSecret is not null) row.EncryptedWebhookSecret = secrets.Protect(webhookSecret);
            if (apiKey is not null && apiKey != secrets.Unprotect(row.EncryptedApiKey))
            {
                row.EncryptedApiKey = secrets.Protect(apiKey);
                row.SellerAccountId = row.SellerUsername = row.SellerCurrency = row.GrantedScopes = row.LastTestError = null;
                row.ShippingManagedByCardNexus = false;
                row.LastTestedAt = null;
                row.LastTestStatus = null;
                // Maybe another account: its orders are read from the start.
                row.OrdersPlacedThrough = row.LastOrderSyncAt = null;
                row.LastOrderSyncError = null;
                row.LastStockSyncAt = null;
                row.LastStockSyncError = null;
                row.LastFinanceSyncAt = row.LastOfferSyncAt = row.OfferSyncRequestedAt = null;
                row.LastFinanceSyncError = row.LastOfferSyncError = row.FinanceMissingScopes = row.OfferMissingScopes = null;
                if (row.Id != 0) CardNexusListingState.AccountChanged(ctx, row.Id);
            }
            ctx.SaveChanges();
            return row;
        }
    }

    /// <summary>Forgets the connection. A site then uses the store's again.</summary>
    public void Remove(int? siteId)
    {
        using var ctx = dbFactory.CreateDbContext();
        using var tx = ctx.Database.BeginTransaction();
        if (ctx.CardNexusSettings.AsNoTracking().FirstOrDefault(s => s.SiteId == siteId) is { } row)
            CardNexusListingState.AccountRemoved(ctx, row.Id);
        ctx.CardNexusSettings.Where(s => s.SiteId == siteId).ExecuteDelete();
        tx.Commit();
    }

    /// <summary>Asks CardNexus whose key it is and keeps the answer. A refusal is a result, not an exception.</summary>
    public async Task<CardNexusSettings> TestAsync(int? siteId, CancellationToken ct = default)
    {
        if (Get(siteId) is not { EncryptedApiKey: { } tested })
            throw new CardNexusSettingsException("Save an API key first.");

        CardNexusAccount? account = null;
        var status = CardNexusTestStatus.Ok;
        string? error = null;
        if (secrets.Unprotect(tested) is not { } key)
            status = CardNexusTestStatus.KeyUnreadable;
        else
            try
            {
                account = await api.GetAccountAsync(key, ct);
            }
            catch (CardNexusApiException ex)
            {
                status = StatusOf(ex);
                error = Describe(ex);
            }

        await using var ctx = await dbFactory.CreateDbContextAsync(ct);
        var row = await ctx.CardNexusSettings.FirstOrDefaultAsync(s => s.SiteId == siteId, ct);
        if (row is null || row.EncryptedApiKey != tested)
            throw new CardNexusSettingsException("The API key was changed during the test. Test the connection again.");
        row.LastTestedAt = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        row.LastTestStatus = status;
        row.LastTestError = error;
        if (account is not null)
        {
            row.SellerAccountId = account.Id;
            row.SellerUsername = account.Username;
            row.SellerCurrency = account.Seller?.Currency;
            row.ShippingManagedByCardNexus = account.Seller?.ShippingManagedByCardNexus ?? false;
            row.GrantedScopes = string.Join(' ', account.Scopes);
            // What was refused for want of a scope is tried again at once: the key may have it now.
            if (row.FinanceMissingScopes is not null) (row.FinanceMissingScopes, row.LastFinanceSyncAt) = (null, null);
            if (row.OfferMissingScopes is not null) (row.OfferMissingScopes, row.LastOfferSyncAt) = (null, null);
        }
        await ctx.SaveChangesAsync(ct);
        return row;
    }

    private static CardNexusTestStatus StatusOf(CardNexusApiException ex) => ex.Status switch
    {
        HttpStatusCode.Unauthorized => CardNexusTestStatus.Unauthorized,
        HttpStatusCode.Forbidden => ex.Code == "FORBIDDEN" ? CardNexusTestStatus.MissingScope : CardNexusTestStatus.Forbidden,
        HttpStatusCode.TooManyRequests => CardNexusTestStatus.RateLimited,
        _ => ex.Code == CardNexusApiException.Unreachable ? CardNexusTestStatus.Unreachable : CardNexusTestStatus.Failed,
    };

    public static string Describe(CardNexusApiException ex)
    {
        var text = $"{ex.Code}: {ex.Message}";
        if (ex.RequiredScopes.Count > 0) text += $" ({string.Join(", ", ex.RequiredScopes)})";
        if (ex.RequestId is not null) text += $" [{ex.RequestId}]";
        return text.Length > CardNexusSettings.MaxErrorLength ? text[..CardNexusSettings.MaxErrorLength] : text;
    }

    /// <summary>The secret as typed, trimmed; null when the saved one stays.</summary>
    private static string? Clean(string? input, string what)
    {
        if (CardNexusSecretProtector.IsPlaceholder(input)) return null;
        var value = input!.Trim();
        // It goes in a header: no spaces, line breaks or other characters.
        if (value.Length > MaxSecretLength || value.Any(c => c is <= ' ' or > '~'))
            throw new CardNexusSettingsException($"That can't be the {what}. Copy it from CardNexus again.");
        return value;
    }
}
