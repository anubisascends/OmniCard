using System.Text;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Reports (<c>/api/reports</c>): sales by period and breakdown with payments by tender, sales by department, customer purchases, stock aging, sealed stock
/// levels, write-offs &amp; gifts, shrinkage and the daily journal CSV. Every report follows the top-bar site (<c>siteId</c>; the readable sites when
/// none) and needs <see cref="Permissions.ReportsRead"/>.
/// </summary>
[RequirePermission(Permissions.ReportsRead)]
public sealed class ReportsController(SalesReportService reports, RequestSiteAccess siteAccess,
    OmniCard.Web.Services.Inventory.InventoryWriteOffService writeOffs, CustomerPurchaseReportService purchases,
    ShrinkageReportService shrinkage) : ApiControllerBase
{
    /// <summary>Reports ▸ Shrinkage: stolen, lost and damaged copies over time (totals, by reason, trend, top games and
    /// locations, the ledger).</summary>
    [HttpGet("shrinkage")]
    [ServerEditionOnly]
    public ActionResult<ShrinkageReportDto> Shrinkage([FromQuery] ShrinkageReportRequest request) =>
        Run(() => shrinkage.Report(request, siteAccess.Current.ScopeTo(request.SiteId)));

    [HttpGet("shrinkage.csv")]
    [ServerEditionOnly]
    public ActionResult ShrinkageCsv([FromQuery] ShrinkageReportRequest request)
    {
        try
        {
            var csv = shrinkage.Csv(request, siteAccess.Current.ScopeTo(request.SiteId));
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
            return File(bytes, "text/csv", $"shrinkage-{request.From:yyyy-MM-dd}-to-{request.To:yyyy-MM-dd}.csv");
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("shrinkage.pdf")]
    [ServerEditionOnly]
    public ActionResult ShrinkagePdf([FromQuery] ShrinkageReportRequest request)
    {
        try
        {
            var bytes = shrinkage.Pdf(request, siteAccess.Current.ScopeTo(request.SiteId));
            return File(bytes, "application/pdf", $"shrinkage-{request.From:yyyy-MM-dd}-to-{request.To:yyyy-MM-dd}.pdf");
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Who bought what (Reports ▸ Customer purchases): order lines searched by customer and/or product,
    /// a page at a time, with totals over everything matched.</summary>
    [HttpGet("customer-purchases")]
    public ActionResult<CustomerPurchaseReportDto> CustomerPurchases([FromQuery] CustomerPurchaseRequest request) =>
        Run(() => purchases.Search(request, siteAccess.Current.ScopeTo(request.SiteId)));

    /// <summary>Copies removed from inventory without a sale (gifts, giveaways, damage, losses) between two days
    /// (both included), newest first.</summary>
    [HttpGet("write-offs")]
    [ServerEditionOnly]
    public ActionResult<IReadOnlyList<WriteOffDto>> WriteOffs([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] int? siteId = null) =>
        Run(() =>
        {
            var (fromUtc, toUtc) = reports.Range(from, to);
            return writeOffs.Between(fromUtc, toUtc, siteAccess.Current.ScopeTo(siteId));
        });

    [HttpPost("sales")]
    public ActionResult<SalesReportDto> Sales([FromBody] SalesReportRequest request) =>
        Run(() => reports.Sales(request, siteAccess.Current.ScopeTo(request.SiteId)));

    [HttpGet("aging")]
    public ActionResult<AgingReportDto> Aging([FromQuery] int? siteId = null, [FromQuery] string? game = null, [FromQuery] int take = 200) =>
        Run(() => reports.Aging(siteAccess.Current.ScopeTo(siteId), game, take));

    [HttpGet("sealed")]
    public ActionResult<IReadOnlyList<SealedStockRowDto>> Sealed([FromQuery] int? siteId = null, [FromQuery] string? game = null) =>
        Run(() => reports.Sealed(siteAccess.Current.ScopeTo(siteId), game));

    /// <summary>Sales by department (Reports ▸ Departments).</summary>
    [HttpGet("departments")]
    public ActionResult<DepartmentReportDto> Departments([FromQuery] DateOnly from, [FromQuery] DateOnly to,
        [FromQuery] int? siteId = null, [FromQuery] string? status = null, [FromQuery] string? tender = null) =>
        Run(() => reports.Departments(new DepartmentReportRequest(from, to, siteId, status, tender), siteAccess.Current.ScopeTo(siteId)));

    [HttpGet("departments.csv")]
    public ActionResult DepartmentsCsv([FromQuery] DateOnly from, [FromQuery] DateOnly to,
        [FromQuery] int? siteId = null, [FromQuery] string? status = null, [FromQuery] string? tender = null)
    {
        try
        {
            var csv = reports.DepartmentsCsv(new DepartmentReportRequest(from, to, siteId, status, tender), siteAccess.Current.ScopeTo(siteId));
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
            return File(bytes, "text/csv", $"sales-by-department-{from:yyyy-MM-dd}-to-{to:yyyy-MM-dd}.csv");
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>The daily journal: one row per sale, return, payment and refund between two days (both included).</summary>
    [HttpGet("journal.csv")]
    public ActionResult Journal([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] int? siteId = null)
    {
        try
        {
            var csv = reports.JournalCsv(from, to, siteAccess.Current.ScopeTo(siteId));
            // A BOM so Excel reads the names as UTF-8.
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
            return File(bytes, "text/csv", $"journal-{from:yyyy-MM-dd}-to-{to:yyyy-MM-dd}.csv");
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private ActionResult<T> Run<T>(Func<T> report)
    {
        try
        {
            return report()!;
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
