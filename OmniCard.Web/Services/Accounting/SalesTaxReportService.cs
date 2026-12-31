using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Accounting;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Web.Services.Accounting;

/// <summary>
/// Reports ▸ Sales tax: what the store owes for a period. Built from the same facts as the sales reports. The store's
/// own sales are split by site and rate, department, and why they weren't taxed; marketplace sales are kept apart,
/// since the marketplace remits their tax. Refunds count in the period they were made.
/// </summary>
public sealed class SalesTaxReportService(
    IDbContextFactory<OmniCardDbContext> dbFactory, SalesReportService reports, IFinancialReportPdfExporter pdf, TimeProvider? clock = null)
{
    /// <exception cref="ReportRequestException">Bad dates.</exception>
    public SalesTaxReportDto Report(DateOnly from, DateOnly to, IReadOnlyCollection<int>? siteIds)
    {
        var (fromUtc, toUtc) = reports.Range(from, to);
        using var ctx = dbFactory.CreateDbContext();
        var facts = reports.Facts(ctx, fromUtc, toUtc, siteIds);
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var departments = ctx.Departments.AsNoTracking().ToDictionary(d => d.Id);

        var store = facts.Where(f => !AccountingJournalService.IsMarketplace(f.Channel)).ToList();
        var sold = store.Where(f => f.Gross != 0m || f.Discounts != 0m || f.Returns != 0m || f.Shipping != 0m || f.Tax != 0m).ToList();

        var rates = sold.GroupBy(f => (f.SiteId, f.TaxRate))
            .Select(g => new SalesTaxRateRowDto(g.Key.SiteId, sites.GetValueOrDefault(g.Key.SiteId) ?? $"#{g.Key.SiteId}", g.Key.TaxRate, Amounts(g)))
            .OrderBy(r => r.SiteName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Rate is null ? 1 : 0).ThenBy(r => r.Rate)
            .ToList();
        var byDepartment = sold.GroupBy(f => f.DepartmentId)
            .OrderBy(g => g.Key is int id && departments.TryGetValue(id, out var d) ? d.SortOrder : int.MaxValue)
            .Select(g => new SalesTaxDepartmentRowDto(g.Key,
                g.Key is int id ? departments.GetValueOrDefault(id)?.Name ?? $"#{id}" : null, Amounts(g)))
            .ToList();
        // Shipping is a part of an order's own amounts, whose other part is an import's value.
        var exempt = sold.Where(f => f.TaxRate is null)
            .SelectMany(f => new[]
            {
                (Reason: f.Untaxed ?? SalesReportService.UntaxedReasons.NotCalculated, Sales: f.Gross - f.Discounts, f.Returns),
                (Reason: SalesReportService.UntaxedReasons.Shipping, Sales: f.Shipping, Returns: 0m),
            })
            .Where(x => x.Sales != 0m || x.Returns != 0m)
            .GroupBy(x => x.Reason).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var (sales, refunds) = (R(g.Sum(x => x.Sales)), R(g.Sum(x => x.Returns)));
                return new SalesTaxExemptRowDto(g.Key, sales, refunds, sales - refunds);
            }).ToList();

        var market = facts.Where(f => AccountingJournalService.IsMarketplace(f.Channel)).ToList();
        var ebayIds = market.Where(f => f.OrderLevel && f.Channel == nameof(SalesChannel.Ebay)).Select(f => f.OrderId).OfType<int>().Distinct().ToList();
        var ebayTax = ctx.EbayOrders.AsNoTracking().Where(e => e.OrderId != null && ebayIds.Contains(e.OrderId!.Value))
            .Select(e => e.CollectAndRemitTax).ToList();
        var marketplaces = market.GroupBy(f => f.Channel ?? nameof(SalesChannel.Ebay)).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SalesTaxMarketplaceRowDto(g.Key,
                g.Where(f => f.Sale && f.OrderId is not null).Select(f => f.OrderId).Distinct().Count() + g.Count(f => f.Sale && f.OrderId is null),
                R(g.Sum(f => f.Gross - f.Discounts)), R(g.Sum(f => f.Shipping)), R(g.Sum(f => f.Returns)),
                g.Key == nameof(SalesChannel.Ebay) && ebayTax.Count > 0 ? R(ebayTax.Sum()) : null))
            .ToList();

        return new SalesTaxReportDto(Amounts(sold), rates, byDepartment, exempt, marketplaces, R(store.Sum(f => f.GiftCards)));
    }

    private static decimal R(decimal v) => CheckoutMath.Round(v);

    private static SalesTaxAmountsDto Amounts(IEnumerable<SalesReportService.Fact> source)
    {
        var facts = source.ToList();
        var taxed = facts.Where(f => f.TaxRate is not null).ToList();
        var untaxed = facts.Where(f => f.TaxRate is null).ToList();
        decimal Net(List<SalesReportService.Fact> of) => R(of.Sum(f => f.Gross - f.Discounts));
        var discounts = R(facts.Sum(f => f.Discounts));
        // Tax can't be charged on shipping here, so it is always exempt.
        var (taxable, exempt) = (Net(taxed), R(untaxed.Sum(f => f.Gross - f.Discounts) + facts.Sum(f => f.Shipping)));
        var (taxableRefunds, exemptRefunds) = (R(taxed.Sum(f => f.Returns)), R(untaxed.Sum(f => f.Returns)));
        var collected = R(facts.Where(f => f.Sale).Sum(f => f.Tax));
        var refunded = R(-facts.Where(f => !f.Sale).Sum(f => f.Tax));
        return new SalesTaxAmountsDto(taxable + exempt + discounts, discounts, taxable, exempt, taxableRefunds, exemptRefunds,
            taxable - taxableRefunds, collected, refunded, collected - refunded);
    }

    // ── Files ────────────────────────────────────────────────────────────────────────────────────────

    public static readonly string[] CsvColumns =
    [
        "Section", "Name", "Rate %", "Gross sales", "Discounts", "Taxable sales", "Exempt sales", "Taxable refunds", "Exempt refunds",
        "Net taxable sales", "Tax collected", "Tax refunded", "Net tax due", "Tax remitted by marketplace",
    ];

    public static string ReasonText(string reason) => reason switch
    {
        SalesReportService.UntaxedReasons.ExemptSale => "Tax-exempt customer or sale",
        SalesReportService.UntaxedReasons.NonTaxableItem => "Non-taxable item",
        SalesReportService.UntaxedReasons.ZeroRate => "0% tax rate",
        SalesReportService.UntaxedReasons.Shipping => "Shipping charged",
        _ => "No tax calculated (orders not rung up at the counter)",
    };

    /// <summary>The whole report as one table; <c>Section</c> says which breakdown a row belongs to, so never add up
    /// rows of different sections.</summary>
    public string Csv(DateOnly from, DateOnly to, IReadOnlyCollection<int>? siteIds)
    {
        var report = Report(from, to, siteIds);
        var csv = new StringBuilder();
        void Row(params string[] cells) => csv.AppendLine(string.Join(',', cells.Select(JournalCsv.Escape)));
        void Line(string section, string name, string rate, SalesTaxAmountsDto a) => Row(section, name, rate, Money(a.Gross), Money(a.Discounts),
            Money(a.Taxable), Money(a.Exempt), Money(a.TaxableRefunds), Money(a.ExemptRefunds), Money(a.NetTaxable), Money(a.TaxCollected),
            Money(a.TaxRefunded), Money(a.NetTax), "");
        Row(CsvColumns);
        foreach (var r in report.Rates) Line("Rate", r.SiteName, Rate(r.Rate), r.Amounts);
        foreach (var d in report.Departments) Line("Department", d.Name ?? "No department", "", d.Amounts);
        foreach (var e in report.Exempt) Row("Exempt", ReasonText(e.Reason), "", Money(e.Sales), "", "", Money(e.Sales), "", Money(e.Refunds), "", "", "", "", "");
        foreach (var m in report.Marketplaces)
            Row("Marketplace (tax remitted by the platform)", Channel(m.Channel), "", Money(m.Sales + m.Shipping), "", "", "", "", Money(m.Refunds), "", "", "", "",
                m.TaxRemitted is decimal t ? Money(t) : "");
        if (report.GiftCardsLoaded != 0m) Row("Not a sale", "Gift cards loaded", "", Money(report.GiftCardsLoaded), "", "", "", "", "", "", "", "", "", "");
        Line("Total", "Store sales", "", report.Store);
        return csv.ToString();
    }

    public byte[] Pdf(DateOnly from, DateOnly to, IReadOnlyCollection<int>? siteIds)
    {
        var report = Report(from, to, siteIds);
        using var ctx = dbFactory.CreateDbContext();
        FinancialPdfColumn[] amounts =
        [
            new("Gross sales", true), new("Discounts", true), new("Taxable", true), new("Exempt", true), new("Refunds", true),
            new("Tax collected", true), new("Tax refunded", true), new("Net tax due", true),
        ];
        static string[] Cells(SalesTaxAmountsDto a) =>
        [
            Money(a.Gross), Money(a.Discounts), Money(a.Taxable), Money(a.Exempt), Money(a.TaxableRefunds + a.ExemptRefunds),
            Money(a.TaxCollected), Money(a.TaxRefunded), Money(a.NetTax),
        ];
        var s = report.Store;
        IReadOnlyList<string> total = ["Total", "", .. Cells(s)];
        var sections = new List<FinancialPdfSection>
        {
            new("Summary", [new("", Width: 3), new("Amount", true)],
            [
                ["Gross sales (store)", Money(s.Gross)], ["Discounts", Money(-s.Discounts)],
                ["Refunds and returns", Money(-(s.TaxableRefunds + s.ExemptRefunds))],
                ["Exempt and non-taxable sales, less refunds", Money(-(s.Exempt - s.ExemptRefunds))],
                ["Net taxable sales", Money(s.NetTaxable)], ["Net sales tax due", Money(s.NetTax)],
            ], TotalRow: true),
            new("By site and rate", [new("Site", Width: 1.8f), new("Rate", true, 0.8f), .. amounts],
                [.. report.Rates.Select(r => (IReadOnlyList<string>)[r.SiteName, r.Rate is null ? "Untaxed" : Rate(r.Rate) + "%", .. Cells(r.Amounts)]), total], TotalRow: true),
            new("By department", [new("Department", Width: 2.6f), .. amounts],
                [.. report.Departments.Select(d => (IReadOnlyList<string>)[d.Name ?? "No department", .. Cells(d.Amounts)]), ["Total", .. Cells(s)]], TotalRow: true),
        };
        if (report.Exempt.Count > 0)
            sections.Add(new("Exempt and non-taxable sales", [new("Reason", Width: 3), new("Sales", true), new("Refunds", true), new("Net", true)],
                report.Exempt.Select(e => (IReadOnlyList<string>)[ReasonText(e.Reason), Money(e.Sales), Money(e.Refunds), Money(e.Net)]).ToList()));
        if (report.Marketplaces.Count > 0)
            sections.Add(new("Marketplace sales (tax remitted by the platform)",
                [new("Marketplace", Width: 2), new("Orders", true), new("Sales", true), new("Shipping", true), new("Refunds", true), new("Tax remitted", true)],
                report.Marketplaces.Select(m => (IReadOnlyList<string>)[Channel(m.Channel), m.Orders.ToString(CultureInfo.InvariantCulture),
                    Money(m.Sales), Money(m.Shipping), Money(m.Refunds), m.TaxRemitted is decimal t ? Money(t) : "Not reported"]).ToList(),
                Note: "Not part of the sales and tax above: the marketplace collected and paid this tax."));
        if (report.GiftCardsLoaded != 0m)
            sections.Add(new("Gift cards loaded", [], [], Note: $"{Money(report.GiftCardsLoaded)}. Not a sale: tax is charged when the card is spent."));
        return pdf.Export(new FinancialReportPdf("Sales tax summary", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}",
            AccountingJournalService.Scope(ctx, siteIds), (clock ?? TimeProvider.System).GetLocalNow().DateTime, sections, Landscape: true));
    }

    private static string Channel(string channel) => channel switch
    {
        nameof(SalesChannel.TcgPlayer) => "TCGplayer",
        nameof(SalesChannel.CardNexus) => "CardNexus",
        _ => "eBay",
    };
    private static string Rate(decimal? rate) => rate?.ToString("0.####", CultureInfo.InvariantCulture) ?? "";
    private static string Money(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
}
