using System.Text.Json;
using OmniCard.Data;
using OmniCard.Shared.Notifications;

namespace OmniCard.Collection.Notifications;

/// <summary>Writes in-app notifications (<see cref="AppNotification"/>) into a context, so they're saved with whatever
/// caused them (or not at all).</summary>
public static class Notifier
{
    public static AppNotification Add(
        OmniCardDbContext ctx, string kind, object? args = null, string? link = null,
        string? permission = null, int? siteId = null, bool warning = false, DateTime? at = null)
    {
        var json = args is null ? "{}" : JsonSerializer.Serialize(args, JsonOptions);
        if (json.Length > AppNotification.MaxArgsLength) json = "{}";
        var note = new AppNotification
        {
            Kind = kind,
            ArgsJson = json,
            Link = link is { Length: > AppNotification.MaxLinkLength } ? null : link,
            Permission = permission,
            SiteId = siteId,
            IsWarning = warning,
            CreatedAt = at ?? DateTime.UtcNow,
        };
        ctx.Notifications.Add(note);
        return note;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}
