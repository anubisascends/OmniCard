using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace OmniCard.CardNexus;

/// <summary>
/// A call CardNexus refused, or that never got an answer (<see cref="Status"/> is null then). Match on
/// <see cref="Code"/>: CardNexus keeps it stable, unlike the message.
/// </summary>
public sealed class CardNexusApiException(string code, HttpStatusCode? status, string message, Exception? inner = null)
    : Exception(message, inner)
{
    /// <summary>No answer: no connection, or it took too long.</summary>
    public const string Unreachable = "UNREACHABLE";
    /// <summary>An answer that isn't CardNexus's (a proxy's error page, say).</summary>
    public const string BadResponse = "BAD_RESPONSE";

    public string Code { get; } = code;
    public HttpStatusCode? Status { get; } = status;

    /// <summary>The error's own details; their shape depends on <see cref="Code"/>. (<c>Data</c> is taken by Exception.)</summary>
    public JsonElement? Details { get; private init; }
    public TimeSpan? RetryAfter { get; private init; }

    /// <summary>What CardNexus support asks for.</summary>
    public string? RequestId { get; private init; }

    /// <summary>The scopes a 403 says the endpoint needs.</summary>
    public IReadOnlyList<string> RequiredScopes =>
        Details is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array
            ? required.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()!).ToList()
            : [];

    /// <summary>Reads the <c>{ code, status, message, data }</c> body every CardNexus error has.</summary>
    internal static CardNexusApiException From(HttpStatusCode status, HttpResponseHeaders headers, string body, DateTimeOffset now)
    {
        string? code = null, message = null;
        JsonElement? details = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                code = Text(doc.RootElement, "code");
                message = Text(doc.RootElement, "message");
                if (doc.RootElement.TryGetProperty("data", out var data)) details = data.Clone();
            }
        }
        catch (JsonException)
        {
            // Not CardNexus's own answer.
        }
        return new CardNexusApiException(code ?? BadResponse, status, message ?? $"CardNexus answered HTTP {(int)status}.")
        {
            Details = details,
            RetryAfter = RetryAfterOf(headers, now),
            RequestId = headers.TryGetValues("X-Request-Id", out var ids) ? ids.FirstOrDefault() : null,
        };
    }

    internal static TimeSpan? RetryAfterOf(HttpResponseHeaders headers, DateTimeOffset now)
    {
        var wait = headers.RetryAfter?.Delta ?? (headers.RetryAfter?.Date - now);
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
