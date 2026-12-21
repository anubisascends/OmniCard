using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Notifications;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;

namespace OmniCard.Web.Api.Controllers;

/// <summary>The top bar's notifications: the newest the user may see (permission + readable site), and marking them
/// seen. The SPA polls <c>GET</c> with <c>after</c> for new ones (a toast) and the unseen count (the bell's badge).</summary>
[Route("api/notifications")]
public sealed class NotificationsController(NotificationService notifications, RequestSiteAccess siteAccess) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationListDto>> Get([FromQuery] int take = 30, [FromQuery] int? after = null)
    {
        var page = await notifications.ListAsync(AppAuthGate.CurrentUserId(HttpContext), siteAccess.Current.ReadableSiteIds, take, after);
        return new NotificationListDto(page.Items.Select(ToDto).ToList(), page.Unseen, page.SeenUpTo, page.LatestId);
    }

    [HttpPost("seen")]
    public async Task<IActionResult> Seen([FromBody] MarkNotificationsSeenRequest request)
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is int userId)
            await notifications.MarkSeenAsync(userId, request.UpToId);
        return NoContent();
    }

    public static NotificationDto ToDto(AppNotification n)
    {
        var args = new Dictionary<string, object?>();
        try
        {
            using var doc = JsonDocument.Parse(n.ArgsJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                foreach (var p in doc.RootElement.EnumerateObject())
                    args[p.Name] = p.Value.ValueKind switch
                    {
                        JsonValueKind.String => p.Value.GetString(),
                        JsonValueKind.Number => p.Value.TryGetInt64(out var l) ? l : p.Value.GetDecimal(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => null,
                    };
        }
        catch (JsonException) { }
        return new NotificationDto(n.Id, n.Kind, args, n.Link, n.IsWarning, DateTime.SpecifyKind(n.CreatedAt, DateTimeKind.Utc));
    }
}
