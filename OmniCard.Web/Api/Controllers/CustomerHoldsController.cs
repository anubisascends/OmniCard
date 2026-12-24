using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Api.Contracts;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Games;
using OmniCard.Shared.Lists;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CustomerHolds;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Customer buy lists (<c>/api/customer-buy-list</c>) and the copies held for customers (<c>/api/customer-holds</c>), both
/// editions. Reading needs <see cref="Permissions.SalesHoldsView"/>, changing <see cref="Permissions.SalesHoldsManage"/>;
/// the hold settings are administrators'. Holds of lots in sites the caller can't read are hidden, and acting on one
/// needs write access to its site (checked by <see cref="CustomerHoldService"/>).
/// </summary>
[Route("api")]
[ServerEditionOnly]
public sealed class CustomerHoldsController(
    CustomerHoldService holds,
    ICustomerHoldSettingsService settings,
    IEnumerable<ICardGameService> gameServices,
    IDecklistService decklists,
    PermissionService permissions,
    RequestSiteAccess siteAccess,
    IDbContextFactory<OmniCardDbContext> dbFactory) : ApiControllerBase
{
    private string? UserName => AppAuthGate.CurrentUsername(HttpContext);

    // ── Customer buy lists ───────────────────────────────────────────────────────────────────

    /// <summary>Requests of every customer (or one): open ones, or with <paramref name="closed"/> the fulfilled and
    /// cancelled ones. <paramref name="siteId"/> keeps those for any site or that one.</summary>
    [HttpGet("customer-buy-list")]
    [RequirePermission(Permissions.SalesHoldsView)]
    public ActionResult<CustomerBuyListPageDto> Items([FromQuery] int? customerId, [FromQuery] string? game,
        [FromQuery] bool closed = false, [FromQuery] int? siteId = null)
    {
        if (game is not null && LocationsController.ParseGame(game) is null)
            return BadRequest(new { error = $"Unknown game '{game}'" });
        return holds.Items(customerId, LocationsController.ParseGame(game), closed, siteId);
    }

    /// <summary>One customer's list, their holds and the last ones resolved.</summary>
    [HttpGet("customers/{customerId:int}/buy-list")]
    [RequirePermission(Permissions.SalesHoldsView)]
    public ActionResult<CustomerBuyListOverviewDto> Overview(int customerId) =>
        Run(() => holds.Overview(customerId, siteAccess.Current));

    [HttpPost("customer-buy-list")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public ActionResult<CustomerBuyListItemDto> Create([FromBody] CustomerBuyListItemCreateRequest request) =>
        Run(() => holds.Add(request, UserName));

    /// <summary>Edits a request; the result's <c>customerHolds</c> are copies its released holds went to.</summary>
    [HttpPut("customer-buy-list/{id:int}")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public IActionResult Update(int id, [FromBody] CustomerBuyListItemUpdateRequest request)
    {
        try
        {
            var (item, cascaded) = holds.Update(id, request, siteAccess.Current, UserName);
            return Ok(new { item, customerHolds = cascaded });
        }
        catch (CustomerHoldException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpDelete("customer-buy-list/{id:int}")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public IActionResult Delete(int id)
    {
        try
        {
            return Ok(new { customerHolds = holds.Remove(id, siteAccess.Current, UserName) });
        }
        catch (CustomerHoldException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpPost("customer-buy-list/bulk")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public ActionResult<CustomerBuyListBulkResultDto> Bulk([FromBody] CustomerBuyListBulkRequest request)
    {
        if (LocationsController.ParseGame(request.Game) is not { } game)
            return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        var service = gameServices.FirstOrDefault(s => s.Game == game);
        if (service is null) return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        return Run(() => holds.Bulk(request, service, decklists, UserName));
    }

    /// <summary>Free copies in stock a request would take.</summary>
    [HttpGet("customer-buy-list/{id:int}/stock")]
    [RequirePermission(Permissions.SalesHoldsView)]
    public ActionResult<IReadOnlyList<CustomerHoldStockDto>> Stock(int id) => Run(() => holds.StockFor(id, siteAccess.Current));

    /// <summary>Holds copies already in stock for a request.</summary>
    [HttpPost("customer-buy-list/{id:int}/hold-stock")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public ActionResult<CustomerHoldActionResultDto> HoldStock(int id, [FromBody] CustomerHoldStockRequest request) =>
        Run(() => holds.HoldStock(id, request, siteAccess.Current, UserName));

    // ── Holds ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>The holds queue: active holds (or the latest resolved, with <paramref name="history"/>).</summary>
    [HttpGet("customer-holds")]
    [RequirePermission(Permissions.SalesHoldsView)]
    public ActionResult<IReadOnlyList<CustomerHoldDto>> Holds([FromQuery] int? siteId, [FromQuery] int? customerId,
        [FromQuery] bool history = false) =>
        Run(() => holds.Holds(siteAccess.Current, siteId, customerId, history));

    [HttpGet("customer-holds/count")]
    [RequirePermission(Permissions.SalesHoldsView)]
    public ActionResult<CustomerHoldCountDto> Count([FromQuery] int? siteId) => holds.Count(siteAccess.Current, siteId);

    [HttpPost("customer-holds/confirm")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public ActionResult<CustomerHoldActionResultDto> Confirm([FromBody] CustomerHoldConfirmRequest request) =>
        Run(() => holds.Confirm(request, siteAccess.Current, UserName));

    [HttpPost("customer-holds/contacted")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public ActionResult<CustomerHoldActionResultDto> Contacted([FromBody] CustomerHoldContactRequest request) =>
        Run(() => holds.Contact(request, siteAccess.Current));

    [HttpPost("customer-holds/extend")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public ActionResult<CustomerHoldActionResultDto> Extend([FromBody] CustomerHoldExtendRequest request) =>
        Run(() => holds.Extend(request, siteAccess.Current));

    [HttpPost("customer-holds/release")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public ActionResult<CustomerHoldActionResultDto> Release([FromBody] CustomerHoldReleaseRequest request) =>
        Run(() => holds.Release(request, siteAccess.Current, UserName));

    /// <summary>The customer has the copies; making an order for them also needs <see cref="Permissions.SalesOrdersCreate"/>.</summary>
    [HttpPost("customer-holds/fulfill")]
    [RequirePermission(Permissions.SalesHoldsManage)]
    public async Task<ActionResult<CustomerHoldActionResultDto>> Fulfill([FromBody] CustomerHoldFulfillRequest request)
    {
        if (request.CreateOrder
            && (AppAuthGate.CurrentUserId(HttpContext) is not { } userId
                || !await permissions.HasPermissionAsync(userId, Permissions.SalesOrdersCreate)))
            return StatusCode(403, new { error = "You don't have the right to create orders." });
        return Run(() => holds.Fulfill(request, siteAccess.Current, UserName));
    }

    // ── Settings ──────────────────────────────────────────────────────────────────────────────

    [HttpGet("customer-holds/settings")]
    [RequirePermission(Permissions.SalesHoldsView)]
    public ActionResult<CustomerHoldSettingsDto> GetSettings() => ToDto(settings.Get());

    [HttpPut("customer-holds/settings")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<CustomerHoldSettingsDto> PutSettings([FromBody] CustomerHoldSettingsDto request)
    {
        var current = settings.Get();
        if (request.DefaultHoldHours is < 0 or > CustomerHoldSettings.MaxHoldHours)
            return BadRequest(new { error = $"A hold can last at most {CustomerHoldSettings.MaxHoldHours} hours." });
        if (!Enum.TryParse<HoldTimerStart>(request.TimerStartsOn, true, out var start) || !Enum.IsDefined(start))
            return BadRequest(new { error = $"Unknown timer start '{request.TimerStartsOn}'." });

        var locations = new Dictionary<int, int>();
        using (var ctx = dbFactory.CreateDbContext())
        {
            foreach (var hold in request.HoldLocations.Where(h => h.LocationId is not null))
            {
                var site = ctx.StorageContainers.Where(c => c.Id == hold.LocationId).Select(c => (int?)c.SiteId).FirstOrDefault();
                if (site is null) return NotFound(new { error = "That location doesn't exist." });
                if (site != hold.SiteId) return BadRequest(new { error = "A site's hold location must be in that site." });
                locations[hold.SiteId] = hold.LocationId!.Value;
            }
        }

        current.DefaultHoldHours = request.DefaultHoldHours is > 0 ? request.DefaultHoldHours : null;
        current.TimerStartsOn = start;
        current.AutoReleaseExpired = request.AutoReleaseExpired;
        current.ExpiringSoonHours = Math.Clamp(request.ExpiringSoonHours, 0, CustomerHoldSettings.MaxHoldHours);
        current.SiteHoldLocationIds = locations;
        settings.Save(current);
        return ToDto(current);
    }

    private CustomerHoldSettingsDto ToDto(CustomerHoldSettings s)
    {
        using var ctx = dbFactory.CreateDbContext();
        var siteNames = ctx.Sites.ToDictionary(x => x.Id, x => x.Name);
        var ids = s.SiteHoldLocationIds.Values.ToList();
        var names = ctx.StorageContainers.Where(c => ids.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
        return new CustomerHoldSettingsDto
        {
            DefaultHoldHours = s.DefaultHoldHours,
            TimerStartsOn = s.TimerStartsOn.ToString(),
            AutoReleaseExpired = s.AutoReleaseExpired,
            ExpiringSoonHours = s.ExpiringSoonHours,
            HoldLocations = siteNames
                .Select(site => new CustomerHoldLocationDto(site.Key, site.Value,
                    s.SiteHoldLocationIds.TryGetValue(site.Key, out var loc) && names.ContainsKey(loc) ? loc : null,
                    s.SiteHoldLocationIds.TryGetValue(site.Key, out var l2) ? names.GetValueOrDefault(l2) : null))
                .OrderBy(h => h.SiteId)
                .ToList(),
        };
    }

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action()!;
        }
        catch (CustomerHoldException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
