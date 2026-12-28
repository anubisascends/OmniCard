using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Events;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web.Events;

internal static class EventTestServices
{
    /// <summary>What store events need, for a test host that has the store, the data folder and the stock service.</summary>
    public static IServiceCollection AddStoreEvents(this IServiceCollection services) => services
        .AddSingleton<OmniCard.Shared.Sales.ISalesSettingsService, SalesSettingsService>().AddSingleton<StoreCreditService>().AddSingleton<GiftCardService>().AddSingleton<OmniCard.Shared.Sales.IListingService, ListingService>()
        .AddSingleton<OmniCard.Shared.Ebay.IEbayListingService, FakeEbayListingService>()
        .AddSingleton<CheckoutService>().AddSingleton<InventoryWriteOffService>().AddSingleton<EventSettingsService>().AddSingleton<EventService>();
}

/// <summary>The event service over the real checkout, returns and store credit, on an in-memory store and a clock that only
/// moves when told.</summary>
internal sealed class EventFixture : IDisposable
{
    public static readonly EventActor Boss = new(8, "boss");
    public static readonly Cashier Clerk = new(7, "clerk", CanDiscount: true, CanOverridePrice: false);
    public static readonly Returner Manager = new(8, "boss", CanRefundCounter: true);

    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-events-" + Guid.NewGuid().ToString("N"));

    public MovingClock Clock { get; } = new();
    public Calendar Google { get; } = new();
    public Factory Db { get; }
    public IDataPathService Data { get; }
    public CounterSettingsService Counter { get; }
    public StoreCreditService Credit { get; }
    public CheckoutService Checkout { get; }
    public ReturnService Returns { get; }
    public EventSettingsService Settings { get; }
    public EventService Events { get; }

    public EventFixture()
    {
        Directory.CreateDirectory(_dir);
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        Db = new Factory(_opts);
        using (var ctx = Db.CreateDbContext()) ctx.Database.EnsureCreated();
        Data = Mock.Of<IDataPathService>(p => p.DataDirectory == _dir);
        Counter = new CounterSettingsService(Data);
        Credit = new StoreCreditService(Db);
        var giftCards = new GiftCardService(Db);
        var stock = new SellableStockService(Db);
        Checkout = new CheckoutService(Db, stock, Counter, Credit, giftCards, new ListingService(Db, new SalesSettingsService(Data)),
            new FakeEbayListingService(), NullLogger<CheckoutService>.Instance, Clock);
        Returns = new ReturnService(Db, Credit, giftCards, Counter, new IntakeSettingsService(Data), clock: Clock);
        Settings = new EventSettingsService(Data, Clock);
        Events = new EventService(Db, Checkout, Counter, Settings, new InventoryWriteOffService(Db, stock, Clock), stock, Google, Clock);
    }

    public DateTime Now => Clock.Now.UtcDateTime;

    public int Customer(string name, decimal credit = 0m)
    {
        using var ctx = Db.CreateDbContext();
        var customer = new Customer { Name = name, Email = name.ToLowerInvariant() + "@example.com" };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        if (credit > 0m) Credit.Adjust(customer.Id, credit, "Start", null, "boss");
        return customer.Id;
    }

    /// <summary>A published event, two days from now unless told otherwise.</summary>
    public int Event(int? slots = null, decimal fee = 0m, bool waitlist = true, int? cutoff = null, bool taxable = false, double inHours = 48,
        int? kit = null, int? siteId = null) =>
        Events.Create(Request(slots, fee, waitlist, cutoff, taxable, inHours, kit) with { SiteId = siteId ?? Site.DefaultSiteId }, SiteAccess.Unrestricted, Boss).Single();

    public StoreEventRequest Request(int? slots = null, decimal fee = 0m, bool waitlist = true, int? cutoff = null, bool taxable = false,
        double inHours = 48, int? kit = null) => new()
    {
        SiteId = Site.DefaultSiteId, Title = "Friday Night", EventType = "Tournament", Game = "Mtg", StartsAtLocal = Now.AddHours(inHours),
        EndsAtLocal = Now.AddHours(inHours + 4), MaxSlots = slots, EnableWaitlist = waitlist, CheckInCutoffMinutes = cutoff, EntryFee = fee,
        IsTaxable = taxable, LinkedInventoryProductId = kit, SyncToGoogle = true, Publish = true,
    };

    public Task<KioskEventDto> SignUp(int eventId, int customerId, bool credit = false, decimal? expected = null, string? playerId = null) =>
        Events.SignUp(eventId, Site.DefaultSiteId, customerId, new KioskEventSignUpRequest(playerId, credit, expected));

    public StoreEventDetailDto Get(int eventId) => Events.Get(eventId, SiteAccess.Unrestricted);

    public EventRegistrationDto Reg(int eventId, int customerId) => Get(eventId).Registrations.Last(r => r.CustomerId == customerId);

    public StoreEventDetailDto Status(int eventId, string status, bool following = false) =>
        Events.SetStatus(eventId, new EventStatusRequest(status, following), SiteAccess.Unrestricted, Boss);

    /// <summary>The cashier takes the whole ticket in cash.</summary>
    public async Task<CounterCompleteResultDto> Pay(int orderId)
    {
        var cart = Checkout.Get(orderId);
        return await Checkout.Complete(orderId, new CounterCompleteRequest
        {
            ExpectedTotal = cart.Total, PaidBefore = cart.Paid, Payments = [new() { Tender = "Cash", Amount = cart.BalanceDue }],
        }, Clerk);
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    internal sealed class Calendar : IEventCalendar
    {
        public bool Connected => true;
        public int Woken { get; private set; }
        public void Wake() => Woken++;
    }

    internal sealed class MovingClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public void Advance(double hours) => Now = Now.AddHours(hours);
    }

    internal sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
