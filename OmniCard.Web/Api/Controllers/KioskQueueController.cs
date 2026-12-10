using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Kiosk;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Staff side of the customer kiosk (Sales ▸ Kiosk): the queue of pick lists customers sent to the counter,
/// claiming one to pull the cards, trimming it, and turning it into an order. A list belongs to its kiosk's
/// site: the queue follows the site picker (a list shows where its kiosk is, or where it holds a copy), the
/// location of a copy in a site the user can't read is left out, and working a list needs write access to
/// its kiosk's site.
/// </summary>
[ServerEditionOnly]
[ApiController]
[ApiAuth]
[Route("api/kiosk-queue")]
public sealed class KioskQueueController(KioskService kiosk, RequestSiteAccess siteAccess) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.SalesKioskView)]
    public ActionResult<IReadOnlyList<KioskQueueEntryDto>> Get([FromQuery] int? siteId = null)
    {
        var access = siteAccess.Current;
        return kiosk.GetQueue(access.ScopeTo(siteId))
            .Select(e => e with
            {
                CanWrite = access.CanWrite(e.SiteId),
                Lines = e.Lines
                    .Select(l => access.CanRead(l.SiteId) ? l : l with { LocationId = null, LocationName = null, Page = null, Slot = null, Section = null })
                    .ToList(),
            })
            .ToList();
    }

    /// <summary>Lists waiting to be claimed (and customers browsing) at kiosks of the readable sites (or
    /// just <paramref name="siteId"/>) — polled for the Sales nav badge.</summary>
    [HttpGet("count")]
    [RequirePermission(Permissions.SalesKioskView)]
    public ActionResult<KioskQueueCountDto> Count([FromQuery] int? siteId = null) =>
        kiosk.GetQueueCount(siteAccess.Current.ScopeTo(siteId));

    [HttpPost("{id:int}/claim")]
    [RequirePermission(Permissions.SalesKioskFulfill)]
    public IActionResult Claim(int id) => Run(id, () =>
        kiosk.Claim(id, AppAuthGate.CurrentUserId(HttpContext) ?? 0, AppAuthGate.CurrentUsername(HttpContext) ?? ""));

    [HttpPost("{id:int}/unclaim")]
    [RequirePermission(Permissions.SalesKioskFulfill)]
    public IActionResult Unclaim(int id) => Run(id, () => kiosk.Unclaim(id));

    /// <summary>Drops copies of one held lot from the list (all of them when <paramref name="quantity"/> is omitted).</summary>
    [HttpDelete("{id:int}/holds/{holdId:int}")]
    [RequirePermission(Permissions.SalesKioskFulfill)]
    public IActionResult RemoveHold(int id, int holdId, [FromQuery] int? quantity) =>
        Run(id, () => kiosk.RemoveQueueHold(id, holdId, quantity));

    [HttpPost("{id:int}/cancel")]
    [RequirePermission(Permissions.SalesKioskFulfill)]
    public IActionResult Cancel(int id) => Run(id, () => kiosk.Cancel(id));

    [HttpPost("{id:int}/order")]
    [RequirePermission(Permissions.SalesKioskFulfill)]
    public ActionResult<KioskCreateOrderResultDto> CreateOrder(int id, [FromBody] KioskCreateOrderRequest request)
    {
        if (Denied(id) is ActionResult denied) return denied;
        try
        {
            return kiosk.CreateOrder(id, request.CustomerId, request.CustomerName);
        }
        catch (KioskException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }

    /// <summary>Working a list needs write access to its kiosk's site (unreadable → 404, read-only → 403).</summary>
    private IActionResult? Denied(int sessionId) =>
        kiosk.SiteOfSession(sessionId) is int site
            ? RequireSiteAccessAttribute.Check(siteAccess.Current, [site], SiteAccessLevel.Write)
            : null;

    private IActionResult Run(int sessionId, Action action)
    {
        if (Denied(sessionId) is { } denied) return denied;
        try
        {
            action();
            return NoContent();
        }
        catch (KioskException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }
}
