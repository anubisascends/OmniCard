using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Settings ▸ CardNexus: the store's connection, or (<c>?siteId=</c>) a site's own. Secrets go in and never come back.</summary>
[Route("api/cardnexus")]
[ServerEditionOnly]
public sealed class CardNexusController(CardNexusSettingsService settings) : ApiControllerBase
{
    [HttpGet("settings")]
    [RequirePermission(Permissions.SettingsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public ActionResult<CardNexusSettingsDto> Get([FromQuery] int? siteId = null) => ToDto(siteId, settings.Get(siteId));

    [HttpPut("settings")]
    [RequirePermission(Permissions.SettingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Site = "siteId")]
    public ActionResult<CardNexusSettingsDto> Save([FromBody] UpdateCardNexusSettingsRequest request, [FromQuery] int? siteId = null)
    {
        try
        {
            return ToDto(siteId, settings.Save(siteId, request.ApiKey, request.WebhookSecret, request.IsEnabled, request.PollingIntervalMinutes,
                request.NightlyReconcile));
        }
        catch (CardNexusSettingsException ex)
        {
            return Refused(ex);
        }
    }

    [HttpDelete("settings")]
    [RequirePermission(Permissions.SettingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Site = "siteId")]
    public ActionResult<CardNexusSettingsDto> Remove([FromQuery] int? siteId = null)
    {
        settings.Remove(siteId);
        return Get(siteId);
    }

    /// <summary>Tries the saved key. CardNexus refusing it is an answer (200), not an error.</summary>
    [HttpPost("test-connection")]
    [RequirePermission(Permissions.SettingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Site = "siteId")]
    public async Task<ActionResult<CardNexusConnectionTestResultDto>> Test([FromQuery] int? siteId = null, CancellationToken ct = default)
    {
        try
        {
            var dto = ToDto(siteId, await settings.TestAsync(siteId, ct));
            return new CardNexusConnectionTestResultDto(dto.Connection == "connected", dto.LastTestStatus!, dto.LastTestError, dto);
        }
        catch (CardNexusSettingsException ex)
        {
            return Refused(ex);
        }
    }

    private ObjectResult Refused(CardNexusSettingsException ex) =>
        ex.NotFound ? NotFound(new { error = ex.Message }) : BadRequest(new { error = ex.Message });

    private CardNexusSettingsDto ToDto(int? siteId, CardNexusSettings? s)
    {
        // CardNexus only calls https addresses.
        var webhookUrl = $"https://{Request.Host}{Request.PathBase}/api/webhooks/cardnexus";
        if (s is null)
            return new CardNexusSettingsDto(siteId)
            {
                UsesStoreSettings = siteId is not null && settings.Get(null) is not null,
                PollingIntervalMinutes = CardNexusSettings.DefaultPollingMinutes,
                WebhookUrl = webhookUrl,
            };
        var scopes = s.GrantedScopes?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        return new CardNexusSettingsDto(siteId)
        {
            HasApiKey = s.EncryptedApiKey is not null,
            MaskedApiKey = settings.MaskedApiKey(s),
            HasWebhookSecret = s.EncryptedWebhookSecret is not null,
            MaskedWebhookSecret = settings.MaskedWebhookSecret(s),
            IsEnabled = s.IsEnabled,
            PollingIntervalMinutes = s.PollingIntervalMinutes,
            Connection = s.LastTestStatus switch { null => "disconnected", CardNexusTestStatus.Ok => "connected", _ => "error" },
            SellerAccountId = s.SellerAccountId,
            SellerUsername = s.SellerUsername,
            SellerCurrency = s.SellerCurrency,
            ShippingManagedByCardNexus = s.ShippingManagedByCardNexus,
            GrantedScopes = scopes,
            // Also what CardNexus refused since, for a key that was never tested.
            MissingScopes = (s.GrantedScopes is null ? [] : CardNexusScopes.Missing(scopes))
                .Union($"{s.FinanceMissingScopes} {s.OfferMissingScopes}".Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList(),
            LastTestedAt = Utc(s.LastTestedAt),
            LastTestStatus = s.LastTestStatus is { } status ? JsonNamingPolicy.CamelCase.ConvertName(status.ToString()) : null,
            LastTestError = s.LastTestError,
            LastOrderSyncAt = Utc(s.LastOrderSyncAt),
            LastOrderSyncError = s.LastOrderSyncError,
            LastWebhookAt = Utc(s.LastWebhookAt),
            NightlyReconcile = s.NightlyReconcile,
            WebhookUrl = webhookUrl,
        };
    }

    private static DateTime? Utc(DateTime? d) => d is DateTime v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
}
