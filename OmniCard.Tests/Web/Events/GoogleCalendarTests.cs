using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sites;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Events;

namespace OmniCard.Tests.Web.Events;

/// <summary>The one-way Google Calendar sync against a pretend Google: signing in, what is written and removed, and what
/// happens while Google refuses or is away.</summary>
public sealed class GoogleCalendarTests : IDisposable
{
    private const string Callback = "https://shop.example/api/google-calendar/callback";
    private readonly EventFixture _f = new();
    private readonly InMemoryCredentialStore _credentials = new();
    private readonly FakeGoogle _google = new();
    private readonly GoogleCalendarService _sync;

    public GoogleCalendarTests() =>
        _sync = new GoogleCalendarService(_f.Db, _f.Data, _credentials, _google, NullLogger<GoogleCalendarService>.Instance, _f.Clock);

    public void Dispose() => _f.Dispose();

    private async Task Connect(string calendar = "shop@group")
    {
        _sync.SaveClient("client-1", "secret-1");
        Assert.True(await _sync.FinishSignInAsync("good-code", State()));
        await _sync.PickCalendarAsync(calendar);
    }

    private string State() => HttpUtility.ParseQueryString(new Uri(_sync.AuthorizationUrl(Callback)).Query)["state"]!;

    private (bool Pending, string? Error, string? Copy) Row(int id)
    {
        using var ctx = _f.Db.CreateDbContext();
        var e = ctx.StoreEvents.Single(x => x.Id == id);
        return (e.SyncPending, e.SyncError, e.GoogleCalendarEventId);
    }

    [Fact]
    public async Task SigningIn_KeepsTheSecretsOutOfTheSettingsAndTheStatus()
    {
        Assert.Equal("no-client", Assert.Throws<EventException>(() => _sync.AuthorizationUrl(Callback)).Code);
        _sync.SaveClient("client-1", "secret-1");
        var url = new Uri(_sync.AuthorizationUrl(Callback));
        var query = HttpUtility.ParseQueryString(url.Query);
        Assert.Equal(("accounts.google.com", "client-1", Callback, "offline"), (url.Host, query["client_id"], query["redirect_uri"], query["access_type"]));

        // Only a sign-in started here, once.
        Assert.False(await _sync.FinishSignInAsync("good-code", "made-up"));
        Assert.False(await _sync.FinishSignInAsync("bad-code", State()));
        Assert.True(await _sync.FinishSignInAsync("good-code", query["state"]));
        Assert.False(await _sync.FinishSignInAsync("good-code", query["state"]));
        var stale = State();
        _f.Clock.Advance(1);
        Assert.False(await _sync.FinishSignInAsync("good-code", stale));

        Assert.False(_sync.Connected); // no calendar yet
        Assert.Equal(["shop@group", "other@group"], (await _sync.CalendarsAsync()).Select(c => c.Id));
        Assert.Equal("no-calendar", (await Assert.ThrowsAsync<EventException>(() => _sync.PickCalendarAsync("someone-elses"))).Code);
        await _sync.PickCalendarAsync("shop@group");
        Assert.True(_sync.Connected);
        var status = _sync.Status(Callback);
        Assert.Equal((true, true, "The Shop"), (status.HasClientSecret, status.Connected, status.CalendarName));
        foreach (var text in new[] { JsonSerializer.Serialize(status), File.ReadAllText(Path.Combine(_f.Data.DataDirectory, "google-calendar.json")) })
        {
            Assert.DoesNotContain("secret-1", text);
            Assert.DoesNotContain("refresh-1", text);
        }

        // Another client signs the old one out.
        _sync.SaveClient("client-1", null);
        Assert.True(_sync.Connected);
        Assert.Throws<EventException>(() => _sync.SaveClient("client-2", null));
        _sync.SaveClient("client-2", "secret-2");
        Assert.False(_sync.Connected);
    }

