using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.BuyList;

namespace OmniCard.Web.Api.Controllers;

/// <summary>The per-game Buy Lists — a global want list plus one per site. Anyone signed in can read them
/// (the lists of sites they can see; owned-copy counts stay within those sites); only administrators change them. The flag on scanned cards is served by
/// <see cref="CardScanController"/> and the customers' view by <see cref="KioskController"/>.</summary>
[ApiController]
[ApiAuth]
[Route("api/buy-list")]
public sealed class BuyListController(BuyListService buyList, RequestSiteAccess siteAccess) : ControllerBase
{
    /// <summary>The global list plus the lists of readable sites; <paramref name="siteId"/> (the top bar's site)
    /// shows only that site's list beside the global one, and its set-aside location.</summary>
    [HttpGet]
    public ActionResult<BuyListPageDto> List([FromQuery] string? game, [FromQuery] bool fulfilled = false,
        [FromQuery] int? siteId = null)
    {
        if (game is not null && LocationsController.ParseGame(game) is null)
            return BadRequest(new { error = $"Unknown game '{game}'" });
        var access = siteAccess.Current;
        return buyList.List(LocationsController.ParseGame(game), fulfilled, access.ReadableSiteIds,
            access.ScopeTo(siteId), siteId is int s && access.CanRead(s) ? s : null);
    }

    [HttpPost]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<BuyListEntryDto> Create([FromBody] BuyListEntryCreateRequest request)
    {
        try
        {
            return buyList.Add(request, AppAuthGate.CurrentUsername(HttpContext));
        }
        catch (BuyListException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<BuyListEntryDto> Update(int id, [FromBody] BuyListEntryUpdateRequest request)
    {
        try
        {
            return buyList.Update(id, request) is { } dto ? dto : NotFound();
        }
        catch (BuyListException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpDelete("{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult Delete(int id) => buyList.Delete(id) ? NoContent() : NotFound();

    [HttpPut("set-aside")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult SetAside([FromBody] BuyListSetAsideRequest request)
    {
        if (LocationsController.ParseGame(request.Game) is not { } game)
            return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        try
        {
            buyList.SetSetAside(game, request.LocationId, request.SiteId);
            return NoContent();
        }
        catch (BuyListException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
