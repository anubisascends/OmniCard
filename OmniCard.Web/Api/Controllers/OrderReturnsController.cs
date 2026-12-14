using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Returns, refunds and voids on an order (<c>/api/orders/{id}/returns</c>, <c>/api/orders/{id}/void</c>), backed by
/// <see cref="ReturnService"/>. Taking copies back needs <c>sales.orders.edit</c> (any order) or
/// <c>sales.counter.refund</c> (counter sales); giving money back on a counter sale, and voiding one, need
/// <c>sales.counter.refund</c>. Write access to the order's site, and to where copies go back, is checked.
/// </summary>
[ServerEditionOnly]
[Route("api/orders")]
public sealed class OrderReturnsController(
    ReturnService returns,
    IReceiptService receipts,
    IReceiptPdfExporter receiptPdf,
    IOrderService orders,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    PermissionService permissions,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    [HttpGet("{id:int}/returns/preview")]
    [RequirePermission(Permissions.SalesOrdersEdit, Permissions.SalesCounterRefund)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public async Task<ActionResult<ReturnPreviewDto>> Preview(int id) =>
        await Run(id, who => returns.Preview(id, siteAccess.Current, who));

    [HttpPost("{id:int}/returns")]
    [RequirePermission(Permissions.SalesOrdersEdit, Permissions.SalesCounterRefund)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public async Task<ActionResult<OrderReturnDto>> Return(int id, [FromBody] ReturnRequest request) =>
        await Run(id, who => returns.Return(id, request, siteAccess.Current, who));

    [HttpPost("{id:int}/void")]
    [RequirePermission(Permissions.SalesCounterRefund)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public async Task<ActionResult<OrderReturnDto>> Void(int id, [FromBody] VoidRequest request) =>
        await Run(id, who => returns.Void(id, request.Reason, siteAccess.Current, who));

    /// <summary>Print-ready HTML return receipt (like the sale's receipt).</summary>
    [HttpGet("{id:int}/returns/{returnId:int}/receipt.html")]
    [RequirePermission(Permissions.SalesOrdersView, Permissions.SalesCounterSell)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "id")]
    public ActionResult ReceiptHtml(int id, int returnId) =>
        BuildReceipt(id, returnId) is { } doc ? Content(ReceiptHtmlRenderer.Render(doc), "text/html") : NotFound();

    [HttpGet("{id:int}/returns/{returnId:int}/receipt.pdf")]
    [RequirePermission(Permissions.SalesOrdersView, Permissions.SalesCounterSell)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "id")]
    public ActionResult ReceiptPdf(int id, int returnId)
    {
        if (BuildReceipt(id, returnId) is not { } doc) return NotFound();
        var bytes = TempFile.Produce(".pdf", p => receiptPdf.Export(doc, p));
        return File(bytes, "application/pdf", $"return-{id}-{returnId}.pdf");
    }

    private ReceiptDocument? BuildReceipt(int orderId, int returnId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var ret = ReturnService.ReturnsOf(ctx, orderId).FirstOrDefault(r => r.Id == returnId);
        return ret is null ? null : ReturnService.ReturnReceipt(receipts.BuildReceipt(orderId), ret, orders.GetLines(orderId));
    }

    /// <summary>Runs a return action as the signed-in user, mapping refusals to their status.</summary>
    private async Task<ActionResult> Run<T>(int orderId, Func<Returner, T> action)
    {
        var userId = AppAuthGate.CurrentUserId(HttpContext);
        var name = AppAuthGate.CurrentUsername(HttpContext) ?? "";
        // No signed-in user (a passphrase-only site) is unrestricted, like the rest of the API there.
        var canRefund = userId is not int uid || await permissions.HasPermissionAsync(uid, Permissions.SalesCounterRefund);
        var canEdit = userId is not int uid2 || await permissions.HasPermissionAsync(uid2, Permissions.SalesOrdersEdit);
        if (!canEdit)
        {
            using var ctx = dbFactory.CreateDbContext();
            var channel = ctx.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => (SalesChannel?)o.Channel).FirstOrDefault();
            if (channel is not null && channel != SalesChannel.Counter)
                return StatusCode(403, new { error = "You don't have the right to take returns on this order." });
        }
        try
        {
            return Ok(action(new Returner(userId, name, canRefund)));
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
