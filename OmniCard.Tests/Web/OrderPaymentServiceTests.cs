using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Payments on a manual order: store credit and gift cards spend from their ledgers, nothing is paid
/// twice over, and taking a payment off gives the money back.</summary>
public class OrderPaymentServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-orderpay-" + Guid.NewGuid().ToString("N"));
    private readonly OrderPaymentService _payments;
    private readonly StoreCreditService _credit;
    private readonly GiftCardService _giftCards;
    private readonly CounterSettingsService _settings;

    public OrderPaymentServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        var factory = new Factory(_opts);
        _credit = new StoreCreditService(factory);
        _giftCards = new GiftCardService(factory);
        _settings = new CounterSettingsService(new DataPath(_dir));
        _payments = new OrderPaymentService(factory, _credit, _giftCards, _settings);
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void SplitPayment_SpendsCreditAndGiftCard_AndRefusesMoreThanIsDue()
    {
        var (order, customer) = SeedOrder(SalesChannel.Manual, lineTotal: 50m, shipping: 5m);
        _credit.Adjust(customer, 20m, "trade-in", null, "test");
        var card = SeedGiftCard("GIFT-1234-5678", 100m);

        _payments.Add(order, "StoreCredit", 20m, null, null, "clerk");
        var gift = _payments.Add(order, "GiftCard", 30m, "gift 1234 5678", null, "clerk");
        Assert.Equal("••••5678", gift.Reference);
        Assert.Equal(card, gift.GiftCardId);

        // 55 due, 50 paid: 5 left.
        var tooMuch = Assert.Throws<CheckoutException>(() => _payments.Add(order, "Cash", 6m, null, null, "clerk"));
        Assert.Equal(409, tooMuch.StatusCode);
        _payments.Add(order, "Cash", 5m, null, null, "clerk");
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "Card", 1m, null, null, "clerk")).StatusCode);

        Assert.Equal(0m, _credit.Balance(customer));
        Assert.Equal(70m, _giftCards.Balance(card));
        var spend = _credit.Entries(customer).First();
        Assert.Equal(-20m, spend.Amount);
        Assert.Equal(order, spend.OrderId);
    }

    [Fact]
    public void StoreCredit_AndGiftCards_MustCoverThePayment()
    {
        var (order, customer) = SeedOrder(SalesChannel.Manual, lineTotal: 100m);
        _credit.Adjust(customer, 10m, "trade-in", null, "test");
        SeedGiftCard("GIFT-0000-0001", 5m);
        var disabled = SeedGiftCard("GIFT-0000-0002", 50m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.GiftCards.Single(g => g.Id == disabled).Disabled = true;
            ctx.SaveChanges();
        }

        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "StoreCredit", 11m, null, null, "c")).StatusCode);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "GiftCard", 6m, "GIFT00000001", null, "c")).StatusCode);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "GiftCard", 1m, "GIFT00000002", null, "c")).StatusCode);
        Assert.Equal(404, Assert.Throws<CheckoutException>(() => _payments.Add(order, "GiftCard", 1m, "NOSUCHCARD", null, "c")).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _payments.Add(order, "Barter", 1m, null, null, "c")).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _payments.Add(order, "Cash", 0m, null, null, "c")).StatusCode);
        Assert.Equal(10m, _credit.Balance(customer));
    }

    [Fact]
    public void TakingAPaymentOff_GivesTheMoneyBack_UntilTheOrderShips()
    {
        var (order, customer) = SeedOrder(SalesChannel.Manual, lineTotal: 40m);
        _credit.Adjust(customer, 25m, "trade-in", null, "test");
        var card = SeedGiftCard("GIFT-9999-0000", 15m);
        var credit = _payments.Add(order, "StoreCredit", 25m, null, null, "c");
        var gift = _payments.Add(order, "GiftCard", 15m, "GIFT99990000", null, "c");

        _payments.Remove(order, credit.Id, null, "c");
        _payments.Remove(order, gift.Id, null, "c");
        Assert.Equal(25m, _credit.Balance(customer));
        Assert.Equal(15m, _giftCards.Balance(card));

        var cash = _payments.Add(order, "Cash", 40m, null, null, "c");
        SetStatus(order, OrderStatus.Shipped);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Remove(order, cash.Id, null, "c")).StatusCode);
    }

    [Fact]
    public void OnlyManualOrdersTakePayments_AndAnOrderWithPaymentsCantBeDeleted()
    {
        var (marketplace, _) = SeedOrder(SalesChannel.TcgPlayer, lineTotal: 10m);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(marketplace, "Cash", 1m, null, null, "c")).StatusCode);
        var (cancelled, _) = SeedOrder(SalesChannel.Manual, lineTotal: 10m);
        SetStatus(cancelled, OrderStatus.Cancelled);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(cancelled, "Cash", 1m, null, null, "c")).StatusCode);

        var (order, _) = SeedOrder(SalesChannel.Manual, lineTotal: 10m);
        _payments.Add(order, "Card", 10m, "1234", null, "c");
        var orders = new OrderService(new Factory(_opts), new ListingService(new Factory(_opts), new Moq.Mock<ISalesSettingsService>().Object),
            new OmniCard.Tests.Services.Ebay.FakeEbayListingService(), Microsoft.Extensions.Logging.Abstractions.NullLogger<OrderService>.Instance);
        var refused = Assert.Throws<InvalidOperationException>(() => orders.DeleteOrder(order));
        Assert.Contains("payments", refused.Message);
    }

    [Fact]
    public void AWalkInCustomer_CantPayWithStoreCredit()
    {
        var (order, customer) = SeedOrder(SalesChannel.Manual, lineTotal: 10m);
        _settings.Update(s => s.WalkInCustomerId = customer);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "StoreCredit", 1m, null, null, "c")).StatusCode);
    }

    // ── Seeding ──────────────────────────────────────────────────────────────────────────────────────

    private (int Order, int Customer) SeedOrder(SalesChannel channel, decimal lineTotal, decimal shipping = 0m)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = "Sam " + Guid.NewGuid().ToString("N")[..6] };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        var order = new Order { CustomerId = customer.Id, Channel = channel, Status = OrderStatus.Created, OrderDate = DateTime.UtcNow, ShippingChargedToBuyer = shipping };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, NameSnapshot = "Play Booster Box", Quantity = 1, UnitSalePrice = lineTotal });
        ctx.SaveChanges();
        return (order.Id, customer.Id);
    }

    private void SetStatus(int orderId, OrderStatus status)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Orders.Single(o => o.Id == orderId).Status = status;
        ctx.SaveChanges();
    }

    private int SeedGiftCard(string code, decimal balance)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var card = new GiftCard { Code = GiftCards.Normalize(code)! };
        ctx.GiftCards.Add(card);
        ctx.SaveChanges();
        ctx.GiftCardEntries.Add(GiftCardService.NewEntry(card.Id, balance, "seed", null, "test", null));
        ctx.SaveChanges();
        return card.Id;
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
