using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    // ── Shipping ──

    private static string Sale(string orderNumber, string action) => $"sales/{Uri.EscapeDataString(orderNumber)}/{action}";

    /// <summary>The carrier services a sale can get a label with. They have no price: CardNexus pays for the label. Needs
    /// <c>sales:read</c>.</summary>
    public Task<CardNexusShippingOptions> GetShippingOptionsAsync(string apiKey, string orderNumber, CancellationToken ct = default) =>
        SendAsync<CardNexusShippingOptions>(apiKey, HttpMethod.Get, Sale(orderNumber, "shipping-options"), ct: ct);

    /// <summary>Makes the sale's one label. Pass the same <paramref name="idempotencyKey"/> to ask again after no answer.</summary>
    public Task<CardNexusLabel> CreateLabelAsync(string apiKey, string orderNumber, string methodId, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<CardNexusLabel>(apiKey, HttpMethod.Post, Sale(orderNumber, "shipping-label"), new { methodId }, idempotencyKey, honoursKey: true, ct: ct);

    /// <summary>A fresh link to the sale's "label", "qr" or "customs" document. It works for 15 minutes and without signing
    /// in: never store it or hand it out (<see cref="DownloadAsync"/>).</summary>
    public async Task<string> GetLabelDocumentUrlAsync(string apiKey, string orderNumber, string kind, CancellationToken ct = default) =>
        (await SendAsync<DocumentLink>(apiKey, HttpMethod.Get, Sale(orderNumber, $"shipping-label/documents/{Uri.EscapeDataString(kind)}"), ct: ct)).Url;

    /// <summary>A fresh link to the packing slip, like <see cref="GetLabelDocumentUrlAsync"/>. In French or English.</summary>
    public async Task<string> GetPackingSlipUrlAsync(string apiKey, string orderNumber, bool french, CancellationToken ct = default) =>
        (await SendAsync<DocumentLink>(apiKey, HttpMethod.Get, Sale(orderNumber, "packing-slip"), language: french ? "fr" : "en", ct: ct)).Url;

    /// <summary>Marks a sale shipped that the seller ships without a CardNexus label; the buyer is told.</summary>
    public Task<CardNexusSale> MarkShippedAsync(string apiKey, string orderNumber, CardNexusShipment shipment,
        IReadOnlyDictionary<string, string>? metadata, CancellationToken ct = default) =>
        SendAsync<CardNexusSale>(apiKey, HttpMethod.Post, Sale(orderNumber, "mark-shipped"),
            new { shipment.TrackingNumber, shipment.TrackingUrl, shipment.SignatureConfirmed, metadata }, honoursKey: true, ct: ct);

    /// <summary>Starts marking several sales shipped in the background; one batch at a time per account.</summary>
    public async Task<CardNexusShipBatch> StartShipBatchAsync(string apiKey, IReadOnlyList<CardNexusBatchShipment> orders, CancellationToken ct = default) =>
        (await SendAsync<BatchEnvelope>(apiKey, HttpMethod.Post, "sales/ship-batches", new { orders }, honoursKey: true, ct: ct)).Batch;

    /// <summary>Every order of a batch with how it went so far.</summary>
    public async Task<(CardNexusShipBatch Batch, IReadOnlyList<CardNexusShipOutcome> Orders)> GetShipBatchAsync(string apiKey, string batchId, CancellationToken ct = default)
    {
        var path = $"sales/ship-batches/{Uri.EscapeDataString(batchId)}?limit=100";
        var orders = new List<CardNexusShipOutcome>();
        string? cursor = null;
        while (true)
        {
            var page = await SendAsync<BatchPage>(apiKey, HttpMethod.Get,
                cursor is null ? path : $"{path}&cursor={Uri.EscapeDataString(cursor)}", ct: ct);
            orders.AddRange(page.Results.Data);
            cursor = page.Results.Pagination.NextCursor;
            if (string.IsNullOrEmpty(cursor) || orders.Count >= page.Batch.Counts.Total) return (page.Batch, orders);
        }
    }

    /// <summary>Corrects a shipped sale's tracking number (twice at most, before the first scan). It does not honour an
    /// idempotency key.</summary>
    public Task<CardNexusSale> CorrectTrackingAsync(string apiKey, string orderNumber, string trackingNumber, string reason, string? reasonDetails,
        CancellationToken ct = default) =>
        SendAsync<CardNexusSale>(apiKey, HttpMethod.Post, Sale(orderNumber, "tracking"), new { trackingNumber, reason, reasonDetails }, ct: ct);

    /// <summary>Accepts the buyer's cancellation request: full refund, and the copies go back on CardNexus. It does not honour
    /// an idempotency key.</summary>
    public Task<CardNexusSale> AcceptCancellationAsync(string apiKey, string orderNumber, CancellationToken ct = default) =>
        SendAsync<CardNexusSale>(apiKey, HttpMethod.Post, Sale(orderNumber, "accept-cancellation"), new { }, ct: ct);

    /// <summary>Moves up to 100 pre-orders to a new ship date; each has an outcome of its own. It does not honour an
    /// idempotency key.</summary>
    public async Task<IReadOnlyList<CardNexusPostponed>> PostponeAsync(string apiKey, IReadOnlyList<string> orderNumbers, DateOnly shipsOn, CancellationToken ct = default) =>
        (await SendAsync<PostponeResult>(apiKey, HttpMethod.Post, "sales/postpone", new { orderNumbers, shipsOn }, ct: ct)).Data;

    /// <summary>Bigger than any label or packing slip.</summary>
    private const int MaxDocumentBytes = 25 * 1024 * 1024;

    /// <summary>Reads a file behind a link CardNexus signed. It gets no API key, and must be https unless CardNexus itself is
    /// configured without.</summary>
    public async Task<(byte[] Bytes, string? ContentType)> DownloadAsync(string link, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, SignedLink(link));
            request.Options.Set(RepeatSafe, true);
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(MaxDocumentBytes, ct);
            return (await response.Content.ReadAsByteArrayAsync(ct), response.Content.Headers.ContentType?.MediaType);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutRejectedException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new CardNexusApiException(CardNexusApiException.BadResponse, null, "The document can't be read from CardNexus.", ex);
        }
    }

    private Uri SignedLink(string link) =>
        Uri.TryCreate(link, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && options.Value.BaseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
            ? url
            : throw new CardNexusApiException(CardNexusApiException.BadResponse, null, "CardNexus sent a link OmniCard can't use.");

    private sealed record DocumentLink(string Url);
    private sealed record BatchEnvelope(CardNexusShipBatch Batch);
    private sealed record BatchPage(CardNexusShipBatch Batch, BatchResults Results);
    private sealed record BatchResults(IReadOnlyList<CardNexusShipOutcome> Data, SalesPagination Pagination);
    private sealed record PostponeResult(IReadOnlyList<CardNexusPostponed> Data);

    // ── Money ──

    /// <summary>What the account has with CardNexus; null when it has no balance yet. Needs <c>financial:read</c>.</summary>
    public async Task<CardNexusAccountBalance?> GetBalanceAsync(string apiKey, CancellationToken ct = default)
    {
        try
        {
            return await SendAsync<CardNexusAccountBalance>(apiKey, HttpMethod.Get, "account/balance", ct: ct);
        }
        catch (CardNexusApiException ex) when (ex.Status == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>The sales under way. Needs <c>sales:read</c>; a 409 <c>NOT_A_SELLER</c> for an account that can't sell.</summary>
    public Task<CardNexusSalesStats> GetSalesStatsAsync(string apiKey, CancellationToken ct = default) =>
        SendAsync<CardNexusSalesStats>(apiKey, HttpMethod.Get, "sales/stats", ct: ct);

    /// <summary>Totals of a period: one of CardNexus's own ("last_30_days"), or "custom" with both dates. Needs
    /// <c>sales:read</c>.</summary>
    public Task<CardNexusSalesReport> GetSalesReportAsync(string apiKey, string period, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        var path = $"sales/report?period={Uri.EscapeDataString(period)}&interval=none";
        if (from is DateOnly f) path += $"&from={f:yyyy-MM-dd}";
        if (to is DateOnly t) path += $"&to={t:yyyy-MM-dd}";
        return SendAsync<CardNexusSalesReport>(apiKey, HttpMethod.Get, path, ct: ct);
    }

    /// <summary>Every monthly statement. Needs <c>financial:read</c>.</summary>
    public async Task<IReadOnlyList<CardNexusStatement>> GetStatementsAsync(string apiKey, CancellationToken ct = default) =>
        (await SendAsync<StatementList>(apiKey, HttpMethod.Get, "financial/monthly-reports", ct: ct)).Data;

    /// <summary>A fresh link to a statement's "invoice" or "csv", like <see cref="GetLabelDocumentUrlAsync"/>; a 409
    /// <c>REPORT_NOT_READY</c> while CardNexus is making it.</summary>
    public async Task<string> GetStatementUrlAsync(string apiKey, string reportId, string format, CancellationToken ct = default) =>
        (await SendAsync<DocumentLink>(apiKey, HttpMethod.Get,
            $"financial/monthly-reports/{Uri.EscapeDataString(reportId)}/download?format={Uri.EscapeDataString(format)}", ct: ct)).Url;

    private sealed record StatementList(IReadOnlyList<CardNexusStatement> Data);

    // ── Offers ──

    /// <summary>The offers made to the seller in these states, newest first. Needs <c>offers:read</c>.</summary>
    public async Task<IReadOnlyList<CardNexusOfferInfo>> GetOffersAsync(string apiKey, IReadOnlyCollection<string>? statuses = null,
        DateTime? createdFrom = null, CancellationToken ct = default)
    {
        var query = "offers?role=seller&limit=100" + string.Concat((statuses ?? []).Select(s => "&status=" + Uri.EscapeDataString(s)));
        if (createdFrom is DateTime from)
            query += "&createdFrom=" + Uri.EscapeDataString(from.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        var offers = new List<CardNexusOfferInfo>();
        string? cursor = null;
        for (var page = 0; page < MaxOfferPages; page++)
        {
            var result = await SendAsync<OffersPage>(apiKey, HttpMethod.Get,
                cursor is null ? query : $"{query}&cursor={Uri.EscapeDataString(cursor)}", ct: ct);
            offers.AddRange(result.Data);
            cursor = result.Pagination.NextCursor;
            if (string.IsNullOrEmpty(cursor)) return offers;
        }
        logger.LogWarning("CardNexus has more than {Count} offers; the oldest weren't read", offers.Count);
        return offers;
    }

    private const int MaxOfferPages = 10;

    /// <summary>One offer with its items and proposals.</summary>
    public Task<CardNexusOfferInfo> GetOfferAsync(string apiKey, string offerId, CancellationToken ct = default) =>
        SendAsync<CardNexusOfferInfo>(apiKey, HttpMethod.Get, $"offers/{Uri.EscapeDataString(offerId)}", ct: ct);

    /// <summary>Answers an offer. "accept" and "decline" name the proposal they answer, "counter" also the new total, "cancel"
    /// nothing. Needs <c>offers:write</c>; a 409 when the proposal isn't the one on the table any more.</summary>
    public Task<CardNexusOfferInfo> AnswerOfferAsync(string apiKey, string offerId, string action, string? proposalId, CardNexusMoney? total,
        CancellationToken ct = default) =>
        SendAsync<CardNexusOfferInfo>(apiKey, HttpMethod.Post, $"offers/{Uri.EscapeDataString(offerId)}/{action}",
            action == "cancel" ? new { } : (object)new { proposalId, total }, honoursKey: true, ct: ct);

    private sealed record OffersPage(IReadOnlyList<CardNexusOfferInfo> Data, SalesPagination Pagination);

    // ── Stock ──

    /// <summary>The catalogue products carrying these TCGplayer ids (200 at most). Ids CardNexus doesn't know are left out.</summary>
    public async Task<IReadOnlyList<CardNexusProduct>> FindProductsAsync(string apiKey, IReadOnlyCollection<int> tcgplayerIds, CancellationToken ct = default)
    {
        const int limit = 200;
        var found = new List<CardNexusProduct>();
        for (var page = 0; page < MaxPages; page++)
        {
            // Only reads, so it may be repeated.
            var result = await SendAsync<ProductsPage>(apiKey, HttpMethod.Post, "products/search",
                new { tcgplayerId = tcgplayerIds, limit, offset = page * limit }, honoursKey: true, ct: ct);
            found.AddRange(result.Data);
            if (!result.Pagination.HasMore || result.Data.Count == 0) break;
        }
        return found;
    }

    /// <summary>Every inventory line with a <c>customId</c> of OmniCard's, for sale or not (at quantity 0 too); with
    /// <paramref name="customId"/> just that one. Needs <c>inventory:read</c>.</summary>
    public Task<IReadOnlyList<CardNexusLine>> GetLinesAsync(string apiKey, string? customId = null, CancellationToken ct = default) =>
        ReadLinesAsync(apiKey, "inventory", customId is null ? $"customIdPrefix={CardNexusCustomId.Prefix}" : $"customId={Uri.EscapeDataString(customId)}", ct);

    /// <summary>The lines with a <c>customId</c> of OmniCard's that are for sale. Needs <c>listings:read</c>.</summary>
    public Task<IReadOnlyList<CardNexusLine>> GetListingsAsync(string apiKey, CancellationToken ct = default) =>
        ReadLinesAsync(apiKey, "listings", $"customIdPrefix={CardNexusCustomId.Prefix}", ct);

    /// <summary>A list that can't be read to its end throws: a line taken as missing would be listed twice.</summary>
    private async Task<IReadOnlyList<CardNexusLine>> ReadLinesAsync(string apiKey, string path, string filter, CancellationToken ct)
    {
        var lines = new List<CardNexusLine>();
        string? cursor = null;
        for (var page = 0; page < MaxLinePages; page++)
        {
            var query = $"{path}?limit=100&{filter}";
            var result = await SendAsync<LinesPage>(apiKey, HttpMethod.Get,
                cursor is null ? query : $"{query}&cursor={Uri.EscapeDataString(cursor)}", ct: ct);
            lines.AddRange(result.Data);
            cursor = result.Pagination.NextCursor;
            if (string.IsNullOrEmpty(cursor)) return lines;
        }
        throw new CardNexusApiException(CardNexusApiException.BadResponse, null, "CardNexus has more lines than OmniCard can read.");
    }

    private const int MaxLinePages = 1000;

    /// <summary>Lines in one call that only sets prices, adds or removes lines: CardNexus's own limit.</summary>
    public const int MaxLines = 200;
    /// <summary>Lines in one call that adjusts quantities. CardNexus only remembers an answer of up to 8 KB for its
    /// idempotency key; with more lines than this a repeat could take the copies off twice.</summary>
    public const int MaxAdjustments = 50;

    /// <summary>Adds lines (<c>{ lines: [...] }</c>). Lines refused are in the answer. Needs <c>inventory:write</c>.</summary>
    public Task<CardNexusCreateResult> CreateLinesAsync(string apiKey, JsonNode body, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<CardNexusCreateResult>(apiKey, HttpMethod.Post, "inventory", body, idempotencyKey, honoursKey: true, ct: ct);

    /// <summary>Changes lines (<c>{ items: [...] }</c>), each with a result of its own. Needs <c>inventory:write</c>.</summary>
    public Task<CardNexusItemResults> UpdateLinesAsync(string apiKey, JsonNode body, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<CardNexusItemResults>(apiKey, HttpMethod.Post, "inventory/bulk/update", body, idempotencyKey, honoursKey: true, ct: ct);

    /// <summary>Removes lines, listed or not; one that is gone already counts as removed. Needs <c>inventory:write</c>.</summary>
    public Task<CardNexusItemResults> DeleteLinesAsync(string apiKey, JsonNode body, string idempotencyKey, CancellationToken ct = default) =>
        SendAsync<CardNexusItemResults>(apiKey, HttpMethod.Post, "inventory/bulk/delete", body, idempotencyKey, honoursKey: true, ct: ct);

    /// <summary>Replaces the account's whole inventory with <paramref name="rows"/>: every line they don't name goes to 0.</summary>
    public async Task<CardNexusJob> StartReplaceImportAsync(string apiKey, JsonArray rows, string idempotencyKey, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(rows.ToJsonString()));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        form.Add(file, "file", "inventory.json");
        form.Add(new StringContent("replace"), "mode");
        form.Add(new StringContent("json"), "format");
        return (await SendAsync<JobEnvelope>(apiKey, HttpMethod.Post, "inventory/bulk/import", form, idempotencyKey, honoursKey: true, ct: ct)).Job;
    }

    public async Task<CardNexusJob> GetJobAsync(string apiKey, string jobId, CancellationToken ct = default) =>
        (await SendAsync<JobEnvelope>(apiKey, HttpMethod.Get, $"inventory/bulk/jobs/{Uri.EscapeDataString(jobId)}", ct: ct)).Job;

    /// <summary>The rows an import refused. <paramref name="reportUrl"/> is a storage link CardNexus signed: it gets no API
    /// key, and must be https unless CardNexus itself is configured without.</summary>
    public async Task<IReadOnlyList<CardNexusRowError>> GetErrorReportAsync(string reportUrl, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, SignedLink(reportUrl));
            request.Options.Set(RepeatSafe, true);
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            return JsonSerializer.Deserialize<ErrorReport>(await response.Content.ReadAsStringAsync(ct), Json)?.Errors ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TimeoutRejectedException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new CardNexusApiException(CardNexusApiException.BadResponse, null, "CardNexus's error report can't be read.", ex);
        }
    }

    private sealed record ProductsPage(IReadOnlyList<CardNexusProduct> Data, ProductsPagination Pagination);
    private sealed record ProductsPagination(bool HasMore = false);
    private sealed record LinesPage(IReadOnlyList<CardNexusLine> Data, SalesPagination Pagination);
    private sealed record JobEnvelope(CardNexusJob Job);
    private sealed record ErrorReport(IReadOnlyList<CardNexusRowError> Errors);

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
        string? idempotencyKey = null, bool honoursKey = false, string? language = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, $"{options.Value.BaseUrl.TrimEnd('/')}/{path.TrimStart('/')}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (language is not null) request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(language));
        if (method == HttpMethod.Post || method == HttpMethod.Patch)
            request.Headers.Add(IdempotencyHeader, idempotencyKey ?? Guid.NewGuid().ToString());
        if (body is not null)
            request.Content = body as HttpContent ?? new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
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
