using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Kiosk;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.CustomerHolds;
using OmniCard.Web.Services.Events;
using OmniCard.Web.Services.Kiosk;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// A customer's own account at a kiosk. Needs an enrolled kiosk and, but for signing in, up and out and for setting a PIN by email, a customer signed in on
/// it (<see cref="KioskCustomerAttribute"/>). The customer always comes from that session: no route, query or body here
/// names one. The session is no staff sign-in, so it opens nothing outside <c>/api/kiosk</c>.
/// </summary>
[ServerEditionOnly]
[NoStore]
[KioskDevice]
[ApiController]
[Route("api/kiosk/account")]
public sealed class KioskAccountController(KioskCustomerService accounts, KioskCatalog catalog, CustomerHoldService holds) : ControllerBase
{
    private KioskDevice Device => KioskDeviceAttribute.DeviceOf(HttpContext);
    private KioskCustomerSession Session => KioskCustomerAttribute.SessionOf(HttpContext);

    [HttpPost("sign-in")]
    public ActionResult<KioskCustomerAccountDto> SignInCustomer([FromBody] KioskCustomerSignInRequest request) => Run(() =>
    {
        var session = accounts.SignIn(Device, request.Login, request.Pin);
        KioskCustomerCookie.Write(HttpContext, session.Token);
        return accounts.Account(session.CustomerId);
    });

    /// <summary>A new customer makes their own account and is signed in to it.</summary>
    [HttpPost("sign-up")]
    public ActionResult<KioskCustomerAccountDto> SignUpCustomer([FromBody] KioskCustomerSignUpRequest request) => Run(() =>
    {
        var session = accounts.SignUp(Device, request);
        KioskCustomerCookie.Write(HttpContext, session.Token);
        return accounts.Account(session.CustomerId);
    });

    /// <summary>Emails a code to a customer on file, to set their PIN with. Answers the same for an address that isn't.</summary>
    [HttpPost("pin-code")]
    public IActionResult SendPinCode([FromBody] KioskPinCodeRequest request) =>
        RunEmpty(() => accounts.SendPinCode(Device, request.Email));

    /// <summary>Sets the PIN with the emailed code and signs the customer in.</summary>
    [HttpPost("pin-code/use")]
    public ActionResult<KioskCustomerAccountDto> UsePinCode([FromBody] KioskPinByCodeRequest request) => Run(() =>
    {
        var session = accounts.SetPinByCode(Device, request.Code, request.NewPin);
        KioskCustomerCookie.Write(HttpContext, session.Token);
        return accounts.Account(session.CustomerId);
    });

    [HttpPost("sign-out")]
    public IActionResult SignOutCustomer()
    {
        accounts.SignOut(Device.Id);
        KioskCustomerCookie.Clear(HttpContext);
        return NoContent();
    }

    [HttpGet]
    [KioskCustomer]
    public ActionResult<KioskCustomerAccountDto> Get() => accounts.Account(Session.CustomerId);

    /// <summary>The customer is still there: restarts the idle time.</summary>
    [HttpPost("ping")]
    [KioskCustomer]
    public IActionResult Ping() => NoContent();

    [HttpPut("address")]
    [KioskCustomer]
    public ActionResult<KioskCustomerAccountDto> Address([FromBody] KioskAddressDto request) => Run(() =>
    {
        accounts.UpdateAddress(Device, Session.CustomerId, request);
        return accounts.Account(Session.CustomerId);
    });

    [HttpPut("pin")]
    [KioskCustomer]
    public IActionResult ChangePin([FromBody] KioskChangePinRequest request) =>
        RunEmpty(() => accounts.ChangePin(Device, Session, request.CurrentPin, request.NewPin));

    /// <summary>The games whose cards can be asked for (in stock or not).</summary>
    [HttpGet("games")]
    [KioskCustomer]
    public ActionResult<IReadOnlyList<KioskCatalog.BrowseGame>> Games() => Ok(catalog.Games());

    [HttpGet("cards")]
    [KioskCustomer]
    public ActionResult<IReadOnlyList<KioskCatalogCardDto>> Cards([FromQuery] string? game, [FromQuery] string? q) =>
        LocationsController.ParseGame(game) is { } g
            ? Ok(catalog.Search(g, q))
            : BadRequest(new { error = "Pick a game.", code = "bad-game" });

    [HttpGet("buy-list")]
    [KioskCustomer]
    public ActionResult<IReadOnlyList<KioskWantDto>> BuyList() => Ok(holds.Own(Session.CustomerId));

    [HttpPost("buy-list")]
    [KioskCustomer]
    public ActionResult<KioskWantDto> Add([FromBody] KioskWantAddRequest request) =>
        Run(() => accounts.AddWant(Device, Session.CustomerId, request));

    [HttpPut("buy-list/{id:int}")]
    [KioskCustomer]
    public ActionResult<KioskWantDto> Update(int id, [FromBody] KioskWantRequest request) =>
        Run(() => accounts.UpdateWant(Device, Session.CustomerId, id, request));

    [HttpDelete("buy-list/{id:int}")]
    [KioskCustomer]
    public IActionResult Remove(int id) => RunEmpty(() => accounts.RemoveWant(Device, Session.CustomerId, id));

    // ── Store events ─────────────────────────────────────────────────────────────────────────────

    /// <summary>Upcoming events at this kiosk's site, with the customer's own place in each.</summary>
    [HttpGet("events")]
    [KioskCustomer]
    public ActionResult<IReadOnlyList<KioskEventDto>> Events([FromServices] EventService events) =>
        Ok(events.ForKiosk(Device.SiteId, Session.CustomerId));

    /// <summary>Sign up. A paid event's seat waits to be paid at the counter, or is paid with store credit when the customer
    /// chose that.</summary>
    [HttpPost("events/{id:int}")]
    [KioskCustomer]
    public Task<ActionResult<KioskEventDto>> JoinEvent(int id, [FromBody] KioskEventSignUpRequest request, [FromServices] EventService events) =>
        RunEvent(() => events.SignUp(id, Device.SiteId, Session.CustomerId, request));

    /// <summary>Give up an unpaid seat or a place on the waitlist.</summary>
    [HttpDelete("events/{id:int}")]
    [KioskCustomer]
    public Task<ActionResult<KioskEventDto>> LeaveEvent(int id, [FromServices] EventService events) =>
        RunEvent(() => Task.FromResult(events.Leave(id, Device.SiteId, Session.CustomerId)));

    private async Task<ActionResult<T>> RunEvent<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (EventException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
        catch (Exception ex) when (ex is OmniCard.Web.Services.Sales.CheckoutException or OmniCard.Web.Services.Intake.StoreCreditException)
        {
            return Conflict(new { error = "That couldn't be paid here. Please ask at the counter.", code = "counter" });
        }
    }

    private IActionResult RunEmpty(Action action) =>
        Run<object?>(() => { action(); return null; }).Result ?? NoContent();

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (KioskException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
        catch (CustomerHoldException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = "buy-list" });
        }
    }
}
