using System.Globalization;
using System.Security;
using System.Text.Json;
using System.Xml.Linq;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>Watchers (Trading API <c>GetMyeBaySelling</c>) and traffic (Analytics API <c>getTrafficReport</c>).</summary>
public sealed class EbayEngagementClient(EbayApi api) : IEbayEngagementClient
{
    private const int MaxPages = 50;
    /// <summary>Listing ids per traffic report (eBay's cap).</summary>
    public const int TrafficBatch = 200;

    public static readonly string[] TrafficMetrics =
    [
        "LISTING_VIEWS_TOTAL", "TOTAL_IMPRESSION_TOTAL", "SALES_CONVERSION_RATE",
        "LISTING_VIEWS_SOURCE_SEARCH_RESULTS_PAGE", "LISTING_VIEWS_SOURCE_DIRECT", "LISTING_VIEWS_SOURCE_STORE",
        "LISTING_VIEWS_SOURCE_OFF_EBAY", "LISTING_VIEWS_SOURCE_OTHER_EBAY",
    ];

    public async Task<EbayResult<List<EbayActiveItem>>> GetActiveItemsAsync(CancellationToken ct = default)
    {
        var all = new List<EbayActiveItem>();
        for (var page = 1; page <= MaxPages; page++)
        {
            var response = await api.SendTradingAsync("GetMyeBaySelling", ActiveListRequest(page), ct);
            if (response is null) return EbayResult<List<EbayActiveItem>>.Fail(EbayApi.NotConnected);
            if (!response.Ok) return EbayResult<List<EbayActiveItem>>.Fail($"eBay answered {(int)response.Status}.");
            var parsed = EbayEngagementParser.ParseActiveList(response.Body, out var pages, out var error);
            if (error is not null) return EbayResult<List<EbayActiveItem>>.Fail(error);
            all.AddRange(parsed);
            if (page >= pages) break;
        }
        return EbayResult<List<EbayActiveItem>>.Of(all);
    }

    public static string ActiveListRequest(int page) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <GetMyeBaySellingRequest xmlns="urn:ebay:apis:eBLBaseComponents">
          <ActiveList>
            <Include>true</Include>
            <IncludeWatchCount>true</IncludeWatchCount>
            <Pagination><EntriesPerPage>200</EntriesPerPage><PageNumber>{page.ToString(CultureInfo.InvariantCulture)}</PageNumber></Pagination>
          </ActiveList>
          <DetailLevel>ReturnAll</DetailLevel>
        </GetMyeBaySellingRequest>
        """;

    public async Task<EbayResult<List<EbayTrafficSnapshot>>> GetTrafficAsync(IReadOnlyList<string> itemIds, DateTime from, DateTime to,
        CancellationToken ct = default)
    {
        var all = new List<EbayTrafficSnapshot>();
        foreach (var batch in itemIds.Distinct().Chunk(TrafficBatch))
        {
            var filter = $"marketplace_ids:{{EBAY_US}},date_range:[{Day(from)}..{Day(to)}],listing_ids:{{{string.Join("|", batch)}}}";
            var url = $"{api.Api}/sell/analytics/v1/traffic_report?dimension=LISTING" +
                      $"&filter={Uri.EscapeDataString(filter)}&metric={string.Join(",", TrafficMetrics)}";
            var response = await api.SendAsync(HttpMethod.Get, url, ct: ct);
            if (response is null) return EbayResult<List<EbayTrafficSnapshot>>.Fail(EbayApi.NotConnected);
            if (!response.Ok) return EbayResult<List<EbayTrafficSnapshot>>.Fail(EbayApi.Describe(response));
            all.AddRange(EbayEngagementParser.ParseTraffic(response.Body));
        }
        return EbayResult<List<EbayTrafficSnapshot>>.Of(all);
    }

    private static string Day(DateTime d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
}

/// <summary>Pure readers of the selling list (XML) and the traffic report (JSON).</summary>
public static class EbayEngagementParser
{
    private static readonly XNamespace Ns = "urn:ebay:apis:eBLBaseComponents";

    public static List<EbayActiveItem> ParseActiveList(string xml, out int totalPages, out string? error)
    {
        totalPages = 1;
        error = null;
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (System.Xml.XmlException) { error = "eBay sent something that isn't a selling list."; return []; }

        var root = doc.Root!;
        var ack = root.Element(Ns + "Ack")?.Value;
        if (string.Equals(ack, "Failure", StringComparison.OrdinalIgnoreCase))
        {
            error = root.Elements(Ns + "Errors").Select(e => e.Element(Ns + "LongMessage")?.Value ?? e.Element(Ns + "ShortMessage")?.Value)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "eBay refused the selling list.";
            return [];
        }
        var active = root.Element(Ns + "ActiveList");
        if (active is null) return [];
        totalPages = int.TryParse(active.Element(Ns + "PaginationResult")?.Element(Ns + "TotalNumberOfPages")?.Value,
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? Math.Max(1, p) : 1;
        return active.Element(Ns + "ItemArray")?.Elements(Ns + "Item").Select(item =>
        {
            int Int(params string[] path)
            {
                XElement? e = item;
                foreach (var name in path) e = e?.Element(Ns + name);
                return int.TryParse(e?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
            }
            var quantity = Int("Quantity");
            var sold = Int("SellingStatus", "QuantitySold");
            var available = item.Element(Ns + "QuantityAvailable") is not null ? Int("QuantityAvailable") : Math.Max(0, quantity - sold);
            return new EbayActiveItem(item.Element(Ns + "ItemID")?.Value ?? "", Int("WatchCount"), available);
        }).Where(i => i.ItemId != "").ToList() ?? [];
    }

    public static List<EbayTrafficSnapshot> ParseTraffic(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var keys = root.Array("header", "metrics").Select(m => m.Str("key") ?? "").ToList();
        var result = new List<EbayTrafficSnapshot>();
        foreach (var record in root.Array("records"))
        {
            var itemId = record.Array("dimensionValues").Select(v => v.Str("value")).FirstOrDefault();
            if (string.IsNullOrEmpty(itemId)) continue;
            var values = record.Array("metricValues").Select(v => v.Str("value")).ToList();
            decimal Metric(string key)
            {
                var i = keys.IndexOf(key);
                return i >= 0 && i < values.Count ? EbayJson.ParseDecimal(values[i]) : 0m;
            }
            int Count(string key) => (int)Math.Round(Metric(key));
            var hasConversion = keys.Contains("SALES_CONVERSION_RATE");
            var conversion = Metric("SALES_CONVERSION_RATE");
            // eBay reports the rate as a percentage on some marketplaces: keep it a fraction.
            if (conversion > 1m) conversion /= 100m;
            result.Add(new EbayTrafficSnapshot(itemId, Count("LISTING_VIEWS_TOTAL"), Count("TOTAL_IMPRESSION_TOTAL"),
                hasConversion ? Math.Round(conversion, 6) : null,
                Count("LISTING_VIEWS_SOURCE_SEARCH_RESULTS_PAGE"), Count("LISTING_VIEWS_SOURCE_DIRECT"),
                Count("LISTING_VIEWS_SOURCE_STORE"), Count("LISTING_VIEWS_SOURCE_OFF_EBAY"), Count("LISTING_VIEWS_SOURCE_OTHER_EBAY")));
        }
        return result;
    }

    internal static string Escape(string s) => SecurityElement.Escape(s) ?? "";
}
