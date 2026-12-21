using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>An eBay REST call's answer.</summary>
public sealed record EbayResponse(HttpStatusCode Status, string Body, Uri? Location)
{
    public bool Ok => (int)Status is >= 200 and < 300;
}

/// <summary>
/// The plumbing every eBay REST client shares: the seller's (or the app's) bearer token, eBay's hosts for the configured
/// environment, JSON bodies with the Content-Language eBay insists on, and errors turned into one readable line.
/// </summary>
public sealed class EbayApi(
    IOptions<EbaySettings> settings,
    IHttpClientFactory httpClientFactory,
    IEbayAuthService auth,
    ILogger<EbayApi> logger)
{
    public const string NotConnected = "Connect to eBay first (Settings ▸ eBay).";

    public EbaySettings Settings => settings.Value;
    public string Api => settings.Value.ApiBaseUrl;
    public string Apiz => settings.Value.ApizBaseUrl;
    public IEbayAuthService Auth => auth;

    /// <summary>Sends a call as the seller. A null result means there is no connection.</summary>
    public async Task<EbayResponse?> SendAsync(HttpMethod method, string url, object? body = null,
        IReadOnlyDictionary<string, string>? headers = null, bool asApplication = false, CancellationToken ct = default)
    {
        var token = asApplication
            ? await auth.GetApplicationTokenAsync() ?? await auth.GetAccessTokenAsync()
            : await auth.GetAccessTokenAsync();
        if (token is null) return null;

        var client = httpClientFactory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (headers is not null)
            foreach (var (name, value) in headers)
                request.Headers.TryAddWithoutValidation(name, value);
        if (body is not null)
        {
            var content = new StringContent(body as string ?? JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
            content.Headers.ContentLanguage.Add("en-US");
            request.Content = content;
        }

        using var response = await client.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            logger.LogWarning("eBay {Method} {Url} answered {Status}: {Body}", method, Redact(url), (int)response.StatusCode,
                text.Length > 2000 ? text[..2000] : text);
        return new EbayResponse(response.StatusCode, text, response.Headers.Location);
    }

    /// <summary>Sends a Trading API (XML) call as the seller, with the OAuth token.</summary>
    public async Task<EbayResponse?> SendTradingAsync(string callName, string xml, CancellationToken ct = default)
    {
        var token = await auth.GetAccessTokenAsync();
        if (token is null) return null;
        var client = httpClientFactory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Api}/ws/api.dll");
        request.Headers.TryAddWithoutValidation("X-EBAY-API-IAF-TOKEN", token);
        request.Headers.TryAddWithoutValidation("X-EBAY-API-CALL-NAME", callName);
        request.Headers.TryAddWithoutValidation("X-EBAY-API-SITEID", "0");
        request.Headers.TryAddWithoutValidation("X-EBAY-API-COMPATIBILITY-LEVEL", "1355");
        request.Content = new StringContent(xml, Encoding.UTF8, "text/xml");
        using var response = await client.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            logger.LogWarning("eBay Trading {Call} answered {Status}", callName, (int)response.StatusCode);
        return new EbayResponse(response.StatusCode, text, null);
    }

    /// <summary>One line on why a call failed: eBay's first error message, else the status.</summary>
    public static string Describe(EbayResponse response)
    {
        try
        {
            using var doc = JsonDocument.Parse(response.Body);
            var first = doc.RootElement.Array("errors").FirstOrDefault();
            if (first.ValueKind == JsonValueKind.Object)
            {
                var message = first.Str("longMessage") ?? first.Str("message");
                var id = first.Str("errorId");
                if (!string.IsNullOrWhiteSpace(message))
                    return id is null ? message : $"{message} ({id})";
            }
        }
        catch (JsonException) { }
        return response.Status switch
        {
            HttpStatusCode.Unauthorized => "eBay refused the sign-in. Connect to eBay again.",
            HttpStatusCode.Forbidden => "eBay refused: this connection lacks the permission. Connect to eBay again.",
            HttpStatusCode.TooManyRequests => "eBay's call limit was reached. It tries again later.",
            _ => $"eBay answered {(int)response.Status}.",
        };
    }

    private static string Redact(string url) => url.Split('?')[0];

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
}
