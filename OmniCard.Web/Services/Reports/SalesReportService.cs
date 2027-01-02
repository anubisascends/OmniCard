using OmniCard.Shared.Pricing;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;

namespace OmniCard.Web.Services.Reports;

/// <summary>A request the reports can't answer (bad dates, unknown period or breakdown): a 400.</summary>
public sealed class ReportRequestException(string message) : Exception(message);

/// <summary>
/// Reports ▸ Sales, Payments, Stock aging and Sealed stock, plus the daily journal CSV. Every figure is built from
/// <b>facts</b>: one per order line sold, per return line, per order (shipping, fees) and per Sell movement with no
/// order line. A line is sold when its stock went out (<see cref="OrderLine.StockRecordedAt"/>), or, with no stock,
/// when its Shipped/Completed order was completed or shipped — the moment <c>GetRealized</c> counts it, so the two
/// agree. Money is before tax; gift cards sold are not sales (spending one is a tender). Days split at midnight in
/// the server's time zone; weeks start on Monday.
/// </summary>
public sealed class SalesReportService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IEnumerable<ICardGameService> gameServices,
    TimeProvider? clock = null,
    IBulkPricingSettingsService? bulk = null,
    OmniCard.Web.Data.AppEdition? edition = null)
{
    public const int MaxDays = 3660;
    public const int MaxOldest = 500;
    public static readonly string[] Periods = ["day", "week", "month", "total"];
    public static readonly string[] Breakdowns = ["channel", "site", "game", "category", "cashier", "department"];
    public static readonly string[] DepartmentStatuses = ["all", "active", "archived"];
    /// <summary>Upper bounds of the aging buckets in days (the last bucket is everything older).</summary>
    public static readonly int[] AgingBuckets = [30, 90, 180, 365];

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    /// <summary>OmniCard Personal has no write-offs or shrinkage: its reports leave out any recorded earlier.</summary>
    private readonly bool _writeOffs = edition?.IsPersonal != true;
    private readonly Dictionary<CardGame, ICardGameService> _games =
        gameServices.GroupBy(g => g.Game).ToDictionary(g => g.Key, g => g.First());

    /// <summary>One piece of a sale or return. <see cref="Sale"/> facts count their order.</summary>
    internal sealed record Fact(
        DateTime At, bool Sale, int? OrderId, int? ReturnId, int SiteId, string? Channel, string? Game, string? Category,
        string? Cashier, int Items, decimal Gross, decimal Discounts, decimal Returns, decimal Tax, decimal Shipping,
        decimal Fees, decimal ShippingCost, decimal Cost, decimal GiftCards, decimal Refund = 0m, int? DepartmentId = null,
        decimal Shrinkage = 0m)
    {
        /// <summary>The rate (percent) the line was taxed at; null when it wasn't taxed.</summary>
        public decimal? TaxRate { get; init; }
        /// <summary>Why a sold line wasn't taxed (<see cref="UntaxedReasons"/>); null when it was.</summary>
        public string? Untaxed { get; init; }
        /// <summary>The order's own amounts (shipping, fees, an import's value), once per order.</summary>
        public bool OrderLevel { get; init; }
    }

    /// <summary>Why a line carried no sales tax.</summary>
    internal static class UntaxedReasons
    {
        public const string ExemptSale = "ExemptSale";
        public const string NonTaxableItem = "NonTaxableItem";
        public const string ZeroRate = "ZeroRate";
        public const string NotCalculated = "NotCalculated";
        public const string Shipping = "Shipping";
    }

    /// <summary>The rate a sold line was taxed at, or why it wasn't.</summary>
    private static (decimal? Rate, string? Untaxed) TaxOf(Order order, OrderLine line, decimal tax)
    {
        if (tax != 0m) return (line.TaxRatePercent ?? order.TaxRate, null);
        if (order.TaxExempt) return (null, UntaxedReasons.ExemptSale);
        if (!line.Taxable) return (null, UntaxedReasons.NonTaxableItem);
        // Taxed, but too little for a cent.
        if (line.TaxRatePercent is > 0m) return (line.TaxRatePercent, null);
        return (null, line.TaxRatePercent is null ? UntaxedReasons.NotCalculated : UntaxedReasons.ZeroRate);
    }

    // ── Sales ────────────────────────────────────────────────────────────────────────────────────────

    public SalesReportDto Sales(SalesReportRequest request, IReadOnlyCollection<int>? siteIds)
    {
        var period = (request.Period ?? "day").ToLowerInvariant();
        if (!Periods.Contains(period)) throw new ReportRequestException($"Unknown period '{request.Period}'.");
        var breakdown = string.IsNullOrWhiteSpace(request.Breakdown) ? null : request.Breakdown.ToLowerInvariant();
        if (breakdown is not null && !Breakdowns.Contains(breakdown))
            throw new ReportRequestException($"Unknown breakdown '{request.Breakdown}'.");
        var (fromUtc, toUtc) = Range(request.From, request.To);

        using var ctx = dbFactory.CreateDbContext();
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var departmentNames = ctx.Departments.AsNoTracking().ToDictionary(d => d.Id, d => d.Name);
        var facts = Facts(ctx, fromUtc, toUtc, siteIds);
        if (_writeOffs) facts.AddRange(ShrinkageFacts(ctx, fromUtc, toUtc, siteIds));

        string? KeyOf(Fact f) => breakdown switch
        {
            "channel" => f.Channel,
            "site" => siteNames.GetValueOrDefault(f.SiteId) ?? $"#{f.SiteId}",
            "game" => f.Game,
            "category" => f.Category,
            "cashier" => f.Cashier,
            "department" => f.DepartmentId is int d ? departmentNames.GetValueOrDefault(d) ?? $"#{d}" : null,
            _ => null,
        };

        var rows = facts
            .GroupBy(f => (Period: PeriodStart(f.At, period), Key: KeyOf(f)))
            .Select(g => Row(g.Key.Period, g.Key.Key, g.ToList()))
            .OrderBy(r => r.Period ?? DateOnly.MinValue)
            .ThenBy(r => r.Key is null ? 1 : 0)
            .ThenBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new SalesReportDto(rows, Row(null, null, facts), Tenders(ctx, fromUtc, toUtc, siteIds));
    }

    private static SalesReportRowDto Row(DateOnly? period, string? key, IReadOnlyList<Fact> facts)
    {
        static decimal R(decimal v) => CheckoutMath.Round(v);
        var gross = R(facts.Sum(f => f.Gross));
        var discounts = R(facts.Sum(f => f.Discounts));
        var returns = R(facts.Sum(f => f.Returns));
        var net = gross - discounts - returns;
        var cost = R(facts.Sum(f => f.Cost));
        var shipping = R(facts.Sum(f => f.Shipping));
        var fees = R(facts.Sum(f => f.Fees));
        var shippingCost = R(facts.Sum(f => f.ShippingCost));
        var margin = net - cost;
        var shrinkage = R(facts.Sum(f => f.Shrinkage));
        return new SalesReportRowDto(
            period, key,
            facts.Where(f => f.Sale && f.OrderId is not null).Select(f => f.OrderId).Distinct().Count(),
            facts.Sum(f => f.Items), gross, discounts, returns, net, R(facts.Sum(f => f.Tax)), shipping, fees,
            shippingCost, cost, margin, net == 0m ? null : Math.Round(margin / net, 4),
            margin + shipping - fees - shippingCost - shrinkage, R(facts.Sum(f => f.GiftCards)), shrinkage);
    }

    /// <summary>
    /// Non-voided shrinkage (stolen, lost, damaged) that happened in the range, as facts that only carry
    /// <see cref="Fact.Shrinkage"/> (the loss at cost) — so the sales report's profit is net of it, like the
    /// Dashboard P&amp;L. Gifts and other write-offs are not shrinkage. Only the sales report adds these:
    /// department sales and shift reports are about money taken.
    /// </summary>
    internal static List<Fact> ShrinkageFacts(OmniCardDbContext ctx, DateTime fromUtc, DateTime toUtc, IReadOnlyCollection<int>? siteIds)
    {
        var reasons = WriteOffReasons.Shrinkage.ToList();
        var rows = ctx.InventoryWriteOffs.AsNoTracking()
            .Where(w => w.VoidedAt == null && reasons.Contains(w.Reason) && w.OccurredAt >= fromUtc && w.OccurredAt < toUtc)
            .Select(w => new { w.OccurredAt, w.SiteId, w.ProductId, w.Game, w.Category, w.Quantity, w.UnitCost })
            .ToList()
            .Where(w => siteIds is null || siteIds.Contains(w.SiteId))
            .ToList();
        if (rows.Count == 0) return [];
        var productIds = rows.Select(r => r.ProductId).Distinct().ToList();
        var departments = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, p.DepartmentId }).ToList().ToDictionary(p => p.Id, p => p.DepartmentId);
        return rows.Select(w => new Fact(
                w.OccurredAt, false, null, null, w.SiteId, null, w.Game.ToString(), w.Category.ToString(), null,
                0, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m,
                DepartmentId: departments.GetValueOrDefault(w.ProductId) ?? OmniCard.Shared.Inventory.Departments.DefaultIdFor(w.Category),
                Shrinkage: ShrinkageMath.Loss(w.Quantity, w.UnitCost)))
            .ToList();
    }

    private static List<TenderReportRowDto> Tenders(OmniCardDbContext ctx, DateTime fromUtc, DateTime toUtc, IReadOnlyCollection<int>? siteIds)
    {
        var payments = (from p in ctx.OrderPayments.AsNoTracking()
                        join o in ctx.Orders.AsNoTracking() on p.OrderId equals o.Id
                        where p.CreatedAt >= fromUtc && p.CreatedAt < toUtc
                        select new { p.Tender, p.Amount, o.SiteId }).ToList()
            .Where(p => siteIds is null || siteIds.Contains(p.SiteId))
            .ToList();
        return payments.GroupBy(p => p.Tender)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var taken = g.Where(p => p.Amount > 0m).Sum(p => p.Amount);
                var refunded = -g.Where(p => p.Amount < 0m).Sum(p => p.Amount);
                return new TenderReportRowDto(g.Key.ToString(), g.Count(p => p.Amount > 0m), taken, refunded, taken - refunded);
            })
            .ToList();
    }

    // ── Sales by department ──────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sales per department between two days: gross, discounts, returns (refunds before tax), net, tax collected,
    /// units (net of copies returned to stock), transactions (orders, plus each sale with no order) and each
    /// department's share of net sales. A line counts under the department recorded when it sold, else its
    /// product's. <see cref="DepartmentReportRequest.Status"/> keeps active or archived departments (an archived
    /// one shows while it has sales in the range); <see cref="DepartmentReportRequest.Tender"/> keeps orders paid
    /// at least partly that way. Gift cards sold are not sales, so they have no department.
    /// </summary>
    public DepartmentReportDto Departments(DepartmentReportRequest request, IReadOnlyCollection<int>? siteIds)
    {
        var status = string.IsNullOrWhiteSpace(request.Status) ? "all" : request.Status.ToLowerInvariant();
        if (!DepartmentStatuses.Contains(status)) throw new ReportRequestException($"Unknown status '{request.Status}'.");
        PaymentTender? tender = null;
        if (!string.IsNullOrWhiteSpace(request.Tender))
            tender = Enum.TryParse<PaymentTender>(request.Tender, ignoreCase: true, out var t) && Enum.IsDefined(t) ? t
                : throw new ReportRequestException($"Unknown payment method '{request.Tender}'.");
        var (fromUtc, toUtc) = Range(request.From, request.To);

        using var ctx = dbFactory.CreateDbContext();
        var departments = ctx.Departments.AsNoTracking().ToDictionary(d => d.Id);
        var facts = Facts(ctx, fromUtc, toUtc, siteIds)
            .Where(f => f.Items != 0 || f.Gross != 0m || f.Discounts != 0m || f.Returns != 0m || f.Tax != 0m)
            .ToList();
        if (tender is PaymentTender paidWith)
        {
            var orderIds = facts.Where(f => f.OrderId is not null).Select(f => f.OrderId!.Value).Distinct().ToList();
            var paid = ctx.OrderPayments.AsNoTracking()
                .Where(p => orderIds.Contains(p.OrderId) && p.Tender == paidWith && p.Amount > 0m)
                .Select(p => p.OrderId).Distinct().ToHashSet();
            facts = facts.Where(f => f.OrderId is int id && paid.Contains(id)).ToList();
        }

        bool Keep(int? id) =>
            status == "all"
            || (id is int d && departments.TryGetValue(d, out var dep) ? dep.IsActive : true) == (status == "active");

        facts = facts.Where(f => Keep(f.DepartmentId)).ToList();
        var groups = facts.GroupBy(f => f.DepartmentId).ToDictionary(g => g.Key, g => g.ToList());
        // Active departments show even with no sales (unless only archived ones were asked for).
        if (status != "archived" && tender is null)
            foreach (var d in departments.Values.Where(d => d.IsActive))
                groups.TryAdd(d.Id, []);

        var totalNet = CheckoutMath.Round(facts.Sum(f => f.Gross - f.Discounts - f.Returns));
        var rows = groups
            .Select(g =>
            {
                var department = g.Key is int id ? departments.GetValueOrDefault(id) : null;
                return DepartmentRow(g.Key, department?.Name ?? (g.Key is int missing ? $"#{missing}" : null),
                    department?.IsActive ?? true, department?.SortOrder ?? int.MaxValue, g.Value, totalNet);
            })
            .OrderBy(r => r.SortOrder)
            .ThenBy(r => r.Row.Name, StringComparer.OrdinalIgnoreCase)
            .Select(r => r.Row)
            .ToList();
        return new DepartmentReportDto(rows, DepartmentRow(null, null, true, 0, facts, totalNet).Row);
    }

    private static (DepartmentReportRowDto Row, int SortOrder) DepartmentRow(
        int? id, string? name, bool active, int sortOrder, IReadOnlyList<Fact> facts, decimal totalNet)
    {
        static decimal R(decimal v) => CheckoutMath.Round(v);
        var gross = R(facts.Sum(f => f.Gross));
        var discounts = R(facts.Sum(f => f.Discounts));
        var returns = R(facts.Sum(f => f.Returns));
        var net = gross - discounts - returns;
        var transactions = facts.Where(f => f.Sale && f.OrderId is not null).Select(f => f.OrderId).Distinct().Count()
                           + facts.Count(f => f.Sale && f.OrderId is null);
        return (new DepartmentReportRowDto(id, name, active, transactions, facts.Sum(f => f.Items), gross, discounts, returns,
            net, R(facts.Sum(f => f.Tax)), totalNet == 0m ? null : Math.Round(net / totalNet, 4)), sortOrder);
    }

    public static readonly string[] DepartmentColumns =
        ["Department", "Status", "Transactions", "Units", "Gross sales", "Discounts", "Returns", "Net sales", "Tax", "Share of net sales"];

    /// <summary>The Sales by Department report as CSV (the rows, then a Total row).</summary>
    public string DepartmentsCsv(DepartmentReportRequest request, IReadOnlyCollection<int>? siteIds)
    {
        var report = Departments(request, siteIds);
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(',', DepartmentColumns.Select(Escape)));
        string[] Cells(DepartmentReportRowDto r, string name, string state) =>
        [
            name, state, r.Transactions.ToString(CultureInfo.InvariantCulture), r.Units.ToString(CultureInfo.InvariantCulture),
            Money(r.Gross), Money(r.Discounts), Money(r.Returns), Money(r.NetSales), Money(r.Tax),
            r.Share is decimal share ? (share * 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%" : "",
        ];
        foreach (var row in report.Rows)
            csv.AppendLine(string.Join(',', Cells(row, row.Name ?? "No department", row.IsActive ? "Active" : "Archived").Select(Escape)));
        csv.AppendLine(string.Join(',', Cells(report.Totals, "Total", "").Select(Escape)));
        return csv.ToString();
    }

    /// <summary>Every sale, return and order-level amount between <paramref name="fromUtc"/> (included) and
    /// <paramref name="toUtc"/> (excluded) in the sites (null = all).</summary>
    internal List<Fact> Facts(OmniCardDbContext ctx, DateTime fromUtc, DateTime toUtc, IReadOnlyCollection<int>? siteIds)
    {
        bool InScope(int site) => siteIds is null || siteIds.Contains(site);
        var facts = new List<Fact>();

        // Orders with something sold in the range: a line whose stock went out then, or a Shipped/Completed order
        // completed/shipped then (its lines without stock, shipping and fees).
        var stockOrderIds = ctx.OrderLines.Where(l => l.StockRecordedAt >= fromUtc && l.StockRecordedAt < toUtc).Select(l => l.OrderId);
        var orders = ctx.Orders.AsNoTracking()
            .Where(o => stockOrderIds.Contains(o.Id)
                        || ((o.Status == OrderStatus.Shipped || o.Status == OrderStatus.Completed)
                            && (o.CompletedAt ?? o.ShippedAt ?? (DateTime?)o.OrderDate) >= fromUtc
                            && (o.CompletedAt ?? o.ShippedAt ?? (DateTime?)o.OrderDate) < toUtc))
            .ToList()
            .Where(o => InScope(o.SiteId))
            .ToDictionary(o => o.Id);

        // Returns in the range, with their orders (sold earlier, perhaps outside the range).
        var returns = ctx.OrderReturns.AsNoTracking().Include(r => r.Lines)
            .Where(r => r.CreatedAt >= fromUtc && r.CreatedAt < toUtc)
            .ToList();
        var returnOrderIds = returns.Select(r => r.OrderId).Where(id => !orders.ContainsKey(id)).Distinct().ToList();
        var returnOrders = ctx.Orders.AsNoTracking().Where(o => returnOrderIds.Contains(o.Id)).ToList()
            .Where(o => InScope(o.SiteId)).ToDictionary(o => o.Id);
        returns = returns.Where(r => orders.ContainsKey(r.OrderId) || returnOrders.ContainsKey(r.OrderId)).ToList();
        // What CardNexus gave back without a return here (a store-only amount, like write-offs).
        var refunds = !_writeOffs ? [] : ctx.CardNexusRefundEntries.AsNoTracking()
            .Where(r => r.CreatedAt >= fromUtc && r.CreatedAt < toUtc).ToList();
        var refundOrderIds = refunds.Select(r => r.OrderId).Where(id => !orders.ContainsKey(id) && !returnOrders.ContainsKey(id)).Distinct().ToList();
        foreach (var o in ctx.Orders.AsNoTracking().Where(o => refundOrderIds.Contains(o.Id)).ToList().Where(o => InScope(o.SiteId)))
            returnOrders[o.Id] = o;

        var allOrderIds = orders.Keys.Concat(returnOrders.Keys).ToList();
        var lines = ctx.OrderLines.AsNoTracking().Where(l => allOrderIds.Contains(l.OrderId)).ToList();
        var linesByOrder = lines.GroupBy(l => l.OrderId).ToDictionary(g => g.Key, g => g.OrderBy(l => l.Id).ToList());
        var lineIds = lines.Select(l => l.Id).ToList();

        // Sell movements without an order line (the old eBay listing sync).
        var orphans = ctx.Movements.AsNoTracking()
            .Where(m => m.Type == MovementType.Sell && m.OrderLineId == null && m.Timestamp >= fromUtc && m.Timestamp < toUtc)
            .ToList();

        // What each line sold: its product (the line's, else its Sell movement's) and its cost.
        var productOfLine = ctx.Movements.AsNoTracking()
            .Where(m => m.OrderLineId != null && lineIds.Contains(m.OrderLineId!.Value))
            .Select(m => new { LineId = m.OrderLineId!.Value, m.ProductId })
            .ToList()
            .GroupBy(m => m.LineId).ToDictionary(g => g.Key, g => g.First().ProductId);
        var costLotIds = lines.Where(l => l.UnitCostSnapshot is null && l.LotId is not null).Select(l => l.LotId!.Value)
            .Concat(orphans.Where(m => m.LotId is not null).Select(m => m.LotId!.Value))
            .Distinct().ToList();
        var lotCosts = LotUnitCosts(ctx, costLotIds);
        var lotIds = lines.Where(l => l.LotId is not null).Select(l => l.LotId!.Value)
            .Concat(orphans.Where(m => m.LotId is not null).Select(m => m.LotId!.Value)).Distinct().ToList();
        var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id))
            .Select(l => new { l.Id, l.ProductId, l.LocationId }).ToList().ToDictionary(l => l.Id);
        var productIds = lines.Select(l => (int?)(l.ProductId ?? productOfLine.GetValueOrDefault(l.Id)))
            .Concat(lines.Where(l => l.LotId is int id && lots.ContainsKey(id)).Select(l => (int?)lots[l.LotId!.Value].ProductId))
            .Concat(orphans.Select(m => (int?)m.ProductId))
            .Where(id => id is > 0).Select(id => id!.Value).Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Game, p.Category, p.DepartmentId }).ToList().ToDictionary(p => p.Id);

        // A line's department: the one recorded when it sold, else its product's today.
        (string? Game, string? Category, int? Department) WhatOf(OrderLine line)
        {
            var id = line.ProductId ?? (productOfLine.TryGetValue(line.Id, out var mp) ? mp
                : line.LotId is int lotId && lots.TryGetValue(lotId, out var lot) ? lot.ProductId : (int?)null);
            return id is int pid && products.TryGetValue(pid, out var p)
                ? (p.Game.ToString(), p.Category.ToString(), line.DepartmentId ?? p.DepartmentId ?? OmniCard.Shared.Inventory.Departments.DefaultIdFor(p.Category))
                : (null, null, line.DepartmentId);
        }
        decimal UnitCost(OrderLine line) =>
            line.UnitCostSnapshot ?? (line.LotId is int lotId ? lotCosts.GetValueOrDefault(lotId) : 0m);

        foreach (var order in orders.Values)
        {
            var orderLines = linesByOrder.GetValueOrDefault(order.Id) ?? [];
            var taxShares = LineTaxShares(order, orderLines);
            var saleDate = SaleDate(order);
            var channel = order.Channel.ToString();
            foreach (var line in orderLines)
            {
                var at = line.StockRecordedAt ?? saleDate;
                if (at is not DateTime when || when < fromUtc || when >= toUtc) continue;
                if (line.GiftCardId is not null)
                {
                    facts.Add(new Fact(when, true, order.Id, null, order.SiteId, channel, null, null, order.CashierName,
                        0, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, line.NetTotal));
                    continue;
                }
                var (game, category, department) = WhatOf(line);
                var (gross, discount, _, tax) = Split(order, line, taxShares.GetValueOrDefault(line.Id));
                var (rate, untaxed) = TaxOf(order, line, tax);
                facts.Add(new Fact(when, true, order.Id, null, order.SiteId, channel, game, category, order.CashierName,
                    line.Quantity, gross, discount, 0m, tax, 0m, 0m, 0m, line.Quantity * UnitCost(line), 0m, DepartmentId: department)
                    { TaxRate = rate, Untaxed = untaxed });
            }
            // The order's own amounts, on the day it was completed or shipped.
            if (saleDate is DateTime sold && sold >= fromUtc && sold < toUtc)
            {
                var imported = orderLines.Count == 0 && order.ImportedProductValue is decimal value;
                facts.Add(new Fact(sold, true, order.Id, null, order.SiteId, channel, null, null, order.CashierName,
                    imported ? order.ImportedItemCount ?? 0 : 0, imported ? order.ImportedProductValue!.Value : 0m, 0m, 0m,
                    0m, order.ShippingChargedToBuyer, order.MarketplaceFees, order.ShippingCost, 0m, 0m)
                    { OrderLevel = true, Untaxed = UntaxedReasons.NotCalculated });
            }
        }

        foreach (var ret in returns)
        {
            var order = orders.GetValueOrDefault(ret.OrderId) ?? returnOrders[ret.OrderId];
            var orderLines = linesByOrder.GetValueOrDefault(order.Id) ?? [];
            var byId = orderLines.ToDictionary(l => l.Id);
            var taxShares = LineTaxShares(order, orderLines);
            foreach (var rl in ret.Lines)
            {
                if (!byId.TryGetValue(rl.OrderLineId, out var line)) continue;
                if (line.GiftCardId is not null)
                {
                    facts.Add(new Fact(ret.CreatedAt, false, order.Id, ret.Id, order.SiteId, order.Channel.ToString(), null, null,
                        ret.CreatedByName, 0, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, -rl.Refund, rl.Refund));
                    continue;
                }
                var (game, category, department) = WhatOf(line);
                var (_, _, netEx, tax) = Split(order, line, taxShares.GetValueOrDefault(line.Id));
                // What the line paid: its net (tax included when prices include it) plus its tax otherwise.
                var paid = Math.Max(0m, line.NetTotal) + (order.PricesIncludeTax ? 0m : tax);
                var preTax = paid == 0m ? 0m : rl.Refund * Math.Max(0m, netEx) / paid;
                var (rate, untaxed) = TaxOf(order, line, tax);
                var copiesBack = rl.Restocked ? rl.Quantity : 0;
                facts.Add(new Fact(ret.CreatedAt, false, order.Id, ret.Id, order.SiteId, order.Channel.ToString(), game, category,
                    ret.CreatedByName, -copiesBack, 0m, 0m, preTax, -(rl.Refund - preTax), 0m, 0m, 0m,
                    -copiesBack * UnitCost(line), 0m, rl.Refund, department)
                    { TaxRate = rate, Untaxed = untaxed });
            }
        }

        // A CardNexus refund names no copies: it is spread over what the order sold.
        foreach (var refund in refunds)
        {
            if ((orders.GetValueOrDefault(refund.OrderId) ?? returnOrders.GetValueOrDefault(refund.OrderId)) is not { } order) continue;
            void Add(decimal goods, decimal shipping, string? game = null, string? category = null, int? department = null) =>
                facts.Add(new Fact(refund.CreatedAt, false, order.Id, null, order.SiteId, order.Channel.ToString(), game, category, order.CashierName,
                    0, 0m, 0m, goods, 0m, shipping, 0m, 0m, 0m, 0m, goods - shipping, department) { Untaxed = UntaxedReasons.NotCalculated });

            var sold = (linesByOrder.GetValueOrDefault(order.Id) ?? []).Where(l => l.NetTotal > 0m).ToList();
            var (left, value) = (refund.Goods, sold.Sum(l => l.NetTotal));
            foreach (var line in sold)
            {
                var share = CheckoutMath.Round(left * line.NetTotal / value);
                var (game, category, department) = WhatOf(line);
                if (share != 0m) Add(share, 0m, game, category, department);
                left -= share;
                value -= line.NetTotal;
            }
            if (left != 0m || refund.Shipping != 0m) Add(left, -refund.Shipping);
        }

        var containerSites = ctx.StorageContainers.AsNoTracking().Select(c => new { c.Id, c.SiteId }).ToList()
            .ToDictionary(c => c.Id, c => c.SiteId);
        foreach (var m in orphans)
        {
            var site = m.LotId is int lotId && lots.TryGetValue(lotId, out var lot) && lot.LocationId is int loc
                       && containerSites.TryGetValue(loc, out var s) ? s : Site.DefaultSiteId;
            if (!InScope(site)) continue;
            var p = products.GetValueOrDefault(m.ProductId);
            facts.Add(new Fact(m.Timestamp, true, null, null, site, null, p?.Game.ToString(), p?.Category.ToString(), null,
                m.Quantity, m.Quantity * (m.UnitValue ?? 0m), 0m, 0m, 0m, 0m, 0m, 0m,
                m.Quantity * (m.LotId is int id ? lotCosts.GetValueOrDefault(id) : 0m), 0m,
                DepartmentId: p is null ? null : p.DepartmentId ?? OmniCard.Shared.Inventory.Departments.DefaultIdFor(p.Category)));
        }
        return facts;
    }

    /// <summary>When a Shipped/Completed order sold (null for any other status).</summary>
    internal static DateTime? SaleDate(Order order) =>
        order.Status is OrderStatus.Shipped or OrderStatus.Completed ? order.CompletedAt ?? order.ShippedAt ?? order.OrderDate : null;

    /// <summary>Each taxable line's share of the order's tax (see <see cref="OrderTax.LineShares"/>).</summary>
    public static Dictionary<int, decimal> LineTaxShares(Order order, IReadOnlyList<OrderLine> lines) =>
        OrderTax.LineShares(order, lines);

    /// <summary>A line's gross, discounts and net before tax, and its tax: with prices that include tax the line's
    /// amounts are scaled down so gross − discounts = net, all before tax.</summary>
    private static (decimal Gross, decimal Discount, decimal NetEx, decimal Tax) Split(Order order, OrderLine line, decimal tax)
    {
        var gross = line.Quantity * line.UnitSalePrice;
        var discount = line.DiscountAmount + line.CartDiscountShare;
        var net = line.NetTotal;
        if (!order.PricesIncludeTax || tax == 0m || net == 0m) return (gross, discount, net, tax);
        var factor = (net - tax) / net;
        return (gross * factor, discount * factor, net - tax, tax);
    }

    /// <summary>The cost of one copy of each lot for a sale with no cost on its line: the lot's Acquire movements
    /// (averaged), else the lot's own unit cost while it exists (as <c>GetRealized</c>).</summary>
    private static Dictionary<int, decimal> LotUnitCosts(OmniCardDbContext ctx, IReadOnlyList<int> lotIds)
    {
        if (lotIds.Count == 0) return [];
        var acquires = ctx.Movements.AsNoTracking()
            .Where(m => m.Type == MovementType.Acquire && m.LotId != null && lotIds.Contains(m.LotId!.Value))
            .Select(m => new { LotId = m.LotId!.Value, m.Quantity, m.UnitValue }).ToList()
            .GroupBy(m => m.LotId)
            .Where(g => g.Sum(m => m.Quantity) > 0)
            .ToDictionary(g => g.Key, g => g.Sum(m => m.Quantity * (m.UnitValue ?? 0m)) / g.Sum(m => m.Quantity));
        var own = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id) && l.UnitCost != null)
            .Select(l => new { l.Id, Cost = l.UnitCost!.Value }).ToList();
        foreach (var lot in own)
            acquires.TryAdd(lot.Id, lot.Cost);
        return acquires;
    }

    // ── Stock aging ──────────────────────────────────────────────────────────────────────────────────

    public AgingReportDto Aging(IReadOnlyCollection<int>? siteIds, string? game, int take = 200)
    {
        var gameFilter = ParseGame(game);
        using var ctx = dbFactory.CreateDbContext();
        var query = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Include(l => l.Product)
            .Where(l => !l.IsTraded && !l.IsMissing && l.Quantity > 0);
        if (gameFilter is CardGame g) query = query.Where(l => l.Product.Game == g);
        var lots = query.ToList();
        var listed = ctx.Listings.AsNoTracking()
            .Where(l => l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked)
            .GroupBy(l => l.LotId).Select(x => new { LotId = x.Key, Quantity = x.Sum(l => l.Quantity) })
            .ToList().ToDictionary(x => x.LotId, x => x.Quantity);
        var (containers, siteNames) = Places(ctx);
        var market = UnitMarkets(lots);
        // Bucket totals count bulk singles at the bulk rate; the oldest-copies list keeps each card's own price.
        var bulkRules = bulk?.Rules ?? BulkRules.None;
        var valueUnit = lots.ToDictionary(l => l.Id, l => l.Product.Category == ProductCategory.Single
            ? bulkRules.UnitValue(l.Product.RequiredGame(), l.Product.Foil, l.Product.FoilType, market.GetValueOrDefault(l.Id), l.GradingCompany is not null)
            : market.GetValueOrDefault(l.Id));
        var today = LocalDate(_clock.GetUtcNow().UtcDateTime);

        var items = lots
            .Select(l => (Lot: l, Copies: l.Quantity - listed.GetValueOrDefault(l.Id)))
            .Where(x => x.Copies > 0)
            .Select(x =>
            {
                var days = Math.Max(0, today.DayNumber - LocalDate(x.Lot.AcquisitionDate).DayNumber);
                var found = x.Lot.LocationId is int id && containers.TryGetValue(id, out var c);
                var container = found ? containers[x.Lot.LocationId!.Value] : (Name: (string?)null, SiteId: Site.DefaultSiteId);
                return new AgingItemDto(x.Lot.Id, x.Lot.Product.Game?.ToString() ?? "", x.Lot.Product.Category.ToString(),
                    x.Lot.Product.Name, x.Lot.Product.SetCode, x.Lot.Product.CollectorNumber, x.Lot.Condition, x.Lot.Product.Foil,
                    container.Name, siteNames.GetValueOrDefault(container.SiteId),
                    DateTime.SpecifyKind(x.Lot.AcquisitionDate, DateTimeKind.Utc), days, x.Copies, x.Lot.UnitCost,
                    market.TryGetValue(x.Lot.Id, out var m) ? m : null);
            })
            .ToList();
        var rows = items
            .GroupBy(i => (i.Game, Bucket: BucketOf(i.Days)))
            .Select(gr => new AgingRowDto(gr.Key.Game, gr.Key.Bucket, gr.Sum(i => i.Copies),
                CheckoutMath.Round(gr.Sum(i => i.Copies * (i.UnitCost ?? 0m))),
                CheckoutMath.Round(gr.Sum(i => i.Copies * valueUnit.GetValueOrDefault(i.LotId)))))
            .OrderBy(r => r.Game).ThenBy(r => r.Bucket)
            .ToList();
        var oldest = items
            .OrderByDescending(i => i.Days)
            .ThenByDescending(i => i.Copies * (i.UnitMarket ?? 0m))
            .Take(Math.Clamp(take, 1, MaxOldest))
            .ToList();
        return new AgingReportDto(rows, oldest);
    }

    public static int BucketOf(int days)
    {
        for (var i = 0; i < AgingBuckets.Length; i++)
            if (days <= AgingBuckets[i]) return i;
        return AgingBuckets.Length;
    }

    /// <summary>Each lot's market price for one copy: singles from the game's catalog, sealed from the product's
    /// last market price. Lots without one are left out.</summary>
    private Dictionary<int, decimal> UnitMarkets(IReadOnlyList<InventoryLot> lots)
    {
        var result = new Dictionary<int, decimal>();
        foreach (var byGame in lots.Where(l => l.Product.Category == ProductCategory.Single).GroupBy(l => l.Product.RequiredGame()))
        {
            if (!_games.TryGetValue(byGame.Key, out var service)) continue;
            foreach (var byFoil in byGame.GroupBy(l => l.Product.Foil))
            {
                var ids = byFoil.Select(l => l.Product.GameCardId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
                if (ids.Count == 0) continue;
                var prices = service.GetCurrentPrices(ids!, byFoil.Key);
                foreach (var lot in byFoil)
                    if (lot.Product.GameCardId is { Length: > 0 } id && prices.TryGetValue(id, out var price) && price > 0m)
                        result[lot.Id] = price;
            }
        }
        foreach (var lot in lots.Where(l => l.Product.Category != ProductCategory.Single && l.Product.LastMarketPrice is > 0m))
            result[lot.Id] = lot.Product.LastMarketPrice!.Value;
        return result;
    }

    // ── Sealed stock ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Sealed products in stock per site, and those sold at a site in the last 30 days (even when none
    /// are left), with copies sold in those 30 days and the last sale.</summary>
    public IReadOnlyList<SealedStockRowDto> Sealed(IReadOnlyCollection<int>? siteIds, string? game)
    {
        var gameFilter = ParseGame(game);
        using var ctx = dbFactory.CreateDbContext();
        var query = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Include(l => l.Product)
            .Where(l => !l.IsTraded && l.Quantity > 0 && l.Product.Category != ProductCategory.Single);
        if (gameFilter is CardGame g) query = query.Where(l => l.Product.Game == g);
        var lots = query.ToList();
        var (containers, siteNames) = Places(ctx);
        int SiteOf(InventoryLot lot) => lot.LocationId is int id && containers.TryGetValue(id, out var c) ? c.SiteId : Site.DefaultSiteId;

        // Sales of sealed products (by the line's product), by the order's site.
        var sealedIds = ctx.Products.AsNoTracking()
            .Where(p => p.Category != ProductCategory.Single && (gameFilter == null || p.Game == gameFilter))
            .Select(p => p.Id);
        var sales = (from l in ctx.OrderLines.AsNoTracking()
                     join o in ctx.Orders.AsNoTracking() on l.OrderId equals o.Id
                     where l.ProductId != null && l.StockRecordedAt != null && sealedIds.Contains(l.ProductId!.Value)
                     select new { ProductId = l.ProductId!.Value, o.SiteId, l.Quantity, At = l.StockRecordedAt!.Value })
            .ToList()
            .Where(s => siteIds is null || siteIds.Contains(s.SiteId))
            .ToList();
        var since = _clock.GetUtcNow().UtcDateTime.AddDays(-30);
        var salesByKey = sales.GroupBy(s => (s.ProductId, s.SiteId))
            .ToDictionary(x => x.Key, x => (Sold30: x.Where(s => s.At >= since).Sum(s => s.Quantity), Last: x.Max(s => s.At)));

        var stock = lots.GroupBy(l => (l.ProductId, Site: SiteOf(l)))
            .ToDictionary(x => x.Key, x => x.ToList());
        var keys = stock.Keys.Concat(salesByKey.Where(kv => kv.Value.Sold30 > 0).Select(kv => kv.Key)).Distinct().ToList();
        var productIds = keys.Select(k => k.ProductId).Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToList().ToDictionary(p => p.Id);

        return keys
            .Where(k => products.ContainsKey(k.ProductId))
            .Select(k =>
            {
                var p = products[k.ProductId];
                var held = stock.GetValueOrDefault(k) ?? [];
                var sold = salesByKey.TryGetValue(k, out var s) ? s : (Sold30: 0, Last: (DateTime?)null);
                return new SealedStockRowDto(p.Id, p.Game?.ToString() ?? "", p.Name, p.SetCode, p.Category.ToString(),
                    siteNames.GetValueOrDefault(k.Item2), held.Sum(l => l.Quantity),
                    CheckoutMath.Round(held.Sum(l => l.Quantity * (l.UnitCost ?? 0m))), p.SellPrice, p.LastMarketPrice,
                    sold.Sold30, sold.Last is DateTime last ? DateTime.SpecifyKind(last, DateTimeKind.Utc) : null);
            })
            .OrderBy(r => r.Game).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.SiteName)
            .ToList();
    }

    // ── Daily journal ────────────────────────────────────────────────────────────────────────────────

    public static readonly string[] JournalColumns =
    [
        "Date", "Time", "Type", "Order", "Site", "Channel", "Customer", "Cashier", "Items", "Net sales", "Tax",
        "Shipping", "Total", "Tender", "Amount", "Reference", "Cost", "Market value",
    ];

    /// <summary>How a write-off's reason reads in the journal (the SPA's labels).</summary>
    public static string WriteOffReasonLabel(WriteOffReason reason) => Inventory.InventoryWriteOffService.ReasonText(reason);

    /// <summary>One row per sale (an order's lines sold that day), return, payment, refund, register cash movement and
    /// write-off (copies removed from inventory without a sale, at their cost and market value then), oldest first,
    /// for the accountant. Times are the server's local time.</summary>
    public string JournalCsv(DateOnly from, DateOnly to, IReadOnlyCollection<int>? siteIds)
    {
        var (fromUtc, toUtc) = Range(from, to);
        using var ctx = dbFactory.CreateDbContext();
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var facts = Facts(ctx, fromUtc, toUtc, siteIds);
        var payments = (from p in ctx.OrderPayments.AsNoTracking()
                        join o in ctx.Orders.AsNoTracking() on p.OrderId equals o.Id
                        where p.CreatedAt >= fromUtc && p.CreatedAt < toUtc
                        select new { Payment = p, o.SiteId, o.Channel, o.CustomerId, o.OrderNumber })
            .ToList()
            .Where(p => siteIds is null || siteIds.Contains(p.SiteId))
            .ToList();
        var orderIds = facts.Where(f => f.OrderId is not null).Select(f => f.OrderId!.Value).Distinct().ToList();
        var orderInfo = ctx.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id))
            .Select(o => new { o.Id, o.CustomerId, o.OrderNumber }).ToList().ToDictionary(o => o.Id);
        var customerIds = orderInfo.Values.Select(o => o.CustomerId).Concat(payments.Select(p => p.CustomerId)).Distinct().ToList();
        var customers = ctx.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name }).ToList().ToDictionary(c => c.Id, c => c.Name);
        string OrderLabel(int? id, string? number) => id is null ? "" : string.IsNullOrWhiteSpace(number) ? $"#{id}" : number!;

        var rows = new List<(DateTime At, int Order, string[] Cells)>();
        string[] Cells(DateTime at, string type, int? orderId, int site, string? channel, string? cashier, int? items,
            decimal? net, decimal? tax, decimal? shipping, decimal? total, string tender, decimal? amount, string? reference,
            decimal? cost = null, decimal? market = null, string? customer = null)
        {
            var info = orderId is int oid ? orderInfo.GetValueOrDefault(oid) : null;
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(at, DateTimeKind.Utc), _clock.LocalTimeZone);
            return
            [
                local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), local.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                type, OrderLabel(orderId, info?.OrderNumber), siteNames.GetValueOrDefault(site) ?? $"#{site}", channel ?? "",
                customer ?? (info is null ? "" : customers.GetValueOrDefault(info.CustomerId) ?? ""), cashier ?? "",
                items?.ToString(CultureInfo.InvariantCulture) ?? "", Money(net), Money(tax), Money(shipping), Money(total), tender,
                Money(amount), reference ?? "", Money(cost), Money(market),
            ];
        }

        // Sales: an order's facts per day (a line shipped later shows on its own day).
        foreach (var g in facts.Where(f => f.Sale).GroupBy(f => (f.OrderId, Day: LocalDate(f.At), Orphan: f.OrderId is null ? f.At : default)))
        {
            var first = g.First();
            var net = g.Sum(f => f.Gross - f.Discounts);
            var tax = g.Sum(f => f.Tax);
            var shipping = g.Sum(f => f.Shipping);
            var giftCards = g.Sum(f => f.GiftCards);
            rows.Add((g.Min(f => f.At), first.OrderId ?? 0, Cells(g.Min(f => f.At), first.OrderId is null ? "Sale (no order)" : "Sale",
                first.OrderId, first.SiteId, first.Channel, first.Cashier, g.Sum(f => f.Items), net, tax, shipping,
                net + tax + shipping + giftCards, "", null, giftCards != 0m ? $"Gift cards {Money(giftCards)}" : null)));
        }
        foreach (var g in facts.Where(f => f.ReturnId is not null).GroupBy(f => f.ReturnId))
        {
            var first = g.First();
            rows.Add((first.At, first.OrderId ?? 0, Cells(first.At, "Return", first.OrderId, first.SiteId, first.Channel, first.Cashier,
                g.Sum(f => f.Items), -g.Sum(f => f.Returns), g.Sum(f => f.Tax), 0m, -g.Sum(f => f.Refund), "", null, null)));
        }
        foreach (var g in facts.Where(f => !f.Sale && f.ReturnId is null).GroupBy(f => (f.OrderId, f.At)))
        {
            var first = g.First();
            rows.Add((first.At, first.OrderId ?? 0, Cells(first.At, "CardNexus refund", first.OrderId, first.SiteId, first.Channel, null,
                0, -g.Sum(f => f.Returns), 0m, g.Sum(f => f.Shipping), -g.Sum(f => f.Refund), "", null, null)));
        }
        foreach (var p in payments)
        {
            var orderId = p.Payment.OrderId;
            orderInfo.TryAdd(orderId, new { Id = orderId, p.CustomerId, p.OrderNumber });
            rows.Add((p.Payment.CreatedAt, orderId, Cells(p.Payment.CreatedAt, p.Payment.Amount < 0m ? "Refund" : "Payment", orderId,
                p.SiteId, p.Channel.ToString(), p.Payment.CreatedByName, null, null, null, null, null, p.Payment.Tender.ToString(),
                p.Payment.Amount, p.Payment.Reference)));
        }

        // Cash into and out of a register drawer that isn't a sale (paid in, payouts, drops).
        var movements = (from m in ctx.CashMovements.AsNoTracking()
                         join r in ctx.RegisterShifts.AsNoTracking() on m.ShiftId equals r.Id
                         where m.CreatedAt >= fromUtc && m.CreatedAt < toUtc
                         select new { Movement = m, r.SiteId })
            .ToList()
            .Where(m => siteIds is null || siteIds.Contains(m.SiteId));
        foreach (var m in movements)
        {
            var type = m.Movement.Type switch
            {
                CashMovementType.PaidIn => "Cash paid in",
                CashMovementType.Drop => "Cash drop",
                _ => "Cash payout",
            };
            rows.Add((m.Movement.CreatedAt, 0, Cells(m.Movement.CreatedAt, type, null, m.SiteId, null, m.Movement.CreatedByName,
                null, null, null, null, null, "Cash", m.Movement.SignedAmount, m.Movement.Reason)));
        }

        // Copies that left without a sale: gifts, giveaways, theft, losses, damage (an expense at their cost), on the
        // day they went (OccurredAt). A voided write-off never happened.
        var writeOffs = ctx.InventoryWriteOffs.AsNoTracking()
            .Where(w => _writeOffs && w.OccurredAt >= fromUtc && w.OccurredAt < toUtc && w.VoidedAt == null)
            .ToList()
            .Where(w => siteIds is null || siteIds.Contains(w.SiteId));
        foreach (var w in writeOffs)
        {
            var what = $"{WriteOffReasonLabel(w.Reason)}: {w.Quantity} × {w.ProductName}";
            if (!string.IsNullOrWhiteSpace(w.Note)) what += $" ({w.Note})";
            rows.Add((w.OccurredAt, 0, Cells(w.OccurredAt, WriteOffReasons.IsShrinkage(w.Reason) ? "Shrinkage" : "Write-off", null, w.SiteId, null, w.CreatedByName, w.Quantity,
                null, null, null, null, "", null, what, (w.UnitCost ?? 0m) * w.Quantity,
                w.UnitMarket is decimal market ? market * w.Quantity : null, w.RecipientName)));
        }

        var csv = new StringBuilder();
        csv.AppendLine(string.Join(',', JournalColumns.Select(Escape)));
        foreach (var row in rows.OrderBy(r => r.At).ThenBy(r => r.Order))
            csv.AppendLine(string.Join(',', row.Cells.Select(Escape)));
        return csv.ToString();
    }

    private static string Money(decimal? value) =>
        value is decimal v ? CheckoutMath.Round(v).ToString("0.00", CultureInfo.InvariantCulture) : "";

    /// <summary>A CSV cell: quoted when it holds a comma, quote or line break; a leading = + - @ is prefixed with
    /// an apostrophe so a spreadsheet never runs it as a formula (except plain negative numbers).</summary>
    public static string Escape(string value)
    {
        if (value.Length > 0 && "=+-@".Contains(value[0]) && !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The UTC instants of <paramref name="from"/>'s first moment and the moment after
    /// <paramref name="to"/>, in the server's time zone.</summary>
    public (DateTime FromUtc, DateTime ToUtc) Range(DateOnly from, DateOnly to)
    {
        if (to < from) throw new ReportRequestException("The end date is before the start date.");
        if (to.DayNumber - from.DayNumber >= MaxDays) throw new ReportRequestException($"Choose at most {MaxDays} days.");
        return (StartOfDayUtc(from), StartOfDayUtc(to.AddDays(1)));
    }

    private DateTime StartOfDayUtc(DateOnly day)
    {
        var zone = _clock.LocalTimeZone;
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // A day that starts inside a clock change starts at the first valid moment after it.
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    /// <summary>The server-local day of a UTC instant.</summary>
    public DateOnly LocalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _clock.LocalTimeZone));

    private DateOnly? PeriodStart(DateTime utc, string period)
    {
        var day = LocalDate(utc);
        return period switch
        {
            "day" => day,
            "week" => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
            "month" => new DateOnly(day.Year, day.Month, 1),
            _ => null,
        };
    }

    private static CardGame? ParseGame(string? game) =>
        string.IsNullOrWhiteSpace(game) ? null
        : Enum.TryParse<CardGame>(game, ignoreCase: true, out var g) && Enum.IsDefined(g) ? g
        : throw new ReportRequestException($"Unknown game '{game}'.");

    private static (Dictionary<int, (string Name, int SiteId)> Containers, Dictionary<int, string> SiteNames) Places(OmniCardDbContext ctx)
    {
        var containers = ctx.StorageContainers.AsNoTracking().Select(c => new { c.Id, c.Name, c.SiteId }).ToList()
            .ToDictionary(c => c.Id, c => (c.Name, c.SiteId));
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        return (containers, sites);
    }
}
