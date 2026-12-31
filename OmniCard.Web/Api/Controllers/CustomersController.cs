using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Kiosk;
using OmniCard.Web.Services.Rewards;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Customer directory + CRUD. Creates/deletes go through <see cref="ICustomerService"/>;
/// edits load-then-patch through the DB factory so the SQL Server <c>RowVersion</c> concurrency token
/// is honored (the service's detached <c>Update</c> would fail the check). Intake buyers may list and
/// create customers too — picking the seller is part of buying their cards.</summary>
public sealed class CustomersController(
    ICustomerService customers,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    StoreCreditService storeCredit,
    RewardService? rewards = null,
    KioskCustomerService? kioskAccounts = null) : ApiControllerBase
{
    private RewardService Rewards => rewards ?? throw new InvalidOperationException("Rewards aren't registered.");
    private KioskCustomerService KioskAccounts => kioskAccounts ?? throw new InvalidOperationException("Kiosk accounts aren't registered.");
    private RewardActor Actor => new(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    private Dictionary<int, RewardLevelRefDto> RewardLevels()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.RewardLevels.AsNoTracking().Select(l => new RewardLevelRefDto(l.Id, l.Name, l.BadgeColor)).ToDictionary(l => l.Id);
    }

    /// <summary>Per customer: open buy list requests and copies held for them now.</summary>
    private (Dictionary<int, int> Wants, Dictionary<int, int> Holds) BuyListCounts()
    {
        using var ctx = dbFactory.CreateDbContext();
        var wants = ctx.CustomerBuyListItems.AsNoTracking()
            .Where(i => i.Status == OmniCard.Shared.CustomerHolds.CustomerBuyListItemStatus.Active
                        || i.Status == OmniCard.Shared.CustomerHolds.CustomerBuyListItemStatus.PartiallyMatched)
            .GroupBy(i => i.CustomerId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionary(x => x.Key, x => x.Count);
        var holds = ctx.CustomerBuyListMatches.AsNoTracking()
            .Where(m => OmniCard.Shared.CustomerHolds.CustomerBuyListMatch.ActiveStatuses.Contains(m.Status))
            .GroupBy(m => m.CustomerId).Select(g => new { g.Key, Copies = g.Sum(m => m.Quantity) })
            .ToDictionary(x => x.Key, x => x.Copies);
        return (wants, holds);
    }

    /// <summary>The customers who can sign in at a kiosk.</summary>
    private HashSet<int> KioskPins()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.CustomerKioskPins.AsNoTracking().Select(p => p.CustomerId).ToHashSet();
    }

    /// <summary>Per customer: eBay orders not cancelled, and what the buyer paid for them less refunds.</summary>
    private Dictionary<int, (int Orders, decimal Spend)> EbaySpend()
    {
        using var ctx = dbFactory.CreateDbContext();
        return (from e in ctx.EbayOrders.AsNoTracking()
                join o in ctx.Orders.AsNoTracking() on e.OrderId equals o.Id
                where o.Status != OrderStatus.Cancelled
                select new { o.CustomerId, e.Total, e.RefundTotal })
            .AsEnumerable()
            .GroupBy(x => x.CustomerId)
            .ToDictionary(g => g.Key, g => (g.Count(), g.Sum(x => x.Total - x.RefundTotal)));
    }

    /// <summary>The same for CardNexus orders.</summary>
    private Dictionary<int, (int Orders, decimal Spend)> CardNexusSpend()
    {
        using var ctx = dbFactory.CreateDbContext();
        return (from c in ctx.CardNexusOrders.AsNoTracking()
                join o in ctx.Orders.AsNoTracking() on c.OrderId equals o.Id
                where o.Status != OrderStatus.Cancelled
                select new { o.CustomerId, Spend = c.Subtotal + c.ShippingAmount - c.Refunded })
            .AsEnumerable()
            .GroupBy(x => x.CustomerId)
            .ToDictionary(g => g.Key, g => (g.Count(), g.Sum(x => x.Spend)));
    }

    [HttpGet]
    [CounterSurface]
    [RequirePermission(Permissions.SalesCustomersView, Permissions.IntakeBuy, Permissions.SalesCounterSell, Permissions.EventsCheckIn)]
    public ActionResult<IReadOnlyList<CustomerDto>> Get()
    {
        var levels = RewardLevels();
        var (wants, holds) = BuyListCounts();
        var ebay = EbaySpend();
        var cardNexus = CardNexusSpend();
        var pins = KioskPins();
        return customers.GetAll()
            .Select(c => DtoMapping.ToDto(c) with
            {
                RewardLevel = c.RewardLevelId is int level ? levels.GetValueOrDefault(level) : null,
                BuyListOpen = wants.GetValueOrDefault(c.Id),
                HoldsActive = holds.GetValueOrDefault(c.Id),
                KioskPinSet = pins.Contains(c.Id),
                EbayOrders = ebay.GetValueOrDefault(c.Id).Orders,
                EbaySpend = ebay.GetValueOrDefault(c.Id).Spend,
                CardNexusOrders = cardNexus.GetValueOrDefault(c.Id).Orders,
                CardNexusSpend = cardNexus.GetValueOrDefault(c.Id).Spend,
            })
            .ToList();
    }

    [HttpGet("{id:int}")]
    [CounterSurface]
    [RequirePermission(Permissions.SalesCustomersView, Permissions.IntakeBuy, Permissions.SalesCounterSell)]
    public ActionResult<CustomerDto> GetOne(int id)
    {
        var c = customers.Get(id);
        return c is null ? NotFound() : DtoMapping.ToDto(c) with
        {
            RewardLevel = c.RewardLevelId is int level ? RewardLevels().GetValueOrDefault(level) : null,
            KioskPinSet = KioskPins().Contains(id),
        };
    }

    /// <summary>A customer's reward level, points, progress to the next level and points history (newest first).</summary>
    [HttpGet("{id:int}/rewards")]
    [ServerEditionOnly]
    [CounterSurface]
    [RequirePermission(Permissions.SalesCustomersView, Permissions.SalesCounterSell)]
    public ActionResult<CustomerRewardsDto> GetRewards(int id) => RunRewards(() => Rewards.Get(id));

    /// <summary>Add or take reward points by hand, with a reason.</summary>
    [HttpPost("{id:int}/rewards/adjust")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesCustomersCredit)]
    public ActionResult<CustomerRewardsDto> AdjustRewards(int id, [FromBody] RewardAdjustRequest request) =>
        RunRewards(() => Rewards.Adjust(id, request.Points, request.Reason, Actor));

    /// <summary>Put the customer on a level by hand, and lock it there or not.</summary>
    [HttpPut("{id:int}/rewards/level")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesCustomersCredit)]
    public ActionResult<CustomerRewardsDto> SetRewardLevel(int id, [FromBody] RewardLevelSetRequest request) =>
        RunRewards(() => Rewards.SetLevel(id, request.LevelId, request.Locked, Actor));

    /// <summary>Give the customer a new kiosk PIN: the one sent, or one made up. The answer is the only time it is shown.</summary>
    [HttpPut("{id:int}/kiosk-pin")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesCustomersEdit)]
    public ActionResult<CustomerKioskPinDto> SetKioskPin(int id, [FromBody] CustomerKioskPinRequest request)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            return new CustomerKioskPinDto(KioskAccounts.SetPin(id, request.Pin, Actor.UserId, Actor.Name));
        }
        catch (KioskException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    /// <summary>Take the customer's kiosk PIN away.</summary>
    [HttpDelete("{id:int}/kiosk-pin")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesCustomersEdit)]
    public IActionResult ClearKioskPin(int id)
    {
        try
        {
            KioskAccounts.ClearPin(id, Actor.UserId, Actor.Name);
            return NoContent();
        }
        catch (KioskException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    private ActionResult<CustomerRewardsDto> RunRewards(Func<CustomerRewardsDto> action)
    {
        try
        {
            return action();
        }
        catch (RewardException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    /// <summary>A customer's store-credit balance and a page of the ledger (newest first).</summary>
    [HttpGet("{id:int}/credit")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesCustomersView)]
    public ActionResult<StoreCreditDto> Credit(int id, [FromQuery] int page = 0, [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null, [FromQuery] string? type = null)
    {
        if (customers.Get(id) is not { } customer)
            return NotFound();
        StoreCreditType? only = null;
        if (!string.IsNullOrEmpty(type))
        {
            if (!TryType(type, out var parsed)) return BadRequest(new { error = $"Unknown store credit type '{type}'." });
            only = parsed;
        }
        var (entries, total) = storeCredit.Page(id, page, pageSize, search, only);
        return new StoreCreditDto(customer.StoreCreditBalance, entries
            .Select(e => new StoreCreditEntryDto(e.Id, e.Type.ToString(), e.Amount, e.BalanceAfter,
                DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc), e.CreatedByName, e.Reason, e.IntakeId, e.OrderId))
            .ToList(), total);
    }

    private static bool TryType(string value, out StoreCreditType type) =>
        Enum.TryParse(value, ignoreCase: true, out type) && Enum.IsDefined(type);

    /// <summary>Manually credit (positive) or debit (negative) store credit, with a reason.</summary>
    [HttpPost("{id:int}/credit")]
    [ServerEditionOnly]
    [RequirePermission(Permissions.SalesCustomersCredit)]
    public ActionResult<StoreCreditDto> AdjustCredit(int id, [FromBody] StoreCreditAdjustRequest request)
    {
        if (!TryType(request.Type, out var type))
            return BadRequest(new { error = $"Unknown store credit type '{request.Type}'." });
        try
        {
            storeCredit.Adjust(id, request.Amount, request.Reason,
                AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "", type);
        }
        catch (StoreCreditException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
        return Credit(id);
    }

    [HttpPost]
    [CounterSurface]
    [RequirePermission(Permissions.SalesCustomersCreate, Permissions.IntakeBuy, Permissions.SalesCounterSell, Permissions.EventsCheckIn)]
    public ActionResult<CustomerDto> Create([FromBody] CustomerUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { error = "Name is required" });

        var created = customers.Create(new Customer
        {
            Name = request.Name.Trim(),
            Email = request.Email,
            Phone = request.Phone,
            AddressLine1 = request.AddressLine1,
            AddressLine2 = request.AddressLine2,
            City = request.City,
            State = request.State,
            PostalCode = request.PostalCode,
            Country = request.Country,
            TaxExempt = request.TaxExempt ?? false,
        });
        return CreatedAtAction(nameof(GetOne), new { id = created.Id }, DtoMapping.ToDto(created));
    }

    [HttpPut("{id:int}")]
    [RequirePermission(Permissions.SalesCustomersEdit)]
    public IActionResult Update(int id, [FromBody] CustomerUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { error = "Name is required" });

        using var ctx = dbFactory.CreateDbContext();
        var existing = ctx.Customers.FirstOrDefault(c => c.Id == id);
        if (existing is null)
            return NotFound();

        existing.Name = request.Name.Trim();
        existing.Email = request.Email;
        existing.Phone = request.Phone;
        existing.AddressLine1 = request.AddressLine1;
        existing.AddressLine2 = request.AddressLine2;
        existing.City = request.City;
        existing.State = request.State;
        existing.PostalCode = request.PostalCode;
        existing.Country = request.Country;
        if (request.TaxExempt is bool exempt)
            existing.TaxExempt = exempt;
        ctx.SaveChanges();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [RequirePermission(Permissions.SalesCustomersDelete)]
    public IActionResult Delete(int id)
    {
        // Deleting the customer would take their credit ledger with it.
        if (storeCredit.Balance(id) != 0)
            return Conflict(new { error = "This customer still has store credit. Use it up or adjust it to zero first." });
        if (customers.Get(id)?.PointsBalance > 0)
            return Conflict(new { error = "This customer still has reward points. Adjust them to zero first." });
        customers.Delete(id);
        return NoContent();
    }
}
