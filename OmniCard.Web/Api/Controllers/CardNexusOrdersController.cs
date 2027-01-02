using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardNexus;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Api.Controllers;

/// <summary>CardNexus orders in Sales: syncing them now, an order's CardNexus side (the order drawer) and shipping it
/// (<see cref="CardNexusFulfillment"/>).</summary>
[Route("api/cardnexus/orders")]
[ServerEditionOnly]
public sealed class CardNexusOrdersController(
    CardNexusOrderSync sync, CardNexusFulfillment fulfillment, CardNexusOrderPollingService worker, CardNexusSettingsService settings, IDbContextFactory<OmniCardDbContext> factory, RequestSiteAccess siteAccess) : ApiControllerBase
{
    [HttpGet("status")]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Site = "siteId")]
    public ActionResult<CardNexusSyncStatusDto> Status([FromQuery] int? siteId = null)
    {
        var active = settings.Active();
        var accounts = active.Where(Used(active, siteId, siteAccess.Current.CanRead)).ToList();
        return new CardNexusSyncStatusDto(accounts.Count > 0, Utc(accounts.Max(a => a.LastOrderSyncAt)),
            accounts.Select(a => a.LastOrderSyncError).FirstOrDefault(e => e is not null), Utc(accounts.Max(a => a.LastWebhookAt)));
    }

    /// <summary>Reads the orders now, with the account used at the site (every one the user may use, without a site).</summary>
    [HttpPost("sync")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Site = "siteId")]
    public async Task<ActionResult<CardNexusSyncResultDto>> Sync([FromQuery] int? siteId = null, CancellationToken ct = default)
    {
        var report = await sync.SyncNowAsync(Used(settings.Active(), siteId, siteAccess.Current.CanWrite), ct);
        if (report is null)
            return Conflict(new { error = "CardNexus isn't connected, or is turned off (Administration ▸ CardNexus).", reason = "notConnected" });
        var o = report.Orders;
        return new CardNexusSyncResultDto(o.Created, o.Updated, o.Cancelled, o.UnlinkedCopies, report.Errors);
    }

    /// <summary>The CardNexus side of OmniCard order <paramref name="orderId"/> (404 when it didn't come from there).</summary>
    [HttpGet("{orderId:int}")]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "orderId")]
    public ActionResult<CardNexusOrderDto> Get(int orderId) => Find(orderId) is { } row ? ToDto(row) : NotFound();

    /// <summary>Reads one order from CardNexus again.</summary>
    [HttpPost("{orderId:int}/refresh")]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "orderId")]
    public async Task<ActionResult<CardNexusOrderDto>> Refresh(int orderId, CancellationToken ct)
    {
        if (Find(orderId) is not { } row) return NotFound();
        try
        {
            await sync.RefreshAsync(row, ct);
        }
        catch (Exception ex) when (Refusal(ex) is { } refusal)
        {
            return refusal;
        }
        return Get(orderId);
    }

    // ── Shipping ──

    [HttpGet("{orderId:int}/shipping-options")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "orderId")]
    public Task<ActionResult<CardNexusShippingOptionsDto>> ShippingOptions(int orderId, CancellationToken ct) => Try<CardNexusShippingOptionsDto>(async () =>
    {
        var options = await fulfillment.OptionsAsync(orderId, ct);
        return new CardNexusShippingOptionsDto(options.ComputedWeightGrams, options.CustomsRequired, options.Data.Select(o =>
            new CardNexusShippingOptionDto(o.MethodId, o.Carrier.Name, o.Service, o.DeliveryType, o.Labelless, o.DropOff, o.SignatureOnDelivery)).ToList());
    });

    // What changes something on CardNexus runs to its end even when the browser goes away: OmniCard has to hear the answer.

    [HttpPost("{orderId:int}/label")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "orderId")]
    public Task<ActionResult<CardNexusOrderDto>> CreateLabel(int orderId, [FromBody] CreateCardNexusLabelRequest request) => Try(async () =>
    {
        await fulfillment.BuyLabelAsync(orderId, request.MethodId, Actor());
        return Get(orderId);
    });

    /// <summary>The "label", "qr" or "customs" document of the order's label.</summary>
    [HttpGet("{orderId:int}/label/{kind}")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "orderId")]
    public Task<ActionResult> LabelDocument(int orderId, string kind, CancellationToken ct) =>
        CardNexusFulfillment.DocumentKinds.Contains(kind) ? Document(orderId, kind, ct) : Task.FromResult<ActionResult>(NotFound());

    [HttpGet("{orderId:int}/packing-slip")]
    [RequirePermission(Permissions.SalesOrdersView, Permissions.SalesOrdersShip)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "orderId")]
    public Task<ActionResult> PackingSlip(int orderId, CancellationToken ct) => Document(orderId, null, ct);

    private async Task<ActionResult> Document(int orderId, string? kind, CancellationToken ct)
    {
        try
        {
            var french = Request.Headers.AcceptLanguage.ToString().StartsWith("fr", StringComparison.OrdinalIgnoreCase);
            var (bytes, type) = await fulfillment.DocumentAsync(orderId, kind, french, ct);
            Response.Headers.CacheControl = "no-store"; // the buyer's name and address
            // Someone else's file on OmniCard's own address: only what a browser can't run is shown.
            return type is "application/pdf" or "image/png" or "image/jpeg" or "image/gif"
                ? File(bytes, type)
                : File(bytes, "application/octet-stream", $"cardnexus-{kind ?? "packing-slip"}-{orderId}");
        }
        catch (Exception ex) when (Refusal(ex) is { } refusal)
        {
            return refusal;
        }
    }

    /// <summary>Marks an order shipped that goes without a CardNexus label, there and here.</summary>
    [HttpPost("{orderId:int}/mark-shipped")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "orderId")]
    public Task<ActionResult<CardNexusOrderDto>> MarkShipped(int orderId, [FromBody] MarkCardNexusShippedRequest request) => Try(async () =>
    {
        await fulfillment.MarkShippedAsync(orderId, request, Actor());
        return Get(orderId);
    });

    [HttpPost("ship-batch")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    public async Task<ActionResult<IReadOnlyList<CardNexusShipResultDto>>> ShipBatch([FromBody] CardNexusShipBatchRequest request)
    {
        if (OrdersProblem(request.Orders.Select(o => o.OrderId).ToList()) is { } problem) return problem;
        var result = await Try<IReadOnlyList<CardNexusShipResultDto>>(async () => Ok(await fulfillment.StartBatchAsync(request.Orders, Actor())));
        worker.Wake();
        return result;
    }

    /// <summary>How far the orders of a batch are.</summary>
    [HttpGet("ship-batch")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    public ActionResult<IReadOnlyList<CardNexusShipResultDto>> ShipBatchStatus([FromQuery] int[] orderIds) =>
        OrdersProblem(orderIds) ?? (ActionResult)Ok(fulfillment.BatchStatus(orderIds));

    [HttpPost("{orderId:int}/tracking")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "orderId")]
    public Task<ActionResult<CardNexusOrderDto>> CorrectTracking(int orderId, [FromBody] CorrectCardNexusTrackingRequest request) => Try(async () =>
    {
        await fulfillment.CorrectTrackingAsync(orderId, request, Actor());
        return Get(orderId);
    });

    [HttpPost("{orderId:int}/accept-cancellation")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "orderId")]
    public Task<ActionResult<CardNexusCancellationResultDto>> AcceptCancellation(int orderId, [FromBody] AcceptCardNexusCancellationRequest request) =>
        Try<CardNexusCancellationResultDto>(async () =>
        {
            var warning = await fulfillment.AcceptCancellationAsync(orderId, request.Restock, siteAccess.Current, Actor());
            return Find(orderId) is { } row ? new CardNexusCancellationResultDto(ToDto(row), warning) : NotFound();
        });

    /// <summary>Moves pre-orders to a later ship date.</summary>
    [HttpPost("postpone")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    public async Task<ActionResult<IReadOnlyList<CardNexusPostponeResultDto>>> Postpone([FromBody] PostponeCardNexusOrdersRequest request) =>
        OrdersProblem(request.OrderIds) is { } problem ? problem
            : await Try<IReadOnlyList<CardNexusPostponeResultDto>>(async () => Ok(await fulfillment.PostponeAsync(request.OrderIds, request.ShipsOn, request.Reason, Actor())));

    /// <summary>A 404 or 403 when one of the orders is at a site the user may not change.</summary>
    private ActionResult? OrdersProblem(IReadOnlyCollection<int> orderIds)
    {
        if (orderIds.Count > CardNexusFulfillment.MaxOrders) return BadRequest(new { error = $"Pick 1 to {CardNexusFulfillment.MaxOrders} orders." });
        using var ctx = factory.CreateDbContext();
        var sites = ctx.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => new { o.Id, o.SiteId }).ToList();
        if (sites.Count != orderIds.Distinct().Count() || sites.Any(s => !siteAccess.Current.CanRead(s.SiteId))) return NotFound();
        return sites.All(s => siteAccess.Current.CanWrite(s.SiteId)) ? null : RequireSiteAccessAttribute.Forbidden();
    }

    private async Task<ActionResult<T>> Try<T>(Func<Task<ActionResult<T>>> work)
    {
        try
        {
            return await work();
        }
        catch (Exception ex) when (Refusal(ex) is { } refusal)
        {
            return refusal;
        }
    }

    /// <summary>The answer to give for a refusal (null for any other exception). <c>code</c> is CardNexus's own.</summary>
    private ActionResult? Refusal(Exception ex) => ex switch
    {
        CheckoutException c => StatusCode(c.StatusCode, c.Body),
        CardNexusSettingsException s => Conflict(new { error = s.Message, reason = "notConnected" }),
        CardNexusApiException a => StatusCode(StatusCodes.Status502BadGateway, new { error = CardNexusFulfillment.Explain(a), reason = "cardNexusRefused", code = a.Code }),
        _ => null,
    };

    private AuditActor Actor() => AuditActor.Of(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    /// <summary>Which accounts a request is about: the one used at <paramref name="siteId"/> (its own, else the store's), or
    /// without a site the store's and those of the sites the user may use.</summary>
    private static Func<CardNexusSettings, bool> Used(IReadOnlyList<CardNexusSettings> active, int? siteId, Func<int, bool> may) =>
        siteId is null ? a => a.SiteId is not int own || may(own)
        : active.Any(a => a.SiteId == siteId) ? a => a.SiteId == siteId
        : a => a.SiteId is null;

    private CardNexusOrder? Find(int orderId)
    {
        using var ctx = factory.CreateDbContext();
        return ctx.CardNexusOrders.AsNoTracking().Include(o => o.Lines).FirstOrDefault(o => o.OrderId == orderId);
    }

    private static CardNexusOrderDto ToDto(CardNexusOrder o) => new()
    {
        OrderNumber = o.OrderNumber,
        Status = o.Status,
        WebUrl = o.WebUrl,
        PlacedAt = DateTime.SpecifyKind(o.PlacedAt, DateTimeKind.Utc),
        ShipBy = Utc(o.ShipBy),
        ShipsOn = o.ShipsOn,
        ShippingManagedByCardNexus = o.ShippingManagedByCardNexus,
        ShippingService = o.ShippingService,
        UntrackedCloseAt = Utc(o.UntrackedCloseAt),
        ShippedAt = Utc(o.ShippedAt),
        TrackingNumber = o.TrackingNumber,
        Carrier = o.Carrier,
        TrackingUrl = o.TrackingUrl,
        TrackingStatus = o.TrackingStatus,
        LabelState = o.LabelState,
        LabelService = o.LabelService,
        LabelDocumentKind = o.LabelDocumentKind,
        LabelHasCustoms = o.LabelHasCustoms,
        Shipping = o.ShipBatchId is not null,
        ShipError = o.ShipError,
        BuyerUsername = o.BuyerUsername,
        BuyerContactEmail = o.BuyerContactEmail,
        ShipToName = o.ShipToName,
        ShipToAddress = o.ShipToAddress,
        ImportVatScheme = o.ImportVatScheme,
        ImportVatNumber = o.ImportVatNumber,
        Currency = o.Currency,
        Subtotal = o.Subtotal,
        ShippingAmount = o.ShippingAmount,
        SellerFeePercent = o.SellerFeePercent,
        SellerFee = o.SellerFee,
        Refunded = o.Refunded,
        PayoutAmount = o.PayoutAmount,
        ExchangeRate = o.ExchangeRate,
        StoreCurrency = CardNexusOrder.StoreCurrency,
        PayoutEligibleAt = Utc(o.PayoutEligibleAt),
        PaidOutAt = Utc(o.PaidOutAt),
        CancelReason = o.CancelReason,
        CancelAutoAcceptAt = Utc(o.CancelAutoAcceptAt),
        StampError = o.StampError,
        Lines = o.Lines.OrderBy(l => l.Id).Select(l => new CardNexusOrderLineDto(l.ProductName, l.Condition, l.Language, l.Finish,
            l.Quantity, l.UnitPrice, l.CustomId, l.LotId, l.UnlinkedQuantity)).ToList(),
        LastSyncedAt = DateTime.SpecifyKind(o.LastSyncedAt, DateTimeKind.Utc),
    };

    private static DateTime? Utc(DateTime? d) => d is DateTime v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
}
