using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Intake — buying singles over the counter (<c>/api/intake</c>): price scanned cards as a cash / trade
/// quote, buy them into the admin's intake location (paying cash or store credit), and review the
/// history. Settings ▸ Intake (PUT) is admin-only.
/// </summary>
[ServerEditionOnly]
public sealed class IntakeController(
    IntakeService intake,
    IIntakeSettingsService settings,
    IStorageContainerService containers,
    RequestSiteAccess siteAccess,
    OmniCard.Web.Services.CustomerHolds.CustomerHoldService? holds = null) : ApiControllerBase
{
    /// <summary>The intake settings — the counter needs the percentages, the customer view and whether
    /// <paramref name="siteId"/> (default: the default site) has an intake location; Settings ▸ Intake
    /// edits the whole thing, one site's location at a time.</summary>
    [HttpGet("settings")]
    [RequirePermission(Permissions.IntakeQuote, Permissions.IntakeHistory, Permissions.SettingsView)]
    public ActionResult<IntakeSettingsDto> GetSettings([FromQuery] int? siteId = null)
    {
        var s = settings.Get();
        var site = siteId ?? Site.DefaultSiteId;
        var location = intake.LocationFor(s, site);
        return IntakeService.ToDto(s, LocationName(location)) with { LocationId = location, SiteId = site };
    }

    [HttpPut("settings")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<IntakeSettingsDto> PutSettings([FromBody] IntakeSettingsDto request)
    {
        if (request.LocationId is int id && containers.GetAll().All(c => c.Id != id))
            return BadRequest(new { error = "That location doesn't exist." });
        if (request.SiteId is int siteId && !siteAccess.Current.CanRead(siteId))
            return BadRequest(new { error = "That site doesn't exist." });
        try
        {
            return GetSettings(intake.SaveSettings(IntakeService.FromDto(request), request.SiteId));
        }
        catch (IntakeException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpPost("quote")]
    [RequirePermission(Permissions.IntakeQuote)]
    public ActionResult<IntakeQuoteDto> Quote([FromBody] IntakeQuoteRequest request)
    {
        if (request.SiteId is int siteId && !siteAccess.Current.CanRead(siteId))
            return NotFound(new { error = "Site not found." });
        try
        {
            return intake.Quote(request);
        }
        catch (IntakeException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpPost("accept")]
    [RequirePermission(Permissions.IntakeBuy)]
    public ActionResult<IntakeAcceptResultDto> Accept([FromBody] IntakeAcceptRequest request)
    {
        // The cards go into the buying site's intake location, so the buyer must be able to write to that site.
        var siteId = request.SiteId ?? Site.DefaultSiteId;
        if (RequireSiteAccessAttribute.Check(siteAccess.Current, [siteId], SiteAccessLevel.Write) is ActionResult denied)
            return denied;
        if (intake.LocationFor(settings.Get(), siteId) is int locationId && !siteAccess.CanWriteLocation(locationId))
            return StatusCode(403, new { error = "You can't add cards to the intake location's site." });
        try
        {
            var result = intake.Accept(request, AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "",
                siteAccess.CanWriteLocation);
            return holds is null ? result : result with { CustomerHolds = holds.MatchNewLots(intake.LotIdsOf(result.IntakeId), siteAccess.Current) };
        }
        catch (IntakeException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, quote = ex.Quote });
        }
    }

    /// <summary>Intake history: buys at sites the user can read, narrowed to <paramref name="siteId"/>.</summary>
    [HttpGet]
    [RequirePermission(Permissions.IntakeHistory)]
    public ActionResult<IntakePageDto> List(
        [FromQuery] int page = 0, [FromQuery] int pageSize = 50, [FromQuery] int? customerId = null,
        [FromQuery] int? userId = null, [FromQuery] DateTime? from = null, [FromQuery] DateTime? to = null,
        [FromQuery] int? siteId = null) =>
        intake.List(page, pageSize, customerId, userId, from, to, siteAccess.Current.ScopeTo(siteId));

    [HttpGet("{id:int}")]
    [RequirePermission(Permissions.IntakeHistory)]
    public ActionResult<IntakeDetailDto> Get(int id) =>
        intake.Get(id) is { } detail && siteAccess.Current.CanRead(detail.Summary.SiteId) ? detail : NotFound();

    private string? LocationName(int? id) => id is int value ? containers.GetAll().FirstOrDefault(c => c.Id == value)?.Name : null;
}