    [Fact]
    public async Task PublishedEvents_AreWritten_FollowChanges_AndGoWhenCancelled()
    {
        var id = _f.Event(slots: 8, fee: 5m);
        var draft = _f.Events.Create(_f.Request() with { Publish = false }, SiteAccess.Unrestricted, EventFixture.Boss).Single();
        var off = _f.Events.Create(_f.Request() with { SyncToGoogle = false }, SiteAccess.Unrestricted, EventFixture.Boss).Single();
        Assert.Equal(0, await _sync.SyncAsync()); // not connected
        await Connect();
        await _sync.SyncAsync();
        var copy = Assert.Single(_google.Calendars["shop@group"]);
        Assert.Equal((false, null, copy.Key), Row(id));
        Assert.Equal(("Friday Night", "2026-06-03T12:00:00"), ((string)copy.Value["summary"]!, DateTimeOffset.Parse((string)copy.Value["start"]!["dateTime"]!).UtcDateTime.ToString("s")));
        Assert.Contains("Entry fee: $5.00 · 8 seats", (string)copy.Value["description"]!);
        Assert.Equal(("Synced", "Off", "Off"), (_f.Get(id).Event.SyncState, _f.Get(draft).Event.SyncState, _f.Get(off).Event.SyncState));

        // Nothing changed: nothing is sent. A sign-up isn't a change either.
        var calls = _google.Calls.Count;
        await _f.SignUp(id, _f.Customer("Ann"));
        await _sync.SyncAsync();
        Assert.Equal(calls, _google.Calls.Count);

        _f.Events.Update(id, _f.Request(slots: 8, fee: 5m) with { Title = "Modern" }, false, SiteAccess.Unrestricted);
        Assert.Equal("Pending", _f.Get(id).Event.SyncState);
        await _sync.SyncAsync();
        Assert.Equal("Modern", (string)Assert.Single(_google.Calendars["shop@group"]).Value["summary"]!);

        _f.Status(id, "Cancelled");
        await _sync.SyncAsync();
        Assert.Empty(_google.Calendars["shop@group"]);
        Assert.Equal((false, null, null), Row(id));
    }

    [Fact]
    public async Task ACopyDeletedInGoogle_IsMadeAgain_AndAHalfFinishedSyncMakesNoSecondOne()
    {
        var id = _f.Event();
        await Connect();
        _google.AfterInsert = () => throw new HttpRequestException("cut off");
        await _sync.SyncAsync();
        Assert.Equal((true, "it can't be reached."), (Row(id).Pending, Row(id).Error));
        Assert.Single(_google.Calendars["shop@group"]);
        _google.AfterInsert = null;
        await _sync.SyncAsync();
        Assert.Equal((false, null, Assert.Single(_google.Calendars["shop@group"]).Key), Row(id));

        _google.Calendars["shop@group"].Clear();
        _f.Events.Update(id, _f.Request() with { Title = "Again" }, false, SiteAccess.Unrestricted);
        await _sync.SyncAsync();
        Assert.Equal("Again", (string)Assert.Single(_google.Calendars["shop@group"]).Value["summary"]!);
    }

    [Fact]
    public async Task ARefusedEvent_KeepsItsError_TellsStaffOnce_AndTheOthersGoOn()
    {
        var bad = _f.Event();
        _f.Events.Update(bad, _f.Request() with { Title = "Refuse me" }, false, SiteAccess.Unrestricted);
        var good = _f.Event(inHours: 72);
        await Connect();
        Assert.Equal(1, await _sync.SyncAsync());
        Assert.Equal("Quota exceeded", Row(bad).Error);
        Assert.Null(Row(good).Error);
        Assert.Equal(("Failed", "Quota exceeded"), (_f.Get(bad).Event.SyncState, _f.Get(bad).Event.SyncError));
        await _sync.SyncAsync();
        using (var ctx = _f.Db.CreateDbContext())
            Assert.Equal(NotificationKinds.EventSyncFailed, Assert.Single(ctx.Notifications).Kind);

        // The event itself works on all the while, and Retry sends it again.
        Assert.Equal("Registered", (await _f.SignUp(bad, _f.Customer("Ann"))).MyStatus);
        _google.Refuse = null;
        _f.Events.RetrySync(bad, SiteAccess.Unrestricted);
        Assert.Equal(1, await _sync.SyncAsync());
        Assert.Equal("Synced", _f.Get(bad).Event.SyncState);
    }

