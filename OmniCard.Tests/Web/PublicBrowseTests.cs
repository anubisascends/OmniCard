using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Web.Events;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Events;
using OmniCard.Web.Services.Kiosk;
using OmniCard.Web.Services.PublicBrowse;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>The public browsing page's API over HTTP, through the same guard and controllers as the real app: the
/// kiosk's locations and nothing else, signed out, read-only, bounded, rate limited, and silent about everything private.</summary>
public sealed class PublicBrowseTests : IAsyncLifetime
{
    private const string Cards = "/api/public/browse/cards?game=Mtg";

    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly string _dir = Directory.CreateTempSubdirectory("omnicard-browse-").FullName;
    private readonly Settings _settings = new();
    private readonly Clock _clock = new();
    private readonly LogLines _log = new();
    private DbContextOptions<OmniCardDbContext> _opts = null!;
    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private int _shop;

    public async Task InitializeAsync()
    {
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        _shop = SeedContainer("Bin code Z9");
        _settings.Value = new KioskSettings { PublicBrowsing = true, LocationIds = [_shop], PublicTitle = "Card Shop" };
        (_app, _http) = await StartAsync();
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
        _conn.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private async Task<(WebApplication App, HttpClient Http)> StartAsync(params string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(_log);
        builder.Services.AddControllers().AddApplicationPart(typeof(PublicBrowseController).Assembly);
        builder.Services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        builder.Services.AddAuthentication(AppAuthGate.Scheme).AddCookie(AppAuthGate.Scheme).AddCookie(KioskAuth.Scheme, KioskAuth.Configure);
        builder.Services.AddSingleton<TimeProvider>(_clock);
        builder.Services.AddSingleton<IKioskSettingsService>(_settings);
        builder.Services.AddSingleton<IKioskCardEnricher, Enricher>();
        builder.Services.AddSingleton<IDbContextFactory<OmniCardDbContext>>(new Factory(_opts));
        builder.Services.AddSingleton<KioskService>();
        builder.Services.AddSingleton(Mock.Of<IDataPathService>(p => p.DataDirectory == _dir));
        builder.Services.AddSingleton<SellableStockService>().AddSingleton<CounterSettingsService>();
        builder.Services.AddStoreEvents();
        builder.Services.AddPublicBrowse();
        var app = builder.Build();
        app.UsePublicBrowse();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return (app, app.GetTestClient());
    }

    // ── What is on show ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ShowsExactlyTheKiosksCards()
    {
        SeedLot(SeedProduct("Sol Ring"), _shop, 2);
        SeedLot(SeedProduct("Secret Card"), SeedContainer("Back room"), 5);
        var missing = SeedLot(SeedProduct("Missing Card"), _shop);
        Change(missing, l => l.IsMissing = true);

        var page = await Get(Cards);
        var card = Assert.Single(page.Items);
        Assert.Equal(("Sol Ring", 2, 5m), (card.Name, card.AvailableQuantity, card.DisplayPrice));

        var kiosk = _app.Services.GetRequiredService<KioskService>();
        var onKiosk = kiosk.Search(kiosk.Enroll("Front", "admin").Id, CardGame.Mtg, null, null, 0, 50);
        Assert.Equal(onKiosk.Items.Select(c => (c.Key, c.Available)), page.Items.Select(c => (c.Id, c.AvailableQuantity)));
    }

    [Fact]
    public async Task CopiesHeldOrListedElsewhere_AreNotOffered()
    {
        var product = SeedProduct("Sol Ring");
        SeedLot(product, _shop, 2);
        var listed = SeedLot(product, _shop, condition: "LP");
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing { LotId = listed, Channel = SalesChannel.Ebay, Status = ListingStatus.Listed, Quantity = 1 });
            ctx.SaveChanges();
        }
        var kiosk = _app.Services.GetRequiredService<KioskService>();
        var device = kiosk.Enroll("Front", "admin").Id;
        kiosk.StartSession(device, "Ada");
        kiosk.AddHold(device, kiosk.Search(device, CardGame.Mtg, null, null, 0, 50).Items.Single().Key, 1);

