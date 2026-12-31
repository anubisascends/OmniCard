using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OmniCard.Shared.CardNexus;
using Polly.Timeout;

namespace OmniCard.CardNexus;

/// <summary>
/// CardNexus's REST API (https://docs.cardnexus.com). Every failure is a <see cref="CardNexusApiException"/>. Waiting for
/// rate limits and trying again happen below this class (<see cref="CardNexusServices.AddCardNexus"/>).
/// </summary>
public sealed class CardNexusApiClient(
    IHttpClientFactory httpClientFactory,
    IOptions<CardNexusApiOptions> options,
    ILogger<CardNexusApiClient> logger,
    TimeProvider? clock = null)
{
    public const string HttpClientName = "CardNexus";
    public const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>Set on a request that may be sent again after a failure that leaves open whether it was carried out.</summary>
    internal static readonly HttpRequestOptionsKey<bool> RepeatSafe = new("CardNexus.RepeatSafe");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    /// <summary>The account the key belongs to. Needs <c>account:read</c>.</summary>
    public Task<CardNexusAccount> GetAccountAsync(string apiKey, CancellationToken ct = default) =>
        SendAsync<CardNexusAccount>(apiKey, HttpMethod.Get, "account/me", ct: ct);

    /// <summary>Pages read of one list at most (100 sales each).</summary>
    private const int MaxPages = 100;

    /// <summary>Every sale the filters let through, newest first. Needs <c>sales:read</c>.</summary>
    /// <param name="needsAction">Only the ones waiting on the seller (to ship, a cancellation request, an open dispute).</param>
    public async Task<IReadOnlyList<CardNexusSale>> GetSalesAsync(string apiKey, DateTime? placedFrom = null, bool needsAction = false,
        CancellationToken ct = default)
    {
        var query = "sales?limit=100";
        if (placedFrom is DateTime from)
            query += "&placedFrom=" + Uri.EscapeDataString(from.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        if (needsAction) query += "&needsAction=true";

        var sales = new List<CardNexusSale>();
        string? cursor = null;
        for (var page = 0; page < MaxPages; page++)
        {
            // A cursor only goes with the filters it came from.
            var result = await SendAsync<SalesPage>(apiKey, HttpMethod.Get,
                cursor is null ? query : $"{query}&cursor={Uri.EscapeDataString(cursor)}", ct: ct);
            sales.AddRange(result.Data);
            cursor = result.Pagination.NextCursor;
            if (string.IsNullOrEmpty(cursor)) return sales;
        }
        logger.LogWarning("CardNexus has more than {Count} sales for {Query}; the oldest weren't read", sales.Count, query);
        return sales;
    }

    /// <summary>One sale in full. Needs <c>sales:read</c>; a 404 when the account isn't its seller.</summary>
    public Task<CardNexusSale> GetSaleAsync(string apiKey, string orderNumber, CancellationToken ct = default) =>
        SendAsync<CardNexusSale>(apiKey, HttpMethod.Get, $"sales/{Uri.EscapeDataString(orderNumber)}", ct: ct);

    /// <summary>Sets the store's own keys on a sale (others keep their value; the buyer never sees them). Needs
    /// <c>sales:write</c>.</summary>
    public Task<CardNexusSale> SetSaleMetadataAsync(string apiKey, string orderNumber, IReadOnlyDictionary<string, string> metadata,
        CancellationToken ct = default) =>
        SendAsync<CardNexusSale>(apiKey, HttpMethod.Patch, $"sales/{Uri.EscapeDataString(orderNumber)}/metadata", new { metadata },
            honoursKey: true, ct: ct);

    private sealed record SalesPage(IReadOnlyList<CardNexusSale> Data, SalesPagination Pagination);
    private sealed record SalesPagination(string? NextCursor = null);

    /// <summary>
    /// Sends a call and reads its answer.
    /// <para>A POST or PATCH always carries an <c>Idempotency-Key</c>: <paramref name="idempotencyKey"/>, or a new one. Pass
    /// your own to repeat the same operation later (CardNexus remembers it for 24 hours).</para>
    /// <para>Only some endpoints honour the key; their reference page says so. Set <paramref name="honoursKey"/> for those,
    /// and the call is tried again after a lost connection or a 5xx too. For the others that could do the work twice, so
    /// only a 429, which did nothing, is tried again.</para>
    /// </summary>
    public async Task<T> SendAsync<T>(string apiKey, HttpMethod method, string path, object? body = null,
        string? idempotencyKey = null, bool honoursKey = false, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, $"{options.Value.BaseUrl.TrimEnd('/')}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (method == HttpMethod.Post || method == HttpMethod.Patch)
            request.Headers.Add(IdempotencyHeader, idempotencyKey ?? Guid.NewGuid().ToString());
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        request.Options.Set(RepeatSafe, method == HttpMethod.Get || honoursKey);

        try
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                var error = CardNexusApiException.From(response.StatusCode, response.Headers, text, (clock ?? TimeProvider.System).GetUtcNow());
                logger.LogWarning("CardNexus {Method} {Path} answered {Status} {Code}: {Message} (request {RequestId})",
                    method, path.Split('?')[0], (int)response.StatusCode, error.Code, error.Message, error.RequestId);
                throw error;
            }
            return JsonSerializer.Deserialize<T>(text, Json) ?? throw new JsonException("The answer is empty.");
        }
        catch (JsonException ex)
        {
            throw new CardNexusApiException(CardNexusApiException.BadResponse, null, "CardNexus sent an answer OmniCard doesn't understand.", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutRejectedException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "CardNexus {Method} {Path} got no answer", method, path.Split('?')[0]);
            throw new CardNexusApiException(CardNexusApiException.Unreachable, null,
                ex is HttpRequestException ? "CardNexus can't be reached." : "CardNexus took too long to answer.", ex);
        }
    }
}