    [Fact]
    public async Task ARevokedSignIn_AsksToConnectAgain_ThenCatchesUp()
    {
        await Connect();
        var id = _f.Event();
        _google.Revoked = true;
        _f.Clock.Advance(0); // the access token below is refused as well
        await _sync.SyncAsync();
        var status = _sync.Status(Callback);
        Assert.Equal((true, 1), (status.NeedsReconnect, status.Failed));
        Assert.False(_sync.Connected);

        _google.Revoked = false;
        Assert.True(await _sync.FinishSignInAsync("good-code", State()));
        await _sync.SyncAsync();
        Assert.Equal((false, null), (Row(id).Pending, Row(id).Error));
        Assert.False(_sync.Status(Callback).NeedsReconnect);
    }

    [Fact]
    public async Task AnotherCalendar_TakesTheEventsOver_AndDisconnectingLeavesThem()
    {
        var id = _f.Event();
        await Connect();
        await _sync.SyncAsync();
        await _sync.PickCalendarAsync("other@group");
        await _sync.SyncAsync();
        Assert.Empty(_google.Calendars["shop@group"]);
        Assert.Equal(Row(id).Copy, Assert.Single(_google.Calendars["other@group"]).Key);

        await _sync.DisconnectAsync();
        Assert.False(_sync.Connected);
        Assert.Contains(_google.Calls, c => c.Contains("/revoke"));
        Assert.Single(_google.Calendars["other@group"]);
    }

    /// <summary>The few Google endpoints the sync uses.</summary>
    private sealed class FakeGoogle : HttpMessageHandler, IHttpMessageHandlerFactory
    {
        public Dictionary<string, Dictionary<string, JsonObject>> Calendars { get; } = new() { ["shop@group"] = [], ["other@group"] = [] };
        public List<string> Calls { get; } = [];
        public string? Refuse { get; set; } = "Refuse me";
        public bool Revoked { get; set; }
        public Action? AfterInsert { get; set; }

        // The Google client disposes what it is given; the app's real factory hands out wrappers.
        public HttpMessageHandler CreateHandler(string name) => new Wrapper(this);
        private sealed class Wrapper(FakeGoogle google) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => google.Answer(request, ct);
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Answer(request, ct);

        private async Task<HttpResponseMessage> Answer(HttpRequestMessage request, CancellationToken ct)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            Calls.Add($"{request.Method} {path}");
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            if (path.EndsWith("/revoke")) return Json(HttpStatusCode.OK, "{}");
            if (path.EndsWith("/token"))
                return body.Contains("bad-code") || Revoked
                    ? Json(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""")
                    : Json(HttpStatusCode.OK, """{"access_token":"access-1","refresh_token":"refresh-1","expires_in":3600,"token_type":"Bearer"}""");
            if (Revoked || request.Headers.Authorization?.Parameter != "access-1") return Error(HttpStatusCode.Unauthorized, "Invalid Credentials");
            if (path.EndsWith("/users/me/calendarList"))
                return Json(HttpStatusCode.OK, """{"items":[{"id":"other@group","summary":"Other"},{"id":"shop@group","summary":"The Shop","primary":true}]}""");

            var parts = path.Split("/calendars/")[1].Split("/events");
            var calendar = Calendars[parts[0]];
            var id = parts[1].TrimStart('/');
            var ev = body.Length > 0 ? JsonNode.Parse(body)!.AsObject() : null;
            if (ev is not null && Refuse is not null && (string?)ev["summary"] == Refuse) return Error(HttpStatusCode.Forbidden, "Quota exceeded");
            switch (request.Method.Method)
            {
                case "POST":
                    if (!calendar.TryAdd((string)ev!["id"]!, ev)) return Error(HttpStatusCode.Conflict, "duplicate");
                    AfterInsert?.Invoke();
                    break;
                case "PUT":
                    if (!calendar.ContainsKey(id)) return Error(HttpStatusCode.NotFound, "Not Found");
                    calendar[id] = ev!;
                    break;
                case "DELETE":
                    return calendar.Remove(id) ? new HttpResponseMessage(HttpStatusCode.NoContent) : Error(HttpStatusCode.Gone, "deleted");
            }
            return Json(HttpStatusCode.OK, ev!.ToJsonString());
        }

        private static HttpResponseMessage Error(HttpStatusCode code, string message) =>
            Json(code, $$$"""{"error":{"code":{{{(int)code}}},"message":"{{{message}}}","errors":[{"message":"{{{message}}}"}]}}""");

        private static HttpResponseMessage Json(HttpStatusCode code, string json) =>
            new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
