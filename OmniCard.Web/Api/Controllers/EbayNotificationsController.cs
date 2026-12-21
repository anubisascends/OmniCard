using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.eBay;
using OmniCard.Shared.Ebay;
using OmniCard.Web.Services.Ebay;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// eBay's notifications (webhooks; Notification API). Anonymous: eBay can't sign in, so every POST must carry eBay's
/// <c>X-EBAY-SIGNATURE</c> (checked against eBay's public key: 412 when it doesn't hold), and a notification only wakes
/// the sync, which then reads the order from eBay itself. Nothing in a payload is trusted or stored beyond the log.
/// GET answers eBay's endpoint challenge. Only answers once an endpoint address is saved (Settings ▸ eBay).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/ebay/notifications")]
public sealed class EbayNotificationsController(
    IEbaySyncSettingsService settings,
    EbayNotificationVerifier verifier,
    IEbaySyncTrigger trigger,
    IDbContextFactory<OmniCardDbContext> factory,
    TimeProvider time,
    ILogger<EbayNotificationsController> logger) : ControllerBase
{
    /// <summary>The largest notification read (eBay's are a few KB).</summary>
    public const int MaxBodyBytes = 256 * 1024;

    [HttpGet]
    public IActionResult Challenge([FromQuery(Name = "challenge_code")] string? challengeCode)
    {
        var s = settings.Get();
        if (string.IsNullOrWhiteSpace(s.NotificationEndpointUrl) || string.IsNullOrEmpty(challengeCode))
            return NotFound();
        var response = EbayNotificationVerifier.ChallengeResponse(challengeCode, s.VerificationToken!, s.NotificationEndpointUrl.Trim());
        return new JsonResult(new { challengeResponse = response }) { ContentType = "application/json" };
    }

    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        var s = settings.Get();
        if (string.IsNullOrWhiteSpace(s.NotificationEndpointUrl))
            return NotFound();

        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxBodyBytes) return StatusCode(StatusCodes.Status413PayloadTooLarge);
        var body = buffer.ToArray();

        var signature = Request.Headers["X-EBAY-SIGNATURE"].ToString();
        if (!await verifier.VerifyAsync(body, signature, ct))
        {
            logger.LogWarning("eBay notification refused: its signature didn't check out");
            Log(null, null, false, "Signature didn't check out.");
            return StatusCode(StatusCodes.Status412PreconditionFailed);
        }

        string? topic = null, notificationId = null, orderId = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            topic = Str(root, "metadata", "topic");
            notificationId = Str(root, "notification", "notificationId");
            if (root.TryGetProperty("notification", out var n) && n.TryGetProperty("data", out var data))
                orderId = FindString(data, "orderId");
        }
        catch (JsonException)
        {
            return BadRequest();
        }

        // eBay retries until it gets a 2xx: a notification already taken is acknowledged again, not acted on twice.
        using (var ctx = factory.CreateDbContext())
        {
            if (notificationId is not null && ctx.EbaySyncLog.AsNoTracking().Any(l => l.NotificationId == notificationId))
                return NoContent();
        }
        Log(topic, notificationId, true, orderId is null ? null : $"Order {orderId}");
        settings.UpdateState(st => st.LastWebhookAt = time.GetUtcNow().UtcDateTime);

        var parts = EbayTopicPicker.PartsFor(topic);
        if (parts != EbaySyncParts.None)
            trigger.Nudge(parts, orderId);
        return NoContent();
    }

    private void Log(string? topic, string? notificationId, bool ok, string? message)
    {
        try
        {
            using var ctx = factory.CreateDbContext();
            ctx.EbaySyncLog.Add(new EbaySyncLogEntry
            {
                Kind = "webhook",
                Topic = topic is { Length: > 64 } ? topic[..64] : topic,
                NotificationId = notificationId is { Length: > 128 } ? notificationId[..128] : notificationId,
                Ok = ok,
                Message = message,
                At = time.GetUtcNow().UtcDateTime,
            });
            ctx.SaveChanges();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Logging an eBay notification failed");
        }
    }

    private static string? Str(JsonElement e, params string[] path)
    {
        foreach (var name in path)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out e)) return null;
        }
        return e.ValueKind == JsonValueKind.String ? e.GetString() : e.ValueKind == JsonValueKind.Number ? e.GetRawText() : null;
    }

    /// <summary>The first string property called <paramref name="name"/> anywhere under <paramref name="e"/>.</summary>
    public static string? FindString(JsonElement e, string name, int depth = 0)
    {
        if (depth > 8) return null;
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                        return p.Value.GetString();
                    if (FindString(p.Value, name, depth + 1) is { } found) return found;
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in e.EnumerateArray())
                    if (FindString(item, name, depth + 1) is { } found) return found;
                break;
        }
        return null;
    }
}
