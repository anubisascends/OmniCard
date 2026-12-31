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

namespace OmniCard.Web.Api.Controllers;

/// <summary>CardNexus orders in Sales: syncing them now, and an order's CardNexus side (the order drawer).</summary>
[Route("api/cardnexus/orders")]
[ServerEditionOnly]
public sealed class CardNexusOrdersController(
    CardNexusOrderSync sync, CardNexusSettingsService settings, IDbContextFactory<OmniCardDbContext> factory, RequestSiteAccess siteAccess) : ApiControllerBase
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
        catch (CardNexusSettingsException ex)
        {
            return Conflict(new { error = ex.Message, reason = "notConnected" });
        }
        catch (CardNexusApiException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = CardNexusSettingsService.Describe(ex), reason = "cardNexusRefused" });
        }
        return Get(orderId);
    }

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
