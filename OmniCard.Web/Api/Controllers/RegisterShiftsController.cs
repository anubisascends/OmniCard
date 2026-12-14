using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// A site's register (<c>/api/counter/shifts</c>): open with a float, cash in and out, close with a blind count,
/// X/Z reports. Opening, cash movements and closing need <see cref="Permissions.SalesCounterShift"/> and write
/// access to the site; the expected cash of an open shift is only shown to <see cref="Permissions.ReportsRead"/>.
/// </summary>
[ServerEditionOnly]
[Route("api/counter/shifts")]
public sealed class RegisterShiftsController(
    RegisterShiftService shifts,
    ISlipPdfExporter slipPdf,
    PermissionService permissions,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    /// <summary>The site's open shift (null when the register is closed).</summary>
    [HttpGet("current")]
    [RequirePermission(Permissions.SalesCounterSell, Permissions.SalesCounterShift)]
    public async Task<ActionResult<RegisterShiftDto?>> Current([FromQuery] int? siteId = null)
    {
        var site = siteId ?? Site.DefaultSiteId;
        if (Denied(site, write: false) is { } denied) return denied;
        return Ok(shifts.Current(site, await SeesExpectedAsync()));
    }

    [HttpGet]
    [RequirePermission(Permissions.ReportsRead)]
    public ActionResult<IReadOnlyList<RegisterShiftDto>> List([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] int? siteId = null)
    {
        try
        {
            return Ok(shifts.List(siteAccess.Current.ScopeTo(siteId), from, to, showExpected: true));
        }
        catch (ReportRequestException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("open")]
    [RequirePermission(Permissions.SalesCounterShift)]
    public ActionResult<RegisterShiftDto> Open([FromBody] ShiftOpenRequest request)
    {
        var site = request.SiteId ?? Site.DefaultSiteId;
        if (Denied(site, write: true) is { } denied) return denied;
        return Run(() => shifts.Open(site, request.OpeningFloat, UserId, UserName));
    }

    [HttpPost("{id:int}/cash")]
    [RequirePermission(Permissions.SalesCounterShift)]
    public ActionResult<CashMovementDto> Cash(int id, [FromBody] CashMovementRequest request)
    {
        if (ShiftDenied(id, write: true) is { } denied) return denied;
        return Run(() => shifts.AddMovement(id, request.Type, request.Amount, request.Reason, UserId, UserName));
    }

    [HttpPost("{id:int}/close")]
    [RequirePermission(Permissions.SalesCounterShift)]
    public ActionResult<RegisterShiftReportDto> Close(int id, [FromBody] ShiftCloseRequest request)
    {
        if (ShiftDenied(id, write: true) is { } denied) return denied;
        return Run(() => shifts.Close(id, request.CountedCash, request.Notes, UserId, UserName));
    }

    /// <summary>The X (open) or Z (closed) report.</summary>
    [HttpGet("{id:int}")]
    [RequirePermission(Permissions.ReportsRead, Permissions.SalesCounterShift)]
    public async Task<ActionResult<RegisterShiftReportDto>> Report(int id)
    {
        if (ShiftDenied(id, write: false) is { } denied) return denied;
        var show = await SeesExpectedAsync();
        return Run(() => shifts.Report(id, show));
    }

    [HttpGet("{id:int}/report.html")]
    [RequirePermission(Permissions.ReportsRead, Permissions.SalesCounterShift)]
    public async Task<IActionResult> ReportHtml(int id)
    {
        if (ShiftDenied(id, write: false) is { } denied) return denied;
        var slip = shifts.Slip(id, await SeesExpectedAsync());
        return Content(SlipHtmlRenderer.Render(slip), "text/html");
    }

    [HttpGet("{id:int}/report.pdf")]
    [RequirePermission(Permissions.ReportsRead, Permissions.SalesCounterShift)]
    public async Task<IActionResult> ReportPdf(int id)
    {
        if (ShiftDenied(id, write: false) is { } denied) return denied;
        var slip = shifts.Slip(id, await SeesExpectedAsync());
        return File(slipPdf.Export(slip), "application/pdf", $"shift-{id}.pdf");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private int? UserId => AppAuthGate.CurrentUserId(HttpContext);
    private string UserName => AppAuthGate.CurrentUsername(HttpContext) ?? "";

    /// <summary>Whether the user sees an open drawer's expected cash (a passphrase-only site sees everything).</summary>
    private async Task<bool> SeesExpectedAsync() =>
        UserId is not int id || await permissions.HasPermissionAsync(id, Permissions.ReportsRead);

    private ActionResult? Denied(int siteId, bool write) =>
        RequireSiteAccessAttribute.Check(siteAccess.Current, [siteId], write ? SiteAccessLevel.Write : SiteAccessLevel.Read) as ActionResult;

    /// <summary>404 for an unknown shift or one at a site the user can't see; 403 when read-only.</summary>
    private ActionResult? ShiftDenied(int id, bool write)
    {
        var shift = shifts.Find(id);
        if (shift is null || !siteAccess.Current.CanRead(shift.SiteId)) return NotFound(new { error = "Shift not found." });
        return Denied(shift.SiteId, write);
    }

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action()!;
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
