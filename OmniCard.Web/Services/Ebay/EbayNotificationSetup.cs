using OmniCard.Shared.Ebay;

namespace OmniCard.Web.Services.Ebay;

/// <summary>Which of eBay's notification topics OmniCard listens to.</summary>
public static class EbayTopicPicker
{
    /// <summary>Topics OmniCard wants by name (issue #308), plus any order/return/cancel/payout/watch topic eBay adds.</summary>
    public static readonly string[] Named =
    [
        "ORDER_CONFIRMATION", "LISTING", "WATCHLIST_REVISION", "ITEM_MARKED_SHIPPED",
        "ORDER_CANCELLATION_ACTIVITY", "ORDER_RETURN_ACTIVITY",
    ];

    private static readonly string[] Words = ["ORDER", "RETURN", "CANCEL", "PAYOUT", "WATCH", "ITEM_SOLD", "ITEM_MARKED"];

    public static bool Wanted(string topicId) =>
        Named.Contains(topicId, StringComparer.OrdinalIgnoreCase)
        || Words.Any(w => topicId.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The topics to subscribe to (enabled, user-scoped, wanted, with a JSON payload), and the wanted ones that
    /// can't be (topic id → why, e.g. a scope the connection lacks).</summary>
    public static (List<EbayTopic> Subscribe, Dictionary<string, string> Skipped) Pick(
        IEnumerable<EbayTopic> topics, IReadOnlyCollection<string> grantedScopes)
    {
        var subscribe = new List<EbayTopic>();
        var skipped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in topics.Where(t => Wanted(t.TopicId)))
        {
            if (!string.Equals(t.Status, "ENABLED", StringComparison.OrdinalIgnoreCase)) { skipped[t.TopicId] = $"eBay has it {t.Status.ToLowerInvariant()}."; continue; }
            if (string.IsNullOrEmpty(t.SchemaVersion)) { skipped[t.TopicId] = "eBay offers no JSON payload for it."; continue; }
            // A topic eBay lists several scopes for takes any one of them.
            if (t.AuthorizationScopes.Count > 0 && !t.AuthorizationScopes.Any(s => grantedScopes.Contains(s)))
            {
                skipped[t.TopicId] = $"Needs the eBay permission {t.AuthorizationScopes[0].Split('/').Last()}.";
                continue;
            }
            subscribe.Add(t);
        }
        return (subscribe, skipped);
    }

    /// <summary>The sync parts a notification of <paramref name="topicId"/> should wake.</summary>
    public static EbaySyncParts PartsFor(string? topicId)
    {
        var t = topicId?.ToUpperInvariant() ?? "";
        var parts = EbaySyncParts.None;
        if (t.Contains("ORDER") || t.Contains("RETURN") || t.Contains("CANCEL") || t.Contains("SOLD") || t.Contains("SHIPPED"))
            parts |= EbaySyncParts.Orders;
        if (t.Contains("PAYOUT") || t.Contains("PAYMENT") || t.Contains("RETURN") || t.Contains("REFUND"))
            parts |= EbaySyncParts.Finances;
        if (t.Contains("WATCH") || t == "LISTING" || t.Contains("ITEM"))
            parts |= EbaySyncParts.Engagement;
        return parts;
    }
}

/// <summary>Points eBay's notifications at this server: the destination for the saved endpoint, and a subscription to
/// every topic <see cref="EbayTopicPicker"/> picks. Safe to run again (finds what exists).</summary>
public sealed class EbayNotificationSetup(IEbayNotificationClient client, IEbayAuthService auth, IEbaySyncSettingsService settings)
{
    public sealed record Result(bool Ok, string? Error, Dictionary<string, string> Subscribed, Dictionary<string, string> Skipped);

    public async Task<Result> RunAsync(CancellationToken ct = default)
    {
        var s = settings.Get();
        if (string.IsNullOrWhiteSpace(s.NotificationEndpointUrl))
            return new Result(false, "Enter this server's public address first.", [], []);
        if (!Uri.TryCreate(s.NotificationEndpointUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return new Result(false, "eBay only calls https:// addresses.", [], []);

        var destination = await client.EnsureDestinationAsync(s.NotificationEndpointUrl.Trim(), s.VerificationToken!, ct);
        if (!destination.Ok)
            return new Result(false, destination.Error, [], []);

        var topics = await client.GetTopicsAsync(ct);
        if (!topics.Ok)
            return new Result(false, topics.Error, [], []);
        var (wanted, skipped) = EbayTopicPicker.Pick(topics.Value!, auth.GrantedScopes);

        var existing = await client.GetSubscriptionsAsync(ct);
        var current = existing.Ok ? existing.Value! : [];
        var subscribed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var topic in wanted)
        {
            if (current.TryGetValue(topic.TopicId, out var sub))
            {
                if (sub.DestinationId != destination.Value || !string.Equals(sub.Status, "ENABLED", StringComparison.OrdinalIgnoreCase))
                {
                    var enabled = await client.EnableSubscriptionAsync(sub.SubscriptionId, topic.TopicId, destination.Value!, topic.SchemaVersion!, ct);
                    if (!enabled.Ok) { skipped[topic.TopicId] = enabled.Error!; continue; }
                }
                subscribed[topic.TopicId] = sub.SubscriptionId;
                continue;
            }
            var made = await client.SubscribeAsync(topic.TopicId, destination.Value!, topic.SchemaVersion!, ct);
            if (made.Ok) subscribed[topic.TopicId] = made.Value!;
            else skipped[topic.TopicId] = made.Error!;
        }

        s = settings.Get();
        s.DestinationId = destination.Value;
        s.Subscriptions = subscribed;
        s.SubscriptionErrors = skipped;
        settings.Save(s);
        return new Result(subscribed.Count > 0, subscribed.Count > 0 ? null : "eBay accepted no topic.", subscribed, skipped);
    }

    public async Task<string?> TestAsync(CancellationToken ct = default)
    {
        var s = settings.Get();
        var first = s.Subscriptions.Values.FirstOrDefault();
        if (first is null) return "Turn notifications on first.";
        var result = await client.TestSubscriptionAsync(first, ct);
        return result.Error;
    }
}
