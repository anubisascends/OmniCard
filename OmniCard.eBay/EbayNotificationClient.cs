using System.Text.Json;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>Notification API: topics, this server's destination, subscriptions, and the public keys eBay signs
/// notifications with. Subscriptions are the seller's (user token); keys are read with an application token.</summary>
public sealed class EbayNotificationClient(EbayApi api) : IEbayNotificationClient
{
    private string Base => $"{api.Api}/commerce/notification/v1";

    public async Task<EbayResult<List<EbayTopic>>> GetTopicsAsync(CancellationToken ct = default)
    {
        var all = new List<EbayTopic>();
        string? url = $"{Base}/topic?limit=100";
        for (var page = 0; page < 20 && url is not null; page++)
        {
            var response = await api.SendAsync(HttpMethod.Get, url, ct: ct);
            if (response is null) return EbayResult<List<EbayTopic>>.Fail(EbayApi.NotConnected);
            if (!response.Ok) return EbayResult<List<EbayTopic>>.Fail(EbayApi.Describe(response));
            all.AddRange(ParseTopics(response.Body, out var next));
            url = next;
        }
        return EbayResult<List<EbayTopic>>.Of(all);
    }

    public static List<EbayTopic> ParseTopics(string json, out string? next)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        next = root.Str("next") is { Length: > 0 } n ? n : null;
        return root.Array("topics").Select(t =>
        {
            // The newest JSON-over-HTTPS payload version that isn't deprecated.
            var schema = t.Array("supportedPayloads")
                .Where(p => !p.Bool("deprecated")
                            && string.Equals(p.Str("format") ?? "JSON", "JSON", StringComparison.OrdinalIgnoreCase)
                            && string.Equals(p.Str("deliveryProtocol") ?? "HTTPS", "HTTPS", StringComparison.OrdinalIgnoreCase))
                .Select(p => p.Str("schemaVersion"))
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .OrderByDescending(v => Version.TryParse(v, out var parsed) ? parsed : new Version(0, 0))
                .FirstOrDefault();
            return new EbayTopic(t.Str("topicId") ?? "", t.Str("scope") ?? "", t.Str("status") ?? "",
                t.Array("authorizationScopes").Select(s => s.GetString() ?? "").Where(s => s != "").ToList(), schema);
        }).Where(t => t.TopicId != "").ToList();
    }

    public async Task<EbayResult<string>> EnsureDestinationAsync(string endpoint, string verificationToken, CancellationToken ct = default)
    {
        var list = await api.SendAsync(HttpMethod.Get, $"{Base}/destination?limit=100", ct: ct);
        if (list is null) return EbayResult<string>.Fail(EbayApi.NotConnected);
        if (!list.Ok) return EbayResult<string>.Fail(EbayApi.Describe(list));

        var body = new
        {
            name = "OmniCard",
            status = "ENABLED",
            deliveryConfig = new { endpoint, verificationToken },
        };
        using (var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(list.Body) ? "{}" : list.Body))
        {
            var existing = doc.RootElement.Array("destinations")
                .FirstOrDefault(d => string.Equals(d.Str("deliveryConfig", "endpoint"), endpoint, StringComparison.OrdinalIgnoreCase));
            if (existing.ValueKind == JsonValueKind.Object && existing.Str("destinationId") is { } id)
            {
                // Same address: make sure it's on and uses our current token (eBay challenges it again).
                var update = await api.SendAsync(HttpMethod.Put, $"{Base}/destination/{Uri.EscapeDataString(id)}", body, ct: ct);
                if (update is null) return EbayResult<string>.Fail(EbayApi.NotConnected);
                return update.Ok ? EbayResult<string>.Of(id) : EbayResult<string>.Fail(EbayApi.Describe(update));
            }
        }

        var created = await api.SendAsync(HttpMethod.Post, $"{Base}/destination", body, ct: ct);
        if (created is null) return EbayResult<string>.Fail(EbayApi.NotConnected);
        if (!created.Ok) return EbayResult<string>.Fail(EbayApi.Describe(created));
        var newId = created.Location?.Segments.LastOrDefault()?.Trim('/');
        return string.IsNullOrEmpty(newId)
            ? EbayResult<string>.Fail("eBay made the destination but didn't say its id.")
            : EbayResult<string>.Of(newId);
    }

    public async Task<EbayResult<Dictionary<string, (string SubscriptionId, string DestinationId, string Status)>>> GetSubscriptionsAsync(
        CancellationToken ct = default)
    {
        var result = new Dictionary<string, (string, string, string)>(StringComparer.OrdinalIgnoreCase);
        string? url = $"{Base}/subscription?limit=100";
        for (var page = 0; page < 20 && url is not null; page++)
        {
            var response = await api.SendAsync(HttpMethod.Get, url, ct: ct);
            if (response is null) return EbayResult<Dictionary<string, (string, string, string)>>.Fail(EbayApi.NotConnected);
            if (!response.Ok) return EbayResult<Dictionary<string, (string, string, string)>>.Fail(EbayApi.Describe(response));
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(response.Body) ? "{}" : response.Body);
            foreach (var s in doc.RootElement.Array("subscriptions"))
                if (s.Str("topicId") is { } topic && s.Str("subscriptionId") is { } id)
                    result[topic] = (id, s.Str("destinationId") ?? "", s.Str("status") ?? "");
            url = doc.RootElement.Str("next") is { Length: > 0 } n ? n : null;
        }
        return EbayResult<Dictionary<string, (string, string, string)>>.Of(result);
    }

    public async Task<EbayResult<string>> SubscribeAsync(string topicId, string destinationId, string schemaVersion, CancellationToken ct = default)
    {
        var response = await api.SendAsync(HttpMethod.Post, $"{Base}/subscription", new
        {
            topicId,
            status = "ENABLED",
            destinationId,
            payload = new { format = "JSON", schemaVersion, deliveryProtocol = "HTTPS" },
        }, ct: ct);
        if (response is null) return EbayResult<string>.Fail(EbayApi.NotConnected);
        if (!response.Ok) return EbayResult<string>.Fail(EbayApi.Describe(response));
        var id = response.Location?.Segments.LastOrDefault()?.Trim('/');
        return string.IsNullOrEmpty(id) ? EbayResult<string>.Fail("eBay didn't say the subscription's id.") : EbayResult<string>.Of(id);
    }

    public async Task<EbayResult<bool>> EnableSubscriptionAsync(string subscriptionId, string topicId, string destinationId,
        string schemaVersion, CancellationToken ct = default)
    {
        var response = await api.SendAsync(HttpMethod.Put, $"{Base}/subscription/{Uri.EscapeDataString(subscriptionId)}", new
        {
            status = "ENABLED",
            destinationId,
            payload = new { format = "JSON", schemaVersion, deliveryProtocol = "HTTPS" },
        }, ct: ct);
        if (response is null) return EbayResult<bool>.Fail(EbayApi.NotConnected);
        return response.Ok ? EbayResult<bool>.Of(true) : EbayResult<bool>.Fail(EbayApi.Describe(response));
    }

    public async Task<EbayResult<bool>> TestSubscriptionAsync(string subscriptionId, CancellationToken ct = default)
    {
        var response = await api.SendAsync(HttpMethod.Post, $"{Base}/subscription/{Uri.EscapeDataString(subscriptionId)}/test", ct: ct);
        if (response is null) return EbayResult<bool>.Fail(EbayApi.NotConnected);
        return response.Ok ? EbayResult<bool>.Of(true) : EbayResult<bool>.Fail(EbayApi.Describe(response));
    }

    public async Task<EbayResult<EbayPublicKey>> GetPublicKeyAsync(string keyId, CancellationToken ct = default)
    {
        var response = await api.SendAsync(HttpMethod.Get, $"{Base}/public_key/{Uri.EscapeDataString(keyId)}", asApplication: true, ct: ct);
        if (response is null) return EbayResult<EbayPublicKey>.Fail(EbayApi.NotConnected);
        if (!response.Ok) return EbayResult<EbayPublicKey>.Fail(EbayApi.Describe(response));
        using var doc = JsonDocument.Parse(response.Body);
        var r = doc.RootElement;
        var key = r.Str("key");
        return string.IsNullOrWhiteSpace(key)
            ? EbayResult<EbayPublicKey>.Fail("eBay sent no key.")
            : EbayResult<EbayPublicKey>.Of(new EbayPublicKey(r.Str("algorithm") ?? "ECDSA", r.Str("digest") ?? "SHA1", key));
    }
}
