using System.Text.Json;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>Finances API calls (served from eBay's <c>apiz</c> host): payouts, transactions and the funds summary.</summary>
public sealed class EbayFinancesClient(EbayApi api) : IEbayFinancesClient
{
    private const int MaxPages = 20;
    private static readonly Dictionary<string, string> Marketplace = new() { ["X-EBAY-C-MARKETPLACE-ID"] = "EBAY_US" };

    public async Task<EbayResult<List<EbayPayoutSnapshot>>> GetPayoutsAsync(DateTime from, CancellationToken ct = default)
    {
        var filter = Uri.EscapeDataString($"payoutDate:[{EbayFulfillmentClient.Iso(from)}..]");
        var url = $"{api.Apiz}/sell/finances/v1/payout?filter={filter}&limit=200&sort=payoutDate";
        var all = new List<EbayPayoutSnapshot>();
        for (var page = 0; page < MaxPages && url is not null; page++)
        {
            var response = await api.SendAsync(HttpMethod.Get, url, headers: Marketplace, ct: ct);
            if (response is null) return EbayResult<List<EbayPayoutSnapshot>>.Fail(EbayApi.NotConnected);
            if (!response.Ok) return EbayResult<List<EbayPayoutSnapshot>>.Fail(EbayApi.Describe(response));
            all.AddRange(EbayFinanceParser.ParsePayouts(response.Body, out var next));
            url = next;
        }
        return EbayResult<List<EbayPayoutSnapshot>>.Of(all);
    }

    public async Task<EbayResult<List<EbayTransactionSnapshot>>> GetTransactionsAsync(DateTime from, CancellationToken ct = default)
    {
        var filter = Uri.EscapeDataString($"transactionDate:[{EbayFulfillmentClient.Iso(from)}..]");
        var url = $"{api.Apiz}/sell/finances/v1/transaction?filter={filter}&limit=1000";
        var all = new List<EbayTransactionSnapshot>();
        for (var page = 0; page < MaxPages && url is not null; page++)
        {
            var response = await api.SendAsync(HttpMethod.Get, url, headers: Marketplace, ct: ct);
            if (response is null) return EbayResult<List<EbayTransactionSnapshot>>.Fail(EbayApi.NotConnected);
            if (!response.Ok) return EbayResult<List<EbayTransactionSnapshot>>.Fail(EbayApi.Describe(response));
            all.AddRange(EbayFinanceParser.ParseTransactions(response.Body, out var next));
            url = next;
        }
        return EbayResult<List<EbayTransactionSnapshot>>.Of(all);
    }

    public async Task<EbayResult<EbayFundsSummary>> GetFundsSummaryAsync(CancellationToken ct = default)
    {
        var response = await api.SendAsync(HttpMethod.Get, $"{api.Apiz}/sell/finances/v1/seller_funds_summary", headers: Marketplace, ct: ct);
        if (response is null) return EbayResult<EbayFundsSummary>.Fail(EbayApi.NotConnected);
        if (!response.Ok) return EbayResult<EbayFundsSummary>.Fail(EbayApi.Describe(response));
        return EbayResult<EbayFundsSummary>.Of(EbayFinanceParser.ParseFunds(response.Body, DateTime.UtcNow));
    }
}

/// <summary>Pure readers of the Finances API's JSON.</summary>
public static class EbayFinanceParser
{
    public static List<EbayPayoutSnapshot> ParsePayouts(string json, out string? next)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        next = NullIfBlank(root.Str("next"));
        return root.Array("payouts").Select(p =>
        {
            var instrument = p.Prop("payoutInstrument");
            var instrumentText = instrument is { } i
                ? string.Join(" · ", new[]
                {
                    i.Str("instrumentType"),
                    i.Str("nickname"),
                    i.Str("accountLastFourDigits") is { Length: > 0 } last4 ? $"••{last4}" : null,
                }.Where(s => !string.IsNullOrWhiteSpace(s)))
                : null;
            return new EbayPayoutSnapshot(
                p.Str("payoutId") ?? "",
                p.Str("payoutStatus") ?? "",
                p.Date("payoutDate") ?? p.Date("lastAttemptedPayoutDate"),
                p.Money("amount"),
                p.Currency("amount") ?? "USD",
                p.Int("transactionCount"),
                NullIfBlank(p.Str("bankReference") ?? p.Str("payoutReference")),
                NullIfBlank(instrumentText));
        }).Where(p => p.PayoutId != "").ToList();
    }

    public static List<EbayTransactionSnapshot> ParseTransactions(string json, out string? next)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        next = NullIfBlank(root.Str("next"));
        return root.Array("transactions").Select(t =>
        {
            var debit = string.Equals(t.Str("bookingEntry"), "DEBIT", StringComparison.OrdinalIgnoreCase);
            var amount = t.Money("amount");
            // Non-sale charges (ad fees…) name their order in references, not orderId.
            var orderId = NullIfBlank(t.Str("orderId"))
                ?? t.Array("references")
                    .Where(r => string.Equals(r.Str("referenceType"), "ORDER_ID", StringComparison.OrdinalIgnoreCase))
                    .Select(r => r.Str("referenceId"))
                    .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            return new EbayTransactionSnapshot(
                t.Str("transactionId") ?? "",
                t.Str("transactionType") ?? "",
                t.Str("transactionStatus"),
                t.Date("transactionDate") ?? DateTime.UtcNow,
                debit ? -amount : amount,
                t.Money("totalFeeAmount"),
                t.Currency("amount") ?? "USD",
                orderId,
                NullIfBlank(t.Str("payoutId")),
                NullIfBlank(t.Str("feeType") ?? t.Str("transactionMemo")));
        }).Where(t => t.TransactionId != "" && t.TransactionType != "").ToList();
    }

    public static EbayFundsSummary ParseFunds(string json, DateTime at)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        return new EbayFundsSummary(r.Money("totalFunds"), r.Money("availableFunds"), r.Money("processingFunds"),
            r.Money("fundsOnHold"), r.Currency("totalFunds") ?? "USD", at);
    }

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
