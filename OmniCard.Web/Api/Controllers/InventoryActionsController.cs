using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Inventory ▸ Open product (<c>/api/inventory/open</c>, <c>/api/inventory/openings</c>) and Remove from inventory
/// (<c>/api/inventory/write-offs</c>). Site access is checked by <see cref="ProductOpeningService"/> and
/// <see cref="InventoryWriteOffService"/> against the caller's sites.
/// </summary>
[Route("api/inventory")]
public sealed class InventoryActionsController(
    ProductOpeningService openings,
    InventoryWriteOffService writeOffs,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    // ── Open product ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Sealed products matching a scanned barcode or a name, those with copies first.</summary>
    [HttpGet("open/find")]
    [RequirePermission(Permissions.InventoryOpen)]
    public ActionResult<IReadOnlyList<ProductDto>> Find([FromQuery] string? q, [FromQuery] int? siteId = null) =>
        Run(() => openings.Find(q, siteAccess.Current.ScopeTo(siteId)));

    /// <summary>A product's lots (with free copies) and saved contents.</summary>
    [HttpGet("open/products/{id:int}")]
    [RequirePermission(Permissions.InventoryOpen)]
    public ActionResult<OpenProductDto> Product(int id, [FromQuery] int? siteId = null) =>
        Run(() => openings.Product(id, siteAccess.Current.ScopeTo(siteId)));

    [HttpPost("open")]
    [RequirePermission(Permissions.InventoryOpen)]
    public ActionResult<OpeningDto> Open([FromBody] OpenProductRequest request) =>
        Run(() => openings.Open(request, siteAccess.Current, Who));

    /// <summary>Openings at the site (or every readable site), newest first.</summary>
    [HttpGet("openings")]
    [RequirePermission(Permissions.InventoryOpen, Permissions.InventoryView)]
    public ActionResult<IReadOnlyList<OpeningDto>> History([FromQuery] int? siteId = null, [FromQuery] int take = 50) =>
        Run(() => openings.History(siteAccess.Current.ScopeTo(siteId), take));

    /// <summary>One opening (the Scan page reads it for the cost of each card it holds).</summary>
    [HttpGet("openings/{id:int}")]
    [RequirePermission(Permissions.InventoryOpen, Permissions.InventoryView, Permissions.ScanCommit)]
    public ActionResult<OpeningDto> Opening(int id) => Run(() => openings.Get(id, siteAccess.Current));

    [HttpPost("openings/{id:int}/undo")]
    [RequirePermission(Permissions.InventoryOpen)]
    public ActionResult<OpeningDto> Undo(int id) => Run(() => openings.Undo(id, siteAccess.Current, Who));

    // ── Remove from inventory ────────────────────────────────────────────────────────────────────────

    /// <summary>A lot's free copies and what one costs and is worth, for the Remove from inventory dialog.</summary>
    [HttpGet("lots/{id:int}/write-off")]
    [RequirePermission(Permissions.InventoryWriteOff)]
    public ActionResult<WriteOffTargetDto> WriteOffTarget(int id) => Run(() => writeOffs.Target(id, siteAccess.Current));

    [HttpPost("write-offs")]
    [RequirePermission(Permissions.InventoryWriteOff)]
    public ActionResult<WriteOffDto> WriteOff([FromBody] WriteOffRequest request) =>
        Run(() => writeOffs.WriteOff(request, siteAccess.Current, Who));

    /// <summary>What a customer was given (gifts and giveaways to them), newest first.</summary>
    [HttpGet("write-offs")]
    [RequirePermission(Permissions.InventoryWriteOff, Permissions.InventoryView, Permissions.ReportsRead)]
    public ActionResult<IReadOnlyList<WriteOffDto>> ForCustomer([FromQuery] int customerId) =>
        Run(() => writeOffs.ForCustomer(customerId, siteAccess.Current.ScopeTo(null)));

    private InventoryActor Who => new(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action()!;
        }
        catch (InventoryActionException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
