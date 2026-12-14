using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Sales ▸ Counter, the store's register (<c>/api/counter</c>): search the site's stock, build a cart (a draft
/// counter order that reserves its copies), discount and reprice with permission, and take payment, which
/// completes the sale and takes the stock out. Selling needs write access to the cart's site.
/// Settings (each site's tax, shelf prices of unlisted singles by condition) are read by sellers and written by admins.
/// </summary>
[ServerEditionOnly]
public sealed class CounterController(
    CheckoutService checkout,
    GiftCardService giftCards,
    CounterSettingsService counterSettings,
    SiteService sites,
    PermissionService permissions,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    [HttpGet("stock")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<IReadOnlyList<CounterStockDto>> Stock([FromQuery] string? q, [FromQuery] int? siteId = null, [FromQuery] int take = 20)
    {
        var site = siteId ?? Site.DefaultSiteId;
        if (Denied(site) is { } denied) return denied;
        if (string.IsNullOrWhiteSpace(q)) return Ok(Array.Empty<CounterStockDto>());
        return Ok(checkout.Search(q, site, take));
    }

    [HttpGet("carts")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<IReadOnlyList<CounterDraftDto>> Drafts([FromQuery] int? siteId = null)
    {
        var site = siteId ?? Site.DefaultSiteId;
        if (Denied(site) is { } denied) return denied;
        return Ok(checkout.Drafts(site));
    }

    [HttpPost("carts")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> Create([FromBody] CounterCreateRequest request)
    {
        var site = request.SiteId ?? Site.DefaultSiteId;
        if (Denied(site) is { } denied) return denied;
        return await Run(async () => checkout.Create(site, await CashierAsync()));
    }

    [HttpGet("carts/{id:int}")]
    [RequirePermission(Permissions.SalesCounterSell, Permissions.SalesOrdersView)]
    public ActionResult<CounterCartDto> Get(int id) => RunForCart(id, write: false, () => checkout.Get(id));

    [HttpPost("carts/{id:int}/lines")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> Add(int id, [FromBody] CounterAddRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.Add(id, request.LotId, request.Quantity, cashier));
    }

    [HttpPatch("carts/{id:int}/lines/{lineId:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> UpdateLine(int id, int lineId, [FromBody] CounterLineUpdateRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.UpdateLine(id, lineId, request, cashier));
    }

    [HttpDelete("carts/{id:int}/lines/{lineId:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<CounterCartDto> RemoveLine(int id, int lineId) =>
        RunForCart(id, write: true, () => checkout.RemoveLine(id, lineId));

    [HttpPut("carts/{id:int}/customer")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<CounterCartDto> SetCustomer(int id, [FromBody] CounterCustomerRequest request) =>
        RunForCart(id, write: true, () => checkout.SetCustomer(id, request.CustomerId));

    [HttpPatch("carts/{id:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> UpdateCart(int id, [FromBody] CounterCartUpdateRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.UpdateCart(id, request, cashier));
    }

    [HttpDelete("carts/{id:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult Discard(int id)
    {
        if (CartDenied(id, write: true) is { } denied) return denied;
        try
        {
            checkout.Discard(id);
            return NoContent();
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    [HttpPost("carts/{id:int}/complete")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCompleteResultDto>> Complete(int id, [FromBody] CounterCompleteRequest request)
    {
        if (CartDenied(id, write: true) is { } denied) return denied;
        var cashier = await CashierAsync();
        return await Run(() => checkout.Complete(id, request, cashier));
    }

    // ── Gift cards ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Sell (load) a gift card: a cart line; the card is loaded when the sale is paid.</summary>
    [HttpPost("carts/{id:int}/gift-cards")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> AddGiftCard(int id, [FromBody] CounterGiftCardRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.AddGiftCard(id, request.Code, request.Amount, cashier));
    }

    /// <summary>A gift card's balance and history, by its number.</summary>
    [HttpGet("gift-cards/{code}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<GiftCardDto> GiftCard(string code) =>
        giftCards.Find(code) is { } card ? ToDto(card) : NotFound(new { error = "No gift card with that number." });

    /// <summary>Correct a card's balance (admins), with a reason.</summary>
    [HttpPost("gift-cards/{code}/adjust")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<GiftCardDto> AdjustGiftCard(string code, [FromBody] GiftCardAdjustRequest request)
    {
        if (giftCards.Find(code) is not { } card) return NotFound(new { error = "No gift card with that number." });
        try
        {
            giftCards.Adjust(card.Id, request.Amount, request.Reason, AppAuthGate.CurrentUserId(HttpContext),
                AppAuthGate.CurrentUsername(HttpContext) ?? "");
            return ToDto(card);
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    /// <summary>Disable a lost or stolen card (admins), or enable it again.</summary>
    [HttpPut("gift-cards/{code}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<GiftCardDto> UpdateGiftCard(string code, [FromBody] GiftCardUpdateRequest request)
    {
        if (giftCards.Find(code) is not { } card) return NotFound(new { error = "No gift card with that number." });
        giftCards.SetDisabled(card.Id, request.Disabled);
        return ToDto(giftCards.Find(code)!);
    }

    private GiftCardDto ToDto(OmniCard.Shared.Sales.GiftCard card) => new(
        card.Id, GiftCards.Format(card.Code), giftCards.Balance(card.Id), card.Disabled, card.CreatedAt,
        giftCards.Entries(card.Id).Select(e => new GiftCardEntryDto(e.CreatedAt, e.Amount, e.Reason, e.CreatedByName, e.OrderId)).ToList());

    // ── Settings ─────────────────────────────────────────────────────────────────────────────────────

    [HttpGet("settings")]
    [RequirePermission(Permissions.SalesCounterSell, Permissions.SettingsView)]
    public ActionResult<CounterSettingsDto> GetSettings()
    {
        var s = counterSettings.Get();
        var siteRows = sites.GetAll()
            .Where(site => siteAccess.Current.CanRead(site.Id))
            .Select(site =>
            {
                var tax = s.TaxFor(site.Id);
                return new CounterSiteTaxDto(site.Id, site.Name, tax.RatePercent, tax.Label, tax.PricesIncludeTax, tax.TaxSingles, tax.TaxSealed,
                    s.RequiresShift(site.Id));
            })
            .ToList();
        return new CounterSettingsDto(siteRows, s.ConditionPricePercents);
    }

    [HttpPut("settings")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<CounterSettingsDto> PutSettings([FromBody] CounterSettingsDto request)
    {
        var known = sites.GetAll().Select(s => s.Id).ToHashSet();
        if (request.Sites.Any(s => !known.Contains(s.SiteId)))
            return BadRequest(new { error = "That site doesn't exist." });
        if (request.Sites.Any(s => s.RatePercent < 0 || s.RatePercent > SiteTaxSettings.MaxRatePercent))
            return BadRequest(new { error = $"A tax rate is between 0 and {SiteTaxSettings.MaxRatePercent} %." });
        counterSettings.Update(s =>
        {
            foreach (var site in request.Sites)
                s.SiteTax[site.SiteId] = new SiteTaxSettings
                {
                    RatePercent = site.RatePercent,
                    Label = site.Label,
                    PricesIncludeTax = site.PricesIncludeTax,
                    TaxSingles = site.TaxSingles,
                    TaxSealed = site.TaxSealed,
                };
            foreach (var site in request.Sites)
            {
                s.ShiftRequiredSiteIds.Remove(site.SiteId);
                if (site.RequireShift) s.ShiftRequiredSiteIds.Add(site.SiteId);
            }
            foreach (var (condition, pct) in request.ConditionPricePercents ?? new Dictionary<string, decimal>())
                s.ConditionPricePercents[condition] = pct;
        });
        return GetSettings();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private async Task<Cashier> CashierAsync()
    {
        var userId = AppAuthGate.CurrentUserId(HttpContext);
        var name = AppAuthGate.CurrentUsername(HttpContext) ?? "";
        // No signed-in user (a passphrase-only site) is unrestricted, like the rest of the API there.
        if (userId is not int id)
            return new Cashier(null, name, CanDiscount: true, CanOverridePrice: true);
        return new Cashier(id, name,
            await permissions.HasPermissionAsync(id, Permissions.SalesCounterDiscount),
            await permissions.HasPermissionAsync(id, Permissions.SalesCounterPrice));
    }

    private ActionResult? Denied(int siteId, bool write = true) =>
        RequireSiteAccessAttribute.Check(siteAccess.Current, [siteId], write ? SiteAccessLevel.Write : SiteAccessLevel.Read) as ActionResult;

    /// <summary>404 for a sale that isn't a counter sale or sits at a site the user can't see; 403 when read-only.</summary>
    private ActionResult? CartDenied(int id, bool write)
    {
        CounterCartDto cart;
        try
        {
            cart = checkout.Get(id);
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
        if (!siteAccess.Current.CanRead(cart.SiteId)) return NotFound(new { error = "Sale not found." });
        return Denied(cart.SiteId, write);
    }

    private ActionResult<T> RunForCart<T>(int id, bool write, Func<T> action)
    {
        if (CartDenied(id, write) is { } denied) return denied;
        try
        {
            return action()!;
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> action)
    {
        try
        {
            return (await action())!;
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
