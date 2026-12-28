using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Rewards;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Web.Events;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CustomerHolds;
using OmniCard.Web.Services.Email;
using OmniCard.Web.Services.Events;
using OmniCard.Web.Services.Kiosk;
using OmniCard.Web.Services.Rewards;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>A customer's own account at the kiosk, over HTTP: signing in with a PIN, the limits on guessing one, that a
/// session reaches its own customer and nothing else, the address, and the buy list.</summary>
public sealed class KioskAccountTests : IAsyncLifetime
{
    private const string Pin = "4821";

    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-kioskacct-" + Guid.NewGuid().ToString("N"));
    private readonly Settings _settings = new();
    private readonly Clock _clock = new();
    private readonly Mailbox _mail = new();
    private DbContextOptions<OmniCardDbContext> _opts = null!;
    private WebApplication _app = null!;
    private int _ann, _bob;
    private Kiosk _kiosk = null!;

    private KioskCustomerService Accounts => _app.Services.GetRequiredService<KioskCustomerService>();
    private CustomerHoldService Holds => _app.Services.GetRequiredService<CustomerHoldService>();

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_dir);
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = Db()) ctx.Database.EnsureCreated();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(KioskAccountController).Assembly);
        builder.Services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        builder.Services.AddAuthentication(AppAuthGate.Scheme).AddCookie(AppAuthGate.Scheme).AddCookie(KioskAuth.Scheme, KioskAuth.Configure);
        builder.Services.AddSingleton<TimeProvider>(_clock);
        builder.Services.AddSingleton<IDataPathService>(Mock.Of<IDataPathService>(p => p.DataDirectory == _dir));
        builder.Services.AddSingleton<IDbContextFactory<OmniCardDbContext>>(new Factory(_opts));
        builder.Services.AddSingleton<IKioskSettingsService>(_settings);
        builder.Services.AddSingleton(Mock.Of<IKioskCardEnricher>());
        builder.Services.AddSingleton(Mock.Of<ICustomerHoldSettingsService>(s => s.Get() == new CustomerHoldSettings()));
        builder.Services.AddSingleton(Catalog());
        builder.Services.AddSingleton<SellableStockService>();
        builder.Services.AddSingleton<CustomerHoldService>();
        builder.Services.AddSingleton<CounterSettingsService>();
        builder.Services.AddSingleton<RewardProgramService>();
        builder.Services.AddSingleton<RewardService>();
        builder.Services.AddSingleton<KioskService>();
        builder.Services.AddSingleton<KioskCatalog>();
        builder.Services.AddSingleton<KioskCustomerService>();
        builder.Services.AddSingleton<IEmailService>(_mail);
        builder.Services.AddStoreEvents();
        builder.Services.AddSingleton<UserService>().AddSingleton(BuyListServices.Create(new Factory(_opts)));
        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();
        // Stands in for the administrator's enrollment, which needs the staff users.
        _app.MapPost("/api/kiosk/test-enroll", async (HttpContext http, KioskService kiosk) =>
        {
            var device = kiosk.Enroll("Front counter", "admin");
            await KioskAuth.SignInAsync(http, device);
            return device.Id;
        });
        await _app.StartAsync();

        _ann = Customer("Ann Lee", "ann@example.com", "+1 (555) 010-1234");
        _bob = Customer("Bob Ray", "bob@example.com", "555-010-9999");
        Accounts.SetPin(_ann, Pin, 1, "boss");
        Accounts.SetPin(_bob, "7305", 1, "boss");
        _kiosk = await EnrollAsync();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _conn.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    // ── Store events ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Events_AreForAnyoneToSee_ButASeatTakesAnAccount()
    {
        var starts = _clock.GetUtcNow().UtcDateTime.AddDays(3);
        var id = _app.Services.GetRequiredService<EventService>().Create(new StoreEventRequest
        {
            SiteId = Site.DefaultSiteId, Title = "Draft Night", EventType = "Tournament", StartsAtLocal = starts, EndsAtLocal = starts.AddHours(3),
            MaxSlots = 1, EnableWaitlist = true, Publish = true,
        }, SiteAccess.Unrestricted, new EventActor(1, "boss")).Single();
        async Task<KioskEventDto> Seen(string path) =>
            Assert.Single((await (await _kiosk.SendTo(HttpMethod.Get, path)).Content.ReadFromJsonAsync<KioskEventDto[]>())!);

        Assert.Equal("Draft Night", (await Seen("/api/kiosk/events")).Title);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _kiosk.Get("/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _kiosk.Send(HttpMethod.Post, $"/events/{id}", new KioskEventSignUpRequest(null, false, null))).StatusCode);

        await _kiosk.SignIn("ann@example.com", Pin);
        var joined = await _kiosk.Send(HttpMethod.Post, $"/events/{id}", new KioskEventSignUpRequest("42", false, null));
        Assert.Equal("Registered", (await joined.Content.ReadFromJsonAsync<KioskEventDto>())!.MyStatus);
        Assert.Equal(HttpStatusCode.Conflict, (await _kiosk.Send(HttpMethod.Post, $"/events/{id}", new KioskEventSignUpRequest(null, false, null))).StatusCode);

        // Another customer sees their own place, never Ann's; the signed-out list has nobody's.
        await _kiosk.SignIn("bob@example.com", "7305");
        Assert.Null((await Seen("/api/kiosk/account/events")).MyStatus);
        await _kiosk.Send(HttpMethod.Delete, $"/events/{id}"); // his own place only: there is none
        using (var ctx = Db()) Assert.Equal((_ann, "42"), ctx.EventRegistrations.Where(r => r.Status == OmniCard.Shared.Events.EventRegistrationStatus.Registered).AsEnumerable().Select(r => (r.CustomerId, r.PlayerId!)).Single());
        Assert.Null((await Seen("/api/kiosk/events")).MyStatus);
        Assert.DoesNotContain("Ann", await (await _kiosk.SendTo(HttpMethod.Get, "/api/kiosk/events")).Content.ReadAsStringAsync());
    }

    // ── Signing in ───────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("ann@example.com")]
    [InlineData("  ANN@Example.com ")]
    [InlineData("5550101234")]
    [InlineData("+1 555 010 1234")]
    public async Task SignsInWithEmailOrPhone(string login)
    {
        var response = await _kiosk.SignIn(login, Pin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("OmniCard.KioskCustomer=")).ToLowerInvariant();
        foreach (var part in new[] { "httponly", "samesite=strict", "path=/api/kiosk" }) Assert.Contains(part, cookie);
        Assert.DoesNotContain("expires", cookie);
        Assert.Equal("Ann Lee", (await _kiosk.Account())!.Name);
    }

    [Fact]
    public async Task EveryFailureAnswersTheSame()
    {
        Customer("No Pin", "nopin@example.com", null);
        string? first = null;
        foreach (var (login, pin) in new (string?, string?)[]
                 { ("ann@example.com", "1357"), ("nobody@example.com", Pin), ("nopin@example.com", Pin), ("", ""), (null, null), ("%", Pin), ("555", Pin) })
        {
            var response = await _kiosk.SignIn(login, pin);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Equal(first ??= body, body);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
        Assert.Contains("Invalid credentials or PIN", first);
    }

    [Fact]
    public async Task FiveWrongPins_LockTheCustomer_OnEveryKiosk_ForAWhile()
    {
        for (var i = 0; i < 5; i++) Assert.Equal("bad-login", await Code(await _kiosk.SignIn("ann@example.com", "1357")));

        // The right PIN fails too, with the same answer; another customer isn't affected.
        var other = await EnrollAsync();
        Assert.Equal("bad-login", await Code(await other.SignIn("ann@example.com", Pin)));
        Assert.Equal(HttpStatusCode.OK, (await other.SignIn("bob@example.com", "7305")).StatusCode);
        using (var ctx = Db())
            Assert.Contains(ctx.AuditEvents, e => e.Kind == AuditKinds.KioskPin && e.CustomerId == _ann && e.Summary.Contains("locked"));

        _clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.OK, (await other.SignIn("ann@example.com", Pin)).StatusCode);
    }

    [Fact]
    public async Task ANewPinFromStaff_UnlocksTheCustomer_AndSignsThemOut()
    {
        await _kiosk.SignIn("ann@example.com", Pin);
        var other = await EnrollAsync();
        for (var i = 0; i < 5; i++) await other.SignIn("ann@example.com", "1357");

        var made = Accounts.SetPin(_ann, null, 1, "boss");
        Assert.Matches("^[0-9]{6}$", made);
        Assert.Equal("signed-out", await Code(await _kiosk.Get("")));
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("ann@example.com", made)).StatusCode);
        Assert.Equal("bad-login", await Code(await other.SignIn("ann@example.com", Pin)));
    }

    [Fact]
    public async Task TooManyFailuresOnOneKiosk_PauseSignInThere()
    {
        for (var i = 0; i < KioskCustomerService.MaxDeviceFailures; i++) await _kiosk.SignIn($"guess{i}@example.com", Pin);
        var refused = await _kiosk.SignIn("ann@example.com", Pin);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await (await EnrollAsync()).SignIn("ann@example.com", Pin)).StatusCode);
        _clock.Advance(KioskCustomerService.DeviceFailureWindow);
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("ann@example.com", Pin)).StatusCode);
    }

    [Fact]
    public void PinsAreSaltedHashes()
    {
        Accounts.SetPin(_bob, Pin, 1, "boss");
        using var ctx = Db();
        var hashes = ctx.CustomerKioskPins.Select(p => p.PinHash).ToList();
        Assert.Equal(2, hashes.Distinct().Count()); // the same PIN twice
        Assert.All(hashes, h => Assert.StartsWith("pbkdf2$sha256$", h));
        Assert.DoesNotContain(ctx.AuditEvents, e => e.Summary.Contains(Pin) || (e.Details != null && e.Details.Contains(Pin)));
    }

    [Theory]
    [InlineData("123")]
    [InlineData("1234567")]
    [InlineData("1111")]
    [InlineData("3456")]
    [InlineData("12a4")]
    public void WeakPins_AreRefused(string pin) => Assert.Throws<KioskException>(() => Accounts.SetPin(_ann, pin, 1, "boss"));

    [Fact]
    public async Task AFamilySharingAPhone_NeedsDifferentPins()
    {
        var kid = Customer("Kim Lee", null, "555 010 1234");
        Assert.Throws<KioskException>(() => Accounts.SetPin(kid, Pin, 1, "boss"));
        Accounts.SetPin(kid, "9042", 1, "boss");
        await _kiosk.SignIn("5550101234", "9042");
        Assert.Equal("Kim Lee", (await _kiosk.Account())!.Name);
        await _kiosk.SignIn("5550101234", Pin);
        Assert.Equal("Ann Lee", (await _kiosk.Account())!.Name);
    }

    [Fact]
    public void ACustomerWithNothingToSignInWith_AndTheWalkIn_GetNoPin()
    {
        Assert.Throws<KioskException>(() => Accounts.SetPin(Customer("Nameless", null, null), null, 1, "boss"));
        var walkIn = Customer("Walk-in", "till@example.com", null);
        using (var ctx = Db()) _app.Services.GetRequiredService<CounterSettingsService>().SetWalkIn(ctx.Customers.Single(c => c.Id == walkIn));
        Assert.Throws<KioskException>(() => Accounts.SetPin(walkIn, null, 1, "boss"));
    }

    // ── Signing up ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ANewCustomer_SignsUp_AndCanSignInAgain()
    {
        var response = await _kiosk.SignUp(" Cy Fox ", "Cy@Example.com", "(555) 010-7777", "8306");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("Cy Fox", (await _kiosk.Account())!.Name); // signed in already

        using (var ctx = Db())
        {
            var cy = ctx.Customers.Single(c => c.Name == "Cy Fox");
            Assert.Equal(("Cy@Example.com", "(555) 010-7777"), (cy.Email, cy.Phone));
            var logged = ctx.AuditEvents.Single(e => e.Kind == AuditKinds.KioskSignUp);
            Assert.Equal(cy.Id, logged.CustomerId);
            Assert.DoesNotContain("8306", logged.Summary);
        }
        await _kiosk.Send(HttpMethod.Post, "/sign-out");
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("5550107777", "8306")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("cy@example.com", "8306")).StatusCode);
    }

    [Theory]
    [InlineData("ANN@example.com ", null)]        // has a PIN
    [InlineData("new@example.com", "5550101234")] // her phone, another email
    [InlineData("nopin@example.com", null)]       // a customer without a PIN
    public async Task SigningUp_NeverReachesACustomerOnFile(string? email, string? phone)
    {
        Customer("No Pin", "nopin@example.com", null);
        var response = await _kiosk.SignUp("Someone", email, phone, "8306");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("on-file", await Code(response));
        Assert.Equal("signed-out", await Code(await _kiosk.Get("")));
        using var ctx = Db();
        Assert.Equal(3, ctx.Customers.Count());
        Assert.Equal(2, ctx.CustomerKioskPins.Count());
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("ann@example.com", Pin)).StatusCode);
    }

    [Theory]
    [InlineData("", "cy@example.com", null, "8306", "bad-name")]
    [InlineData("Cy", null, " ", "8306", "no-login")]
    [InlineData("Cy", "cy.example.com", null, "8306", "bad-email")]
    [InlineData("Cy", "cy@example", null, "8306", "bad-email")]
    [InlineData("Cy", "cy@a@example.com", null, "8306", "bad-email")]
    [InlineData("Cy", null, "12345", "8306", "bad-phone")]
    [InlineData("Cy", null, "555 010 7777 call me", "8306", "bad-phone")]
    [InlineData("Cy", "cy@example.com", null, "1234", "weak-pin")]
    [InlineData("Cy", "cy@example.com", null, null, "weak-pin")]
    public async Task ASignUpWithSomethingWrong_MakesNoCustomer(string? name, string? email, string? phone, string? pin, string code)
    {
        Assert.Equal(code, await Code(await _kiosk.SignUp(name, email, phone, pin)));
        using var ctx = Db();
        Assert.Equal(2, ctx.Customers.Count());
    }

    [Fact]
    public async Task SignUp_CanBeTurnedOff_AndNeedsAKiosk()
    {
        _settings.Value.AllowSignUp = false;
        Assert.Equal("sign-up-off", await Code(await _kiosk.SignUp("Cy", "cy@example.com", null, "8306")));
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("ann@example.com", Pin)).StatusCode);
        _settings.Value.AllowSignUp = true;
        _settings.Value.CustomerAccounts = false;
        Assert.Equal("sign-up-off", await Code(await _kiosk.SignUp("Cy", "cy@example.com", null, "8306")));
        _settings.Value.CustomerAccounts = true;
        Assert.Equal("not-enrolled", await Code(await new Kiosk(_app.GetTestClient()).SignUp("Cy", "cy@example.com", null, "8306")));
    }

    [Fact]
    public async Task SignUps_AreLimitedPerKiosk()
    {
        // Asking whose email is on file counts as failed sign-ins do.
        for (var i = 0; i < KioskCustomerService.MaxDeviceFailures; i++) await _kiosk.SignUp("Cy", "ann@example.com", null, "8306");
        Assert.Equal("too-many", await Code(await _kiosk.SignUp("Cy", "cy@example.com", null, "8306")));
        _clock.Advance(KioskCustomerService.DeviceFailureWindow);

        for (var i = 0; i < KioskCustomerService.MaxDeviceSignUps; i++)
            Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignUp("Cy", $"cy{i}@example.com", null, "8306")).StatusCode);
        Assert.Equal("too-many", await Code(await _kiosk.SignUp("Cy", "last@example.com", null, "8306")));
        _clock.Advance(KioskCustomerService.SignUpWindow);
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignUp("Cy", "last@example.com", null, "8306")).StatusCode);
    }

    // ── A PIN by email ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ACustomerWithoutAPin_SetsOneWithTheEmailedCode()
    {
        var cy = Customer("Cy Fox", "Cy@Example.com", null);
        Assert.Equal(HttpStatusCode.NoContent, (await _kiosk.AskCode(" cy@example.com ")).StatusCode);
        var (to, text) = await _mail.Next();
        Assert.Equal("Cy@Example.com", to); // the address on file
        var code = Codes(text).Single();

        // A weak PIN doesn't use the code up.
        Assert.Equal("weak-pin", await Code(await _kiosk.UseCode(code, "1234")));
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.UseCode(code, "8306")).StatusCode);
        Assert.Equal("Cy Fox", (await _kiosk.Account())!.Name);
        using (var ctx = Db())
        {
            var logged = ctx.AuditEvents.Single(e => e.CustomerId == cy);
            Assert.Equal(AuditKinds.KioskPin, logged.Kind);
            Assert.DoesNotContain(code, logged.Summary);
        }
        Assert.Equal("bad-code", await Code(await _kiosk.UseCode(code, "9042"))); // once only
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("cy@example.com", "8306")).StatusCode);
    }

    [Fact]
    public async Task AForgottenPin_IsReplaced_AndTheAccountUnlockedAndSignedOutElsewhere()
    {
        var other = await EnrollAsync();
        await other.SignIn("ann@example.com", Pin);
        for (var i = 0; i < 5; i++) await _kiosk.SignIn("ann@example.com", "1357");
        await _kiosk.AskCode("ann@example.com");
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.UseCode(Codes((await _mail.Next()).Text).Single(), "8306")).StatusCode);
        Assert.Equal("signed-out", await Code(await other.Get("")));
        Assert.Equal("bad-login", await Code(await other.SignIn("ann@example.com", Pin)));
        Assert.Equal(HttpStatusCode.OK, (await other.SignIn("ann@example.com", "8306")).StatusCode);
    }

    [Fact]
    public async Task AnAddressNotOnFile_GetsTheSameAnswer_AndNoMail()
    {
        var known = await _kiosk.AskCode("ann@example.com");
        await _mail.Next();
        var unknown = await _kiosk.AskCode("nobody@example.com");
        Assert.Equal((known.StatusCode, await known.Content.ReadAsStringAsync()), (unknown.StatusCode, await unknown.Content.ReadAsStringAsync()));
        Assert.Equal("bad-code", await Code(await _kiosk.UseCode("123456", "8306")));
        await _kiosk.AskCode("bob@example.com");
        Assert.Equal("bob@example.com", (await _mail.Next()).To); // nothing went out in between
    }

    [Fact]
    public async Task AFamilySharingAnAddress_GetsACodeEach()
    {
        var kid = Customer("Kim Lee", "ann@example.com", null);
        await _kiosk.AskCode("ann@example.com");
        var text = (await _mail.Next()).Text;
        var codes = Codes(text);
        Assert.Equal(2, codes.Count);
        Assert.True(text.IndexOf("Ann Lee") < text.IndexOf(codes[0]) && text.IndexOf("Kim Lee") < text.IndexOf(codes[1]));
        Assert.Equal("weak-pin", await Code(await _kiosk.UseCode(codes[1], Pin))); // Ann's
        await _kiosk.UseCode(codes[1], "9042");
        Assert.Equal("Kim Lee", (await _kiosk.Account())!.Name);
        using var ctx = Db();
        Assert.Contains(ctx.CustomerKioskPins, p => p.CustomerId == kid);
    }

    [Fact]
    public async Task ACode_WorksOnItsKiosk_ForTenMinutes_AndFiveTries()
    {
        async Task<string> Ask()
        {
            await _kiosk.AskCode("ann@example.com");
            return Codes((await _mail.Next()).Text).Single();
        }
        static string Wrong(string code) => code == "000000" ? "000001" : "000000";

        var code = await Ask();
        Assert.Equal("bad-code", await Code(await (await EnrollAsync()).UseCode(code, "8306")));
        _clock.Advance(KioskCustomerService.CodeLife);
        Assert.Equal("bad-code", await Code(await _kiosk.UseCode(code, "8306")));

        code = await Ask();
        for (var i = 0; i < KioskCustomerService.MaxCodeTries; i++) Assert.Equal("bad-code", await Code(await _kiosk.UseCode(Wrong(code), "8306")));
        Assert.Equal("bad-code", await Code(await _kiosk.UseCode(code, "8306")));

        // The address on the record changed after the code went out.
        _clock.Advance(KioskCustomerService.DeviceFailureWindow);
        code = await Ask();
        using (var ctx = Db())
        {
            ctx.Customers.Single(c => c.Id == _ann).Email = "ann.lee@example.com";
            ctx.SaveChanges();
        }
        Assert.Equal("bad-code", await Code(await _kiosk.UseCode(code, "8306")));
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("ann.lee@example.com", Pin)).StatusCode); // the old PIN stands
    }

    [Fact]
    public async Task CodesAreLimitedPerAddress_OnEveryKiosk()
    {
        for (var i = 0; i < KioskCustomerService.MaxCodesPerAddress; i++)
            Assert.Equal(HttpStatusCode.NoContent, (await _kiosk.AskCode("ann@example.com")).StatusCode);
        var other = await EnrollAsync();
        Assert.Equal("too-many", await Code(await other.AskCode("ANN@example.com")));
        Assert.Equal(HttpStatusCode.NoContent, (await other.AskCode("bob@example.com")).StatusCode);
        _clock.Advance(KioskCustomerService.CodeWindow);
        Assert.Equal(HttpStatusCode.NoContent, (await other.AskCode("ann@example.com")).StatusCode);
    }

    [Fact]
    public async Task WithoutAMailServer_OrAccounts_OrAnAddress_NoCodeIsSent()
    {
        Assert.Equal("bad-email", await Code(await _kiosk.AskCode("5550101234")));
        Assert.True(Accounts.PinByEmail);
        _mail.Configured = false;
        Assert.False(Accounts.PinByEmail);
        Assert.Equal("pin-by-email-off", await Code(await _kiosk.AskCode("ann@example.com")));
        _mail.Configured = true;
        _settings.Value.CustomerAccounts = false;
        Assert.Equal("pin-by-email-off", await Code(await _kiosk.AskCode("ann@example.com")));
    }

    private static List<string> Codes(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, @"^\d{6}\r?$", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Value.Trim()).ToList();

    // ── The session ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheSessionEnds_WhenIdle_SignedOut_TurnedOff_OrDeleted()
    {
        _settings.Value.CustomerTimeoutSeconds = 60;
        async Task SignedIn() => Assert.Equal(HttpStatusCode.OK, (await _kiosk.SignIn("ann@example.com", Pin)).StatusCode);
        async Task SignedOut() => Assert.Equal("signed-out", await Code(await _kiosk.Get("")));

        await SignedIn();
        for (var i = 0; i < 4; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(50));
            Assert.Equal(HttpStatusCode.NoContent, (await _kiosk.Send(HttpMethod.Post, "/ping")).StatusCode);
        }
        _clock.Advance(TimeSpan.FromSeconds(60) + KioskCustomerService.TimeoutGrace + TimeSpan.FromSeconds(1));
        await SignedOut();

        await SignedIn();
        var stolen = _kiosk.Cookies["OmniCard.KioskCustomer"];
        await _kiosk.Send(HttpMethod.Post, "/sign-out");
        _kiosk.Cookies["OmniCard.KioskCustomer"] = stolen; // the old token is dead, not just forgotten
        await SignedOut();

        await SignedIn();
        _settings.Value.CustomerAccounts = false;
        await SignedOut();
        Assert.Equal("accounts-off", await Code(await _kiosk.SignIn("ann@example.com", Pin)));
        _settings.Value.CustomerAccounts = true;
        await SignedOut(); // turning it back on doesn't bring anyone back

        await SignedIn();
        using (var ctx = Db())
        {
            ctx.Customers.Remove(ctx.Customers.Single(c => c.Id == _ann));
            ctx.SaveChanges();
            Assert.DoesNotContain(ctx.CustomerKioskPins, p => p.CustomerId == _ann);
        }
        await SignedOut();
    }

    [Fact]
    public async Task ASessionWorksOnlyOnItsOwnKiosk_AndNotWithoutOne()
    {
        await _kiosk.SignIn("ann@example.com", Pin);
        var token = _kiosk.Cookies["OmniCard.KioskCustomer"];

        var other = await EnrollAsync();
        other.Cookies["OmniCard.KioskCustomer"] = token;
        Assert.Equal("signed-out", await Code(await other.Get("")));

        var none = new Kiosk(_app.GetTestClient());
        none.Cookies["OmniCard.KioskCustomer"] = token;
        Assert.Equal("not-enrolled", await Code(await none.Get("")));
        Assert.Equal("not-enrolled", await Code(await none.SignIn("ann@example.com", Pin)));

        _app.Services.GetRequiredService<KioskService>().Revoke(_kiosk.DeviceId);
        Assert.Equal("not-enrolled", await Code(await _kiosk.Get("")));
    }

    [Theory]
    [InlineData("/api/customers")]
    [InlineData("/api/customers/1")]
    [InlineData("/api/customers/1/rewards")]
    [InlineData("/api/customers/1/buy-list")]
    [InlineData("/api/customer-buy-list")]
    [InlineData("/api/orders")]
    [InlineData("/api/kiosk-settings")]
    public async Task StaffAddresses_RefuseTheKiosksSession(string path)
    {
        await _kiosk.SignIn("ann@example.com", Pin);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _kiosk.SendTo(HttpMethod.Get, path)).StatusCode);
    }

    [Fact]
    public async Task NothingIsStored_ErrorsIncluded()
    {
        void NoStore(HttpResponseMessage r) => Assert.True(r.Headers.CacheControl?.NoStore, $"{r.RequestMessage!.RequestUri} {(int)r.StatusCode}");
        NoStore(await _kiosk.Get("")); // 401
        NoStore(await _kiosk.SignIn("ann@example.com", "1357"));
        NoStore(await _kiosk.SignIn("ann@example.com", Pin));
        foreach (var path in new[] { "", "/buy-list", "/games", "/cards?game=Mtg&q=bolt", "/cards?game=nope" }) NoStore(await _kiosk.Get(path));
        NoStore(await _kiosk.Send(HttpMethod.Put, "/address", new KioskAddressDto { City = "Nowhere" })); // 400
        NoStore(await _kiosk.Send(HttpMethod.Post, "/sign-out"));
        NoStore(await new Kiosk(_app.GetTestClient()).Get("")); // no kiosk
    }

    // ── The account ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ShowsRewardsAndAddress_AndNothingPrivate()
    {
        using (var ctx = Db())
        {
            var gold = new RewardLevel { Name = "Gold", SortOrder = 1, BadgeColor = "#ffcc00", QualificationThreshold = 100 };
            ctx.RewardLevels.AddRange(gold, new RewardLevel { Name = "Mythic", SortOrder = 2, QualificationThreshold = 500 });
            ctx.SaveChanges();
            var ann = ctx.Customers.Single(c => c.Id == _ann);
            (ann.RewardLevelId, ann.PointsBalance, ann.LifetimePointsEarned) = (gold.Id, 230, 310);
            ctx.SaveChanges();
        }
        await _kiosk.SignIn("ann@example.com", Pin);
        Assert.Null((await _kiosk.Account())!.Rewards); // no program

        _app.Services.GetRequiredService<RewardProgramService>().Save(new RewardSettings { Enabled = true });
        var rewards = (await _kiosk.Account())!.Rewards!;
        Assert.Equal(("Gold", 230, "Mythic"), (rewards.Level!.Name, rewards.Points, rewards.Next!.Level.Name));

        // Their contact details only as a reminder of which they gave.
        var account = (await _kiosk.Account())!;
        Assert.Equal(("a•••@example.com", "•••1234"), (account.ContactEmail, account.ContactPhone));

        var json = await (await _kiosk.Get("")).Content.ReadAsStringAsync();
        foreach (var secret in new[] { "ann@example.com", "010-1234", "customerId", "taxExempt" })
            Assert.DoesNotContain(secret, json);
    }

    [Fact]
    public async Task ShowsTheirOwnStoreCredit_ReadOnly_WithoutWhatStaffWrote()
    {
        var credit = new OmniCard.Web.Services.Intake.StoreCreditService(new Factory(_opts));
        credit.Adjust(_bob, 999m, "Bob's", 1, "boss");
        credit.Adjust(_ann, 25m, "Haggled, watch out", 1, "boss", StoreCreditType.TradeInBuylist);
        int order;
        using (var ctx = Db())
        {
            var sale = new Order { CustomerId = _ann, OrderNumber = "S-1042" };
            ctx.Orders.Add(sale);
            ctx.SaveChanges();
            order = sale.Id;
            OmniCard.Web.Services.Intake.StoreCreditService.Post(ctx, _ann, -12.5m, StoreCreditType.OrderRedemption, "Sale", 1, "boss", order);
            ctx.SaveChanges();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await _kiosk.Get("")).StatusCode);
        await _kiosk.SignIn("ann@example.com", Pin);

        // A customer id in the query changes nothing.
        var response = await _kiosk.Get($"?customerId={_bob}&id={_bob}");
        Assert.True(response.Headers.CacheControl!.NoStore);
        var json = await response.Content.ReadAsStringAsync();
        foreach (var secret in new[] { "Haggled", "boss", "999" }) Assert.DoesNotContain(secret, json);
        var account = (await _kiosk.Account())!;
        Assert.Equal(12.5m, account.StoreCreditBalance);
        Assert.Equal([("OrderRedemption", -12.5m, 12.5m, "S-1042"), ("TradeInBuylist", 25m, 25m, null)],
            account.StoreCreditHistory.Select(e => (e.Type, e.Amount, e.BalanceAfter, e.Order)));

        for (var i = 0; i < 25; i++) credit.Adjust(_ann, 1m, "More", 1, "boss");
        account = (await _kiosk.Account())!;
        Assert.Equal((37.5m, KioskCustomerService.StoreCreditHistoryLength), (account.StoreCreditBalance, account.StoreCreditHistory.Count));

        // Nothing changes it from here.
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
            Assert.False((await _kiosk.Send(method, "/credit", new { amount = 5, reason = "x" })).IsSuccessStatusCode);
        Assert.Equal(37.5m, credit.Balance(_ann));
    }

    [Fact]
    public async Task ChangesTheAddress_Checked_AndLoggedWithoutIt()
    {
        await _kiosk.SignIn("ann@example.com", Pin);
        Task<HttpResponseMessage> Put(KioskAddressDto a) => _kiosk.Send(HttpMethod.Put, "/address", a);

        var saved = await Put(new KioskAddressDto { AddressLine1 = " 1 Main St ", City = "Springfield", State = "IL", PostalCode = "62701" });
        Assert.Equal("1 Main St", (await saved.Content.ReadFromJsonAsync<KioskCustomerAccountDto>())!.Address.AddressLine1);
        using (var ctx = Db())
        {
            Assert.Equal(("1 Main St", "Springfield"), (ctx.Customers.Single(c => c.Id == _ann).AddressLine1, ctx.Customers.Single(c => c.Id == _ann).City));
            Assert.Null(ctx.Customers.Single(c => c.Id == _bob).AddressLine1);
            var log = ctx.AuditEvents.Single(e => e.Kind == AuditKinds.KioskAddress);
            Assert.Equal((_ann, "Kiosk (Front counter)"), (log.CustomerId, log.UserName));
            Assert.DoesNotContain("Main", log.Summary);
        }

        Assert.Equal("bad-address", await Code(await Put(new KioskAddressDto { AddressLine1 = new string('x', 121) })));
        Assert.Equal("bad-address", await Code(await Put(new KioskAddressDto { AddressLine1 = "1 Main\r\nSt" })));
        Assert.Equal("bad-address", await Code(await Put(new KioskAddressDto { City = "Springfield" })));

        _settings.Value.AllowAddressEdit = false;
        Assert.Equal(HttpStatusCode.Forbidden, (await Put(new KioskAddressDto { AddressLine1 = "2 Main St" })).StatusCode);
        Assert.False((await _kiosk.Account())!.CanEditAddress);
    }

    [Fact]
    public async Task ChangingThePin_NeedsTheCurrentOne_AndWrongTriesLock()
    {
        await _kiosk.SignIn("ann@example.com", Pin);
        Task<HttpResponseMessage> Change(string current, string next) => _kiosk.Send(HttpMethod.Put, "/pin", new KioskChangePinRequest(current, next));

        Assert.Equal("weak-pin", await Code(await Change(Pin, "1111")));
        Assert.Equal(HttpStatusCode.NoContent, (await Change(Pin, "2580")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _kiosk.Get("")).StatusCode); // still signed in here

        for (var i = 0; i < 5; i++) Assert.Equal("bad-pin", await Code(await Change(Pin, "9630")));
        Assert.Equal("signed-out", await Code(await _kiosk.Get("")));
        Assert.Equal("bad-login", await Code(await _kiosk.SignIn("ann@example.com", "2580")));
    }

    // ── The buy list ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SearchesTheCatalog_AndAddsWhatTheServerKnowsOfTheCard()
    {
        await _kiosk.SignIn("ann@example.com", Pin);
        var games = await (await _kiosk.Get("/games")).Content.ReadFromJsonAsync<List<KioskCatalog.BrowseGame>>();
        Assert.Equal(["Mtg"], games!.Select(g => g.Game)); // the others have no catalog
        var card = Assert.Single((await (await _kiosk.Get("/cards?game=Mtg&q=bolt")).Content.ReadFromJsonAsync<List<KioskCatalogCardDto>>())!);

        var added = await Add(card.CardId, card.Name, quantity: 99, note: "For my cube\n");
        Assert.Equal(("Lightning Bolt", "LEA", 20, "Active", "For my cube", false),
            (added.Name, added.SetCode, added.DesiredQuantity, added.Status, added.Note, added.Merged));
        using (var ctx = Db())
        {
            var item = ctx.CustomerBuyListItems.Single();
            Assert.Equal((_ann, true, "For my cube", null, "Kiosk (Front counter)"),
                (item.CustomerId, item.AddedAtKiosk, item.CustomerNote, item.Notes, item.CreatedByName));
        }
        Assert.Equal("unknown-card", await Code(await Post(new KioskWantAddRequest { Game = "Mtg", CardId = "made-up", Name = "Lightning Bolt" })));
        Assert.True((await Add(card.CardId, card.Name)).Merged);
        Assert.Equal(20, (await List()).Single().DesiredQuantity);
        // Staff see who added it.
        Assert.True(Holds.Items(_ann, null, closed: false).Items.Single().AddedAtKiosk);
    }

    [Fact]
    public async Task AddsACardOnShow_ButNotOneThatIsnt()
    {
        var (shown, hidden) = (Product("Sol Ring"), Product("Black Lotus"));
        var shelf = Container("Shelf");
        Lot(shown, shelf);
        Lot(hidden, Container("Safe"));
        _settings.Value.LocationIds = [shelf];
        await _kiosk.SignIn("ann@example.com", Pin);

        var added = await Post(new KioskWantAddRequest { Key = $"{shown}|NM|en", Name = "Something else" });
        Assert.Equal("Sol Ring", (await added.Content.ReadFromJsonAsync<KioskWantDto>())!.Name);
        Assert.Equal("gone", await Code(await Post(new KioskWantAddRequest { Key = $"{hidden}|NM|en" })));
        Assert.Equal("bad-key", await Code(await Post(new KioskWantAddRequest { Key = "nonsense" })));
    }

    [Fact]
    public async Task AnotherCustomersRequests_DontExist()
    {
        var bobs = Holds.Add(new CustomerBuyListItemCreateRequest
        {
            CustomerId = _bob, Game = "Mtg", Name = "Sol Ring", GameCardId = "sol", DesiredQuantity = 2, Notes = "Owes us money",
        }, "clerk");
        await _kiosk.SignIn("ann@example.com", Pin);

        Assert.Empty(await List());
        Assert.Equal(HttpStatusCode.NotFound, (await _kiosk.Send(HttpMethod.Put, $"/buy-list/{bobs.Id}", new KioskWantRequest { DesiredQuantity = 9 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _kiosk.Send(HttpMethod.Delete, $"/buy-list/{bobs.Id}")).StatusCode);
        // A customer id anywhere in the request changes nothing.
        await _kiosk.Send(HttpMethod.Post, $"/buy-list?customerId={_bob}",
            new { customerId = _bob, game = "Mtg", cardId = "bolt-lea", name = "Lightning Bolt", desiredQuantity = 1 });
        Assert.Equal("Ann Lee", (await (await _kiosk.Get($"?customerId={_bob}")).Content.ReadFromJsonAsync<KioskCustomerAccountDto>())!.Name);

        using var ctx = Db();
        Assert.Equal(2, ctx.CustomerBuyListItems.Single(i => i.CustomerId == _bob).DesiredQuantity);
        Assert.Single(ctx.CustomerBuyListItems.Where(i => i.CustomerId == _ann));
    }

    [Fact]
    public async Task ShowsHolds_KeepsWhatStaffSet_AndNeverTheirNotes()
    {
        var item = Holds.Add(new CustomerBuyListItemCreateRequest
        {
            CustomerId = _ann, Game = "Mtg", Name = "Sol Ring", GameCardId = "sol", DesiredQuantity = 2, Priority = "High", Notes = "Haggles",
        }, "clerk");
        await _kiosk.SignIn("ann@example.com", Pin);
        Assert.Equal("Active", (await List()).Single().Status);

        var lot = Lot(Product("Sol Ring"), Container("Box"));
        var hold = Assert.Single(Holds.MatchNewLots([lot], SiteAccess.Unrestricted));
        Assert.Equal(("Matched", 0), ((await List()).Single().Status, (await List()).Single().OnHoldQuantity)); // not promised yet
        using (var ctx = Db())
        {
            ctx.CustomerBuyListMatches.Single(m => m.Id == hold.Id).Status = CustomerHoldStatus.OnHold;
            ctx.SaveChanges();
        }
        Assert.Equal(("OnHold", 1), ((await List()).Single().Status, (await List()).Single().OnHoldQuantity));
        Assert.Equal(1, (await _kiosk.Account())!.OnHold);
        Assert.DoesNotContain("Haggles", await (await _kiosk.Get("/buy-list")).Content.ReadAsStringAsync());

        var changed = await _kiosk.Send(HttpMethod.Put, $"/buy-list/{item.Id}",
            new KioskWantRequest { DesiredQuantity = 1, MatchSpecificity = "ExactPrinting", Finish = "NonFoil", MinCondition = "LP", MaxPrice = 4, Note = "Soon" });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        using (var ctx = Db())
        {
            var saved = ctx.CustomerBuyListItems.Single();
            Assert.Equal(("High", "Haggles", "Soon", 4m, "LP"), (saved.Priority.ToString(), saved.Notes, saved.CustomerNote, saved.MaxPrice, saved.MinCondition));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await _kiosk.Send(HttpMethod.Delete, $"/buy-list/{item.Id}")).StatusCode);
        Assert.Empty(await List());
        using (var ctx = Db()) Assert.Equal(CustomerHoldStatus.Released, ctx.CustomerBuyListMatches.Single().Status);
    }

    [Fact]
    public async Task TheListIsLimited()
    {
        _settings.Value.MaxActiveBuyListItems = 1;
        await _kiosk.SignIn("ann@example.com", Pin);
        await Add("bolt-lea", "Lightning Bolt");
        Assert.Equal(HttpStatusCode.Conflict,
            (await Post(new KioskWantAddRequest { Game = "Mtg", CardId = "bolt-lea", Name = "Lightning Bolt", Finish = "Foil" })).StatusCode);
        Assert.Equal(2, (await Add("bolt-lea", "Lightning Bolt")).DesiredQuantity); // more of the same still fits
        Assert.Equal((1, 1), ((await _kiosk.Account())!.BuyListActive, (await _kiosk.Account())!.BuyListMax));
        Assert.Equal("note-too-long", await Code(await Post(new KioskWantAddRequest
            { Game = "Mtg", CardId = "bolt-lea", Name = "Lightning Bolt", Note = new string('x', 501) })));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────

    private OmniCardDbContext Db() => new(_opts);

    private async Task<Kiosk> EnrollAsync()
    {
        var kiosk = new Kiosk(_app.GetTestClient());
        kiosk.DeviceId = await (await kiosk.SendTo(HttpMethod.Post, "/api/kiosk/test-enroll")).Content.ReadFromJsonAsync<int>();
        return kiosk;
    }

    private static async Task<string?> Code(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private Task<HttpResponseMessage> Post(KioskWantAddRequest request) => _kiosk.Send(HttpMethod.Post, "/buy-list", request);

    private async Task<KioskWantDto> Add(string cardId, string name, int quantity = 1, string? note = null)
    {
        var response = await Post(new KioskWantAddRequest { Game = "Mtg", CardId = cardId, Name = name, DesiredQuantity = quantity, Note = note });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<KioskWantDto>())!;
    }

    private async Task<List<KioskWantDto>> List() => (await (await _kiosk.Get("/buy-list")).Content.ReadFromJsonAsync<List<KioskWantDto>>())!;

    private int Customer(string name, string? email, string? phone) => Save(new Customer { Name = name, Email = email, Phone = phone }).Id;

    private int Product(string name) => Save(new Product
    {
        Game = CardGame.Mtg, Category = ProductCategory.Single, Name = name, SetCode = "C21", SetName = "Commander 2021", CollectorNumber = "1", GameCardId = name,
    }).Id;

    private int Container(string name) => Save(new StorageContainer { Name = name, ContainerType = ContainerType.Binder }).Id;

    private int Lot(int productId, int containerId) =>
        Save(new InventoryLot { ProductId = productId, LocationId = containerId, Quantity = 1, Condition = "NM" }).Id;

    private T Save<T>(T entity) where T : class
    {
        using var ctx = Db();
        ctx.Add(entity);
        ctx.SaveChanges();
        return entity;
    }

    private static ICardService Catalog()
    {
        var bolt = new CardMatch { GameSpecificId = "bolt-lea", Name = "Lightning Bolt", SetCode = "LEA", SetName = "Alpha", CollectorNumber = "161" };
        var mtg = new Mock<ICardGameService>();
        mtg.Setup(g => g.GetAvailableSets()).Returns([new SetInfo("LEA", "Alpha")]);
        mtg.Setup(g => g.SearchCards(It.Is<string>(q => q.Contains("bolt")), It.IsAny<int>())).Returns([bolt]);
        mtg.Setup(g => g.SearchCards(It.Is<string>(q => !q.Contains("bolt")), It.IsAny<int>())).Returns([]);
        mtg.Setup(g => g.GetPrintings(It.IsAny<string>())).Returns<string>(n => n == bolt.Name ? [bolt] : []);
        mtg.Setup(g => g.GetCurrentPrices(It.IsAny<IEnumerable<string>>(), It.IsAny<bool>())).Returns([]);
        var cards = new Mock<ICardService>();
        cards.Setup(c => c.GetGameService(It.IsAny<CardGame>())).Throws(new InvalidOperationException("no catalog"));
        cards.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(mtg.Object);
        return cards.Object;
    }

    /// <summary>One kiosk's browser: keeps its cookies and sends them all, wherever it asks.</summary>
    private sealed class Kiosk(HttpClient http)
    {
        public Dictionary<string, string> Cookies { get; } = [];
        public int DeviceId { get; set; }

        public Task<HttpResponseMessage> SignIn(string? login, string? pin) => Send(HttpMethod.Post, "/sign-in", new KioskCustomerSignInRequest(login, pin));
        public Task<HttpResponseMessage> SignUp(string? name, string? email, string? phone, string? pin) =>
            Send(HttpMethod.Post, "/sign-up", new KioskCustomerSignUpRequest(name, email, phone, pin));
        public Task<HttpResponseMessage> AskCode(string? email) => Send(HttpMethod.Post, "/pin-code", new KioskPinCodeRequest(email));
        public Task<HttpResponseMessage> UseCode(string? code, string? pin) => Send(HttpMethod.Post, "/pin-code/use", new KioskPinByCodeRequest(code, pin));
        public Task<HttpResponseMessage> Get(string path) => Send(HttpMethod.Get, path);
        public async Task<KioskCustomerAccountDto?> Account() => await (await Get("")).Content.ReadFromJsonAsync<KioskCustomerAccountDto>();
        public Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body = null) => SendTo(method, "/api/kiosk/account" + path, body);

        public async Task<HttpResponseMessage> SendTo(HttpMethod method, string path, object? body = null)
        {
            var request = new HttpRequestMessage(method, path);
            if (Cookies.Count > 0) request.Headers.Add("Cookie", string.Join("; ", Cookies.Select(c => $"{c.Key}={c.Value}")));
            if (body is not null) request.Content = JsonContent.Create(body);
            var response = await http.SendAsync(request);
            if (response.Headers.TryGetValues("Set-Cookie", out var set))
                foreach (var cookie in set)
                {
                    var pair = cookie.Split(';')[0].Split('=', 2);
                    if (pair[1].Length == 0) Cookies.Remove(pair[0]);
                    else Cookies[pair[0]] = pair[1];
                }
            return response;
        }
    }

    private sealed class Mailbox : IEmailService
    {
        private readonly System.Threading.Channels.Channel<(string To, string Text)> _sent =
            System.Threading.Channels.Channel.CreateUnbounded<(string, string)>();
        public bool Configured { get; set; } = true;
        public EmailSettings Get() => new() { Host = "mail", FromAddress = "shop@example.com", FromName = "The Shop" };
        public Task SendAsync(string to, string subject, string text, CancellationToken ct = default) => _sent.Writer.WriteAsync((to, text), ct).AsTask();
        public async Task<(string To, string Text)> Next() => await _sent.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20));
    }

    private sealed class Settings : IKioskSettingsService
    {
        public KioskSettings Value { get; private set; } = new() { Enabled = true };
        public KioskSettings Get() => Value;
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
}
