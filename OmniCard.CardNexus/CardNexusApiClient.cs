using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