        var card = Assert.Single((await Get(Cards)).Items);
        Assert.Equal(("NM", 1), (card.Condition, card.AvailableQuantity));
    }

    [Fact]
    public async Task LocationChanges_ApplyAtOnce_AndSoldCopiesWithinTheSnapshotsLifetime()
    {
        var lot = SeedLot(SeedProduct("Sol Ring"), _shop);
        Assert.Equal(1, (await Get(Cards)).Total);

        Change(lot, l => l.Quantity = 0);
        Assert.Equal(1, (await Get(Cards)).Total);
        _clock.Advance(PublicBrowseService.SnapshotLifetime);
        Assert.Equal(0, (await Get(Cards)).Total);

        SeedLot(SeedProduct("Lightning Bolt"), _shop);
        _settings.Value.LocationIds = [];
        Assert.Equal(0, (await Get(Cards)).Total);
        _settings.Value.LocationIds = [_shop];
        Assert.Equal(1, (await Get(Cards)).Total);
    }

    [Fact]
    public async Task SearchFiltersSortAndPages()
    {
        SeedLot(SeedProduct("Alpha", set: "Dominaria", rarity: "rare", price: "3"), _shop);
        SeedLot(SeedProduct("Beta", set: "Dominaria", rarity: "common", price: "1"), _shop, condition: "LP");
        SeedLot(SeedProduct("Gamma", set: "Ixalan", rarity: "rare", price: "9"), _shop);

        Assert.Equal(["Alpha", "Beta", "Gamma"], await Names(""));
        Assert.Equal(["Gamma", "Beta", "Alpha"], await Names("&sortBy=name&sortDirection=desc"));
        Assert.Equal(["Gamma", "Alpha", "Beta"], await Names("&sortBy=price&sortDirection=desc"));
        Assert.Equal(["Alpha", "Beta"], await Names("&set=Dominaria"));
        Assert.Equal(["Beta"], await Names("&condition=lp"));
        Assert.Equal(["Alpha", "Gamma"], await Names("&rarity=rare"));
        Assert.Equal(["Alpha"], await Names("&minPrice=2&maxPrice=5.50"));
        Assert.Equal(["Alpha"], await Names("&q=domin%20ALPH"));
        Assert.Equal(["Gamma"], await Names("&page=2&pageSize=2"));

        var filters = await _http.GetFromJsonAsync<BrowseFiltersDto>("/api/public/browse/filters?game=Mtg");
        Assert.Equal(["Dominaria", "Ixalan"], filters!.Sets.Select(s => s.Name));
        Assert.Equal(["NM", "LP"], filters.Conditions);
        Assert.Equal(["common", "rare"], filters.Rarities);
        Assert.Equal("Mtg", Assert.Single((await _http.GetFromJsonAsync<List<PublicGameDto>>("/api/public/browse/games"))!).Id);
    }

    [Fact]
    public async Task Slabs_AreListedApart_OnceTheyAreShown_WithoutTheirCertificate()
    {
        var product = SeedProduct("Alpha", price: "3");
        SeedLot(product, _shop);
        _opts.Slab(SeedLot(product, _shop), "87654321", "9.5", GradingCompany.Bgs);

        Assert.Empty((await Get(Cards + "&graded=true")).Items);
        Assert.False((await _http.GetFromJsonAsync<PublicBrowseInfoDto>("/api/public/browse/info"))!.ShowSlabs);

        _settings.Value.ShowSlabs = true; // applies at once, no waiting for the kept cards to expire
        Assert.True((await _http.GetFromJsonAsync<PublicBrowseInfoDto>("/api/public/browse/info"))!.ShowSlabs);
        Assert.Equal("NM", Assert.Single((await Get(Cards)).Items).Condition);
        var slab = Assert.Single((await Get(Cards + "&graded=true&condition=BGS%209.5&q=alpha%20bgs")).Items);
        Assert.Equal(("BGS 9.5", 1, (decimal?)null), (slab.Condition, slab.AvailableQuantity, slab.DisplayPrice));
        Assert.DoesNotContain("87654321", await _http.GetStringAsync(Cards + "&graded=true"));
        Assert.Empty((await Get(Cards + "&graded=true&q=87654321")).Items);

        var filters = await _http.GetFromJsonAsync<BrowseFiltersDto>("/api/public/browse/filters?game=Mtg&graded=true");
        Assert.Equal(["BGS 9.5"], filters!.Conditions);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync(Cards + "&condition=BGS%209.5")).StatusCode);
    }

    [Fact]
    public async Task HiddenPrices_CantBeWorkedOut()
    {
        SeedLot(SeedProduct("Alpha", price: "3"), _shop);
        SeedLot(SeedProduct("Gamma", price: "9"), _shop);
        _settings.Value.ShowPrices = false;

        var page = await Get(Cards + "&sortBy=price&sortDirection=desc&minPrice=5");
        Assert.Equal(["Alpha", "Gamma"], page.Items.Select(c => c.Name));
        Assert.All(page.Items, c => Assert.Null(c.DisplayPrice));
        Assert.False((await _http.GetFromJsonAsync<PublicBrowseInfoDto>("/api/public/browse/info"))!.ShowPrices);
    }

    [Fact]
    public async Task WithSeveralSites_TheStoreIsNamed_NeverTheLocation()
    {
        SeedLot(SeedProduct("Sol Ring"), _shop);
        Assert.Null(Assert.Single((await Get(Cards)).Items).PublicLocationName);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Sites.Add(new Site { Name = "Shed" });
            ctx.SaveChanges();
        }
        _clock.Advance(PublicBrowseService.SnapshotLifetime);
        var body = await _http.GetStringAsync(Cards);
        Assert.DoesNotContain("Bin code Z9", body);
        Assert.NotNull(Assert.Single((await Get(Cards)).Items).PublicLocationName);
    }

    // ── Nothing private ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CardsCarryOnlyTheAllowedFields()
    {
        var lot = SeedLot(SeedProduct("Sol Ring"), _shop);
        Change(lot, l => { l.UnitCost = 123.45m; l.Section = "Lane Q7"; });

        var body = await _http.GetStringAsync(Cards);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(
            ["availableQuantity", "collectorNumber", "condition", "displayPrice", "foilType", "game", "id", "imageUrl", "isFoil",
             "language", "name", "publicLocationName", "rarity", "setCode", "setName"],
            json.RootElement.GetProperty("items")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("123.45", body);
        Assert.DoesNotContain("Lane Q7", body);
        Assert.DoesNotContain("Bin code", body);
    }

    [Fact]
    public async Task Events_AreTheUpcomingPublishedOnes_WithNobodysNames()
    {
        var events = _app.Services.GetRequiredService<EventService>();
        var starts = _clock.GetUtcNow().UtcDateTime.AddDays(3);
        var request = new StoreEventRequest
        {
            SiteId = Site.DefaultSiteId, Title = "Draft Night", EventType = "Tournament", StartsAtLocal = starts, EndsAtLocal = starts.AddHours(3),
            MaxSlots = 4, EnableWaitlist = true, EntryFee = 15m, PrizeSupportNotes = "Staff only", Publish = true,
        };
        int Add(StoreEventRequest r) => events.Create(r, SiteAccess.Unrestricted, new EventActor(1, "boss")).Single();
        var id = Add(request);
        Add(request with { Title = "Not published", Publish = false });
        Add(request with { Title = "Over", StartsAtLocal = starts.AddDays(-9), EndsAtLocal = starts.AddDays(-8) });
        int customer;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var c = new Customer { Name = "Ann Private", Email = "ann@example.com" };
            ctx.Customers.Add(c);
            ctx.SaveChanges();
            customer = c.Id;
        }
        events.Register(id, new EventRegisterRequest(customer, "PLAYER77"), SiteAccess.Unrestricted, new EventActor(1, "boss"));

        var body = await _http.GetStringAsync("/api/public/browse/events");
        using var json = JsonDocument.Parse(body);
        var ev = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(
            ["availability", "description", "endsAt", "entryFee", "eventType", "game", "publicLocationName", "spotsLeft", "startsAt", "timeZone", "title"],
            ev.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("Draft Night", 3), (ev.GetProperty("title").GetString(), ev.GetProperty("spotsLeft").GetInt32()));
        foreach (var secret in new[] { "Ann", "example.com", "PLAYER77", "Staff only", "Not published", "Over" }) Assert.DoesNotContain(secret, body);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _http.PostAsJsonAsync("/api/public/browse/events", new { })).StatusCode);

        _app.Services.GetRequiredService<EventSettingsService>().Save(new OmniCard.Shared.Events.EventSettings { ShowOnPublicPage = false });
        Assert.Equal("[]", await _http.GetStringAsync("/api/public/browse/events"));
    }

    [Theory]
    [InlineData("/card-images/Mtg/0a1b.jpg", true)]
    [InlineData("https://cards.example/x.png", true)]
    [InlineData("/scans/customer.jpg", false)]
    [InlineData("C:\\data\\scans\\1.jpg", false)]
    [InlineData("http://cards.example/x.png", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(null, false)]
    public void OnlyCatalogArtIsLinked(string? uri, bool kept) =>
        Assert.Equal(kept ? uri : null, PublicBrowseService.PublicImageUrl(uri));

    [Fact]
    public async Task AFailure_SaysNothingAboutItself_AndLogsOneCleanLine()
    {
        _settings.Broken = true; // would name a file path

        var response = await _http.GetAsync(Cards + "&q=x%0D%0AFAKE%20LOG%20LINE");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret", body);
        Assert.DoesNotContain("Exception", body);
        Assert.Contains(_log.Lines, l => l.Contains("q=xFAKE LOG LINE"));
    }

    // ── Who may do what ─────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("info")]
    [InlineData("games")]
    [InlineData("filters?game=Mtg")]
    [InlineData("cards?game=Mtg")]
    [InlineData("cards?game=bad&page=0")]
    public async Task TurnedOff_EverythingIsNotFound(string path)
    {
        _settings.Value.PublicBrowsing = false;
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/api/public/browse/" + path)).StatusCode);
    }

    [Fact]
    public void ItIsOffByDefault() => Assert.False(new KioskSettings().PublicBrowsing);

    [Fact]
    public async Task ItWorksWhileTheKioskIsClosed()
    {
        _settings.Value.Enabled = false;
        Assert.Equal("Card Shop", (await _http.GetFromJsonAsync<PublicBrowseInfoDto>("/api/public/browse/info"))!.Title);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task NothingUnderPublicTakesAWrite(string method)
    {
        foreach (var path in new[] { "/api/public/browse/cards", "/api/public/browse/holds", "/api/public/anything" })
        {
            var response = await _http.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
            Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        }
    }

    [Fact]
    public async Task HeadAnswersLikeGet_AndNoCookieIsSet()
    {
        var request = new HttpRequestMessage(HttpMethod.Head, Cards);
        request.Headers.Add("Cookie", "OmniCard.Auth=whatever");
        var response = await _http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("/api/kiosk/session/holds")]
    [InlineData("/api/kiosk/session/holds/remove")]
    [InlineData("/api/kiosk/session/submit")]
    [InlineData("/api/kiosk-queue/1/order")]
    public async Task ReservingCards_IsRefusedToAVisitor(string path)
    {
        var response = await _http.PostAsJsonAsync(path, new { key = "1|NM|en|1", quantity = 1 });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>Deny by default: an endpoint without a sign-in or permission check has to be listed here on purpose.</summary>
    [Fact]
    public void EndpointsReachableSignedOut_AreTheKnownOnes()
    {
        var open = typeof(PublicBrowseController).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
                .Where(m => Has<AllowAnonymousAttribute>(t, m) || !Guarded(t, m))
                .Select(m => $"{t.Name[..^"Controller".Length]}.{m.Name}"))
            .Distinct().ToList();

        var unexpected = open.Where(a => !a.StartsWith("PublicBrowse.") && !KnownOpen.Contains(a)).Order(StringComparer.Ordinal);
        Assert.True(!unexpected.Any(), "Reachable without signing in: " + string.Join(", ", unexpected));
        Assert.Equal(5, open.Count(a => a.StartsWith("PublicBrowse.")));
    }

    private static readonly HashSet<string> KnownOpen =
    [
        // Signing in and out.
        "Auth.CompleteSetup", "Auth.GetSignInStep", "Auth.Login", "Auth.Logout", "Auth.PinLogin", "Auth.Register", "Auth.Status",
        // eBay calling back: checked by OAuth state and by signature.
        "Ebay.Callback", "EbayNotifications.Challenge", "EbayNotifications.Receive",
        // CardNexus calling: checked by signature.
        "CardNexusWebhooks.Receive",
        // Setting up a kiosk takes an administrator's password; its status says only that it isn't one yet.
        "Kiosk.Enroll", "Kiosk.Status", "Kiosk.Unenroll",
    ];

    /// <summary>Has an authorization check that asks who is calling (the edition and "is it turned on" checks don't).</summary>
    private static bool Guarded(Type controller, MethodInfo action) =>
        controller.GetCustomAttributes(inherit: true).Concat(action.GetCustomAttributes(inherit: true))
            .Any(a => a is ApiAuthAttribute or RequirePermissionAttribute || a.GetType().Name == "KioskDeviceAttribute");

    private static bool Has<T>(Type controller, MethodInfo action) where T : Attribute =>
        controller.GetCustomAttribute<T>() is not null || action.GetCustomAttribute<T>() is not null;

    // ── Bad input ───────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("game=")]
    [InlineData("game=Nope")]
    [InlineData("game=1")]
    [InlineData("game=Mtg&page=0")]
    [InlineData("game=Mtg&page=999999999")]
    [InlineData("game=Mtg&pageSize=61")]
    [InlineData("game=Mtg&pageSize=-1")]
    [InlineData("game=Mtg&sortBy=UnitCost")]
    [InlineData("game=Mtg&sortBy=name;DROP TABLE Lots")]
    [InlineData("game=Mtg&sortDirection=sideways")]
    [InlineData("game=Mtg&condition=' OR 1=1 --")]
    [InlineData("game=Mtg&minPrice=-1")]
    [InlineData("game=Mtg&minPrice=abc")]
    public async Task ValuesOutsideTheAllowedOnes_AreRefused(string query)
    {
        var response = await _http.GetAsync("/api/public/browse/cards?" + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ASearchOfMoreThan100Characters_IsRefused()
    {
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync(Cards + "&q=" + new string('a', 100))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync(Cards + "&q=" + new string('a', 101))).StatusCode);
    }

    [Theory]
    [InlineData("' OR '1'='1")]
    [InlineData("'; DROP TABLE Lots; --")]
    [InlineData("\" UNION SELECT Password FROM Users --")]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("[a-z]")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("{{constructor.constructor('alert(1)')()}}")]
    [InlineData("../../../../etc/passwd")]
    [InlineData("a\0b\r\nSet-Cookie: x=1")]
    public async Task InjectionPayloads_AreJustWordsThatMatchNothing(string payload)
    {
        SeedLot(SeedProduct("Sol Ring"), _shop);
        foreach (var field in new[] { "q", "set", "rarity" })
        {
            var response = await _http.GetAsync($"{Cards}&{field}={Uri.EscapeDataString(payload)}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(0, (await response.Content.ReadFromJsonAsync<PagedResult<PublicCardDto>>())!.Total);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
        Assert.Equal(1, (await Get(Cards)).Total);
    }

    [Theory]
    [InlineData("/card-images/Mtg/0a1b2c.jpg", true)]
    [InlineData("/card-images/Mtg/0a1b2c.png", true)]
    [InlineData("/card-images/../kiosk-settings.json", false)]
    [InlineData("/card-images/Mtg/../../appsettings.json", false)]
    [InlineData("/card-images/Mtg/..\\secrets.jpg", false)]
    [InlineData("/card-images/Mtg/a.jpg.tmp", false)]
    [InlineData("/card-images/Mtg/a.jpg\n", false)]
    [InlineData("/card-images/a.jpg", false)]
    [InlineData("/card-images/Mtg/%2e%2e%2fa.jpg", false)]
    public void ImageRequests_AreOnlyTheCachesOwnNames(string path, bool allowed) =>
        Assert.Equal(allowed, PublicBrowseSecurity.IsCardImagePath(path));

    // ── Headers and limits ──────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Cards)]
    [InlineData("/browse")]
    [InlineData("/app/browse.html")]
    public async Task SecurityHeadersAreSet(string path)
    {
        var headers = (await _http.GetAsync(path)).Headers;
        var csp = headers.GetValues("Content-Security-Policy").Single();
        foreach (var part in new[] { "default-src 'self'", "script-src 'self';", "object-src 'none'", "frame-ancestors 'none'" })
            Assert.Contains(part, csp);
        Assert.Equal("nosniff", headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task EachVisitorHasTheirOwnLimit_BehindAReverseProxyToo()
    {
        var (app, http) = await StartAsync($"--{PublicBrowseSecurity.RequestsPerMinuteKey}=3", "--ForwardedHeaders_Enabled=true");
        await using var _ = app;
        async Task<HttpResponseMessage> From(string ip, string path = "/api/public/browse/info")
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("X-Forwarded-For", ip);
            return await http.SendAsync(request);
        }

        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await From("203.0.113.7")).StatusCode);
        var refused = await From("203.0.113.7");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        Assert.True(refused.Headers.Contains("Content-Security-Policy"));
        // Addresses that don't exist count as well; other visitors and the rest of the app aren't affected.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await From("203.0.113.7", "/api/public/nothing")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await From("203.0.113.8")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await From("203.0.113.7", "/api/kiosk/games")).StatusCode);
    }

    [Fact]
    public void AnIPv6Household_CountsAsOneVisitor()
    {
        static string Key(string ip) => PublicBrowseSecurity.ClientKey(IPAddress.Parse(ip));
        Assert.Equal(Key("2001:db8:1:2::1"), Key("2001:db8:1:2:ffff::9"));
        Assert.NotEqual(Key("2001:db8:1:2::1"), Key("2001:db8:1:3::1"));
        Assert.Equal(Key("203.0.113.7"), Key("::ffff:203.0.113.7"));
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────────────────

    private async Task<PagedResult<PublicCardDto>> Get(string url) => (await _http.GetFromJsonAsync<PagedResult<PublicCardDto>>(url))!;

    private async Task<string[]> Names(string query) => (await Get(Cards + query)).Items.Select(c => c.Name).ToArray();

    private int SeedContainer(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Binder };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    /// <summary>The catalog id carries the price for <see cref="Enricher"/>.</summary>
    private int SeedProduct(string name, string set = "Commander 2021", string rarity = "uncommon", string price = "5")
    {
        using var ctx = new OmniCardDbContext(_opts);
        var p = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Single, Name = name, SetCode = set[..3].ToUpperInvariant(), SetName = set,
            CollectorNumber = "1", Rarity = rarity, GameCardId = $"{name}:{price}",
        };
        ctx.Products.Add(p);
        ctx.SaveChanges();
        return p.Id;
    }

    private int SeedLot(int productId, int containerId, int quantity = 1, string condition = "NM")
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, LocationId = containerId, Quantity = quantity, Condition = condition };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private void Change(int lotId, Action<InventoryLot> change)
    {
        using var ctx = new OmniCardDbContext(_opts);
        change(ctx.Lots.Single(l => l.Id == lotId));
        ctx.SaveChanges();
    }

    private sealed class Enricher : IKioskCardEnricher
    {
        public void Enrich(IReadOnlyList<CollectionCard> cards, bool prices)
        {
            if (prices)
                foreach (var c in cards) c.MarketPrice = decimal.Parse(c.GameCardId.Split(':')[1]);
        }
    }

    private sealed class Settings : IKioskSettingsService
    {
        public KioskSettings Value { get; set; } = new();
        public bool Broken { get; set; }
        public KioskSettings Get() => Broken ? throw new IOException("secret path C:\\data") : Value;
        public void Save(KioskSettings settings) => Value = settings;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> opts) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(opts);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class LogLines : ILoggerProvider, ILogger
    {
        public List<string> Lines { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format)
        {
            lock (Lines) Lines.Add(format(state, ex));
        }
    }
}
