using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales.Ebay;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Ebay;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// The eBay sync (issue #308): its status and settings (Settings ▸ eBay ▸ Order sync), running it now, turning eBay's
/// notifications on, its log, payouts (Sales ▸ eBay), an order's eBay side (the order drawer), sending tracking, and
/// offers to watchers.
/// </summary>
[Route("api/ebay/sync")]
public sealed class EbaySyncController(
    IEbayAuthService auth,
    IEbaySyncSettingsService syncSettings,
    EbaySyncCoordinator coordinator,
    EbayNotificationSetup notificationSetup,
    IEbayNegotiationClient negotiation,
    IDbContextFactory<OmniCardDbContext> factory,
    IOptions<EbaySettings> ebaySettings,
    RequestSiteAccess siteAccess,
    TimeProvider time) : ApiControllerBase
{
    [HttpGet("status")]
    [RequirePermission(Permissions.EbayView)]
    public ActionResult<EbaySyncStatusDto> Status()
    {
        var s = syncSettings.Get();
        var state = syncSettings.GetState();
        var subscriptions = s.Subscriptions.Select(kv => new EbaySubscriptionDto(kv.Key, kv.Value, null))
            .Concat(s.SubscriptionErrors.Where(kv => !s.Subscriptions.ContainsKey(kv.Key))
                .Select(kv => new EbaySubscriptionDto(kv.Key, null, kv.Value)))
            .OrderBy(x => x.TopicId, StringComparer.Ordinal).ToList();
        return new EbaySyncStatusDto
        {
            Connected = auth.IsConnected,
            MissingScopes = auth.MissingScopes,
            Settings = ToDto(s),
            SuggestedEndpointUrl = $"https://{Request.Host}{Request.PathBase}/api/ebay/notifications",
            NotificationsReady = s.Subscriptions.Count > 0 && !string.IsNullOrWhiteSpace(s.NotificationEndpointUrl),
            DestinationId = s.DestinationId,
            Subscriptions = subscriptions,
            LastOrderSyncAt = Utc(state.LastOrderSyncAt),
            LastFinanceSyncAt = Utc(state.LastFinanceSyncAt),
            LastEngagementSyncAt = Utc(state.LastEngagementSyncAt),
            LastWebhookAt = Utc(state.LastWebhookAt),
            Errors = state.Errors.Where(kv => kv.Key != "scopes").ToDictionary(kv => kv.Key, kv => kv.Value),
            Funds = state.Funds is { } f ? new EbayFundsDto(f.TotalFunds, f.AvailableFunds, f.ProcessingFunds, f.FundsOnHold, f.Currency, Utc(f.At)!.Value) : null,
            OrdersToShip = CountToShip(null, SalesChannel.Ebay),
        };
    }

    [HttpPut("settings")]
    [RequirePermission(Permissions.EbayManage)]
    public ActionResult<EbaySyncStatusDto> SaveSettings([FromBody] EbaySyncSettingsDto dto)
    {
        var endpoint = string.IsNullOrWhiteSpace(dto.NotificationEndpointUrl) ? null : dto.NotificationEndpointUrl.Trim();
        if (endpoint is not null && (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            return BadRequest(new { error = "eBay only calls https:// addresses.", reason = "endpointNotHttps" });

        var s = syncSettings.Get();
        var endpointChanged = !string.Equals(s.NotificationEndpointUrl, endpoint, StringComparison.Ordinal);
        s.Enabled = dto.Enabled;
        s.PollMinutes = Math.Clamp(dto.PollMinutes, EbaySyncSettings.MinPollMinutes, EbaySyncSettings.MaxPollMinutes);
        s.PushTracking = dto.PushTracking;
        s.DriftAlerts = dto.DriftAlerts;
        s.DriftAlertPercent = Math.Clamp(dto.DriftAlertPercent, 1m, 500m);
        s.NotificationEndpointUrl = endpoint;
        if (endpointChanged)
        {
            // A new address needs eBay pointed at it again.
            s.DestinationId = null;
            s.Subscriptions = [];
            s.SubscriptionErrors = [];
        }
        syncSettings.Save(s);
        return Status();
    }

    [HttpPost("run")]
    [RequirePermission(Permissions.EbayManage)]
    public async Task<ActionResult<EbaySyncRunResultDto>> Run([FromBody] EbaySyncRunRequest? request, CancellationToken ct)
    {
        if (!auth.IsConnected)
            return BadRequest(new { error = "Connect to eBay first.", reason = "notConnected" });
        var parts = ParseParts(request?.Parts);
        var report = await coordinator.RunAsync(parts, ct);
        return new EbaySyncRunResultDto(
            report.Orders?.Created, report.Orders?.Updated, report.Orders?.Cancelled,
            report.Finances?.NewPayouts, report.Finances?.NewTransactions,
            report.Engagement?.Updated, report.TrackingPushed, report.DriftCount, report.Errors);
    }

    public static EbaySyncParts ParseParts(IReadOnlyList<string>? names)
    {
        if (names is null || names.Count == 0) return EbaySyncParts.All;
        var parts = EbaySyncParts.None;
        foreach (var n in names)
            if (Enum.TryParse<EbaySyncParts>(n, ignoreCase: true, out var p) && p != EbaySyncParts.None)
                parts |= p;
        return parts == EbaySyncParts.None ? EbaySyncParts.All : parts;
    }

    [HttpPost("notifications")]
    [RequirePermission(Permissions.EbayManage)]
    public async Task<ActionResult<EbaySubscribeResultDto>> TurnOnNotifications(CancellationToken ct)
    {
        if (!auth.IsConnected)
            return BadRequest(new { error = "Connect to eBay first.", reason = "notConnected" });
        var result = await notificationSetup.RunAsync(ct);
        var subs = result.Subscribed.Select(kv => new EbaySubscriptionDto(kv.Key, kv.Value, null))
            .Concat(result.Skipped.Select(kv => new EbaySubscriptionDto(kv.Key, null, kv.Value)))
            .OrderBy(x => x.TopicId, StringComparer.Ordinal).ToList();
        return new EbaySubscribeResultDto(result.Ok, result.Error, subs);
    }

    [HttpPost("notifications/test")]
    [RequirePermission(Permissions.EbayManage)]
    public async Task<IActionResult> TestNotifications(CancellationToken ct)
    {
        var error = await notificationSetup.TestAsync(ct);
        return error is null ? NoContent() : BadRequest(new { error, reason = "testFailed" });
    }

    [HttpGet("log")]
    [RequirePermission(Permissions.EbayView)]
    public ActionResult<IReadOnlyList<EbaySyncLogEntryDto>> Log([FromQuery] int take = 100)
    {
        using var ctx = factory.CreateDbContext();
        return ctx.EbaySyncLog.AsNoTracking().OrderByDescending(l => l.Id).Take(Math.Clamp(take, 1, 500)).ToList()
            .Select(l => new EbaySyncLogEntryDto(l.Id, DateTime.SpecifyKind(l.At, DateTimeKind.Utc), l.Kind, l.Topic, l.Ok, l.Message))
            .ToList();
    }

    /// <summary>eBay payouts (newest first), the seller's funds, and what's still waiting to be paid out.</summary>
    [HttpGet("payouts")]
    [RequirePermission(Permissions.ReportsRead)]
    public ActionResult<EbayPayoutListDto> Payouts([FromQuery] int take = 50)
    {
        using var ctx = factory.CreateDbContext();
        var payouts = ctx.EbayPayouts.AsNoTracking().OrderByDescending(p => p.PayoutDate).ThenByDescending(p => p.Id)
            .Take(Math.Clamp(take, 1, 500)).ToList();
        var ids = payouts.Select(p => p.PayoutId).ToList();
        var orderCounts = ctx.EbayOrders.AsNoTracking().Where(o => o.PayoutId != null && ids.Contains(o.PayoutId))
            .GroupBy(o => o.PayoutId!).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count);
        var paid = ctx.EbayPayouts.AsNoTracking().Where(p => p.Status == "SUCCEEDED").Select(p => p.PayoutId).ToList().ToHashSet();
        var pending = ctx.EbayOrders.AsNoTracking()
            .Where(o => o.NetProceeds != null && o.CancelState != "CANCELED")
            .Select(o => new { o.PayoutId, o.NetProceeds }).ToList()
            .Where(o => o.PayoutId is null || !paid.Contains(o.PayoutId)).ToList();
        var funds = syncSettings.GetState().Funds;
        return new EbayPayoutListDto(
            payouts.Select(p => new EbayPayoutDto(p.PayoutId, Utc(p.PayoutDate), p.Status, p.Amount, p.Currency, p.TransactionCount,
                p.BankReference, p.Instrument, orderCounts.GetValueOrDefault(p.PayoutId))).ToList(),
            funds is null ? null : new EbayFundsDto(funds.TotalFunds, funds.AvailableFunds, funds.ProcessingFunds, funds.FundsOnHold, funds.Currency, Utc(funds.At)!.Value),
            pending.Sum(o => o.NetProceeds ?? 0m), pending.Count);
    }

    /// <summary>Orders synced from a marketplace (eBay, CardNexus) still to ship (the Orders item's badge).</summary>
    [HttpGet("to-ship")]
    [RequirePermission(Permissions.SalesOrdersView)]
    public ActionResult<object> ToShip([FromQuery] int? siteId = null) =>
        new { count = CountToShip(siteId, SalesChannel.Ebay, SalesChannel.CardNexus) };

    private int CountToShip(int? siteId, params SalesChannel[] channels)
    {
        var sites = siteAccess.Current.ScopeTo(siteId);
        using var ctx = factory.CreateDbContext();
        var orders = ctx.Orders.AsNoTracking()
            .Where(o => channels.Contains(o.Channel) && !o.IsPreOrder
                        && (o.Status == OrderStatus.Created || o.Status == OrderStatus.Packed));
        if (sites is not null) orders = orders.Where(o => sites.Contains(o.SiteId));
        return orders.Count();
    }

    /// <summary>The eBay side of OmniCard order <paramref name="orderId"/> (404 when it didn't come from eBay).</summary>
    [HttpGet("orders/{orderId:int}")]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "orderId")]
    public ActionResult<EbayOrderDto> Order(int orderId)
    {
        using var ctx = factory.CreateDbContext();
        var row = ctx.EbayOrders.AsNoTracking().Include(o => o.Lines).FirstOrDefault(o => o.OrderId == orderId);
        if (row is null) return NotFound();
        var order = ctx.Orders.AsNoTracking().FirstOrDefault(o => o.Id == orderId);
        var payout = row.PayoutId is null ? null : ctx.EbayPayouts.AsNoTracking().FirstOrDefault(p => p.PayoutId == row.PayoutId);
        var canPush = order is not null && EbayTracking.Candidates(ctx, orderId, ignoreAttempts: true).Count > 0;
        return ToDto(row, payout, canPush, ebaySettings.Value.WebBaseUrl);
    }

    /// <summary>Sends the order's carrier + tracking number to eBay now.</summary>
    [HttpPost("orders/{orderId:int}/tracking")]
    [RequirePermission(Permissions.SalesOrdersEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Order = "orderId")]
    public async Task<ActionResult<EbayOrderDto>> PushTracking(int orderId, CancellationToken ct)
    {
        using (var ctx = factory.CreateDbContext())
        {
            if (!ctx.EbayOrders.Any(o => o.OrderId == orderId)) return NotFound();
            if (EbayTracking.Candidates(ctx, orderId, ignoreAttempts: true).Count == 0)
                return Conflict(new { error = "Ship the order with a tracking number and carrier first.", reason = "nothingToPush" });
        }
        try
        {
            await coordinator.PushTrackingAsync(orderId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return BadRequest(new { error = ex.Message, reason = "ebayRefused" });
        }
        return Order(orderId);
    }

    /// <summary>Re-reads one eBay order from eBay now.</summary>
    [HttpPost("orders/{orderId:int}/refresh")]
    [RequirePermission(Permissions.SalesOrdersView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Order = "orderId")]
    public async Task<ActionResult<EbayOrderDto>> Refresh(int orderId, CancellationToken ct)
    {
        string? ebayId;
        using (var ctx = factory.CreateDbContext())
            ebayId = ctx.EbayOrders.AsNoTracking().Where(o => o.OrderId == orderId).Select(o => o.EbayOrderId).FirstOrDefault();
        if (ebayId is null) return NotFound();
        coordinator.Nudge(EbaySyncParts.Orders, ebayId);
        await coordinator.RunAsync(EbaySyncParts.Orders, ct);
        return Order(orderId);
    }

    /// <summary>Sends an offer to the interested buyers of a lot's eBay listing (eBay picks them; nobody is named).</summary>
    [HttpPost("offers")]
    [RequirePermission(Permissions.EbayManage)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotId")]
    public async Task<ActionResult<EbaySendOfferResultDto>> SendOffer([FromBody] EbaySendOfferRequest request, CancellationToken ct)
    {
        if (request.DiscountPercent is < 5 or > 90)
            return BadRequest(new { error = "eBay takes offers of 5 % to 90 % off.", reason = "badDiscount" });
        using var ctx = factory.CreateDbContext();
        var listing = ctx.EbayListings.FirstOrDefault(e => e.LotId == request.LotId && e.Status == EbayListingStatus.Active);
        if (listing is null || string.IsNullOrEmpty(listing.EbayItemId))
            return NotFound(new { error = "This copy has no live eBay listing.", reason = "noListing" });
        var result = await negotiation.SendOfferAsync(listing.EbayItemId, request.DiscountPercent, Math.Max(1, request.Quantity),
            request.Message is { Length: > 2000 } m ? m[..2000] : request.Message, request.DurationDays, ct);
        if (!result.Ok) return BadRequest(new { error = result.Error, reason = "ebayRefused" });
        listing.OfferSentAt = time.GetUtcNow().UtcDateTime;
        ctx.SaveChanges();
        return new EbaySendOfferResultDto(result.Value);
    }

    public static EbayOrderDto ToDto(EbayOrder row, EbayPayout? payout, bool canPush, string webBase)
    {
        var payments = string.IsNullOrEmpty(row.PaymentsJson)
            ? []
            : JsonSerializer.Deserialize<List<EbayPaymentSnapshot>>(row.PaymentsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        var payoutState = payout?.Status.ToUpperInvariant() switch
        {
            null => "pending",
            "SUCCEEDED" => "paid",
            "TERMINAL_FAILED" or "REVERSED" => "failed",
            _ => "initiated",
        };
        return new EbayOrderDto
        {
            EbayOrderId = row.EbayOrderId,
            BuyerUsername = row.BuyerUsername,
            CreationDate = DateTime.SpecifyKind(row.CreationDate, DateTimeKind.Utc),
            FulfillmentStatus = row.FulfillmentStatus,
            PaymentStatus = row.PaymentStatus,
            CancelState = row.CancelState,
            Currency = row.Currency,
            PriceSubtotal = row.PriceSubtotal,
            DeliveryCost = row.DeliveryCost,
            PriceDiscount = row.PriceDiscount,
            Tax = row.Tax,
            CollectAndRemitTax = row.CollectAndRemitTax,
            Total = row.Total,
            TotalFeeBasisAmount = row.TotalFeeBasisAmount,
            TotalMarketplaceFee = row.TotalMarketplaceFee,
            TotalDueSeller = row.TotalDueSeller,
            RefundTotal = row.RefundTotal,
            Payments = payments.Select(p => new EbayPaymentDto(p.Method, p.ReferenceId, Utc(p.Date), p.Amount, p.Status)).ToList(),
            FulfillmentInstructionsType = row.FulfillmentInstructionsType,
            ShipByDate = Utc(row.ShipByDate),
            MaxEstimatedDeliveryDate = Utc(row.MaxEstimatedDeliveryDate),
            ShipToName = row.ShipToName,
            ShipToAddress = row.ShipToAddress,
            FromBestOffer = row.FromBestOffer,
            SoldViaAdCampaign = row.SoldViaAdCampaign,
            NetProceeds = row.NetProceeds,
            FinanceFees = row.FinanceFees,
            ShippingLabelCost = row.ShippingLabelCost,
            PayoutState = payoutState,
            PayoutId = row.PayoutId,
            PayoutDate = Utc(payout?.PayoutDate),
            BankReference = payout?.BankReference,
            TrackingPushedAt = Utc(row.TrackingPushedAt),
            TrackingPushedNumber = row.TrackingPushedNumber,
            TrackingPushError = row.TrackingPushError,
            CanPushTracking = canPush,
            Lines = row.Lines.OrderBy(l => l.Id).Select(l => new EbayOrderLineDto(l.LineItemId, l.LegacyItemId, l.Sku, l.Title,
                l.Quantity, l.LineItemCost, l.Tax, l.CollectAndRemitTax, Utc(l.ShipByDate), l.FromBestOffer, l.SoldViaAdCampaign,
                l.LotId, l.UnmatchedQuantity)).ToList(),
            ViewUrl = string.IsNullOrEmpty(webBase) ? null : $"{webBase}/sh/ord/details?orderid={Uri.EscapeDataString(row.EbayOrderId)}",
            LastSyncedAt = DateTime.SpecifyKind(row.LastSyncedAt, DateTimeKind.Utc),
        };
    }

    private static EbaySyncSettingsDto ToDto(EbaySyncSettings s) => new()
    {
        Enabled = s.Enabled,
        PollMinutes = s.PollMinutes,
        PushTracking = s.PushTracking,
        DriftAlerts = s.DriftAlerts,
        DriftAlertPercent = s.DriftAlertPercent,
        NotificationEndpointUrl = s.NotificationEndpointUrl,
    };

    private static DateTime? Utc(DateTime? d) => d is DateTime v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : null;
}
