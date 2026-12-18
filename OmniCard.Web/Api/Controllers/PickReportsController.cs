using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Pick reports (<c>/api/pick-reports</c>), both editions: made from Reports ▸ Stock aging, printed (PDF with the code as
/// a barcode), opened again by code and checked off on Reports ▸ Pick reports. Reading and making them needs
/// <see cref="Permissions.ReportsRead"/>; checking lines off moves stock, so moving singles also needs
/// <see cref="Permissions.CollectionEdit"/> and sealed product <see cref="Permissions.InventoryEdit"/>. Site access is
/// checked by <see cref="PickReportService"/>.
/// </summary>
[Route("api/pick-reports")]
[RequirePermission(Permissions.ReportsRead)]
public sealed class PickReportsController(
    PickReportService pickReports,
    IPickReportPdfExporter pdf,
    PermissionService permissions,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    /// <summary>Recent pick reports the caller can read, newest first (<paramref name="open"/>: only those not finished).</summary>
    [HttpGet]
    public ActionResult<IReadOnlyList<PickReportSummaryDto>> List([FromQuery] int? siteId = null, [FromQuery] bool open = false,
        [FromQuery] int take = 50) =>
        Run(() => pickReports.List(siteAccess.Current, siteId, open, take));

    [HttpPost]
    public ActionResult<PickReportDto> Create([FromBody] CreatePickReportRequest request) =>
        Run(() => pickReports.Create(request, siteAccess.Current, Who));

    /// <summary>The report with a code typed or scanned (<c>PK-7KQ2MX</c>; case, dashes and the <c>PK</c> don't matter).</summary>
    [HttpGet("find")]
    public ActionResult<PickReportDto> Find([FromQuery] string? code) => Run(() => pickReports.Find(code, siteAccess.Current));

    [HttpGet("{id:int}")]
    public ActionResult<PickReportDto> Get(int id) => Run(() => pickReports.Get(id, siteAccess.Current));

    /// <summary>The printable pick sheet.</summary>
    [HttpGet("{id:int}.pdf")]
    public IActionResult Pdf(int id)
    {
        try
        {
            var (report, siteName) = pickReports.ForPdf(id, siteAccess.Current);
            var bytes = TempFile.Produce(".pdf", p => pdf.Export(report, siteName, p));
            return File(bytes, "application/pdf", $"pick-report-{report.Code}.pdf");
        }
        catch (PickReportException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    /// <summary>Checks lines off: move them to a location, confirm where they already are, or skip them.</summary>
    [HttpPost("{id:int}/verify")]
    public async Task<ActionResult<PickReportDto>> Verify(int id, [FromBody] VerifyPickLinesRequest request)
    {
        var rights = await RightsAsync();
        return Run(() => pickReports.Verify(id, request, siteAccess.Current, Who, rights));
    }

    /// <summary>Puts confirmed or skipped lines back to not checked.</summary>
    [HttpPost("{id:int}/reset")]
    public ActionResult<PickReportDto> Reset(int id, [FromBody] ResetPickLinesRequest request) =>
        Run(() => pickReports.Reset(id, request, siteAccess.Current));

    private async Task<PickMoveRights> RightsAsync()
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is not { } userId) return PickMoveRights.None;
        return new PickMoveRights(
            await permissions.HasPermissionAsync(userId, Permissions.CollectionEdit),
            await permissions.HasPermissionAsync(userId, Permissions.InventoryEdit));
    }

    private InventoryActor Who => new(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action()!;
        }
        catch (PickReportException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
