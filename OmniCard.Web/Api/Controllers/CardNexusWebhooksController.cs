using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OmniCard.CardNexus;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.CardNexus;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// CardNexus's webhooks. Anonymous: CardNexus can't sign in, so every delivery must carry a fresh signature made with a
/// connection's signing secret. A payload is trusted for little: an order's number, or that an offer changed, which
/// is then read from CardNexus itself, and the balance (<see cref="CardNexusFinance.Accept"/>). Answers 404 while no signing secret is saved.
/// </summary>
[ApiController]
[AllowAnonymous]
[ServerEditionOnly]
[Route("api/webhooks/cardnexus")]
public sealed class CardNexusWebhooksController(
    CardNexusSettingsService settings, CardNexusOrderSync sync, CardNexusOrderPollingService worker, CardNexusStockSignal stock, CardNexusOffers offers,
    CardNexusFinance finance, TimeProvider clock,
    ILogger<CardNexusWebhooksController> logger) : ControllerBase
{
    /// <summary>An order with hundreds of items fits.</summary>
    public const int MaxBodyBytes = 1024 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        var accounts = settings.WebhookAccounts();
        if (accounts.Count == 0) return NotFound();

        // The signature is over the exact bytes sent.
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        var body = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);

        string? id = Request.Headers[CardNexusWebhookVerifier.IdHeader], timestamp = Request.Headers[CardNexusWebhookVerifier.TimestampHeader],
            signature = Request.Headers[CardNexusWebhookVerifier.SignatureHeader];
        if (!CardNexusWebhookVerifier.IsRecent(timestamp, clock.GetUtcNow()))
        {
            logger.LogWarning("CardNexus webhook refused: it was signed more than {Minutes} minutes away from this server's clock", CardNexusWebhookVerifier.Tolerance.TotalMinutes);
            return BadRequest();
        }
        var account = accounts.FirstOrDefault(a => CardNexusWebhookVerifier.IsSignedWith(a.Secret, id, timestamp, body.Span, signature)).Settings;
        if (account is null)
        {
            logger.LogWarning("CardNexus webhook refused: its signature matches no saved signing secret");
            return BadRequest();
        }

        try
        {
            using var payload = JsonDocument.Parse(body);
            if (sync.Accept(account, payload.RootElement) || offers.Accept(account, payload.RootElement)) worker.Wake();
            else if (finance.Accept(account, payload.RootElement)) return Ok();
            // A reconciliation is over: the stock sync asks how it went.
            else if (CardNexusOrderSync.IsImportCompleted(payload.RootElement)) stock.Wake();
        }
        catch (JsonException)
        {
            return BadRequest();
        }
        // Anything it can't use is accepted too: a refusal only makes CardNexus send it again.
        return Ok();
    }
}
