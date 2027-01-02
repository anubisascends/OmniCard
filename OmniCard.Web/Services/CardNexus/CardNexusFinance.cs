using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardNexus;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>
/// The money on CardNexus (issue #348): the balance, the sales under way and the monthly statements, read now and then, when
/// asked, and for the balance also from its webhook. Each part fails by itself: a key that may not read one of them still
/// gets the others, and orders and stock never wait for any.
/// </summary>
public sealed class CardNexusFinance(
    CardNexusApiClient api, CardNexusSettingsService settings, IDbContextFactory<OmniCardDbContext> factory, TimeProvider clock,
    ILogger<CardNexusFinance> logger)
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    /// <summary>How long a period's totals are shown again without asking CardNexus: every page view would be a call.</summary>
    private static readonly TimeSpan ReportLife = TimeSpan.FromMinutes(5);
    public static readonly string[] Periods =
        ["last_7_days", "last_30_days", "last_90_days", "this_month", "last_month", "this_year", "last_year", "custom"];
    public static readonly string[] StatementFormats = ["invoice", "csv"];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<string, (DateTime At, CardNexusSalesReport Report)> _reports = new();

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task RunDueAsync(CancellationToken ct = default)
    {
        foreach (var account in settings.Active().Where(a => a.PollingIntervalMinutes > 0
                     && (a.LastFinanceSyncAt is not DateTime last || Now - last >= Interval)))
            await SyncAsync(account, ct);
    }

    /// <summary>Reads everything now. Returns what went wrong, other than scopes the key lacks.</summary>
    public async Task<string?> SyncAsync(CardNexusSettings account, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            string? error = null;
            var missing = new List<string>();
            if (settings.ApiKey(account) is not { } key) error = CardNexusOrderSync.KeyUnreadable;
            else
            {
                async Task Part(string scope, Func<Task> read)
                {
                    try
                    {
                        await read();
                    }
                    catch (CardNexusApiException ex) when (ex.Status == HttpStatusCode.Forbidden && ex.Code == "FORBIDDEN")
                    {
                        missing.AddRange(ex.RequiredScopes.Count > 0 ? ex.RequiredScopes : [scope]);
                    }
                    catch (CardNexusApiException ex)
                    {
                        error ??= CardNexusSettingsService.Describe(ex);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogError(ex, "Reading CardNexus's money failed");
                        error ??= "Something went wrong; see the server log.";
                    }
                }
                await Part("financial:read", async () =>
                {
                    if (await api.GetBalanceAsync(key, ct) is { } balance) Keep(account, balance);
                });
                await Part("sales:read", () => ReadStatsAsync(account, key, ct));
                await Part("financial:read", async () => Keep(account, await api.GetStatementsAsync(key, ct)));
            }
            var now = Now;
            var scopes = missing.Count == 0 ? null : Cut(string.Join(' ', missing.Distinct()), 200);
            using var ctx = factory.CreateDbContext();
            // Unless its key was replaced meanwhile.
            Mine(ctx, account).ExecuteUpdate(s => s
                .SetProperty(x => x.LastFinanceSyncAt, now).SetProperty(x => x.LastFinanceSyncError, Cut(error, CardNexusSettings.MaxErrorLength))
                .SetProperty(x => x.FinanceMissingScopes, scopes));
            return error;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReadStatsAsync(CardNexusSettings account, string key, CancellationToken ct)
    {
        try
        {
            var stats = await api.GetSalesStatsAsync(key, ct);
            Change(account, b =>
            {
                (b.AwaitingShipmentCount, b.AwaitingShipmentValue) = (stats.AwaitingShipment.Count, stats.AwaitingShipment.Value.Amount);
                (b.ShippedCount, b.ShippedValue) = (stats.Shipped.Count, stats.Shipped.Value.Amount);
                (b.PendingFunds, b.StatsCurrency, b.StatsAt) = (stats.PendingFunds.Amount, Cut(stats.Currency, 3), Now);
            });
        }
        catch (CardNexusApiException ex) when (ex.Code == "NOT_A_SELLER")
        {
            // Nothing to count yet.
        }
    }

    private void Keep(CardNexusSettings account, CardNexusAccountBalance balance) => Change(account, b =>
    {
        var at = Utc(balance.UpdatedAt);
        if (b.UpdatedAt > at) return; // webhooks don't come in order
        (b.Available, b.Pending, b.Currency, b.UpdatedAt) = (balance.Available.Amount, balance.Pending.Amount, Cut(balance.Available.Currency, 3), at);
    });

    private void Change(CardNexusSettings account, Action<CardNexusBalance> change)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var ctx = factory.CreateDbContext();
            if (!Mine(ctx, account).Any()) return;
            var row = ctx.CardNexusBalances.FirstOrDefault(b => b.SettingsId == account.Id);
            if (row is null) ctx.CardNexusBalances.Add(row = new CardNexusBalance { SettingsId = account.Id });
            change(row);
            try
            {
                ctx.SaveChanges();
                return;
            }
            catch (DbUpdateException) when (attempt < 4)
            {
                // A webhook and the sync at the same moment.
            }
        }
    }

    private void Keep(CardNexusSettings account, IReadOnlyList<CardNexusStatement> statements)
    {
        using var ctx = factory.CreateDbContext();
        if (!Mine(ctx, account).Any()) return;
        var rows = ctx.CardNexusMonthlyReports.Where(r => r.SettingsId == account.Id).ToDictionary(r => r.ReportId);
        foreach (var s in statements.Where(s => s.Id.Length <= 200).DistinctBy(s => s.Id))
        {
            if (!rows.TryGetValue(s.Id, out var row))
                ctx.CardNexusMonthlyReports.Add(row = new CardNexusMonthlyReport { SettingsId = account.Id, ReportId = s.Id });
            (row.Year, row.Month, row.Status) = (s.Period.Year, s.Period.Month, Cut(s.Status, 20)!);
            (row.SellerFees, row.Currency) = (s.SellerFees?.Amount ?? 0m, Cut(s.SellerFees?.Currency ?? account.SellerCurrency, 3) ?? "");
            (row.OrderCount, row.PurchaseCount, row.HasInvoice, row.HasCsv) = (s.OrderCount, s.PurchaseCount, s.HasInvoice, s.HasCsv);
            (row.CreatedAt, row.SyncedAt) = (Utc(s.CreatedAt), Now);
        }
        ctx.SaveChanges();
    }

    private static IQueryable<CardNexusSettings> Mine(OmniCardDbContext ctx, CardNexusSettings account) =>
        ctx.CardNexusSettings.Where(s => s.Id == account.Id && s.EncryptedApiKey == account.EncryptedApiKey);

    /// <summary>A verified <c>balance.updated</c> webhook brings the balance itself, so it needs no scope and no call. False
    /// when it is another event.</summary>
    public bool Accept(CardNexusSettings account, JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
            || type.GetString() != "balance.updated") return false;
        if (!account.IsEnabled) return true;
        try
        {
            if (payload.TryGetProperty("data", out var data) && data.Deserialize<CardNexusAccountBalance>(Json) is { Available: not null, Pending: not null } balance)
            {
                Keep(account, balance);
                return true;
            }
        }
        catch (JsonException)
        {
        }
        logger.LogWarning("A CardNexus balance.updated webhook holds no balance OmniCard can read");
        return true;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The totals of a period. Throws <see cref="CheckoutException"/>, <see cref="CardNexusSettingsException"/> or
    /// <see cref="CardNexusApiException"/>.</summary>
    public async Task<CardNexusSalesReport> ReportAsync(CardNexusSettings account, string period, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        if (!Periods.Contains(period)) throw new CheckoutException(400, "Unknown period.");
        if (period != "custom") from = to = null;
        else if (from is null || to is null || to < from) throw new CheckoutException(400, "Pick a first and a last day, in that order.");
        var cacheKey = $"{account.Id}|{account.EncryptedApiKey}|{period}|{from:O}|{to:O}";
        if (_reports.TryGetValue(cacheKey, out var kept) && Now - kept.At < ReportLife) return kept.Report;
        var report = await api.GetSalesReportAsync(KeyOf(account), period, from, to, ct);
        foreach (var old in _reports.Where(r => Now - r.Value.At >= ReportLife).Select(r => r.Key).ToList()) _reports.TryRemove(old, out _);
        _reports[cacheKey] = (Now, report);
        return report;
    }

    /// <summary>A statement's file, read through a link that is used once and kept nowhere.</summary>
    public async Task<(byte[] Bytes, string? ContentType)> StatementAsync(CardNexusSettings account, string reportId, string format, CancellationToken ct = default) =>
        await api.DownloadAsync(await api.GetStatementUrlAsync(KeyOf(account), reportId, format, ct), ct);

    private string KeyOf(CardNexusSettings account) =>
        settings.ApiKey(account) ?? throw new CardNexusSettingsException(CardNexusOrderSync.KeyUnreadable);

    private static DateTime Utc(DateTime d) => d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : DateTime.SpecifyKind(d, DateTimeKind.Utc);
    private static string? Cut(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
