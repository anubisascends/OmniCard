using System.Text;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Events;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Events;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Store events and their players (the Events page). Events of sites the caller can't read aren't found; changing one
/// takes write access to its site. Everything needs <see cref="Permissions.EventsView"/>; an action's own permission comes on
/// top. OmniCard Server only.</summary>
[Route("api/events")]
[ServerEditionOnly]
[RequirePermission(Permissions.EventsView)]
public sealed class EventsController(EventService events, EventSettingsService settings, GoogleCalendarService google,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    private EventActor Actor => new(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? "");

    [HttpGet]
    public ActionResult<IReadOnlyList<StoreEventDto>> List([FromQuery] int? siteId = null, [FromQuery] bool past = false) =>
        Run(() => events.List(siteAccess.Current.ScopeTo(siteId), past));

    [HttpGet("{id:int}")]
    public ActionResult<StoreEventDetailDto> Get(int id) => Run(() => events.Get(id, siteAccess.Current));

    /// <summary>The roster for tournament software: names, emails, player ids, payment and check-in.</summary>
    [HttpGet("{id:int}/roster.csv")]
    public IActionResult Roster(int id)
    {
        var result = Run(() => events.Roster(id, siteAccess.Current));
        return result.Result ?? File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(result.Value.Csv)).ToArray(), "text/csv; charset=utf-8", result.Value.FileName);
    }

    /// <summary>Makes an event, or every date of a repeating one; answers with their ids.</summary>
    [HttpPost]
    [RequirePermission(Permissions.EventsManage)]
    public ActionResult<IReadOnlyList<int>> Create([FromBody] StoreEventRequest request) =>
        Run(() => events.Create(request, siteAccess.Current, Actor));

    [HttpPut("{id:int}")]
    [RequirePermission(Permissions.EventsManage)]
    public ActionResult<StoreEventDetailDto> Update(int id, [FromBody] StoreEventRequest request, [FromQuery] bool following = false) =>
        Run(() => events.Update(id, request, following, siteAccess.Current));

    [HttpPut("{id:int}/status")]
    [RequirePermission(Permissions.EventsManage)]
    public ActionResult<StoreEventDetailDto> SetStatus(int id, [FromBody] EventStatusRequest request) =>
        Run(() => events.SetStatus(id, request, siteAccess.Current, Actor));

    [HttpDelete("{id:int}")]
    [RequirePermission(Permissions.EventsManage)]
    public IActionResult Delete(int id) =>
        Run<object?>(() => { events.Delete(id, siteAccess.Current); return null; }).Result ?? NoContent();

    [HttpPost("{id:int}/sync")]
    [RequirePermission(Permissions.EventsManage)]
    public ActionResult<StoreEventDetailDto> RetrySync(int id) => Run(() => events.RetrySync(id, siteAccess.Current));

    // ── Players ──────────────────────────────────────────────────────────────────────────────────────

    [HttpPost("{id:int}/registrations")]
    [RequirePermission(Permissions.EventsCheckIn)]
    public ActionResult<StoreEventDetailDto> Register(int id, [FromBody] EventRegisterRequest request) =>
        Run(() => events.Register(id, request, siteAccess.Current, Actor));

    [HttpPut("{id:int}/registrations/{registrationId:int}")]
    [RequirePermission(Permissions.EventsCheckIn)]
    public ActionResult<StoreEventDetailDto> SetPlayerId(int id, int registrationId, [FromBody] EventPlayerRequest request) =>
        Run(() => events.SetPlayerId(id, registrationId, request.PlayerId, siteAccess.Current));

    [HttpPost("{id:int}/registrations/{registrationId:int}/check-in")]
    [RequirePermission(Permissions.EventsCheckIn)]
    public ActionResult<StoreEventDetailDto> CheckIn(int id, int registrationId) =>
        Run(() => events.CheckIn(id, registrationId, siteAccess.Current));

    [HttpDelete("{id:int}/registrations/{registrationId:int}/check-in")]
    [RequirePermission(Permissions.EventsCheckIn)]
    public ActionResult<StoreEventDetailDto> UndoCheckIn(int id, int registrationId) =>
        Run(() => events.UndoCheckIn(id, registrationId, siteAccess.Current));

    /// <summary>Give a waitlisted customer a free seat.</summary>
    [HttpPost("{id:int}/registrations/{registrationId:int}/seat")]
    [RequirePermission(Permissions.EventsCheckIn)]
    public ActionResult<StoreEventDetailDto> Seat(int id, int registrationId) =>
        Run(() => events.SeatFromWaitlist(id, registrationId, siteAccess.Current, Actor));

    [HttpPost("{id:int}/registrations/{registrationId:int}/cancel")]
    [RequirePermission(Permissions.EventsCheckIn)]
    public ActionResult<StoreEventDetailDto> Cancel(int id, int registrationId, [FromBody] EventCancelRegistrationRequest request) =>
        Run(() => events.Cancel(id, registrationId, request, siteAccess.Current, Actor));

    /// <summary>After check-in closed: give up the seats of everyone not checked in.</summary>
    [HttpPost("{id:int}/release-unclaimed")]
    [RequirePermission(Permissions.EventsCheckIn)]
    public ActionResult<EventActionResultDto> ReleaseUnclaimed(int id) =>
        Run(() => events.ReleaseUnclaimed(id, siteAccess.Current, Actor));

    /// <summary>Store credit prizes: needs the right to adjust store credit too.</summary>
    [HttpPost("{id:int}/prizes")]
    [RequirePermission(Permissions.SalesCustomersCredit)]
    public ActionResult<EventActionResultDto> Prizes(int id, [FromBody] EventPrizesRequest request) =>
        Run(() => events.GivePrizes(id, request, siteAccess.Current, Actor));

    /// <summary>Take one linked kit per player out of stock: needs the right to remove stock too.</summary>
    [HttpPost("{id:int}/kits")]
    [RequirePermission(Permissions.InventoryWriteOff)]
    public ActionResult<EventActionResultDto> Kits(int id) =>
        Run(() => events.GiveKits(id, siteAccess.Current, Actor));

    // ── Settings ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Defaults for new events and the store's zone.</summary>
    [HttpGet("settings")]
    public ActionResult<EventSettingsDto> Settings() => ToDto(settings.Get());

    [HttpPut("settings")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<EventSettingsDto> SaveSettings([FromBody] EventSettingsDto dto) => Run(() => ToDto(settings.Save(new EventSettings
    {
        TimeZoneId = dto.TimeZoneId, ReservationHoldHours = dto.ReservationHoldHours, ShowOnKiosk = dto.ShowOnKiosk, ShowOnPublicPage = dto.ShowOnPublicPage,
    })));

    private EventSettingsDto ToDto(EventSettings s) => new(s.TimeZoneId, s.ReservationHoldHours, s.ShowOnKiosk, s.ShowOnPublicPage)
    {
        ServerTimeZone = OmniCard.Collection.Events.EventSchedule.IanaId(settings.ServerZone), GoogleConnected = google.Connected,
    };

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (EventException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
        catch (CheckoutException ex)
        {
            return StatusCode(ex.StatusCode, ex.Body);
        }
        catch (InventoryActionException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
        catch (StoreCreditException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}

/// <summary>Settings ▸ Google Calendar: the store's connection, set up by an administrator. The secret and tokens never
/// leave the server.</summary>
[Route("api/google-calendar")]
[ServerEditionOnly]
[ApiAuth(RequireAdmin = true)]
public sealed class GoogleCalendarController(GoogleCalendarService google, ILogger<GoogleCalendarController> logger) : ApiControllerBase
{
    private const string SettingsPage = "/app/settings/google-calendar";

    private string RedirectUri => $"{Request.Scheme}://{Request.Host}{Request.PathBase}/api/google-calendar/callback";

    [HttpGet]
    public ActionResult<GoogleCalendarStatusDto> Status() => google.Status(RedirectUri);

    [HttpPut("client")]
    public Task<ActionResult<GoogleCalendarStatusDto>> SaveClient([FromBody] GoogleCalendarCredentialsRequest request) => Run(() =>
    {
        google.SaveClient(request.ClientId, request.ClientSecret);
        return Task.CompletedTask;
    });

    /// <summary>Google's sign-in page, for the browser to go to.</summary>
    [HttpPost("connect")]
    public ActionResult<GoogleAuthUrlDto> Connect()
    {
        try
        {
            return new GoogleAuthUrlDto(google.AuthorizationUrl(RedirectUri));
        }
        catch (EventException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }

    /// <summary>Google sends the administrator's browser back here. Only a sign-in this server started counts, and only for a
    /// signed-in administrator.</summary>
    [HttpGet("callback")]
    public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, [FromQuery] string? error)
    {
        if (!string.IsNullOrEmpty(error))
            logger.LogWarning("Google Calendar sign-in returned an error");
        var ok = string.IsNullOrEmpty(error) && await google.FinishSignInAsync(code, state, HttpContext.RequestAborted);
        return Redirect($"{SettingsPage}?google={(ok ? "connected" : "failed")}");
    }

    [HttpPost("disconnect")]
    public Task<ActionResult<GoogleCalendarStatusDto>> Disconnect() => Run(() => google.DisconnectAsync(HttpContext.RequestAborted));

    [HttpGet("calendars")]
    public async Task<ActionResult<IReadOnlyList<GoogleCalendarDto>>> Calendars()
    {
        try
        {
            return Ok(await google.CalendarsAsync(HttpContext.RequestAborted));
        }
        catch (EventException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }

    [HttpPut("calendar")]
    public Task<ActionResult<GoogleCalendarStatusDto>> Pick([FromBody] GoogleCalendarPickRequest request) =>
        Run(() => google.PickCalendarAsync(request.CalendarId, HttpContext.RequestAborted));

    private async Task<ActionResult<GoogleCalendarStatusDto>> Run(Func<Task> action)
    {
        try
        {
            await action();
            return google.Status(RedirectUri);
        }
        catch (EventException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.Code });
        }
    }
}
