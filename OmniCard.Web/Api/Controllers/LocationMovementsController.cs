using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Inventory;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Data;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Locations;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Who moved what where (Locations ▸ Location movements). Admins only. Reading works in both editions;
/// correcting a movement is for stores (<see cref="ServerEditionOnlyAttribute"/>).</summary>
[Route("api/locations/movements")]
[ApiAuth(RequireAdmin = true)]
public sealed class LocationMovementsController(LocationMovementService movements, AppEdition edition) : ApiControllerBase
{
    /// <summary>Newest first. <paramref name="userId"/> 0 = the server itself; <paramref name="from"/> /
    /// <paramref name="to"/> are instants (<paramref name="to"/> exclusive).</summary>
    [HttpGet]
    public ActionResult<LocationMovementPageDto> List([FromQuery] int? userId, [FromQuery] int? fromLocationId, [FromQuery] int? toLocationId,
        [FromQuery] string? department, [FromQuery] string? item, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to,
        [FromQuery] int page = 0, [FromQuery] int pageSize = 50)
    {
        LocationDepartment? parsed = null;
        if (!string.IsNullOrWhiteSpace(department))
        {
            if (!Enum.TryParse<LocationDepartment>(department, ignoreCase: true, out var d) || !Enum.IsDefined(d))
                return BadRequest(new { error = $"Unknown department '{department}'." });
            parsed = d;
        }
        return movements.List(new LocationMovementQuery
        {
            UserId = userId, FromLocationId = fromLocationId, ToLocationId = toLocationId, Department = parsed, Item = item,
            From = from?.UtcDateTime, To = to?.UtcDateTime, Page = page, PageSize = pageSize,
        }, CanEdit);
    }

    [HttpGet("users")]
    public ActionResult<IReadOnlyList<LocationMovementUserDto>> Users() => Ok(movements.Users());

    [HttpGet("{id:int}")]
    public ActionResult<LocationMovementDto> Get(int id) => LocationAdminResults.Run(() => movements.Get(id, CanEdit));

    /// <summary>What is where the movement came from, to add an item it missed.</summary>
    [HttpGet("{id:int}/candidates")]
    [ServerEditionOnly]
    public ActionResult<IReadOnlyList<LocationMovementCandidateDto>> Candidates(int id, [FromQuery] string? q) =>
        LocationAdminResults.Run(() => movements.Candidates(id, q));

    /// <summary>Corrects the movement and moves the stock to match, all or nothing. 409 when copies aren't there any
    /// more, are listed or reserved, or the destination's type doesn't take them.</summary>
    [HttpPut("{id:int}")]
    [ServerEditionOnly]
    public ActionResult<LocationMovementDto> Edit(int id, [FromBody] EditLocationMovementRequest request) =>
        LocationAdminResults.Run(() => movements.Edit(id, request,
            new InventoryActor(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "")));

    private bool CanEdit => !edition.IsPersonal;
}
