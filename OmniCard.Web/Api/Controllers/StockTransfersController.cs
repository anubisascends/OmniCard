using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Security;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Stock transfers between sites (Inventory ▸ Transfers), OmniCard Server only. <see cref="StockTransferService"/>
/// checks the caller's sites: the sending site dispatches and cancels, the receiving site requests and receives.
/// </summary>
[Route("api/stock-transfers")]
[ServerEditionOnly]
public sealed class StockTransfersController(
    StockTransferService transfers,
    IStockTransferPdfExporter pdf,
    PermissionService permissions,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    /// <summary><paramref name="view"/>: incoming, outgoing, transit, history (none = all).</summary>
    [HttpGet]
    [RequirePermission(Permissions.TransfersView)]
    public ActionResult<IReadOnlyList<StockTransferSummaryDto>> List([FromQuery] string? view, [FromQuery] int? siteId, [FromQuery] string? q) =>
        Run(() => transfers.List(view, siteAccess.Current.ScopeTo(siteId), q));

    [HttpGet("incoming-count")]
    [RequirePermission(Permissions.TransfersView)]
    public ActionResult<int> IncomingCount([FromQuery] int? siteId) =>
        Run(() => transfers.IncomingCount(siteAccess.Current.ScopeTo(siteId)));

    /// <summary>Copies on their way from or to the site (or every readable site).</summary>
    [HttpGet("in-transit")]
    [RequirePermission(Permissions.TransfersView)]
    public ActionResult<IReadOnlyList<InTransitItemDto>> InTransit([FromQuery] int? siteId) =>
        Run(() => transfers.InTransit(siteAccess.Current.ScopeTo(siteId)));

    [HttpGet("sites")]
    [RequirePermission(Permissions.TransfersManage)]
    public ActionResult<IReadOnlyList<TransferSiteDto>> Sites() => Run(() => transfers.Sites(siteAccess.Current));

    /// <summary>Stock to put on a transfer: by search, or by a scanned code.</summary>
    [HttpGet("stock")]
    [RequirePermission(Permissions.TransfersManage)]
    public ActionResult<IReadOnlyList<TransferStockDto>> Stock([FromQuery] int siteId, [FromQuery] string? q, [FromQuery] string? code) =>
        Run(() => transfers.FindStock(siteId, q, code, siteAccess.Current));

    /// <summary>The lots picked on Collection or Inventory, as stock to send.</summary>
    [HttpPost("stock")]
    [RequirePermission(Permissions.TransfersManage)]
    public ActionResult<IReadOnlyList<TransferStockDto>> StockOf([FromBody] LotIdsRequest request) =>
        Run(() => transfers.Stock(request.LotIds, siteAccess.Current));

    [HttpGet("{id:int}")]
    [RequirePermission(Permissions.TransfersView)]
    public ActionResult<StockTransferDto> Get(int id) => Run(() => transfers.Get(id, siteAccess.Current));

    [HttpPost]
    [RequirePermission(Permissions.TransfersManage)]
    public ActionResult<StockTransferDto> Create([FromBody] StockTransferCreateRequest request) =>
        Run(() => transfers.Create(request, siteAccess.Current, Who));

    [HttpPut("{id:int}")]
    [RequirePermission(Permissions.TransfersManage)]
    public ActionResult<StockTransferDto> Update(int id, [FromBody] StockTransferUpdateRequest request) =>
        Run(() => transfers.Update(id, request, siteAccess.Current));

    /// <summary>Sends a request to the site that has the stock.</summary>
    [HttpPost("{id:int}/submit")]
    [RequirePermission(Permissions.TransfersManage)]
    public ActionResult<StockTransferDto> Submit(int id, [FromBody] StockTransferRevisionRequest request) =>
        Run(() => transfers.Submit(id, request.Revision, siteAccess.Current));

    /// <summary>Takes the copies out of stock and on their way. 409 with code <c>listed</c> when listings must end first.</summary>
    [HttpPost("{id:int}/dispatch")]
    [RequirePermission(Permissions.TransfersManage)]
    public async Task<ActionResult<StockTransferDto>> Dispatch(int id, [FromBody] StockTransferDispatchRequest request)
    {
        try
        {
            return Ok(await transfers.DispatchAsync(id, request, siteAccess.Current, Who));
        }
        catch (TransferListedException ex) { return Conflict(new { error = ex.Message, code = "listed" }); }
        catch (InventoryActionException ex) { return StatusCode(ex.StatusCode, new { error = ex.Message }); }
    }

    /// <summary>Calls a transfer off. One that's on its way also needs <c>transfers.cancel</c>.</summary>
    [HttpPost("{id:int}/cancel")]
    [RequirePermission(Permissions.TransfersManage, Permissions.TransfersCancel)]
    public async Task<ActionResult<StockTransferDto>> Cancel(int id, [FromBody] StockTransferCancelRequest request)
    {
        var mayRecall = AppAuthGate.CurrentUserId(HttpContext) is int userId && await permissions.HasPermissionAsync(userId, Permissions.TransfersCancel);
        return Run(() => transfers.Cancel(id, request, siteAccess.Current, Who, mayRecall));
    }

    /// <summary>The items a scan names while receiving.</summary>
    [HttpGet("{id:int}/find")]
    [RequirePermission(Permissions.TransfersReceive)]
    public ActionResult<IReadOnlyList<int>> Find(int id, [FromQuery] string? code) => Run(() => transfers.FindItems(id, code, siteAccess.Current));

    [HttpPost("{id:int}/receive")]
    [RequirePermission(Permissions.TransfersReceive)]
    public ActionResult<StockTransferDto> Receive(int id, [FromBody] StockTransferReceiveRequest request)
    {
        try
        {
            return Run(() => transfers.Receive(id, request, siteAccess.Current, Who));
        }
        catch (LocationRuleException ex) { return Conflict(new { error = ex.Message }); }
    }

    [HttpGet("{id:int}/packing-slip.pdf")]
    [RequirePermission(Permissions.TransfersView)]
    public IActionResult PackingSlip(int id) => Pdf(id, "packing-slip", pdf.ExportPackingSlip);

    [HttpGet("{id:int}/discrepancies.pdf")]
    [RequirePermission(Permissions.TransfersView)]
    public IActionResult Discrepancies(int id) => Pdf(id, "discrepancies", pdf.ExportDiscrepancies);

    private IActionResult Pdf(int id, string name, Action<OmniCard.Shared.Inventory.StockTransfer, string, string, string> export)
    {
        try
        {
            var (transfer, from, to) = transfers.ForPdf(id, siteAccess.Current);
            var bytes = TempFile.Produce(".pdf", p => export(transfer, from, to, p));
            return File(bytes, "application/pdf", $"{transfer.TransferNumber}-{name}.pdf");
        }
        catch (InventoryActionException ex) { return StatusCode(ex.StatusCode, new { error = ex.Message }); }
    }

    private InventoryActor Who => new(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return Ok(action());
        }
        catch (InventoryActionException ex) { return StatusCode(ex.StatusCode, new { error = ex.Message }); }
    }
}
