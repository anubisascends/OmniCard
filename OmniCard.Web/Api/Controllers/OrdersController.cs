using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Orders board: the customizable kanban lanes, the orders, status/lane changes, and full
/// order CRUD (create, edit header, add/remove line items, delete). Backed by
/// <see cref="IOrderService"/>; header edits load-patch through the DB factory so the SQL Server
/// <c>RowVersion</c> concurrency token is honored. Orders belong to a site (<see cref="Order.SiteId"/>):
/// the list follows the site picker and only shows readable sites, and every per-order endpoint checks
/// the order's site like a location (unreadable → 404, read-only → 403).</summary>
public sealed class OrdersController(
    IOrderService orders,
    ICustomerService customers,
    ISalesSettingsService settings,
    IReceiptService receipts,
    IReceiptPdfExporter receiptPdf,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    RequestSiteAccess siteAccess,
    SellableStockService stock,
    OrderPaymentService? payments = null,
    CheckoutService? checkout = null,
    IEbaySyncTrigger? ebaySync = null,
    CardNexusOrderPollingService? cardNexus = null) : ApiControllerBase
{
    private OrderPaymentService Payments => payments ?? throw new InvalidOperationException("Order payments aren't registered.");

    /// <summary>Records a payment on a manual order (cash, card, store credit, gift card, reward points or other).</summary>
    [HttpPost("{id:int}/payments")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public ActionResult<OrderPaymentDto> AddPayment(int id, [FromBody] CounterPaymentRequest request)
    {
        if (CounterProblem(id) is { } preOrder) return preOrder;
        try
        {
            var p = Payments.Add(id, request.Tender, request.Amount, request.Reference,
                AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");
            return PaymentDtos.From(p);
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, ex.Body);
        }
    }

    /// <summary>The customer's reward points on a manual order that hasn't shipped; null when it takes none.</summary>
    [HttpGet("{id:int}/rewards")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "id")]
    public ActionResult<RewardPreviewDto?> Rewards(int id)
    {
        try
        {
            return new JsonResult(Payments.Rewards(id));
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, ex.Body);
        }
    }

    /// <summary>Takes a payment off a manual order that hasn't shipped (store credit, gift card money and points go back).</summary>
    [HttpDelete("{id:int}/payments/{paymentId:int}")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public IActionResult RemovePayment(int id, int paymentId)
    {
        if (CounterProblem(id) is { } preOrder) return preOrder;
        try
        {
            Payments.Remove(id, paymentId, AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");
            return NoContent();
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, ex.Body);
        }
    }

    /// <summary>Downloadable PDF receipt for an order.</summary>
    [HttpGet("{id:int}/receipt.pdf")]
    [CounterSurface]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "id")]
    public IActionResult Receipt(int id)
    {
        var doc = ReceiptOf(id);
        var bytes = TempFile.Produce(".pdf", p => receiptPdf.Export(doc, p));
        return File(bytes, "application/pdf", $"receipt-{id}.pdf");
    }

    /// <summary>Print-ready HTML receipt sized to the configured roll width (<c>@page size: {width}mm
    /// auto</c>) and auto-opening the browser print dialog. Preferred for thermal printers — it avoids the
    /// PDF path's tendency to pad the job out to a full Letter/A4 sheet.</summary>
    [HttpGet("{id:int}/receipt.html")]
    [CounterSurface]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "id")]
    public ContentResult ReceiptHtml(int id)
    {
        var doc = ReceiptOf(id);
        return Content(ReceiptHtmlRenderer.Render(doc), "text/html");
    }

    /// <summary>The order's receipt; for a ticket still open at the counter, its tab slip.</summary>
    private ReceiptDocument ReceiptOf(int id)
    {
        var doc = receipts.BuildReceipt(id);
        return checkout is not null && orders.GetOrder(id) is { } order && CheckoutService.IsOpenCart(order)
            ? TabReceipt.Build(doc, checkout.Get(id), orders.GetPayments(id), DateTime.Now)
            : doc;
    }

    /// <summary>The kanban lanes in board order (customizable; falls back to built-in defaults).</summary>
    [HttpGet("lanes")]
    [RequirePermission(Permissions.SalesOrdersView)]
    public ActionResult<IReadOnlyList<WorkflowLaneDto>> Lanes() =>
        settings.GetWorkflowLanes().Select(DtoMapping.ToDto).ToList();

    /// <summary>The orders of the readable sites (or just <paramref name="siteId"/>), newest first, each
    /// with its customer name, site name and line count/total for the kanban cards.</summary>
    [HttpGet]
    [RequirePermission(Permissions.SalesOrdersView)]
    public ActionResult<IReadOnlyList<OrderDto>> Get([FromQuery] int? siteId = null)
    {
        // A cart still being rung up at the counter isn't an order yet, nor is a pre-order waiting to be picked up:
        // they stay off the board.
        var list = orders.GetOrders(siteAccess.Current.ScopeTo(siteId))
            .Where(o => !CheckoutService.IsOpenCart(o) && !o.IsOpenPreOrder).ToList();
        var cardNexus = CardNexusSummaries(list);
        return Decorate(list).Select(o => DtoMapping.ToDto(o) with { CardNexus = cardNexus.GetValueOrDefault(o.Id) }).ToList();
    }

    private Dictionary<int, CardNexusOrderSummaryDto> CardNexusSummaries(List<Order> list)
    {
        if (!list.Any(o => o.Channel == SalesChannel.CardNexus)) return [];
        static DateTime? Utc(DateTime? d) => d is DateTime v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
        using var ctx = dbFactory.CreateDbContext();
        return ctx.CardNexusOrders.AsNoTracking().Where(r => r.OrderId != null)
            .Select(r => new
            {
                r.OrderId, r.Status, r.ShipBy, r.ShipsOn, r.ShippingManagedByCardNexus, r.LabelState, r.ShippingService, r.CancelAutoAcceptAt, r.ShipBatchId, r.ShipError,
            })
            .AsEnumerable().DistinctBy(r => r.OrderId).ToDictionary(r => r.OrderId!.Value, r => new CardNexusOrderSummaryDto(r.Status, Utc(r.ShipBy), r.ShipsOn,
                r.ShippingManagedByCardNexus, r.LabelState == CardNexusSaleStatus.LabelCreated, r.ShippingService, Utc(r.CancelAutoAcceptAt), r.ShipBatchId != null, r.ShipError));
    }

    /// <summary>Hydrates the display-only customer name + line count/total for card/result display.</summary>
    private List<Order> Decorate(List<Order> list)
    {
        var summaries = orders.GetOrderLineSummaries().ToDictionary(s => s.OrderId);
        var customerNames = customers.GetAll().ToDictionary(c => c.Id, c => c.Name);
        var siteNames = SiteNames();
        foreach (var o in list)
        {
            o.CustomerNameDisplay = customerNames.GetValueOrDefault(o.CustomerId);
            o.SiteNameDisplay = siteNames.GetValueOrDefault(o.SiteId);
            if (summaries.TryGetValue(o.Id, out var s))
            {
                o.LineItemCount = s.ItemCount;
                o.LineTotal = s.Total;
            }
        }
        return list;
    }

    /// <summary>Move an order to a new status/lane (kanban drag). On a transition to Shipped this
    /// records the sale + marks listings sold (eBay auto-end is stubbed until Phase 5).</summary>
    [HttpPut("{id:int}/status")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] SetOrderStatusRequest req)
    {
        if (CounterProblem(id) is { } preOrder) return preOrder;
        if (!Enum.TryParse<OrderStatus>(req.Status, ignoreCase: true, out var status))
            return BadRequest(new { error = $"Invalid status '{req.Status}'." });
        using (var ctx = dbFactory.CreateDbContext())
        {
            // A voided ticket (or a cancelled pre-order) was never sold: there is nothing to move on.
            if (status != OrderStatus.Cancelled
                && ctx.Orders.Any(o => o.Id == id && o.Channel == SalesChannel.Counter && o.Status == OrderStatus.Cancelled)
                && !ctx.OrderLines.Any(l => l.OrderId == id && l.StockRecordedAt != null))
                return Conflict(new { error = "This ticket was voided before it was sold. Ring it up again at the counter." });
        }
        await orders.SetStatusAsync(id, status, req.StageKey);
        NudgeMarketplace(id, status);
        return NoContent();
    }

    /// <summary>An eBay or CardNexus order that just shipped here: tell them now rather than at the next poll.</summary>
    private void NudgeMarketplace(int orderId, OrderStatus status)
    {
        if (status is not (OrderStatus.Shipped or OrderStatus.Completed)) return;
        switch (orders.GetOrder(orderId)?.Channel)
        {
            case SalesChannel.Ebay: ebaySync?.Nudge(EbaySyncParts.Tracking); break;
            case SalesChannel.CardNexus: cardNexus?.Wake(); break;
        }
    }

    // --- Ship by scanning the label ---

    /// <summary>Looks up the order(s) whose tracking number matches a scanned label barcode and, when
    /// <see cref="ShipScanRequest.Ship"/> is set and exactly one open (Created/Packed) order matches,
    /// ships it — the Ship page's auto-ship path. Shipping goes through the same
    /// <see cref="IOrderService.SetStatusAsync"/> as a kanban drag into the Shipped lane.</summary>
    [HttpPost("ship-scan")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    public async Task<ActionResult<ShipScanResultDto>> ShipScan([FromBody] ShipScanRequest req)
    {
        var tracking = TrackingNumbers.Extract(req.Code);
        if (tracking.Length == 0)
            return BadRequest(new { error = "Scan or enter a tracking number." });

        // Orders of sites the user can't read don't exist for them.
        var access = siteAccess.Current;
        var matches = orders.FindByTracking(req.Code).Where(o => access.CanRead(o.SiteId)).ToList();
        var open = matches.Where(IsOpen).ToList();

        if (open.Count == 1)
        {
            if (!req.Ship)
                return new ShipScanResultDto("ready", tracking, Decorate(open).Select(DtoMapping.ToDto).ToList());
            if (!access.CanWrite(open[0].SiteId))
                return RequireSiteAccessAttribute.Forbidden();
            await ShipAsync(open[0].Id);
            var shipped = orders.GetOrder(open[0].Id)!;
            return new ShipScanResultDto("shipped", tracking, Decorate([shipped]).Select(DtoMapping.ToDto).ToList());
        }
        if (open.Count > 1)
            return new ShipScanResultDto("ambiguous", tracking, Decorate(open).Select(DtoMapping.ToDto).ToList());
        if (matches.Count > 0)
            return new ShipScanResultDto("alreadyShipped", tracking, Decorate(matches).Select(DtoMapping.ToDto).ToList());
        return new ShipScanResultDto("notFound", tracking, []);
    }

    /// <summary>Ships one open order into the first Shipped-behavior lane (the Ship page's confirm /
    /// pick-from-several path). 409 when the order isn't Created/Packed.</summary>
    [HttpPost("{id:int}/ship")]
    [RequirePermission(Permissions.SalesOrdersShip, Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public async Task<ActionResult<OrderDto>> Ship(int id)
    {
        if (CounterProblem(id) is { } preOrder) return preOrder;
        var order = orders.GetOrder(id);
        if (order is null)
            return NotFound();
        if (!IsOpen(order))
            return Conflict(new { error = $"Order is already {order.Status.ToString().ToLowerInvariant()}." });

        await ShipAsync(id);
        return DtoMapping.ToDto(Decorate([orders.GetOrder(id)!])[0]);
    }

    private static bool IsOpen(Order o) => o.Status is OrderStatus.Created or OrderStatus.Packed;

    private Task ShipAsync(int orderId)
    {
        var lane = settings.GetWorkflowLanes().FirstOrDefault(l => l.Behavior == OrderStatus.Shipped);
        return ShipAndNudgeAsync(orderId, lane?.Key);
    }

    private async Task ShipAndNudgeAsync(int orderId, string? laneKey)
    {
        await orders.SetStatusAsync(orderId, OrderStatus.Shipped, laneKey);
        NudgeMarketplace(orderId, OrderStatus.Shipped);
    }

    // --- CRUD ---

    /// <summary>An order's header + line items for the detail/edit view.</summary>
    [HttpGet("{id:int}")]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "id")]
    public ActionResult<OrderDetailDto> GetOne(int id)
    {
        var order = orders.GetOrder(id);
        if (order is null)
            return NotFound();

        order.CustomerNameDisplay = customers.Get(order.CustomerId)?.Name;
        order.SiteNameDisplay = SiteNames().GetValueOrDefault(order.SiteId);
        var lines = orders.GetLines(id);
        order.LineItemCount = lines.Sum(l => l.Quantity);
        order.LineTotal = lines.Sum(l => l.UnitSalePrice * l.Quantity);

        using var ctx = dbFactory.CreateDbContext();
        var returned = ReturnService.ReturnedCopies(ctx, id);
        return new OrderDetailDto(DtoMapping.ToDto(order),
            lines.Select(l => ToLineDto(l) with { Returned = returned.GetValueOrDefault(l.Id) }).ToList())
        {
            Payments = PaymentDtos.From(orders.GetPayments(id)),
            Returns = ReturnService.ReturnsOf(ctx, id),
        };
    }

    [HttpPost]
    [RequirePermission(Permissions.SalesOrdersCreate)]
    public ActionResult<OrderDto> Create([FromBody] CreateOrderRequest req)
    {
        if (req.CustomerId <= 0 || customers.Get(req.CustomerId) is null)
            return BadRequest(new { error = "A valid customer is required" });
        if (!Enum.TryParse<SalesChannel>(req.Channel, ignoreCase: true, out var channel) || !Enum.IsDefined(channel))
            return BadRequest(new { error = $"Invalid channel '{req.Channel}'" });
        if (channel == SalesChannel.Counter)
            return BadRequest(new { error = "Counter sales are rung up on Sales ▸ Counter." });
        if (channel == SalesChannel.CardNexus)
            return BadRequest(new { error = "CardNexus orders come in by themselves (Sync CardNexus orders)." });
        if (req.SiteId is int siteId && SiteProblem(siteId) is { } problem)
            return problem;

        var created = orders.CreateOrder(req.CustomerId, channel,
            string.IsNullOrWhiteSpace(req.OrderNumber) ? null : req.OrderNumber, req.SiteId);
        created.CustomerNameDisplay = customers.Get(created.CustomerId)?.Name;
        created.SiteNameDisplay = SiteNames().GetValueOrDefault(created.SiteId);
        return CreatedAtAction(nameof(GetOne), new { id = created.Id }, DtoMapping.ToDto(created));
    }

    /// <summary>Edit a pre-ship order's header. Load-then-patch for the rowversion token.</summary>
    [HttpPut("{id:int}")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public IActionResult Update(int id, [FromBody] UpdateOrderRequest req)
    {
        if (CounterProblem(id) is { } preOrder) return preOrder;
        if (!Enum.TryParse<SalesChannel>(req.Channel, ignoreCase: true, out var channel))
            return BadRequest(new { error = $"Invalid channel '{req.Channel}'" });
        if (req.SiteId is int siteId && SiteProblem(siteId) is { } problem)
            return problem;

        using var ctx = dbFactory.CreateDbContext();
        var order = ctx.Orders.FirstOrDefault(o => o.Id == id);
        if (order is null)
            return NotFound();
        if (channel != order.Channel && (channel == SalesChannel.Counter || order.Channel == SalesChannel.Counter))
            return BadRequest(new { error = "A counter sale stays a counter sale, and no other order can become one." });
        if (channel != order.Channel && (channel == SalesChannel.CardNexus || order.Channel == SalesChannel.CardNexus))
            return BadRequest(new { error = "A CardNexus order stays a CardNexus order, and no other order can become one." });

        order.Channel = channel;
        order.OrderNumber = string.IsNullOrWhiteSpace(req.OrderNumber) ? null : req.OrderNumber;
        order.TrackingNumber = req.TrackingNumber;
        order.Carrier = req.Carrier;
        order.ShippingChargedToBuyer = req.ShippingChargedToBuyer;
        order.ShippingCost = req.ShippingCost;
        order.MarketplaceFees = req.MarketplaceFees;
        order.Notes = req.Notes;
        if (req.SiteId is int newSite)
            order.SiteId = newSite;
        ctx.SaveChanges();
        return NoContent();
    }

    /// <summary>A 400/403/404 for a site an order can't be put in (unknown, or not writable), else null.</summary>
    private ActionResult? SiteProblem(int siteId)
    {
        using var ctx = dbFactory.CreateDbContext();
        if (!siteAccess.Current.CanRead(siteId) || !ctx.Sites.Any(s => s.Id == siteId))
            return BadRequest(new { error = "Choose a site you can see." });
        return siteAccess.Current.CanWrite(siteId) ? null : RequireSiteAccessAttribute.Forbidden();
    }

    private Dictionary<int, string> SiteNames()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
    }

    [HttpDelete("{id:int}")]
    [RequirePermission(Permissions.SalesOrdersDelete)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id")]
    public IActionResult Delete(int id)
    {
        if (CounterProblem(id) is { } preOrder) return preOrder;
        try
        {
            orders.DeleteOrder(id);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            // DeleteOrder throws on a Shipped/Completed order (its sale is already recorded).
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("{id:int}/lines")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "id", Lots = "LotId")]
    public ActionResult<OrderLineDto> AddLine(int id, [FromBody] AddOrderLineRequest req)
    {
        if (CounterProblem(id) is { } preOrder) return preOrder;
        var order = orders.GetOrder(id);
        if (order is null)
            return NotFound();
        if (req.LotId <= 0)
            return BadRequest(new { error = "A card (lot) is required" });
        if (req.Quantity < 1)
            return BadRequest(new { error = "Quantity must be at least 1." });
        if (req.UnitSalePrice < 0)
            return BadRequest(new { error = "The price can't be negative." });
        if (order.Status is not (OrderStatus.Created or OrderStatus.Packed))
            return Conflict(new { error = $"Order is {order.Status.ToString().ToLowerInvariant()}; lines can only be added before it ships." });

        // Any copy in stock can be sold (listed or not) — never more than are free.
        var available = stock.Available(req.LotId);
        if (available < req.Quantity)
            return Conflict(new
            {
                error = available == 0
                    ? "Every copy of this item is already on an open order or held at the kiosk."
                    : $"Only {available} of this item {(available == 1 ? "is" : "are")} free to sell.",
            });

        var line = orders.AddLine(id, req.LotId, req.UnitSalePrice, req.Quantity);
        return ToLineDto(line);
    }

    /// <summary>The order editor's add search: copies to sell whose name, set code or set name contains every
    /// word of <paramref name="q"/> (or whose collector number / UPC is one of them, or a scanned card label),
    /// singles and sealed product alike, with the copies not already on an open order or held at the kiosk.
    /// <paramref name="inStock"/> offers every copy in stock (listed ones carry their listing); otherwise only
    /// listed copies (the default). <paramref name="game"/> is ignored when the store-wide "search all games"
    /// sales setting is on. Only copies in sites the user can change are offered (adding one needs write
    /// access to its site). With <paramref name="siteId"/> (the order's site) that site's copies come first
    /// and copies elsewhere carry their site's name; with <paramref name="onlySite"/> only that site's copies
    /// are offered.</summary>
    [HttpGet("sellable")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    public ActionResult<IReadOnlyList<SellableListingDto>> Sellable(
        [FromQuery] string? q, [FromQuery] string? game, [FromQuery] int take = 20,
        [FromQuery] int? siteId = null, [FromQuery] bool onlySite = false, [FromQuery] bool inStock = false)
    {
        var gameFilter = settings.OrderSearchAllGames ? null : LocationsController.ParseGame(game);
        var writable = siteAccess.Current.WritableSiteIds;
        IReadOnlyCollection<int>? scope = writable;
        if (siteId is int only && onlySite)
            scope = writable is null || writable.Contains(only) ? [only] : [];
        if (scope is { Count: 0 })
            return new List<SellableListingDto>();

        var found = stock.Search(new SellableStockQuery(q, gameFilter, scope, siteId, ListedOnly: !inStock, take));
        var siteNames = SiteNames();
        return found.Select(x => new SellableListingDto(
                x.LotId, x.Name, x.SetName, x.SetCode, x.CollectorNumber, x.Condition, x.IsFoil,
                x.Listing?.ListedPrice ?? x.Price, x.Listing?.Status.ToString() ?? "", x.Available)
            {
                SiteId = x.SiteId,
                // Named only when it differs from the order's site, so a one-site store never sees it.
                SiteName = siteId is int preferred && x.SiteId != preferred ? siteNames.GetValueOrDefault(x.SiteId) : null,
                Category = x.Category.ToString(),
                IsListed = x.Listing is not null,
                Channel = x.Listing?.Channel.ToString(),
                Price = x.Price,
                MarketPrice = x.MarketPrice,
            })
            .ToList();
    }

    [HttpDelete("lines/{lineId:int}")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, OrderLine = "lineId")]
    public IActionResult RemoveLine(int lineId)
    {
        using (var ctx = dbFactory.CreateDbContext())
        {
            var orderId = ctx.OrderLines.AsNoTracking().Where(l => l.Id == lineId).Select(l => (int?)l.OrderId).FirstOrDefault();
            if (orderId is int oid && CounterProblem(oid) is { } preOrder) return preOrder;
        }
        try
        {
            orders.RemoveLine(lineId);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        return NoContent();
    }

    /// <summary>A 409 for what is finished at the counter, never shipped, edited or paid here: an open pre-order, and a
    /// ticket that is still being rung up or paid off.</summary>
    private ActionResult? CounterProblem(int orderId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var order = ctx.Orders.AsNoTracking().FirstOrDefault(o => o.Id == orderId);
        if (order is { IsPreOrder: true, Status: OrderStatus.Created })
            return Conflict(new { error = "This is a pre-order: change it on Sales ▸ Pre-orders and hand it over at the counter." });
        return order is not null && CheckoutService.IsOpenCart(order)
            ? Conflict(new { error = "This sale is still open: change it on Sales ▸ Counter or Sales ▸ Register." })
            : null;
    }

    private static OrderLineDto ToLineDto(OrderLine l) => new(
        l.Id, l.LotId, l.NameSnapshot, l.SetSnapshot, l.ConditionSnapshot, l.IsFoilSnapshot,
        l.Quantity, l.UnitSalePrice)
    {
        StockOut = l.StockRecordedAt is not null,
        Discount = l.DiscountAmount + l.CartDiscountShare,
        Taxable = l.Taxable,
    };
}
