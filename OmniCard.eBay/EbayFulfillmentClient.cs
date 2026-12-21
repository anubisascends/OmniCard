using System.Globalization;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>Fulfillment API calls: orders (with their tax breakdown) and pushing tracking.</summary>
public sealed class EbayFulfillmentClient(EbayApi api) : IEbayFulfillmentClient
{
    /// <summary>Pages read in one poll at most (200 orders a page).</summary>
    public const int MaxPages = 25;

    public async Task<EbayResult<List<EbayOrderSnapshot>>> GetOrdersModifiedSinceAsync(DateTime since, CancellationToken ct = default)
    {
        // eBay keeps two years of orders; the filter can't reach further back.
        var from = since < DateTime.UtcNow.AddYears(-2).AddDays(1) ? DateTime.UtcNow.AddYears(-2).AddDays(1) : since;
        var filter = Uri.EscapeDataString($"lastmodifieddate:[{Iso(from)}..]");
        var url = $"{api.Api}/sell/fulfillment/v1/order?filter={filter}&limit=200&fieldGroups=TAX_BREAKDOWN";
        var all = new List<EbayOrderSnapshot>();
        for (var page = 0; page < MaxPages && url is not null; page++)
        {
            var response = await api.SendAsync(HttpMethod.Get, url, ct: ct);
            if (response is null) return EbayResult<List<EbayOrderSnapshot>>.Fail(EbayApi.NotConnected);
            if (!response.Ok) return EbayResult<List<EbayOrderSnapshot>>.Fail(EbayApi.Describe(response));
            all.AddRange(EbayOrderParser.ParsePage(response.Body, out var next, out _));
            url = string.IsNullOrEmpty(next) ? null : next;
        }
        return EbayResult<List<EbayOrderSnapshot>>.Of(all);
    }

    public async Task<EbayResult<EbayOrderSnapshot>> GetOrderAsync(string orderId, CancellationToken ct = default)
    {
        var response = await api.SendAsync(HttpMethod.Get,
            $"{api.Api}/sell/fulfillment/v1/order/{Uri.EscapeDataString(orderId)}?fieldGroups=TAX_BREAKDOWN", ct: ct);
        if (response is null) return EbayResult<EbayOrderSnapshot>.Fail(EbayApi.NotConnected);
        if (!response.Ok) return EbayResult<EbayOrderSnapshot>.Fail(EbayApi.Describe(response));
        return EbayResult<EbayOrderSnapshot>.Of(EbayOrderParser.Parse(response.Body));
    }

    public async Task<EbayResult<string>> PushTrackingAsync(string orderId, IReadOnlyList<(string LineItemId, int Quantity)> lines,
        string carrierCode, string trackingNumber, DateTime shippedAt, CancellationToken ct = default)
    {
        var body = new
        {
            lineItems = lines.Select(l => new { lineItemId = l.LineItemId, quantity = l.Quantity }).ToList(),
            shippedDate = Iso(shippedAt),
            shippingCarrierCode = carrierCode,
            trackingNumber,
        };
        var response = await api.SendAsync(HttpMethod.Post,
            $"{api.Api}/sell/fulfillment/v1/order/{Uri.EscapeDataString(orderId)}/shipping_fulfillment", body, ct: ct);
        if (response is null) return EbayResult<string>.Fail(EbayApi.NotConnected);
        if (!response.Ok) return EbayResult<string>.Fail(EbayApi.Describe(response));
        // 201 with the new fulfillment's URL in Location.
        var id = response.Location?.Segments.LastOrDefault()?.Trim('/') ?? "";
        return EbayResult<string>.Of(id);
    }

    internal static string Iso(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
