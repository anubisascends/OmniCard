using System.Collections.Concurrent;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Sales.CardNexus;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>
/// Turns the amounts of CardNexus sales made in another currency into the store's own, at the rate of the day each sale was
/// made (issue #348). A sale comes in without waiting for this, so its copies are reserved at once: until its rate is known
/// the numbers count as they are, and this tries again. Only a currency and a day are ever sent to the rate service.
/// Prices that go to CardNexus are turned the other way, at the rate of today (<see cref="TodayAsync"/>).
/// </summary>
public sealed class CardNexusExchange(
    IHttpClientFactory http, IConfiguration configuration, IDbContextFactory<OmniCardDbContext> factory, TimeProvider clock,
    ILogger<CardNexusExchange> logger)
{
    public const string BaseUrlKey = "ExchangeRates:BaseUrl";
    /// <summary>Free, without a key; has every currency CardNexus sells in, and on a day without trading the last rate.</summary>
    public const string DefaultBaseUrl = "https://api.frankfurter.dev/v2";
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>A currency and day that gave no rate isn't asked for again before this.</summary>
    private readonly ConcurrentDictionary<(string Currency, DateOnly Day), DateTime> _notBefore = new();
    private readonly ConcurrentDictionary<string, (DateOnly Day, decimal Rate)> _latest = new();
    /// <summary>How long prices go by the last rate when today's can't be read.</summary>
    private const int LatestLifeDays = 7;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Converts every sale that has no rate yet. Called only by the order sync, which runs one thing at a time.</summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        List<(int Id, string Currency, DateOnly Day)> waiting;
        using (var ctx = factory.CreateDbContext())
            waiting = ctx.CardNexusOrders.AsNoTracking()
                .Where(o => o.ExchangeRate == null && o.Currency != CardNexusOrder.StoreCurrency && o.Currency != "")
                .Select(o => new { o.Id, o.Currency, o.PlacedAt }).ToList()
                .ConvertAll(o => (o.Id, o.Currency, DateOnly.FromDateTime(o.PlacedAt)));
        foreach (var group in waiting.GroupBy(o => (o.Currency, o.Day)))
        {
            if (await TryRateAsync(group.Key.Currency, group.Key.Day, ct) is not decimal rate) continue;
            foreach (var (id, _, _) in group) Convert(id, rate);
        }
    }

    /// <summary>What one unit of <paramref name="currency"/> is worth today: read once a day, else the last one known. Null when
    /// there is none to go by.</summary>
    public async Task<decimal?> TodayAsync(string currency, CancellationToken ct = default)
    {
        if (currency == CardNexusOrder.StoreCurrency) return 1m;
        var today = DateOnly.FromDateTime(Now);
        var known = _latest.TryGetValue(currency, out var latest);
        if (known && latest.Day == today) return latest.Rate;
        if (await TryRateAsync(currency, today, ct) is decimal rate)
        {
            _latest[currency] = (today, rate);
            return rate;
        }
        return known && latest.Day >= today.AddDays(-LatestLifeDays) ? latest.Rate : null;
    }

    /// <summary>A price of OmniCard's in a currency worth <paramref name="rate"/>; never nothing.</summary>
    public static decimal FromStore(decimal price, decimal rate) => Math.Max(0.01m, Math.Round(price / rate, 2, MidpointRounding.AwayFromZero));

    private async Task<decimal?> TryRateAsync(string currency, DateOnly day, CancellationToken ct)
    {
        if (Now < _notBefore.GetValueOrDefault((currency, day))) return null;
        var rate = await RateAsync(currency, day, ct);
        if (rate is null) _notBefore[(currency, day)] = Now + RetryAfter;
        else _notBefore.TryRemove((currency, day), out _);
        return rate;
    }

    private void Convert(int id, decimal rate)
    {
        using var ctx = factory.CreateDbContext();
        if (ctx.CardNexusOrders.Include(o => o.Lines).FirstOrDefault(o => o.Id == id) is not { ExchangeRate: null } row) return;
        var order = ctx.Orders.FirstOrDefault(o => o.Id == row.OrderId);
        var lines = order is null ? [] : ctx.OrderLines.Where(l => l.OrderId == order.Id).ToList();
        CardNexusOrderImporter.Convert(row, order, lines, rate);
        try
        {
            ctx.SaveChanges();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Somebody is editing the order: the next run converts it.
        }
    }

    /// <summary>What one unit of <paramref name="currency"/> was worth that day; null when that can't be found out now.</summary>
    private async Task<decimal?> RateAsync(string currency, DateOnly day, CancellationToken ct)
    {
        try
        {
            var root = (configuration[BaseUrlKey] is { Length: > 0 } set ? set : DefaultBaseUrl).TrimEnd('/');
            using var client = http.CreateClient();
            client.Timeout = Timeout;
            var rates = await client.GetFromJsonAsync<List<Quote>>(
                $"{root}/rates?base={Uri.EscapeDataString(currency)}&quotes={CardNexusOrder.StoreCurrency}&date={day:yyyy-MM-dd}", ct);
            if (rates?.FirstOrDefault(r => r.Base == currency && r.To == CardNexusOrder.StoreCurrency) is { Rate: > 0m } found) return found.Rate;
            logger.LogWarning("No exchange rate for {Currency} on {Day}", currency, day);
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "The exchange rate for {Currency} on {Day} couldn't be read; trying again later", currency, day);
        }
        return null;
    }

    private sealed record Quote(string Base, [property: System.Text.Json.Serialization.JsonPropertyName("quote")] string To, decimal Rate);
}
