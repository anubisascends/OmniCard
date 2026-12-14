using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Register shifts: every payment taken at a site while its register is open lands on the shift, the
/// drawer's expected cash adds up, one shift per site, a site may require the register to sell, and the Z report.</summary>
public class RegisterShiftServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-shifts-" + Guid.NewGuid().ToString("N"));
    private readonly Factory _factory;
    private readonly CheckoutService _checkout;
    private readonly ReturnService _returns;
    private readonly OrderPaymentService _payments;
    private readonly CounterSettingsService _settings;
    private readonly SalesReportService _reports;
    private readonly RegisterShiftService _shifts;
    private static readonly Cashier Clerk = new(7, "clerk", CanDiscount: true, CanOverridePrice: true);
    private static readonly Returner Manager = new(null, "manager", CanRefundCounter: true);

    public RegisterShiftServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();

        _factory = new Factory(_opts);
        var data = new DataPath(_dir);
        _settings = new CounterSettingsService(data);
        var credit = new StoreCreditService(_factory);
        var giftCards = new GiftCardService(_factory);
        var listings = new ListingService(_factory, new Mock<ISalesSettingsService>().Object);
        _checkout = new CheckoutService(_factory, new SellableStockService(_factory), _settings, credit, giftCards, listings,
            new FakeEbayListingService(), NullLogger<CheckoutService>.Instance);
        _returns = new ReturnService(_factory, credit, giftCards, _settings, new IntakeSettingsService(data));
        _payments = new OrderPaymentService(_factory, credit, giftCards, _settings);
        _reports = new SalesReportService(_factory, []);
        var receipts = new Mock<IReceiptService>();
        receipts.Setup(r => r.NewSlip(It.IsAny<string>())).Returns((string title) => new SlipDocument { Title = title });
        _shifts = new RegisterShiftService(_factory, _reports, receipts.Object);
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task TheDrawer_AddsUpFloatCashSalesRefundsAndMovements()
    {
        var shift = _shifts.Open(Site.DefaultSiteId, 100m, 7, "clerk");
        var shelf = SeedLocation("Shelf");

        // 250 handed over for 247.50: the payment is 247.50 (the change came back out).
        var cashOrder = await SellAsync(shelf, 247.50m, ("Cash", 250m));
        await SellAsync(shelf, 30m, ("Card", 30m));

        // 10 of the cash sale goes back in cash (a money-only refund).
        var line = Assert.Single(_returns.Preview(cashOrder, SiteAccess.Unrestricted, Manager).Lines);
        _returns.Return(cashOrder, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = false }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 10m }],
        }, SiteAccess.Unrestricted, Manager);

        _shifts.AddMovement(shift.Id, "PaidIn", 20m, "More coins", 7, "clerk");
        _shifts.AddMovement(shift.Id, "Payout", 5m, "Pizza", 7, "clerk");
        _shifts.AddMovement(shift.Id, "drop", 50m, null, 7, "clerk");

        // 100 + 247.50 − 10 + 20 − 5 − 50
        Assert.Equal(302.50m, _shifts.Current(Site.DefaultSiteId, showExpected: true)!.ExpectedCash);
        Assert.Null(_shifts.Current(Site.DefaultSiteId, showExpected: false)!.ExpectedCash);   // counted blind

        var z = _shifts.Close(shift.Id, 300m, "Short a little", 7, "clerk");
        Assert.Equal(302.50m, z.ExpectedCash);
        Assert.Equal(300m, z.Shift.CountedCash);
        Assert.Equal(-2.50m, z.Shift.OverShort);
        Assert.Equal(2, z.Shift.Sales);
        Assert.Equal(247.50m, z.CashSales);
        Assert.Equal(10m, z.CashRefunds);
        Assert.Equal(20m, z.PaidIn);
        Assert.Equal(55m, z.PaidOut);
        Assert.Equal(3, z.Movements.Count);
        Assert.Equal(277.50m, z.Gross);
        var tenders = z.Tenders.ToDictionary(t => t.Tender);
        Assert.Equal((247.50m, 10m, 237.50m), (tenders["Cash"].Taken, tenders["Cash"].Refunded, tenders["Cash"].Net));
        Assert.Equal(30m, tenders["Card"].Taken);

        // Closed: the stored figures stand, even when another payment comes later.
        await SellAsync(shelf, 5m, ("Cash", 5m));
        Assert.Equal(302.50m, _shifts.Report(shift.Id, showExpected: false).ExpectedCash);
        Assert.Equal(3, Payments().Count(p => p.ShiftId == shift.Id));
        Assert.Null(Payments().Last().ShiftId);
    }

    [Fact]
    public void ASite_HasOneOpenShift_AndAClosedShiftTakesNoMore()
    {
        var shift = _shifts.Open(Site.DefaultSiteId, 50m, 7, "clerk");
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _shifts.Open(Site.DefaultSiteId, 50m, 7, "clerk")).StatusCode);
        var other = _shifts.Open(SeedSite("Shop"), 0m, 7, "clerk");   // another site has its own register
        Assert.NotEqual(shift.Id, other.Id);

        _shifts.Close(shift.Id, 50m, null, 7, "clerk");
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _shifts.Close(shift.Id, 50m, null, 7, "clerk")).StatusCode);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _shifts.AddMovement(shift.Id, "PaidIn", 1m, null, 7, "clerk")).StatusCode);
        Assert.Null(_shifts.Current(Site.DefaultSiteId, showExpected: true));
        Assert.NotNull(_shifts.Open(Site.DefaultSiteId, 50m, 7, "clerk"));
    }

    [Theory]
    [InlineData("Payout", 5, null)]       // a payout says what for
    [InlineData("PaidIn", 0, "x")]
    [InlineData("Drop", -1, "x")]
    [InlineData("Tip", 5, "x")]
    public void BadCashMovements_AreRefused(string type, decimal amount, string? reason)
    {
        var shift = _shifts.Open(Site.DefaultSiteId, 0m, 7, "clerk");
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _shifts.AddMovement(shift.Id, type, amount, reason, 7, "clerk")).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _shifts.Open(SeedSite("Other"), -5m, 7, "clerk")).StatusCode);
    }

    [Fact]
    public void ManualOrderPayments_LandOnTheirSitesOpenShift()
    {
        var shift = _shifts.Open(Site.DefaultSiteId, 0m, 7, "clerk");
        var here = SeedManualOrder(Site.DefaultSiteId, 40m);
        var there = SeedManualOrder(SeedSite("Warehouse"), 40m);
        Assert.Equal(shift.Id, _payments.Add(here, "Cash", 40m, null, 7, "clerk").ShiftId);
        Assert.Null(_payments.Add(there, "Cash", 40m, null, 7, "clerk").ShiftId);
        Assert.Equal(40m, _shifts.Current(Site.DefaultSiteId, showExpected: true)!.ExpectedCash);
    }

    [Fact]
    public async Task ASiteThatRequiresTheRegister_SellsOnlyWhileItIsOpen()
    {
        _settings.Update(s => s.ShiftRequiredSiteIds.Add(Site.DefaultSiteId));
        var shelf = SeedLocation("Shelf");
        var ex = await Assert.ThrowsAsync<CheckoutException>(() => SellAsync(shelf, 10m, ("Card", 10m)));
        Assert.Equal(409, ex.StatusCode);

        var shift = _shifts.Open(Site.DefaultSiteId, 0m, 7, "clerk");
        var order = await SellAsync(shelf, 10m, ("Cash", 10m));
        _shifts.Close(shift.Id, 10m, null, 7, "clerk");

        // Cash can't go back while it's closed; a card refund can.
        var line = Assert.Single(_returns.Preview(order, SiteAccess.Unrestricted, Manager).Lines);
        ReturnRequest Refund(string tender) => new()
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = false }],
            Refunds = [new CounterPaymentRequest { Tender = tender, Amount = 10m }],
        };
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _returns.Return(order, Refund("Cash"), SiteAccess.Unrestricted, Manager)).StatusCode);
        _returns.Return(order, Refund("Card"), SiteAccess.Unrestricted, Manager);
    }

    [Fact]
    public async Task TheZReport_PrintsTheDrawer_AndTheJournalListsCashMovements()
    {
        var shift = _shifts.Open(Site.DefaultSiteId, 100m, 7, "clerk");
        await SellAsync(SeedLocation("Shelf"), 20m, ("Cash", 20m));
        _shifts.AddMovement(shift.Id, "Drop", 50m, "To the safe", 7, "clerk");

        var x = _shifts.Slip(shift.Id, showExpected: false);
        Assert.Equal("X REPORT", x.Title);
        Assert.DoesNotContain(x.Sections.SelectMany(s => s.Rows), r => r.Label == "Expected");

        _shifts.Close(shift.Id, 75m, null, 7, "clerk");
        var z = _shifts.Slip(shift.Id, showExpected: false);
        Assert.Equal("Z REPORT", z.Title);
        var rows = z.Sections.SelectMany(s => s.Rows).ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal("70.00", rows["Expected"]);
        Assert.Equal("75.00", rows["Counted"]);
        Assert.Equal("5.00", rows["Over"]);
        Assert.Equal("20.00", rows["Net sales"]);

        var today = DateOnly.FromDateTime(DateTime.Now);
        var journal = _reports.JournalCsv(today.AddDays(-1), today.AddDays(1), null);
        Assert.Contains(journal.Split('\n'), l => l.Contains("Cash drop") && l.Contains("-50.00") && l.Contains("To the safe"));
        Assert.Single(_shifts.List(null, today.AddDays(-1), today.AddDays(1), showExpected: true));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private async Task<int> SellAsync(int locationId, decimal price, (string Tender, decimal Amount) payment)
    {
        var product = SeedProduct("Item " + Guid.NewGuid().ToString("N")[..6]);
        var lot = SeedLot(product, locationId);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        var added = _checkout.Add(cart.Id, lot, 1, Clerk);
        _checkout.UpdateLine(cart.Id, added.Lines.Last().Id, new CounterLineUpdateRequest { UnitPrice = price }, Clerk);
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = _checkout.Get(cart.Id).Total,
            Payments = [new CounterPaymentRequest { Tender = payment.Tender, Amount = payment.Amount }],
        }, Clerk);
        return cart.Id;
    }

    private List<OrderPayment> Payments()
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.OrderPayments.AsNoTracking().OrderBy(p => p.Id).ToList();
    }

    private int SeedSite(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var site = new Site { Name = name };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    private int SeedManualOrder(int siteId, decimal total)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = "Sam " + Guid.NewGuid().ToString("N")[..6] };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Manual, Status = OrderStatus.Created, OrderDate = DateTime.UtcNow, SiteId = siteId };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, NameSnapshot = "Box", Quantity = 1, UnitSalePrice = total });
        ctx.SaveChanges();
        return order.Id;
    }

    private int SeedLocation(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int SeedProduct(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = name, SetCode = "C21", SetName = "C21" };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int SeedLot(int productId, int locationId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = 1, Condition = "NM", LocationId = locationId, UnitCost = 1m };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    { public OmniCardDbContext CreateDbContext() => new(o); }

    private sealed class DataPath(string dir) : IDataPathService
    {
        public string DataDirectory => dir;
        public string ScansDirectory => dir;
        public string TempScansDirectory => dir;
        public string SymbolsCacheDirectory => dir;
        public string LogsDirectory => dir;
        public string TradesDirectory => dir;
        public string? PendingDataDirectory => null;
        public bool IsMigrationPending => false;
        public void SetPendingDataDirectory(string path) { }
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}
