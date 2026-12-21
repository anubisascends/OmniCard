using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Notifications;

namespace OmniCard.Web.Services;

/// <summary>A user's view of the notifications: the newest they may see, and how many they haven't.</summary>
public sealed record NotificationPage(IReadOnlyList<AppNotification> Items, int Unseen, int SeenUpTo, int LatestId);

/// <summary>
/// Reads in-app notifications (<see cref="AppNotification"/>) for a user: only those whose permission they hold and
/// whose site they can read. What they've seen is one "seen up to" id kept as their user preference
/// <see cref="PreferenceKey"/>. Notifications older than <see cref="KeepDays"/> are dropped.
/// </summary>
public sealed class NotificationService(
    IDbContextFactory<OmniCardDbContext> factory,
    PermissionService permissions,
    UserPreferenceService preferences,
    TimeProvider time)
{
    public const string PreferenceKey = "notifications";
    public const int KeepDays = 60;
    public const int MaxTake = 100;

    public async Task<NotificationPage> ListAsync(int? userId, IReadOnlyCollection<int>? readableSites, int take = 30, int? afterId = null)
    {
        take = Math.Clamp(take, 1, MaxTake);
        var granted = userId is int id ? await permissions.GetEffectiveAsync(id) : null;
        var seenUpTo = userId is int uid ? await SeenUpToAsync(uid) : 0;
        var cutoff = time.GetUtcNow().UtcDateTime.AddDays(-KeepDays);

        using var ctx = factory.CreateDbContext();
        var query = ctx.Notifications.AsNoTracking().Where(n => n.CreatedAt >= cutoff);
        if (afterId is int after) query = query.Where(n => n.Id > after);
        // Visibility is checked in memory: the permission set is the user's, the list is short.
        var visible = query.OrderByDescending(n => n.Id).Take(500).ToList()
            .Where(n => Visible(n, granted, readableSites))
            .ToList();
        var unseen = visible.Count(n => n.Id > seenUpTo);
        var latest = visible.Count == 0 ? 0 : visible.Max(n => n.Id);
        return new NotificationPage(visible.Take(take).ToList(), unseen, seenUpTo, latest);
    }

    /// <summary>Whether a user with <paramref name="granted"/> (null = no sign-in on this site: everything) and
    /// <paramref name="readableSites"/> (null = every site) sees <paramref name="n"/>.</summary>
    public static bool Visible(AppNotification n, IReadOnlySet<string>? granted, IReadOnlyCollection<int>? readableSites) =>
        (n.Permission is null || granted is null || granted.Contains(n.Permission))
        && (n.SiteId is null || readableSites is null || readableSites.Contains(n.SiteId.Value));

    public async Task<int> SeenUpToAsync(int userId)
    {
        var all = await preferences.GetAllAsync(userId);
        if (!all.TryGetValue(PreferenceKey, out var json)) return 0;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("seenUpTo", out var v) && v.TryGetInt32(out var id) ? id : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    /// <summary>Marks everything up to <paramref name="upToId"/> seen (never moves back).</summary>
    public async Task MarkSeenAsync(int userId, int upToId)
    {
        var current = await SeenUpToAsync(userId);
        if (upToId <= current) return;
        await preferences.SetAsync(userId, PreferenceKey, JsonSerializer.Serialize(new { seenUpTo = upToId }));
    }

    /// <summary>Drops notifications past their keeping time.</summary>
    public int Purge()
    {
        using var ctx = factory.CreateDbContext();
        return Purge(ctx, time.GetUtcNow().UtcDateTime);
    }

    /// <summary>Drops notifications older than <see cref="KeepDays"/> (the eBay sync loop calls this daily).</summary>
    public static int Purge(OmniCardDbContext ctx, DateTime now) =>
        ctx.Notifications.Where(n => n.CreatedAt < now.AddDays(-KeepDays)).ExecuteDelete();
}
