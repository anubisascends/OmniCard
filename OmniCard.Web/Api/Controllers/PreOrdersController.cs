using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Sales ▸ Pre-orders (<c>/api/preorders</c>): book a customer's pre-order of sealed product, take deposits, set stock
/// aside in booking order, pick up at the counter (<c>sales.counter.sell</c>) and cancel. Server only, like the
/// counter. Site access is checked by <see cref="PreOrderService"/> against the caller's sites.
/// </summary>
[Route("api/preorders")]
[ServerEditionOnly]
public sealed class PreOrdersController(
    PreOrderService preOrders,
    OrderPaymentService payments,
    PermissionService permissions,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    /// <summary>Pre-orders at the site (or every readable site). <paramref name="status"/>: open (default), ready,
    /// waiting, closed or all.</summary>
    [HttpGet]
    [RequirePermission(Permissions.SalesPreOrdersView, Permissions.SalesPreOrdersManage, Permissions.SalesCounterSell)]
    public ActionResult<IReadOnlyList<PreOrderSummaryDto>> List([FromQuery] int? siteId, [FromQuery] string? status, [FromQuery] int? customerId) =>
        Run(() => preOrders.List(siteAccess.Current.ScopeTo(siteId), status, customerId));

    /// <summary>What open pre-orders need per product and site.</summary>
    [HttpGet("products")]
    [RequirePermission(Permissions.SalesPreOrdersView, Permissions.SalesPreOrdersManage)]
    public ActionResult<IReadOnlyList<PreOrderProductDto>> Products([FromQuery] int? siteId) =>
        Run(() => preOrders.Products(siteAccess.Current.ScopeTo(siteId)));

    /// <summary>Sealed products to book, by name, set code or barcode.</summary>
    [HttpGet("products/search")]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public ActionResult<IReadOnlyList<PreOrderableProductDto>> SearchProducts([FromQuery] string? q, [FromQuery] string? game) =>
        Run(() => preOrders.SearchProducts(q, game));

    [HttpGet("{id:int}")]
    [RequirePermission(Permissions.SalesPreOrdersView, Permissions.SalesPreOrdersManage, Permissions.SalesCounterSell)]
    public ActionResult<PreOrderDto> Get(int id) => Run(() => preOrders.Get(id, siteAccess.Current));

    [HttpPost]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public async Task<ActionResult<PreOrderDto>> Create([FromBody] PreOrderCreateRequest request)
    {
        var clerk = await ClerkAsync();
        return Run(() => preOrders.Create(request, siteAccess.Current, clerk));
    }

    /// <summary>Sets a product's quantity (0 takes it off; a new product is added) and, when given, its price.</summary>
    [HttpPut("{id:int}/items/{productId:int}")]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public async Task<ActionResult<PreOrderDto>> SetItem(int id, int productId, [FromBody] PreOrderItemUpdateRequest request)
    {
        var clerk = await ClerkAsync();
        return Run(() => preOrders.SetItem(id, productId, request, siteAccess.Current, clerk));
    }

    [HttpPatch("{id:int}")]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public ActionResult<PreOrderDto> Update(int id, [FromBody] PreOrderUpdateRequest request) =>
        Run(() => preOrders.Update(id, request, siteAccess.Current));

    /// <summary>Takes a deposit (any tender; at most the price before tax less what's paid).</summary>
    [HttpPost("{id:int}/payments")]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public ActionResult<PreOrderDto> AddPayment(int id, [FromBody] CounterPaymentRequest request) =>
        Run(() =>
        {
            var current = preOrders.Get(id, siteAccess.Current);
            if (!current.CanWrite)
                throw new CheckoutException(403, "You can only look at this site's pre-orders.");
            payments.Add(id, request.Tender, request.Amount, request.Reference,
                AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");
            return preOrders.Get(id, siteAccess.Current);
        });

    /// <summary>Takes a deposit off (taken by mistake); store credit and gift card money goes back.</summary>
    [HttpDelete("{id:int}/payments/{paymentId:int}")]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public ActionResult<PreOrderDto> RemovePayment(int id, int paymentId) =>
        Run(() =>
        {
            var current = preOrders.Get(id, siteAccess.Current);
            if (!current.CanWrite)
                throw new CheckoutException(403, "You can only look at this site's pre-orders.");
            if (current.Status is "PickedUp" or "Cancelled")
                throw new CheckoutException(409, "This pre-order is finished.");
            payments.Remove(id, paymentId, AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");
            return preOrders.Get(id, siteAccess.Current);
        });

    /// <summary>Sets aside free stock for waiting pre-orders, in booking order.</summary>
    [HttpPost("allocate")]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public ActionResult<IReadOnlyList<PreOrderAllocationDto>> Allocate([FromQuery] int? siteId) =>
        Run(() => preOrders.Allocate(siteId, siteAccess.Current));

    /// <summary>Picks up what's set aside, paying what's due at the counter.</summary>
    [HttpPost("{id:int}/pick-up")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<PreOrderPickUpResultDto>> PickUp(int id, [FromBody] PreOrderPickUpRequest request)
    {
        var clerk = await ClerkAsync();
        try
        {
            return await preOrders.PickUp(id, request, siteAccess.Current, clerk);
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpPost("{id:int}/cancel")]
    [RequirePermission(Permissions.SalesPreOrdersManage)]
    public async Task<ActionResult<PreOrderDto>> Cancel(int id, [FromBody] PreOrderCancelRequest request)
    {
        var clerk = await ClerkAsync();
        return Run(() => preOrders.Cancel(id, request, siteAccess.Current, clerk));
    }

    private async Task<PreOrderClerk> ClerkAsync()
    {
        var userId = AppAuthGate.CurrentUserId(HttpContext);
        var name = AppAuthGate.CurrentUsername(HttpContext) ?? "";
        // No signed-in user (a passphrase-only site) is unrestricted, like the rest of the API there.
        if (userId is not int id)
            return new PreOrderClerk(null, name, CanOverridePrice: true, CanRefund: true);
        return new PreOrderClerk(id, name,
            await permissions.HasPermissionAsync(id, Permissions.SalesCounterPrice),
            await permissions.HasPermissionAsync(id, Permissions.SalesCounterRefund));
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
