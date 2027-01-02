using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardNexus;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CardNexus;
using static OmniCard.Web.Api.Infrastructure.CardNexusRefusal;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Sales ▸ CardNexus money: balances, totals of a period, statements and what each order brought in
/// (<see cref="CardNexusFinance"/>).</summary>
[Route("api/cardnexus/financials")]
[ServerEditionOnly]
[RequirePermission(Permissions.ReportsFinancials)]
public sealed class CardNexusFinanceController(
    CardNexusFinance finance, CardNexusSettingsService settings, IDbContextFactory<OmniCardDbContext> factory, RequestSiteAccess siteAccess) : ApiControllerBase
{
    [HttpGet]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public ActionResult<IReadOnlyList<CardNexusFinanceAccountDto>> Get([FromQuery] int? siteId = null)
    {
        var accounts = Accounts(settings.Active(), siteId, siteAccess.Current.CanRead);
        var ids = accounts.Select(a => a.Id).ToList();
        using var ctx = factory.CreateDbContext();
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var balances = ctx.CardNexusBalances.AsNoTracking().Where(b => ids.Contains(b.SettingsId)).ToDictionary(b => b.SettingsId);
        var statements = ctx.CardNexusMonthlyReports.AsNoTracking().Where(r => ids.Contains(r.SettingsId)).ToList().ToLookup(r => r.SettingsId);
        return accounts.Select(a =>
        {
            var b = balances.GetValueOrDefault(a.Id);
            var mine = statements[a.Id].OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).ThenByDescending(r => r.Id).ToList();
            var since = mine.Count == 0 ? DateTime.MaxValue : new DateTime(mine[^1].Year, mine[^1].Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var fees = ctx.CardNexusOrders.AsNoTracking().Where(o => o.AccountSiteId == a.SiteId && o.PaidOutAt >= since)
                .Select(o => new { At = o.PaidOutAt!.Value, o.SellerFee, o.Currency }).ToList()
                .GroupBy(o => (o.At.Year, o.At.Month, o.Currency)).ToDictionary(g => g.Key, g => g.Sum(o => o.SellerFee));
            return new CardNexusFinanceAccountDto(a.Id, a.SiteId, a.SiteId is int own ? sites.GetValueOrDefault(own) : null, a.SellerUsername)
            {
                Currency = b?.Currency ?? b?.StatsCurrency ?? a.SellerCurrency,
                Available = b?.Available,
                Pending = b?.Pending,
                BalanceAt = Utc(b?.UpdatedAt),
                UnderWay = b?.StatsAt is null ? null
                    : new CardNexusUnderWayDto(b.AwaitingShipmentCount, b.AwaitingShipmentValue, b.ShippedCount, b.ShippedValue, b.PendingFunds),
                LastSyncAt = Utc(a.LastFinanceSyncAt),
                LastError = a.LastFinanceSyncError,
                MissingScopes = Missing(a, a.FinanceMissingScopes, "financial:read", "sales:read"),
                Statements = mine.Select(r => new CardNexusStatementDto(r.Id, r.Year, r.Month, r.Status, r.SellerFees, r.Currency, r.OrderCount,
                    r.HasInvoice, r.HasCsv, fees.TryGetValue((r.Year, r.Month, r.Currency), out var ours) ? ours : null)).ToList(),
            };
        }).ToList();
    }

    /// <summary>Reads balances and statements from CardNexus now.</summary>
    [HttpPost("sync")]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public async Task<ActionResult<IReadOnlyList<CardNexusFinanceAccountDto>>> Sync([FromQuery] int? siteId = null, CancellationToken ct = default)
    {
        foreach (var account in Accounts(settings.Active(), siteId, siteAccess.Current.CanRead)) await finance.SyncAsync(account, ct);
        return Get(siteId);
    }

    /// <summary>The totals of a period: one of <see cref="CardNexusFinance.Periods"/>, "custom" with both days.</summary>
    [HttpGet("{settingsId:int}/report")]
    public async Task<ActionResult<CardNexusReportDto>> Report(int settingsId, [FromQuery] string period = "last_30_days",
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, CancellationToken ct = default)
    {
        if (Account(settingsId) is not { } account) return NotFound(new { error = "Not found." });
        try
        {
            var r = await finance.ReportAsync(account, period, from, to, ct);
            var t = r.Totals;
            return new CardNexusReportDto(r.Currency, Day(r.Period.From), Day(r.Period.To), t.Orders, t.Cards, t.Revenue.Amount, t.ItemSales.Amount,
                t.Shipping.Amount, t.Refunded.Amount, t.SellerFees.Amount, t.Net.Amount, t.CancelledOrders, r.Excluded?.OtherCurrencyOrders ?? 0);
        }
        catch (Exception ex) when (Of(ex) is { } refusal)
        {
            return refusal;
        }
    }

    private static string Day(string date) => date.Length > 10 ? date[..10] : date;

    /// <summary>A statement's "invoice" (PDF) or "csv".</summary>
    [HttpGet("statements/{id:int}/{format}")]
    public async Task<ActionResult> Statement(int id, string format, CancellationToken ct)
    {
        if (!CardNexusFinance.StatementFormats.Contains(format)) return NotFound(new { error = "Not found." });
        CardNexusMonthlyReport? row;
        using (var ctx = factory.CreateDbContext())
            row = ctx.CardNexusMonthlyReports.AsNoTracking().FirstOrDefault(r => r.Id == id);
        if (row is null || Account(row.SettingsId) is not { } account) return NotFound(new { error = "Not found." });
        try
        {
            var (bytes, type) = await finance.StatementAsync(account, row.ReportId, format, ct);
            Response.Headers.CacheControl = "no-store";
            var name = $"cardnexus-{row.Year}-{row.Month:00}";
            // Someone else's file on OmniCard's own address: always saved, never shown as a page.
            return format == "csv" ? File(bytes, "text/csv", name + ".csv")
                : type == "application/pdf" ? File(bytes, type, name + ".pdf")
                : File(bytes, "application/octet-stream", name);
        }
        catch (CardNexusApiException ex) when (ex.Code == "REPORT_NOT_READY")
        {
            return Conflict(new { error = "CardNexus is still making this statement. Try again later.", reason = "notReady" });
        }
        catch (Exception ex) when (Of(ex) is { } refusal)
        {
            return refusal;
        }
    }

    /// <summary>What the orders brought in, newest first.</summary>
    [HttpGet("orders")]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public ActionResult<CardNexusOrderMoneyPageDto> Orders([FromQuery] int? siteId = null, [FromQuery] bool unpaidOnly = false,
        [FromQuery] int skip = 0, [FromQuery] int take = 25)
    {
        take = Math.Clamp(take, 1, 200);
        skip = Math.Max(0, skip);
        var scope = siteAccess.Current.ScopeTo(siteId);
        using var ctx = factory.CreateDbContext();
        var rows = ctx.CardNexusOrders.AsNoTracking().Where(c => !c.Status.StartsWith("cancelled") && c.Status != CardNexusSaleStatus.PendingPayment);
        // An order that is gone belongs to no site: only somebody who sees every site is shown it.
        if (scope is not null) rows = rows.Where(c => ctx.Orders.Any(o => o.Id == c.OrderId && scope.Contains(o.SiteId)));
        if (unpaidOnly) rows = rows.Where(c => c.PaidOutAt == null);
        var total = rows.Count();
        var page = rows.OrderByDescending(c => c.PlacedAt).ThenByDescending(c => c.Id).Skip(skip).Take(take).ToList();

        var orderIds = page.Select(c => c.OrderId).OfType<int>().ToList();
        var known = ctx.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => o.Id).ToHashSet();
        var costs = ctx.OrderLines.AsNoTracking().Where(l => orderIds.Contains(l.OrderId)).Select(l => new
            {
                l.OrderId, l.Quantity, Cost = l.UnitCostSnapshot ?? ctx.Lots.Where(x => x.Id == l.LotId).Select(x => x.UnitCost).FirstOrDefault(),
            }).ToList()
            .Where(l => l.Cost is not null).GroupBy(l => l.OrderId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity * l.Cost!.Value));
        return new CardNexusOrderMoneyPageDto(total, skip, take, page.Select(c =>
        {
            var shipping = c.ShippingManagedByCardNexus ? 0m : c.ShippingAmount;
            var orderId = c.OrderId is int id && known.Contains(id) ? id : (int?)null;
            var net = c.PayoutAmount ?? c.Subtotal + shipping - c.SellerFee - c.Refunded;
            return new CardNexusOrderMoneyDto(orderId, c.OrderNumber, Utc(c.PlacedAt)!.Value, c.Status, c.Currency, c.Subtotal, shipping, c.SellerFee,
                c.Refunded, net, c.PayoutAmount is not null, Utc(c.PaidOutAt),
                orderId is int o && costs.TryGetValue(o, out var cost) ? cost : null,
                c.ExchangeRate is null ? null : c.ToStore(net));
        }).ToList());
    }

    private CardNexusSettings? Account(int id) => Accounts(settings.Active(), null, siteAccess.Current.CanRead).FirstOrDefault(a => a.Id == id);
}
