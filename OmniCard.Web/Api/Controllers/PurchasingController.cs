using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Purchasing;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Inventory ▸ Purchasing (<c>/api/purchasing</c>): suppliers, purchase orders, receiving deliveries, reorder points,
/// low stock and Reorder. Site access is checked by <see cref="PurchasingService"/> against the caller's sites.
/// </summary>
[Route("api/purchasing")]
[ServerEditionOnly]
public sealed class PurchasingController(PurchasingService purchasing, RequestSiteAccess siteAccess) : ApiControllerBase
{
    // ── Suppliers ────────────────────────────────────────────────────────────────────────────────────

    [HttpGet("suppliers")]
    [RequirePermission(Permissions.PurchasingView, Permissions.PurchasingManage, Permissions.PurchasingReceive)]
    public ActionResult<IReadOnlyList<SupplierDto>> Suppliers() => Ok(purchasing.Suppliers());

    [HttpPost("suppliers")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<SupplierDto> CreateSupplier([FromBody] SupplierRequest request) => Run(() => purchasing.SaveSupplier(null, request));

    [HttpPut("suppliers/{id:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<SupplierDto> UpdateSupplier(int id, [FromBody] SupplierRequest request) => Run(() => purchasing.SaveSupplier(id, request));

    [HttpDelete("suppliers/{id:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public IActionResult DeleteSupplier(int id) => RunVoid(() => purchasing.DeleteSupplier(id));

    // ── Purchase orders ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Purchase orders at the site (or every readable site), newest first. <paramref name="status"/>:
    /// <c>open</c> (draft, ordered, partly received) or one status.</summary>
    [HttpGet("orders")]
    [RequirePermission(Permissions.PurchasingView, Permissions.PurchasingManage, Permissions.PurchasingReceive)]
    public ActionResult<IReadOnlyList<PurchaseOrderSummaryDto>> Orders([FromQuery] int? siteId, [FromQuery] string? status, [FromQuery] int? supplierId) =>
        Run(() => purchasing.Orders(siteAccess.Current.ScopeTo(siteId), status, supplierId));

    [HttpGet("orders/{id:int}")]
    [RequirePermission(Permissions.PurchasingView, Permissions.PurchasingManage, Permissions.PurchasingReceive)]
    public ActionResult<PurchaseOrderDto> Order(int id) => Run(() => purchasing.Order(id, siteAccess.Current));

    [HttpPost("orders")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<PurchaseOrderDto> Create([FromBody] PurchaseOrderCreateRequest request) =>
        Run(() => purchasing.Create(request, siteAccess.Current, Who));

    [HttpPut("orders/{id:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<PurchaseOrderDto> Update(int id, [FromBody] PurchaseOrderUpdateRequest request) =>
        Run(() => purchasing.Update(id, request, siteAccess.Current));

    [HttpDelete("orders/{id:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public IActionResult Delete(int id) => RunVoid(() => purchasing.Delete(id, siteAccess.Current));

    [HttpPost("orders/{id:int}/lines")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<PurchaseOrderDto> AddLine(int id, [FromBody] PurchaseOrderLineRequest request) =>
        Run(() => purchasing.AddLine(id, request, siteAccess.Current));

    [HttpPut("orders/{id:int}/lines/{lineId:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<PurchaseOrderDto> UpdateLine(int id, int lineId, [FromBody] PurchaseOrderLineUpdateRequest request) =>
        Run(() => purchasing.UpdateLine(id, lineId, request, siteAccess.Current));

    [HttpDelete("orders/{id:int}/lines/{lineId:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<PurchaseOrderDto> RemoveLine(int id, int lineId) =>
        Run(() => purchasing.RemoveLine(id, lineId, siteAccess.Current));

    [HttpPost("orders/{id:int}/ordered")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<PurchaseOrderDto> MarkOrdered(int id) => Run(() => purchasing.MarkOrdered(id, siteAccess.Current));

    [HttpPost("orders/{id:int}/cancel")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<PurchaseOrderDto> Cancel(int id) => Run(() => purchasing.Cancel(id, siteAccess.Current));

    [HttpPost("orders/{id:int}/close")]
    [RequirePermission(Permissions.PurchasingManage, Permissions.PurchasingReceive)]
    public ActionResult<PurchaseOrderDto> Close(int id) => Run(() => purchasing.Close(id, siteAccess.Current));

    [HttpPost("orders/{id:int}/receive")]
    [RequirePermission(Permissions.PurchasingReceive)]
    public ActionResult<PurchaseReceiveResultDto> Receive(int id, [FromBody] PurchaseReceiveRequest request) =>
        Run(() => purchasing.Receive(id, request, siteAccess.Current, Who));

    // ── Reorder points + low stock ───────────────────────────────────────────────────────────────────

    [HttpGet("products/{productId:int}/reorder")]
    [RequirePermission(Permissions.PurchasingView, Permissions.PurchasingManage, Permissions.InventoryView)]
    public ActionResult<IReadOnlyList<ReorderPointDto>> ReorderPoints(int productId) =>
        Run(() => purchasing.ReorderPoints(productId, siteAccess.Current));

    [HttpPut("products/{productId:int}/reorder/{siteId:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<IReadOnlyList<ReorderPointDto>> SetReorderPoint(int productId, int siteId, [FromBody] ReorderPointRequest request) =>
        Run(() => purchasing.SetReorderPoint(productId, siteId, request, siteAccess.Current));

    [HttpDelete("products/{productId:int}/reorder/{siteId:int}")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<IReadOnlyList<ReorderPointDto>> ClearReorderPoint(int productId, int siteId) =>
        Run(() => purchasing.SetReorderPoint(productId, siteId, null, siteAccess.Current));

    [HttpGet("low-stock")]
    [RequirePermission(Permissions.PurchasingView, Permissions.PurchasingManage)]
    public ActionResult<IReadOnlyList<LowStockRowDto>> LowStock([FromQuery] int? siteId, [FromQuery] string? game) =>
        Run(() => purchasing.LowStock(siteAccess.Current.ScopeTo(siteId), game));

    /// <summary>Sealed products to put on an order line: by name, set code or barcode.</summary>
    [HttpGet("products")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<IReadOnlyList<PurchasableProductDto>> Products([FromQuery] string? q, [FromQuery] string? game) =>
        Ok(purchasing.Products(q, game));

    [HttpPost("reorder")]
    [RequirePermission(Permissions.PurchasingManage)]
    public ActionResult<ReorderResultDto> Reorder([FromBody] ReorderRequest request) =>
        Run(() => purchasing.Reorder(request, siteAccess.Current, Who));

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private Purchaser Who => new(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action()!;
        }
        catch (PurchasingException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }

    private IActionResult RunVoid(Action action)
    {
        try
        {
            action();
            return NoContent();
        }
        catch (PurchasingException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }
}
