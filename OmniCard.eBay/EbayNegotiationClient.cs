using System.Globalization;
using System.Text.Json;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>Negotiation API: which listings can take an offer to interested buyers, and sending one. eBay picks the
/// buyers (watchers, cart abandoners); the seller never learns who they are.</summary>
public sealed class EbayNegotiationClient(EbayApi api) : IEbayNegotiationClient
{
    private static readonly Dictionary<string, string> Marketplace = new() { ["X-EBAY-C-MARKETPLACE-ID"] = "EBAY_US" };

    public async Task<EbayResult<List<string>>> FindEligibleItemsAsync(CancellationToken ct = default)
    {
        var ids = new List<string>();
        for (var offset = 0; offset < 10_000; offset += 200)
        {
            var response = await api.SendAsync(HttpMethod.Get,
                $"{api.Api}/sell/negotiation/v1/find_eligible_items?limit=200&offset={offset}", headers: Marketplace, ct: ct);
            if (response is null) return EbayResult<List<string>>.Fail(EbayApi.NotConnected);
            // 204: nothing is eligible.
            if (response.Status == System.Net.HttpStatusCode.NoContent || string.IsNullOrWhiteSpace(response.Body)) break;
            if (!response.Ok) return EbayResult<List<string>>.Fail(EbayApi.Describe(response));
            var page = ParseEligible(response.Body, out var total);
            ids.AddRange(page);
            if (page.Count == 0 || offset + 200 >= total) break;
        }
        return EbayResult<List<string>>.Of(ids);
    }

    public static List<string> ParseEligible(string json, out int total)
    {
        using var doc = JsonDocument.Parse(json);
        total = doc.RootElement.Int("total");
        return doc.RootElement.Array("eligibleItems").Select(i => i.Str("listingId")).OfType<string>().ToList();
    }

    public async Task<EbayResult<int>> SendOfferAsync(string itemId, decimal discountPercent, int quantity, string? message,
        int durationDays, CancellationToken ct = default)
    {
        var body = new
        {
            allowCounterOffer = false,
            message = string.IsNullOrWhiteSpace(message) ? null : message.Trim(),
            offerDuration = new { unit = "DAY", value = Math.Clamp(durationDays, 1, 7) },
            offeredItems = new[]
            {
                new
                {
                    listingId = itemId,
                    discountPercentage = Math.Round(discountPercent, 0).ToString(CultureInfo.InvariantCulture),
                    quantity = Math.Max(1, quantity),
                },
            },
        };
        var response = await api.SendAsync(HttpMethod.Post, $"{api.Api}/sell/negotiation/v1/send_offer_to_interested_buyers",
            body, headers: Marketplace, ct: ct);
        if (response is null) return EbayResult<int>.Fail(EbayApi.NotConnected);
        if (!response.Ok) return EbayResult<int>.Fail(EbayApi.Describe(response));
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(response.Body) ? "{}" : response.Body);
        return EbayResult<int>.Of(doc.RootElement.Array("offers").Count());
    }
}
