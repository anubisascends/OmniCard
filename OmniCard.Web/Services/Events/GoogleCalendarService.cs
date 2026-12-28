using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Http;
using Google.Apis.Services;
using Google.Apis.Util.Store;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Events;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Security;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.Events;

/// <summary>
/// One-way sync of store events to a Google Calendar: published events are written there and follow every change;
/// cancelled, unpublished and switched-off ones are removed. Nothing is ever read back.
/// <para>An event that changed carries <see cref="StoreEvent.SyncPending"/>, written with the change itself, so events work
/// the same while Google is away: <see cref="GoogleCalendarSyncWorker"/> catches up. Each copy's id is made here and saved
/// before it is sent, so a sync cut off halfway never makes a second copy.</para>
/// <para>The client secret and the tokens are kept with eBay's in the encrypted <see cref="ICredentialStore"/>, never in the
/// database (SQL reports could read them there); the rest is in <c>google-calendar.json</c>.</para>
/// </summary>
public sealed class GoogleCalendarService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IDataPathService dataPath,
    ICredentialStore credentials,
    IHttpMessageHandlerFactory handlers,
    ILogger<GoogleCalendarService> logger,
    TimeProvider? clock = null) : IEventCalendar
{
    public const string HttpClientName = "GoogleCalendar";
    private const string SecretKey = "OmniCard.Google.ClientSecret";
    private const string TokenKey = "OmniCard.Google.Token";
    private const string User = "store";
    private const string ReconnectMessage = "Google no longer accepts the sign-in. Connect Google Calendar again.";
    private static readonly string[] Scopes = [CalendarService.Scope.CalendarEvents, CalendarService.Scope.CalendarReadonly];
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(15);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private sealed class Settings
    {
        public string? ClientId { get; set; }
        public string? CalendarId { get; set; }
        public string? CalendarName { get; set; }
        public bool NeedsReconnect { get; set; }
    }

    private readonly string _path = Path.Combine(dataPath.DataDirectory, "google-calendar.json");
    private readonly object _lock = new();
    private readonly ConcurrentDictionary<string, (string RedirectUri, DateTime Expires)> _states = new();
    private readonly SemaphoreSlim _syncing = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, 1);
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ── Connecting ───────────────────────────────────────────────────────────────────────────────────

    public bool Connected => credentials.Exists(TokenKey) && Read() is { CalendarId: not null, NeedsReconnect: false };

    public GoogleCalendarStatusDto Status(string redirectUri)
    {
        var s = Read();
        using var ctx = dbFactory.CreateDbContext();
        return new GoogleCalendarStatusDto(s.ClientId, credentials.Exists(SecretKey), credentials.Exists(TokenKey), s.CalendarId, s.CalendarName, redirectUri)
        {
            NeedsReconnect = s.NeedsReconnect,
            Pending = ctx.StoreEvents.Count(e => e.SyncPending && e.SyncError == null),
            Failed = ctx.StoreEvents.Count(e => e.SyncError != null),
        };
    }

    /// <summary>Saves the OAuth client. A null secret keeps the one saved. Another client id signs the old one out.</summary>
    public void SaveClient(string? clientId, string? secret)
    {
        clientId = clientId?.Trim();
        secret = secret?.Trim();
        if (string.IsNullOrEmpty(clientId) || clientId.Length > 300 || secret?.Length > 300)
            throw new EventException(400, "bad-client", "Paste the client ID and client secret from Google Cloud.");
        var s = Read();
        var changed = s.ClientId != clientId;
        if (string.IsNullOrEmpty(secret) && (changed || !credentials.Exists(SecretKey)))
            throw new EventException(400, "no-secret", "Paste the client secret that goes with this client ID.");
        if (changed)
        {
            credentials.Delete(TokenKey);
            s = new Settings { ClientId = clientId };
        }
        if (!string.IsNullOrEmpty(secret)) credentials.Set(SecretKey, secret);
        Write(s);
    }

    /// <summary>Google's sign-in page for an administrator starting the connection from <paramref name="redirectUri"/>.</summary>
    public string AuthorizationUrl(string redirectUri)
    {
        using var flow = Flow();
        foreach (var (old, value) in _states)
            if (value.Expires <= Now) _states.TryRemove(old, out _);
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        _states[state] = (redirectUri, Now + StateLifetime);
        var request = flow.CreateAuthorizationCodeRequest(redirectUri);
        request.State = state;
        return request.Build().AbsoluteUri;
    }

    /// <summary>Google sent the administrator back with a code: false unless this server started that sign-in and Google
    /// takes the code.</summary>
    public async Task<bool> FinishSignInAsync(string? code, string? state, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(code) || state is null || !_states.TryRemove(state, out var started) || started.Expires <= Now)
            return false;
        try
        {
            using var flow = Flow();
            var token = await flow.ExchangeCodeForTokenAsync(User, code, started.RedirectUri, ct);
            if (string.IsNullOrEmpty(token.RefreshToken))
            {
                logger.LogWarning("Google Calendar sign-in gave no refresh token");
                credentials.Delete(TokenKey);
                return false;
            }
            var s = Read();
            s.NeedsReconnect = false;
            Write(s);
            // Whatever couldn't be written while signed out goes now.
            if (s.CalendarId is not null) MarkForSync();
            Wake();
            return true;
        }
        catch (Exception ex) when (ex is TokenResponseException or HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Google Calendar sign-in failed");
            return false;
        }
    }

    /// <summary>Forgets the sign-in (and tells Google). Events already in the calendar stay there.</summary>
    public async Task DisconnectAsync(CancellationToken ct = default)
    {
        if (Token() is { } token)
        {
            try
            {
                using var flow = Flow();
                await flow.RevokeTokenAsync(User, token.RefreshToken ?? token.AccessToken, ct);
            }
            catch (Exception ex) when (ex is TokenResponseException or GoogleApiException or HttpRequestException or TaskCanceledException or EventException)
            {
                logger.LogInformation(ex, "Google Calendar's sign-in couldn't be revoked; it is forgotten here");
            }
        }
        credentials.Delete(TokenKey);
        var s = Read();
        s.CalendarId = s.CalendarName = null;
        s.NeedsReconnect = false;
        Write(s);
    }

    /// <summary>The calendars the account can write to.</summary>
    public Task<IReadOnlyList<GoogleCalendarDto>> CalendarsAsync(CancellationToken ct = default) => Ask(async service =>
    {
        var found = new List<GoogleCalendarDto>();
        string? page = null;
        do
        {
            var request = service.CalendarList.List();
            request.MinAccessRole = CalendarListResource.ListRequest.MinAccessRoleEnum.Writer;
            request.PageToken = page;
            var list = await request.ExecuteAsync(ct);
            found.AddRange((list.Items ?? []).Select(c => new GoogleCalendarDto(c.Id, c.SummaryOverride ?? c.Summary ?? c.Id, c.Primary == true)));
            page = list.NextPageToken;
        } while (page is not null && found.Count < 1000);
        return (IReadOnlyList<GoogleCalendarDto>)found.OrderByDescending(c => c.Primary).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    });

    /// <summary>Picks the calendar events go to. Upcoming events already in another one move over.</summary>
    public async Task PickCalendarAsync(string calendarId, CancellationToken ct = default)
    {
        var picked = (await CalendarsAsync(ct)).FirstOrDefault(c => c.Id == calendarId)
                     ?? throw new EventException(404, "no-calendar", "That calendar isn't in this Google account, or it can't be written to.");
        var s = Read();
        s.CalendarId = picked.Id;
        s.CalendarName = picked.Name;
        Write(s);
        MarkForSync();
        Wake();
    }

    private void MarkForSync()
    {
        using var ctx = dbFactory.CreateDbContext();
        var now = Now;
        ctx.StoreEvents.Where(e => e.EndsAt > now && (e.SyncToGoogle || e.GoogleCalendarEventId != null) || e.SyncError != null)
            .ExecuteUpdate(u => u.SetProperty(e => e.SyncPending, true).SetProperty(e => e.SyncError, (string?)null));
    }

    private async Task<T> Ask<T>(Func<CalendarService, Task<T>> ask)
    {
        try
        {
            using var service = Service() ?? throw new EventException(409, "not-connected", "Connect Google Calendar first.");
            return await ask(service);
        }
        catch (Exception ex) when (SignedOut(ex))
        {
            NeedsReconnect();
            throw new EventException(409, "reconnect", ReconnectMessage);
        }
        catch (Exception ex) when (ex is GoogleApiException or HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Google Calendar didn't answer");
            throw new EventException(502, "google", $"Google Calendar didn't answer: {Describe(ex)}");
        }
    }

    // ── Syncing ──────────────────────────────────────────────────────────────────────────────────────

    public void Wake()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { } // already awake
    }

    internal Task<bool> WaitAsync(TimeSpan most, CancellationToken ct) => _wake.WaitAsync(most, ct);

    /// <summary>Brings the calendar in line with every event waiting for it. An event Google refuses keeps its error and is
    /// tried again on the next round; the others go on. Returns how many were synced.</summary>
    public async Task<int> SyncAsync(CancellationToken ct = default)
    {
        if (!Connected) return 0;
        await _syncing.WaitAsync(ct);
        try
        {
            using var service = Service();
            if (service is null || Read().CalendarId is not string calendarId) return 0;
            List<int> due;
            using (var ctx = dbFactory.CreateDbContext())
                due = ctx.StoreEvents.Where(e => e.SyncPending).OrderBy(e => e.StartsAt).Select(e => e.Id).ToList();
            var synced = 0;
            foreach (var id in due)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    await SyncOne(service, calendarId, id, ct);
                    synced++;
                }
                catch (Exception ex) when (SignedOut(ex))
                {
                    logger.LogWarning(ex, "Google Calendar no longer accepts the sign-in");
                    NeedsReconnect();
                    Failed(id, ReconnectMessage, everyPending: true);
                    break;
                }
                catch (Exception ex) when (ex is GoogleApiException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Event {EventId} couldn't be written to Google Calendar", id);
                    Failed(id, Describe(ex), everyPending: false);
                    // Google is away: the rest would only wait for the same time-out.
                    if (ex is HttpRequestException or TaskCanceledException) break;
                }
            }
            return synced;
        }
        finally
        {
            _syncing.Release();
        }
    }

    private async Task SyncOne(CalendarService service, string calendarId, int id, CancellationToken ct)
    {
        StoreEvent? ev;
        string site;
        using (var ctx = dbFactory.CreateDbContext())
        {
            ev = ctx.StoreEvents.AsNoTracking().FirstOrDefault(e => e.Id == id);
            if (ev is null) return;
            site = ctx.Sites.AsNoTracking().Where(s => s.Id == ev.SiteId).Select(s => s.Name).FirstOrDefault() ?? "";
        }
        var wanted = ev.SyncToGoogle && ev.Status is (StoreEventStatus.Published or StoreEventStatus.InProgress or StoreEventStatus.Completed);

        // Gone from there, or moving to another calendar: take the old copy away.
        if (ev.GoogleCalendarEventId is string old && (!wanted || ev.GoogleCalendarId != calendarId))
        {
            await DeleteAsync(service, ev.GoogleCalendarId ?? calendarId, old, moving: wanted, ct);
            SaveCopy(id, null, null);
            ev.GoogleCalendarEventId = null;
        }
        if (wanted)
        {
            var fresh = ev.GoogleCalendarEventId is null || ev.LastSyncedAt is null;
            var copyId = ev.GoogleCalendarEventId ?? NewCopy(id, calendarId);
            var body = Body(ev, site);
            // A new copy is inserted; if a sync cut off earlier had already done so, it is updated.
            if (!fresh || !await InsertAsync(service, calendarId, copyId, body, ct))
                if (!await UpdateAsync(service, calendarId, copyId, body, ct))
                    await InsertAsync(service, calendarId, NewCopy(id, calendarId), body, ct); // someone deleted it for good
        }
        Done(id, ev.Revision);
    }

    private static Event Body(StoreEvent ev, string site)
    {
        var text = new List<string>();
        if (ev.Game is { } game) text.Add(game.DisplayName());
        text.Add(ev.EntryFee > 0m ? $"Entry fee: ${ev.EntryFee:0.00}" : "Free entry");
        if (ev.MaxSlots is int max) text.Add($"{max} seats");
        var about = string.Join(" · ", text);
        return new Event
        {
            Summary = ev.Title,
            Location = site,
            Description = ev.Description is null ? about : $"{about}\n\n{ev.Description}",
            Start = At(ev.StartsAt),
            End = At(ev.EndsAt),
            Status = "confirmed", // also brings back a copy deleted by hand
        };

        EventDateTime At(DateTime utc) => new()
        {
            DateTimeDateTimeOffset = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), TimeZone = ev.TimeZoneId,
        };
    }

    /// <summary>False when the id is taken already.</summary>
    private static async Task<bool> InsertAsync(CalendarService service, string calendarId, string copyId, Event body, CancellationToken ct)
    {
        body.Id = copyId;
        try
        {
            await service.Events.Insert(body, calendarId).ExecuteAsync(ct);
            return true;
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }
    }

    /// <summary>False when it isn't there.</summary>
    private static async Task<bool> UpdateAsync(CalendarService service, string calendarId, string copyId, Event body, CancellationToken ct)
    {
        body.Id = copyId;
        try
        {
            await service.Events.Update(body, calendarId, copyId).ExecuteAsync(ct);
            return true;
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return false;
        }
    }

    /// <param name="moving">The old calendar may be out of reach now (another account): then its copy stays behind.</param>
    private static async Task DeleteAsync(CalendarService service, string calendarId, string copyId, bool moving, CancellationToken ct)
    {
        try
        {
            await service.Events.Delete(calendarId, copyId).ExecuteAsync(ct);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
                                            || (moving && ex.HttpStatusCode == HttpStatusCode.Forbidden))
        {
            // Already gone.
        }
    }

    // The writes below touch only the sync's own columns, whatever staff change meanwhile.

    private string NewCopy(int id, string calendarId)
    {
        var copyId = Guid.NewGuid().ToString("n"); // Google takes 5–1024 of a–v and 0–9
        SaveCopy(id, copyId, calendarId);
        return copyId;
    }

    private void SaveCopy(int id, string? copyId, string? calendarId)
    {
        using var ctx = dbFactory.CreateDbContext();
        ctx.StoreEvents.Where(e => e.Id == id).ExecuteUpdate(u => u.SetProperty(e => e.GoogleCalendarEventId, copyId)
            .SetProperty(e => e.GoogleCalendarId, calendarId).SetProperty(e => e.LastSyncedAt, (DateTime?)null));
    }

    private void Done(int id, int revision)
    {
        using var ctx = dbFactory.CreateDbContext();
        var now = Now;
        ctx.StoreEvents.Where(e => e.Id == id).ExecuteUpdate(u => u.SetProperty(e => e.LastSyncedAt, now).SetProperty(e => e.SyncError, (string?)null)
            // Changed while it was being sent: it goes again.
            .SetProperty(e => e.SyncPending, e => e.Revision != revision));
    }

    private void Failed(int id, string error, bool everyPending)
    {
        if (error.Length > StoreEvent.MaxSyncErrorLength) error = error[..StoreEvent.MaxSyncErrorLength];
        using var ctx = dbFactory.CreateDbContext();
        var ev = ctx.StoreEvents.AsNoTracking().FirstOrDefault(e => e.Id == id);
        ctx.StoreEvents.Where(e => e.Id == id || (everyPending && e.SyncPending)).ExecuteUpdate(u => u.SetProperty(e => e.SyncError, error));
        if (ev is null || ev.SyncError is not null) return; // told already
        Notifier.Add(ctx, NotificationKinds.EventSyncFailed, new { title = ev.Title }, $"/events/{id}", Permissions.EventsManage, ev.SiteId, warning: true, at: Now);
        ctx.SaveChanges();
    }

    // ── Google ───────────────────────────────────────────────────────────────────────────────────────

    private static bool SignedOut(Exception ex) => ex is TokenResponseException { Error.Error: "invalid_grant" or "unauthorized_client" or "invalid_client" }
        or GoogleApiException { HttpStatusCode: HttpStatusCode.Unauthorized };

    private static string Describe(Exception ex) => ex switch
    {
        GoogleApiException { Error.Message: { Length: > 0 } message } => message,
        GoogleApiException api => $"HTTP {(int)api.HttpStatusCode}",
        TaskCanceledException => "it took too long.",
        _ => "it can't be reached.",
    };

    private void NeedsReconnect()
    {
        var s = Read();
        s.NeedsReconnect = true;
        Write(s);
    }

    private GoogleAuthorizationCodeFlow Flow()
    {
        if (Read().ClientId is not string clientId || credentials.Get(SecretKey) is not string secret)
            throw new EventException(409, "no-client", "Save the Google client ID and secret first.");
        return new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets { ClientId = clientId, ClientSecret = secret },
            Scopes = Scopes,
            Prompt = "consent", // without it a second sign-in gives no refresh token
            DataStore = new TokenStore(credentials),
            HttpClientFactory = new Clients(handlers),
            DefaultExponentialBackOffPolicy = ExponentialBackOffPolicy.None,
        });
    }

    private TokenResponse? Token() =>
        credentials.Get(TokenKey) is string json ? JsonSerializer.Deserialize<TokenResponse>(json, TokenStore.Json) : null;

    /// <summary>The Calendar API, signed in; the access token renews itself. Null when not connected.</summary>
    private CalendarService? Service()
    {
        if (Token() is not { } token || Read().ClientId is null || !credentials.Exists(SecretKey)) return null;
        var service = new CalendarService(new BaseClientService.Initializer
        {
            HttpClientInitializer = new UserCredential(Flow(), User, token),
            HttpClientFactory = new Clients(handlers),
            ApplicationName = "OmniCard",
            GZipEnabled = false, // the shared handlers don't unzip
            DefaultExponentialBackOffPolicy = ExponentialBackOffPolicy.None, // the worker tries again
        });
        service.HttpClient.Timeout = TimeSpan.FromSeconds(30);
        return service;
    }

    private Settings Read()
    {
        lock (_lock)
        {
            try
            {
                return File.Exists(_path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(_path), Json) ?? new() : new();
            }
            catch (JsonException)
            {
                return new();
            }
        }
    }

    private void Write(Settings settings)
    {
        lock (_lock)
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, Json));
    }

    /// <summary>Google's HTTP clients over the app's own handlers (which tests and the browser suite redirect).</summary>
    private sealed class Clients(IHttpMessageHandlerFactory handlers) : HttpClientFactory
    {
        protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => handlers.CreateHandler(HttpClientName);
    }

    /// <summary>Keeps Google's tokens in the app's encrypted credential store.</summary>
    private sealed class TokenStore(ICredentialStore credentials) : IDataStore
    {
        /// <summary>By property name, not Google's own (snake_case) wire names: only this class reads it.</summary>
        public static readonly JsonSerializerOptions Json = new();

        public Task StoreAsync<T>(string key, T value)
        {
            credentials.Set(TokenKey, JsonSerializer.Serialize(value, Json));
            return Task.CompletedTask;
        }

        public Task DeleteAsync<T>(string key)
        {
            credentials.Delete(TokenKey);
            return Task.CompletedTask;
        }

        public Task<T> GetAsync<T>(string key) =>
            Task.FromResult(credentials.Get(TokenKey) is string json ? JsonSerializer.Deserialize<T>(json, Json)! : default!);

        public Task ClearAsync() => DeleteAsync<TokenResponse>(User);
    }
}

/// <summary>Syncs when an event changed, and every few minutes tries again what failed.</summary>
public sealed class GoogleCalendarSyncWorker(GoogleCalendarService google, OmniCard.Web.Data.AppEdition edition,
    ILogger<GoogleCalendarSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (edition.IsPersonal) return;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await google.WaitAsync(Retry, stoppingToken);
                try
                {
                    await google.SyncAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Google Calendar sync failed");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
