using System.Text;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Accounting;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Accounting journal exports and the sales tax report (<c>/api/accounting</c>, OmniCard Server only). The chart
/// of accounts takes <see cref="Permissions.SettingsEdit"/>, everything else <see cref="Permissions.ReportsFinancials"/>.</summary>
[ServerEditionOnly]
public sealed class AccountingController(
    AccountingChartService chart, AccountingJournalService journal, SalesTaxReportService salesTax, RequestSiteAccess siteAccess) : ApiControllerBase
{
    private string UserName => AppAuthGate.CurrentUsername(HttpContext) ?? "";

    [HttpGet("chart")]
    [RequirePermission(Permissions.SettingsEdit)]
    public ActionResult<AccountingChartDto> Chart() => chart.Get();

    [HttpPut("chart")]
    [RequirePermission(Permissions.SettingsEdit)]
    public ActionResult<AccountingChartDto> UpdateChart([FromBody] AccountingChartUpdateRequest request) =>
        Run(() => chart.Update(request, UserName));

    [HttpGet("journal")]
    [RequirePermission(Permissions.ReportsFinancials)]
    public ActionResult<AccountingJournalPreviewDto> Preview([FromQuery] AccountingJournalRequest request) =>
        Run(() => journal.Preview(request, siteAccess.Current.ScopeTo(request.SiteId)));

    [HttpGet("journal.pdf")]
    [RequirePermission(Permissions.ReportsFinancials)]
    public ActionResult JournalPdf([FromQuery] AccountingJournalRequest request) =>
        Download(() => journal.Pdf(request, siteAccess.Current.ScopeTo(request.SiteId)), "application/pdf",
            $"journal-{request.From:yyyy-MM-dd}-to-{request.To:yyyy-MM-dd}.pdf");

    [HttpGet("exports")]
    [RequirePermission(Permissions.ReportsFinancials)]
    public ActionResult<IReadOnlyList<AccountingExportBatchDto>> Exports([FromQuery] int? siteId = null) =>
        Ok(journal.Batches(siteAccess.Current.ScopeTo(siteId)));

    /// <summary>Downloads the import file and marks its days exported. 409 with <c>needsConfirm</c> when some were
    /// exported before.</summary>
    [HttpPost("exports")]
    [RequirePermission(Permissions.ReportsFinancials)]
    public ActionResult Export([FromBody] AccountingJournalRequest request)
    {
        try
        {
            var (csv, name) = journal.Export(request, siteAccess.Current.ScopeTo(request.SiteId), AppAuthGate.CurrentUserId(HttpContext), UserName);
            // No byte-order mark: it would become part of the first column's name in an importer that doesn't expect one.
            return File(Encoding.UTF8.GetBytes(csv), "text/csv", name);
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (AccountingExportException ex)
        {
            return Conflict(new { error = ex.Message, needsConfirm = ex.NeedsConfirm });
        }
    }

    [HttpGet("sales-tax")]
    [RequirePermission(Permissions.ReportsFinancials)]
    public ActionResult<SalesTaxReportDto> SalesTax([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] int? siteId = null) =>
        Run(() => salesTax.Report(from, to, siteAccess.Current.ScopeTo(siteId)));

    [HttpGet("sales-tax.csv")]
    [RequirePermission(Permissions.ReportsFinancials)]
    public ActionResult SalesTaxCsv([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] int? siteId = null) =>
        // A BOM so Excel reads the names as UTF-8.
        Download(() => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(salesTax.Csv(from, to, siteAccess.Current.ScopeTo(siteId)))],
            "text/csv", $"sales-tax-{from:yyyy-MM-dd}-to-{to:yyyy-MM-dd}.csv");

    [HttpGet("sales-tax.pdf")]
    [RequirePermission(Permissions.ReportsFinancials)]
    public ActionResult SalesTaxPdf([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] int? siteId = null) =>
        Download(() => salesTax.Pdf(from, to, siteAccess.Current.ScopeTo(siteId)), "application/pdf",
            $"sales-tax-{from:yyyy-MM-dd}-to-{to:yyyy-MM-dd}.pdf");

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

    private ActionResult Download(Func<byte[]> file, string type, string name)
    {
        try
        {
            return File(file(), type, name);
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
