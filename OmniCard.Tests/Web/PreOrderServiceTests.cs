using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Purchasing;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Pre-orders: booked for a named customer, stock set aside in booking order (on booking, on receipt, on
/// request), deposits, pickup at the counter (partial pickups move the rest on), cancel with a refund, and low stock
/// counting what's promised.</summary>
public class PreOrderServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-preorders-" + Guid.NewGuid().ToString("N"));
    private readonly PreOrderService _preOrders;
    private readonly OrderPaymentService _payments;
    private readonly PurchasingService _purchasing;
    private readonly SellableStockService _stock;
    private readonly CounterSettingsService _settings;
    private static readonly SiteAccess All = SiteAccess.Unrestricted;
    private static readonly PreOrderClerk Clerk = new(3, "clerk", CanOverridePrice: false, CanRefund: false);
    private static readonly PreOrderClerk Manager = new(4, "manager", CanOverridePrice: true, CanRefund: true);

    public PreOrderServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();

        var factory = new Factory(_opts);
        _settings = new CounterSettingsService(new DataPath(_dir));
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        var credit = new StoreCreditService(factory);
        var giftCards = new GiftCardService(factory);
        var listings = new ListingService(factory, new Moq.Mock<ISalesSettingsService>().Object);
        _stock = new SellableStockService(factory);
        _preOrders = new PreOrderService(factory, _stock, _settings, credit, giftCards, listings, new FakeEbayListingService(),
            NullLogger<PreOrderService>.Instance);
        _payments = new OrderPaymentService(factory, credit, giftCards, _settings);
        _purchasing = new PurchasingService(factory, preOrders: _preOrders);
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Booking_WaitsForStock_ThenAReceiptSetsCopiesAsideInBookingOrder()
    {
        var shelf = Location("Back room");
        var box = Product("Foundations Play Booster Box", sellPrice: 120m);
        var alice = Customer("Alice");
        var bob = Customer("Bob");
        var first = Book(alice, box, 2);
        var second = Book(bob, box, 2);
        Assert.Equal("Waiting", first.Status);
        Assert.Equal(240m, first.Subtotal);
        Assert.Equal(264m, first.Total); // 10% tax, an estimate until pickup

        var po = _purchasing.Create(new PurchaseOrderCreateRequest(null, Supplier("Alliance"), shelf, null, null, 0m, 0m, null), All, new Purchaser(1, "buyer"));
        po = _purchasing.AddLine(po.Id, new PurchaseOrderLineRequest(box, 3, 90m), All);
        var received = _purchasing.Receive(po.Id, new PurchaseReceiveRequest(po.Lines[0].Id, null, 3, null, false), All, new Purchaser(1, "buyer"));

        Assert.Equal([(first.Id, "Alice", 2), (second.Id, "Bob", 1)],
            received.PreOrders.Select(a => (a.OrderId, a.CustomerName, a.Quantity)).ToList());
        Assert.Equal("Ready", _preOrders.Get(first.Id, All).Status);
        var bobs = _preOrders.Get(second.Id, All);
        Assert.Equal("PartlyReady", bobs.Status);
        var item = Assert.Single(bobs.Items);
        Assert.Equal((2, 1, 1), (item.Quantity, item.SetAside, item.Waiting));
        Assert.Equal("Back room", Assert.Single(item.Places).LocationName);

        // Set-aside copies are reserved: the counter can't sell them.
        using var ctx = new OmniCardDbContext(_opts);
        var lot = ctx.Lots.Single(l => l.ProductId == box);
        Assert.Equal(0, _stock.Available(lot.Id));
        // Open pre-orders are neither carts nor on the board.
        var order = ctx.Orders.Single(o => o.Id == first.Id);
        Assert.False(CheckoutService.IsOpenCart(order));
        Assert.True(order.IsOpenPreOrder);
    }

    [Fact]
    public void Booking_WithStockOnHand_SetsItAsideAtOnce_AndNeedsANamedCustomerAndSealedProduct()
    {
        var box = Product("Bundle", sellPrice: 50m);
        AddLot(box, 1, Location("Shelf"));
        var booked = Book(Customer("Cara"), box, 1);
        Assert.Equal("Ready", booked.Status);

        var walkIn = Customer("Walk-in");
        _settings.SetWalkIn(Load<Customer>(walkIn));
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => Book(walkIn, box, 1)).StatusCode);

        var single = Product("Sol Ring", sellPrice: 1m, category: ProductCategory.Single);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => Book(Customer("Dan"), single, 1)).StatusCode);

        // A price other than the shelf price needs the right to change prices.
        var refused = Assert.Throws<CheckoutException>(() => _preOrders.Create(new PreOrderCreateRequest
        {
            CustomerId = Customer("Eve"), Items = [new PreOrderItemRequest(box, 1, 40m)],
        }, All, Clerk));
        Assert.Equal(403, refused.StatusCode);
        var discounted = _preOrders.Create(new PreOrderCreateRequest
        {
            CustomerId = Customer("Fay"), Items = [new PreOrderItemRequest(box, 1, 40m)],
        }, All, Manager);
        Assert.Equal(40m, discounted.Subtotal);
        Assert.Equal("Waiting", discounted.Status); // the only copy went to Cara, booked first
    }

    [Fact]
    public async Task PickUp_PaysWhatsDueAfterTheDeposit_AndSellsTheCopies()
    {
        var box = Product("Play Booster Box", sellPrice: 120m);
        var lot = AddLot(box, 2, Location("Shelf"));
        var booked = Book(Customer("Gus"), box, 2);
        _payments.Add(booked.Id, "Card", 50m, "1234", 3, "clerk");
        // A deposit is at most the price before tax.
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(booked.Id, "Cash", 200m, null, 3, "clerk")).StatusCode);

        var view = _preOrders.Get(booked.Id, All);
        Assert.Equal(50m, view.Paid);
        var pickUp = view.PickUp!;
        Assert.Equal((264m, 214m, false), (pickUp.Total, pickUp.Due, pickUp.Partial));

        var result = await _preOrders.PickUp(booked.Id, new PreOrderPickUpRequest
        {
            ExpectedTotal = 264m, Payments = [new CounterPaymentRequest { Tender = "Cash", Amount = 220m }],
        }, All, Clerk);
        Assert.Equal((264m, 6m, (int?)null), (result.Total, result.Change, result.RestOrderId));

        using var ctx = new OmniCardDbContext(_opts);
        var order = ctx.Orders.Single(o => o.Id == booked.Id);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Equal(24m, order.TaxTotal);
        Assert.False(ctx.Lots.Any(l => l.Id == lot));
        Assert.Equal(2, ctx.Movements.Where(m => m.Type == MovementType.Sell).Sum(m => m.Quantity));
        Assert.Equal(264m, ctx.OrderPayments.Where(p => p.OrderId == booked.Id).AsEnumerable().Sum(p => p.Amount));
        Assert.Equal("PickedUp", _preOrders.Get(booked.Id, All).Status);
    }

    [Fact]
    public async Task PickUp_OfWhatsHere_MovesTheRestAndMoneyBeyondItToANewPreOrder()
    {
        var box = Product("Collector Booster Box", sellPrice: 100m);
        AddLot(box, 1, Location("Shelf"));
        var booked = Book(Customer("Hal"), box, 3);
        _payments.Add(booked.Id, "Cash", 300m, null, 3, "clerk"); // paid in full ahead

        var pickUp = _preOrders.Get(booked.Id, All).PickUp!;
        Assert.Equal((110m, 0m, 190m, true), (pickUp.Total, pickUp.Due, pickUp.MovesOn, pickUp.Partial));

        var result = await _preOrders.PickUp(booked.Id, new PreOrderPickUpRequest { ExpectedTotal = 110m }, All, Clerk);
        var rest = _preOrders.Get(result.RestOrderId!.Value, All);
        Assert.Equal(("Waiting", 2, 190m), (rest.Status, rest.Items.Single().Quantity, rest.Paid));
        Assert.Equal(booked.BookedAt, rest.BookedAt); // keeps its place in the queue
        Assert.Equal(110m, _preOrders.Get(booked.Id, All).Paid);
    }

    [Fact]
    public void Cancel_ReleasesTheCopies_AndRefundsWhatItIsTold()
    {
        var box = Product("Commander Deck", sellPrice: 45m);
        var lot = AddLot(box, 1, Location("Shelf"));
        var ivy = Customer("Ivy");
        var booked = Book(ivy, box, 1);
        _payments.Add(booked.Id, "Cash", 20m, null, 3, "clerk");

        Assert.Equal(403, Assert.Throws<CheckoutException>(() =>
            _preOrders.Cancel(booked.Id, new PreOrderCancelRequest { Refund = 20m }, All, Clerk)).StatusCode);
        var cancelled = _preOrders.Cancel(booked.Id, new PreOrderCancelRequest { Refund = 15m, Tender = "StoreCredit" }, All, Manager);

        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(5m, cancelled.Paid); // the rest is kept
        Assert.Equal(15m, cancelled.CustomerCredit);
        Assert.Equal(1, _stock.Available(lot));
    }

    [Fact]
    public void Allocation_ReleasesCopiesThatAreGone_AndFewerCopiesReleaseSetAsideOnes()
    {
        var box = Product("Prerelease Pack", sellPrice: 30m);
        var shelf = Location("Shelf");
        var lot = AddLot(box, 2, shelf);
        var booked = Book(Customer("Jo"), box, 2);
        Assert.Equal("Ready", booked.Status);

        var fewer = _preOrders.SetItem(booked.Id, box, new PreOrderItemUpdateRequest(1, null), All, Clerk);
        Assert.Equal((1, 1), (fewer.Items.Single().Quantity, fewer.Items.Single().SetAside));
        Assert.Equal(1, _stock.Available(lot));

        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Remove(ctx.Lots.Single(l => l.Id == lot));
            ctx.SaveChanges();
        }
        _preOrders.Allocate(null, All);
        Assert.Equal("Waiting", _preOrders.Get(booked.Id, All).Status);

        // New stock elsewhere at the site is found by Allocate.
        AddLot(box, 1, shelf);
        var given = Assert.Single(_preOrders.Allocate(null, All));
        Assert.Equal((booked.Id, 1), (given.OrderId, given.Quantity));
    }

    [Fact]
    public void LowStock_TakesPreOrderedCopiesOffOnHand()
    {
        var box = Product("Draft Booster Box", sellPrice: 100m);
        AddLot(box, 4, Location("Shelf"));
        _purchasing.SetReorderPoint(box, Site.DefaultSiteId, new ReorderPointRequest(2, 6, null), All);
        Assert.Empty(_purchasing.LowStock(null));

        Book(Customer("Kim"), box, 3);
        var row = Assert.Single(_purchasing.LowStock(null));
        Assert.Equal((4, 3, 5), (row.OnHand, row.PreOrdered, row.Suggested));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private PreOrderDto Book(int customerId, int productId, int quantity) =>
        _preOrders.Create(new PreOrderCreateRequest { CustomerId = customerId, Items = [new PreOrderItemRequest(productId, quantity, null)] },
            All, Clerk);

    private T Load<T>(int id) where T : class
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Set<T>().Find(id)!;
    }

    private int Product(string name, decimal? sellPrice, ProductCategory category = ProductCategory.Box)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = CardGame.Mtg, Category = category, Name = name, SellPrice = sellPrice };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int Customer(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = name };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        return customer.Id;
    }

    private int Location(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var box = new StorageContainer { Name = name, SiteId = Site.DefaultSiteId };
        ctx.StorageContainers.Add(box);
        ctx.SaveChanges();
        return box.Id;
    }

    private int Supplier(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var supplier = new Supplier { Name = name };
        ctx.Suppliers.Add(supplier);
        ctx.SaveChanges();
        return supplier.Id;
    }

    private int AddLot(int productId, int quantity, int locationId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, LocationId = locationId, UnitCost = 50m };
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
