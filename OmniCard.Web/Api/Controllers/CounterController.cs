using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Sales ▸ Counter, the store's register (<c>/api/counter</c>): search the site's stock, build a cart (a draft
/// counter order that reserves its copies), discount and reprice with permission, and take payment, which
/// completes the sale and takes the stock out. Selling needs write access to the cart's site.
/// Settings (each site's tax, shelf prices of unlisted singles by condition) are read by sellers and written by admins.
/// </summary>
[ServerEditionOnly]
[CounterSurface]
public sealed class CounterController(
    CheckoutService checkout,
    GiftCardService giftCards,
    CounterSettingsService counterSettings,
    SiteService sites,
    StaffRights rights,
    RegisterDeviceService registers,
    StaffApprovalService approvals,
    Microsoft.EntityFrameworkCore.IDbContextFactory<OmniCard.Data.OmniCardDbContext> dbFactory,
    RequestSiteAccess siteAccess,
    IReceiptService receipts,
    IOrderService orders,
    OmniCard.Shared.Audit.IReceiptPdfExporter receiptPdf) : ApiControllerBase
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

    /// <summary>A scanned barcode (card label or UPC), matched exactly against the site's stock.</summary>
    [HttpGet("barcode")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<CounterBarcodeResultDto> Barcode([FromQuery] string? code, [FromQuery] int? siteId = null)
    {
        var site = siteId ?? Site.DefaultSiteId;
        if (Denied(site) is { } denied) return denied;
        return Ok(checkout.Barcode(code, site));
    }

    /// <summary>The departments ad-hoc items can be rung up under.</summary>
    [HttpGet("departments")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<IReadOnlyList<CounterDepartmentDto>> Departments() => Ok(checkout.Departments());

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
        return RunForCart(id, write: true, () => checkout.Add(id, request.LotId, request.Quantity, cashier, Revision));
    }

    /// <summary>Ring up an ad-hoc item (a department and a price, no stock).</summary>
    [HttpPost("carts/{id:int}/ad-hoc")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> AddAdHoc(int id, [FromBody] CounterAdHocRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.AddAdHoc(id, request, cashier, Revision));
    }

    [HttpPatch("carts/{id:int}/lines/{lineId:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> UpdateLine(int id, int lineId, [FromBody] CounterLineUpdateRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.UpdateLine(id, lineId, request, cashier, Revision));
    }

    [HttpDelete("carts/{id:int}/lines/{lineId:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<CounterCartDto> RemoveLine(int id, int lineId) =>
        RunForCart(id, write: true, () => checkout.RemoveLine(id, lineId, Revision));

    [HttpPut("carts/{id:int}/customer")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<CounterCartDto> SetCustomer(int id, [FromBody] CounterCustomerRequest request) =>
        RunForCart(id, write: true, () => checkout.SetCustomer(id, request.CustomerId, Revision));

    /// <summary>Put the customer's reward points on the cart (0 takes them off).</summary>
    [HttpPut("carts/{id:int}/points")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<CounterCartDto> SetPoints(int id, [FromBody] CounterPointsRequest request) =>
        RunForCart(id, write: true, () => checkout.SetPoints(id, request, Revision));

    [HttpPatch("carts/{id:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> UpdateCart(int id, [FromBody] CounterCartUpdateRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.UpdateCart(id, request, cashier, Revision));
    }

    /// <summary>Throw a cart away. One with payments on it needs <paramref name="voidPayments"/> (the cashier confirmed
    /// it) and the refund right: every payment goes back the way it was made.</summary>
    [HttpDelete("carts/{id:int}")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult> Discard(int id, [FromQuery] bool voidPayments = false, [FromQuery] string? reason = null)
    {
        if (CartDenied(id, write: true) is { } denied) return denied;
        var cashier = await CashierAsync();
        try
        {
            checkout.Discard(id, cashier, voidPayments, reason, Revision);
            return NoContent();
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, ex.Body);
        }
    }

    // ── Tabs: a cart paid over several visits ────────────────────────────────────────────────────────

    /// <summary>Put a cart aside (a parked ticket), its payments kept on it.</summary>
    [HttpPost("carts/{id:int}/park")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult<CounterCartDto> Park(int id, [FromBody] CounterParkRequest request) =>
        RunForCart(id, write: true, () => checkout.Park(id, request.Note, Revision));

    /// <summary>Pay part of what's due; the cart stays open.</summary>
    [HttpPost("carts/{id:int}/payments")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterPaymentResultDto>> AddPayment(int id, [FromBody] CounterPartialPaymentRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.AddPayment(id, request, cashier, Revision));
    }

    /// <summary>Void a payment on an open cart (<c>sales.counter.refund</c>, or a manager's approval).</summary>
    [HttpPost("carts/{id:int}/payments/{paymentId:int}/void")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> VoidPayment(int id, int paymentId, [FromBody] CounterVoidPaymentRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.VoidPayment(id, paymentId, request.Reason, cashier, Revision));
    }

    /// <summary>Give back what was paid beyond the cart's total (<c>sales.counter.refund</c>, or a manager's approval).</summary>
    [HttpPost("carts/{id:int}/refund-excess")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> RefundExcess(int id, [FromBody] CounterRefundExcessRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.RefundExcess(id, request, cashier, Revision));
    }

    /// <summary>The tab's slip, ready to print: items, every payment with its date, what's paid and what's left.</summary>
    [HttpGet("carts/{id:int}/tab.html")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult TabHtml(int id) =>
        Tab(id, doc => Content(ReceiptHtmlRenderer.Render(doc), "text/html"));

    [HttpGet("carts/{id:int}/tab.pdf")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public ActionResult TabPdf(int id) =>
        Tab(id, doc => File(TempFile.Produce(".pdf", p => receiptPdf.Export(doc, p)), "application/pdf", $"tab-{id}.pdf"));

    private ActionResult Tab(int id, Func<ReceiptDocument, ActionResult> print)
    {
        if (CartDenied(id, write: false) is { } denied) return denied;
        var cart = checkout.Get(id);
        if (cart.Status != "Cart") return Conflict(new { error = "That sale is already complete: print its receipt." });
        return print(TabReceipt.Build(receipts.BuildReceipt(id), cart, orders.GetPayments(id), DateTime.Now));
    }

    [HttpPost("carts/{id:int}/complete")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCompleteResultDto>> Complete(int id, [FromBody] CounterCompleteRequest request)
    {
        if (CartDenied(id, write: true) is { } denied) return denied;
        var cashier = await CashierAsync();
        return await Run(() => checkout.Complete(id, request, cashier, Revision));
    }

    // ── Gift cards ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Sell (load) a gift card: a cart line; the card is loaded when the sale is paid.</summary>
    [HttpPost("carts/{id:int}/gift-cards")]
    [RequirePermission(Permissions.SalesCounterSell)]
    public async Task<ActionResult<CounterCartDto>> AddGiftCard(int id, [FromBody] CounterGiftCardRequest request)
    {
        var cashier = await CashierAsync();
        return RunForCart(id, write: true, () => checkout.AddGiftCard(id, request.Code, request.Amount, cashier, Revision));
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
            AuditLog.Write(dbFactory, AuditKinds.GiftCardAdjust, AuditActor.Of(rights.UserId, rights.Name),
                $"Gift card {GiftCards.Masked(card.Code)}: {(request.Amount >= 0 ? "+" : "")}{request.Amount:0.00} (balance {giftCards.Balance(card.Id):0.00}).",
                amount: request.Amount, reason: request.Reason, details: new { giftCardId = card.Id, card = GiftCards.Masked(card.Code), request.Amount });
            return ToDto(card);
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, ex.Body);
        }
    }

    /// <summary>Disable a lost or stolen card (admins), or enable it again.</summary>
    [HttpPut("gift-cards/{code}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<GiftCardDto> UpdateGiftCard(string code, [FromBody] GiftCardUpdateRequest request)
    {
        if (giftCards.Find(code) is not { } card) return NotFound(new { error = "No gift card with that number." });
        if (card.Disabled != request.Disabled)
        {
            giftCards.SetDisabled(card.Id, request.Disabled);
            AuditLog.Write(dbFactory, AuditKinds.GiftCardAdjust, AuditActor.Of(rights.UserId, rights.Name),
                $"Gift card {GiftCards.Masked(card.Code)} {(request.Disabled ? "disabled" : "enabled again")}.",
                details: new { giftCardId = card.Id, card = GiftCards.Masked(card.Code), disabled = request.Disabled });
        }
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
        return new CounterSettingsDto(siteRows, s.ConditionPricePercents)
        {
            IdleLockMinutes = s.IdleLockMinutes,
            DiscountLimitPercent = s.DiscountLimitPercent,
        };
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
        if (request.IdleLockMinutes is < 0 or > CounterSettings.MaxIdleLockMinutes)
            return BadRequest(new { error = $"Lock after 0 (never) to {CounterSettings.MaxIdleLockMinutes} minutes." });
        if (request.DiscountLimitPercent is < 0 or > 100)
            return BadRequest(new { error = "A discount limit is between 0 and 100 %." });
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
            if (request.IdleLockMinutes is int idle) s.IdleLockMinutes = idle;
            s.DiscountLimitPercent = request.DiscountLimitPercent;
        });
        return GetSettings();
    }

    // ── Registers ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Every register (Administration ▸ Counter), this browser's marked.</summary>
    [HttpGet("registers")]
    [ApiAuth(RequireAdmin = true)]
    public async Task<ActionResult<IReadOnlyList<RegisterDeviceDto>>> Registers()
    {
        var mine = await RegisterAuth.DeviceIdAsync(HttpContext);
        var names = sites.GetAll().ToDictionary(x => x.Id, x => x.Name);
        return Ok(registers.List().Select(d => new RegisterDeviceDto(d.Id, d.Name, d.SiteId, names.GetValueOrDefault(d.SiteId),
            d.CreatedAt, d.CreatedBy, d.LastSeenAt, d.RevokedAt, d.Id == mine && d.RevokedAt is null)).ToList());
    }

    /// <summary>Makes this browser a register (admins): it then shows the PIN pad and locks when idle.</summary>
    [HttpPost("registers/enroll")]
    [ApiAuth(RequireAdmin = true)]
    public async Task<ActionResult<RegisterInfoDto>> Enroll([FromBody] RegisterEnrollRequest request)
    {
        if (AppAuthGate.IsPinSession(HttpContext))
            return StatusCode(403, new { error = "Sign in with your password to set up a register." });
        var device = registers.Enroll(request.Name, request.SiteId ?? Site.DefaultSiteId, AuditActor.Of(rights.UserId, rights.Name));
        await RegisterAuth.SignInAsync(HttpContext, device);
        return new RegisterInfoDto(device.Id, device.Name, device.SiteId, counterSettings.Get().IdleLockMinutes);
    }

    /// <summary>Stops this browser being a register (admins).</summary>
    [HttpPost("registers/leave")]
    [ApiAuth(RequireAdmin = true)]
    public async Task<IActionResult> Leave()
    {
        if (await RegisterAuth.DeviceIdAsync(HttpContext) is int id)
            registers.Revoke(id, AuditActor.Of(rights.UserId, rights.Name));
        await RegisterAuth.SignOutAsync(HttpContext);
        return NoContent();
    }

    [HttpPut("registers/{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult UpdateRegister(int id, [FromBody] RegisterUpdateRequest request) =>
        registers.Update(id, request.Name, request.SiteId) ? NoContent() : NotFound(new { error = "Register not found." });

    /// <summary>Revokes a register: its PIN pad and PIN sign-ins stop at once.</summary>
    [HttpDelete("registers/{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult RevokeRegister(int id) =>
        registers.Revoke(id, AuditActor.Of(rights.UserId, rights.Name)) ? NoContent() : NotFound(new { error = "Register not found." });

    // ── Manager approval ─────────────────────────────────────────────────────────────────────────────

    /// <summary>Who could approve <paramref name="permission"/> here (people with a PIN who hold it).</summary>
    [HttpGet("approvers")]
    public async Task<ActionResult<IReadOnlyList<PinPersonDto>>> Approvers([FromQuery] string permission)
    {
        if (!StaffApprovalService.Approvable.Contains(permission))
            return BadRequest(new { error = "That can't be approved." });
        if (registers.Active(await RegisterAuth.DeviceIdAsync(HttpContext)) is null)
            return StatusCode(403, new { error = "A manager can approve only at a register." });
        var people = await approvals.PeopleWithAsync(permission);
        return Ok(people.Where(p => p.Id != rights.UserId).Select(p => new PinPersonDto(p.Id, p.Name)).ToList());
    }

    /// <summary>A manager's PIN approves one action for the signed-in cashier at this register: send the token back in
    /// the <c>X-OmniCard-Approval</c> header with that action, within two minutes.</summary>
    [HttpPost("approvals")]
    public async Task<ActionResult<ApprovalDto>> Approve([FromBody] ApprovalRequest request)
    {
        if (rights.UserId is not int cashier)
            return BadRequest(new { error = "Sign in first." });
        var device = registers.Active(await RegisterAuth.DeviceIdAsync(HttpContext));
        if (device is null)
            return StatusCode(403, new { error = "A manager can approve only at a register." });
        var outcome = await approvals.IssueAsync(cashier, device.Id, request.UserId, request.Pin, request.Permission);
        return outcome.Result switch
        {
            ApprovalResult.Ok => new ApprovalDto(outcome.Token!, outcome.ApproverName!),
            ApprovalResult.WrongPin => BadRequest(new { error = $"Wrong PIN. {outcome.AttemptsLeft} tries left." }),
            ApprovalResult.Locked => BadRequest(new { error = $"Too many wrong PINs. That PIN is locked for {PinPolicy.LockFor.TotalMinutes:0} minutes." }),
            ApprovalResult.NoPin => BadRequest(new { error = "That person has no PIN." }),
            ApprovalResult.NotAllowed => StatusCode(403, new { error = $"{outcome.ApproverName} can't approve that either." }),
            _ => BadRequest(new { error = "That can't be approved." }),
        };
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The cashier and their rights for this request, with the manager's approval it carries (if any).</summary>
    private async Task<Cashier> CashierAsync()
    {
        StaffApproval? approval = null;
        async Task<bool> Can(string permission)
        {
            var (allowed, approved) = await rights.CanAsync(permission);
            approval ??= approved;
            return allowed;
        }
        var discount = await Can(Permissions.SalesCounterDiscount);
        var price = await Can(Permissions.SalesCounterPrice);
        var large = await Can(Permissions.SalesCounterLargeDiscount);
        var refund = await Can(Permissions.SalesCounterRefund);
        return new Cashier(rights.UserId, rights.Name, discount, price, large, approval, refund);
    }

    /// <summary>The cart's revision the register had on screen (<c>?revision=</c>): a change made from an older copy of the
    /// cart than the server's is refused, so two registers can't work on one ticket without seeing each other.</summary>
    private int? Revision => int.TryParse(Request.Query["revision"], out var revision) ? revision : null;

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
            return StatusCode(ex.StatusCode, ex.Body);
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
            return StatusCode(ex.StatusCode, ex.Body);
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
            return StatusCode(ex.StatusCode, ex.Body);
        }
    }
}
