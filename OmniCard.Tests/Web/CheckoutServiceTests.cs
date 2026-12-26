using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Sales ▸ Counter: carts reserve stock, prices/discounts follow permissions, and paying records the
/// payments, store credit and stock in one go.</summary>
public class CheckoutServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-checkout-" + Guid.NewGuid().ToString("N"));
    private readonly CheckoutService _checkout;
    private readonly CounterSettingsService _settings;
    private readonly StoreCreditService _credit;
    private readonly GiftCardService _giftCards;
    private readonly RecordingEbay _ebay = new();
    private static readonly Cashier Clerk = new(null, "clerk", CanDiscount: false, CanOverridePrice: false);
    private static readonly Cashier Manager = new(null, "manager", CanDiscount: true, CanOverridePrice: true);

    public CheckoutServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();

        var factory = new Factory(_opts);
        _settings = new CounterSettingsService(new DataPath(_dir));
        _credit = new StoreCreditService(factory);
        var listings = new ListingService(factory, new Moq.Mock<ISalesSettingsService>().Object);
        _giftCards = new GiftCardService(factory);
        _checkout = new CheckoutService(factory, new SellableStockService(factory), _settings, _credit, _giftCards, listings, _ebay,
            NullLogger<CheckoutService>.Instance);
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void NewCart_IsAWalkInSale_ThatStaysOffTheBoard_AndReservesItsCopies()
    {
        var box = SeedSealed("Play Booster Box", quantity: 2, shelfPrice: 120m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);

        Assert.True(cart.WalkIn);
        Assert.Equal("Walk-in", cart.CustomerName);
        cart = _checkout.Add(cart.Id, box, 2, Clerk);
        Assert.Equal(240m, cart.Total);

        // A second cart can't take the same copies.
        var other = _checkout.Create(Site.DefaultSiteId, Clerk);
        var refused = Assert.Throws<CheckoutException>(() => _checkout.Add(other.Id, box, 1, Clerk));
        Assert.Equal(409, refused.StatusCode);
        Assert.Empty(_checkout.Search("booster", Site.DefaultSiteId));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.True(CheckoutService.IsOpenCart(ctx.Orders.Single(o => o.Id == cart.Id)));
        // Both carts share one walk-in customer.
        Assert.Single(ctx.Customers);
    }

    [Fact]
    public void AStaleWalkInId_NeverMakesARealCustomerTheWalkIn()
    {
        int real;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Customers.Add(new Customer { Name = "Riley" });
            ctx.SaveChanges();
            real = ctx.Customers.Single().Id;
        }
        // Settings kept from another database, naming this customer as the walk-in.
        _settings.Update(s => { s.WalkInCustomerId = real; s.WalkInCustomerCreatedAt = new DateTime(2020, 1, 1); });

        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Assert.True(cart.WalkIn);
        Assert.NotEqual(real, cart.CustomerId);
        Assert.False(_checkout.SetCustomer(cart.Id, real).WalkIn);

        // Settings saved before the creation time was kept still find a customer named Walk-in, and keep it.
        _settings.Update(s => s.WalkInCustomerCreatedAt = null);
        Assert.Equal(cart.CustomerId, _checkout.Create(Site.DefaultSiteId, Clerk).CustomerId);
        Assert.NotNull(_settings.Get().WalkInCustomerCreatedAt);
    }

    [Fact]
    public void AddingTheSameLotAgain_JoinsItsLine()
    {
        var box = SeedSealed("Play Booster Box", quantity: 3, shelfPrice: 100m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.Add(cart.Id, box, 1, Clerk);
        cart = _checkout.Add(cart.Id, box, 1, Clerk);

        var line = Assert.Single(cart.Lines);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(3, line.Available);
    }

    [Fact]
    public void ListedCopy_SellsAtItsListedPrice_UnlistedSingle_AtMarketTimesCondition()
    {
        var listed = SeedSingle("Sol Ring", listedPrice: 2.50m);
        var sealedUnpriced = SeedSealed("Mystery Box", quantity: 1, shelfPrice: null, market: 40m);

        var stock = _checkout.Search("sol", Site.DefaultSiteId);
        Assert.Equal(2.50m, Assert.Single(stock).Price);
        Assert.Equal("Manual", stock[0].ListingChannel);
        Assert.Equal(40m, Assert.Single(_checkout.Search("mystery", Site.DefaultSiteId)).Price);
    }

    [Fact]
    public void DiscountsAndPriceChanges_NeedTheirPermissions()
    {
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);
        var line = cart.Lines[0].Id;

        Assert.Equal(403, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { Discount = 5m }, Clerk)).StatusCode);
        Assert.Equal(403, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { UnitPrice = 90m }, Clerk)).StatusCode);
        Assert.Equal(403, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Clerk)).StatusCode);

        cart = _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { UnitPrice = 90m, Discount = 5m }, Manager);
        Assert.True(cart.Lines[0].PriceOverridden);
        Assert.Equal(85m, cart.Total);
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Manager);
        Assert.Equal(8.50m, cart.CartDiscount);
        Assert.Equal(76.50m, cart.Total);
        // Anyone may name the cart; taking the tax off a line needs the discount permission.
        Assert.Equal("Sam", _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { Note = " Sam " }, Clerk).Note);
        Assert.Equal(403, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { Taxable = false }, Clerk)).StatusCode);
        Assert.False(_checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { Taxable = false }, Manager).Lines[0].Taxable);
        Assert.True(_checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { Taxable = true }, Clerk).Lines[0].Taxable);
        Assert.False(cart.Lines[0].Unpriced);
    }

    [Fact]
    public void AnUnpricedCopy_CanBePricedByAnyCashier()
    {
        var lot = SeedSealed("Odd Promo Pack", quantity: 1, shelfPrice: null);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, lot, 1, Clerk);
        Assert.Equal(0m, cart.Lines[0].UnitPrice);
        Assert.True(cart.Lines[0].Unpriced);

        cart = _checkout.UpdateLine(cart.Id, cart.Lines[0].Id, new CounterLineUpdateRequest { UnitPrice = 4m }, Clerk);
        Assert.Equal(4m, cart.Total);
    }

    [Fact]
    public async Task Complete_TaxesTheSite_TakesCashWithChange_AndTakesTheStockOut()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 8.25m, TaxSingles = false });
        var box = SeedSealed("Play Booster Box", quantity: 2, shelfPrice: 100m);
        var single = SeedSingle("Sol Ring", listedPrice: 2m);
        var cart = _checkout.Create(Site.DefaultSiteId, Manager);
        _checkout.Add(cart.Id, box, 1, Manager);
        cart = _checkout.Add(cart.Id, single, 1, Manager);

        // Sealed taxed (100 × 8.25 % = 8.25), the single not (site setting).
        Assert.Equal(8.25m, cart.Tax);
        Assert.Equal(110.25m, cart.Total);

        var result = await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 110.25m,
            Payments = [new CounterPaymentRequest { Tender = "Card", Amount = 50m }, new CounterPaymentRequest { Tender = "Cash", Amount = 70m }],
        }, Manager);

        Assert.Equal(9.75m, result.Change);
        using var ctx = new OmniCardDbContext(_opts);
        var order = ctx.Orders.Single(o => o.Id == cart.Id);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.NotNull(order.CompletedAt);
        Assert.Equal(8.25m, order.TaxTotal);
        Assert.Equal(8.25m, order.TaxRate);
        var payments = ctx.OrderPayments.Where(p => p.OrderId == order.Id).OrderBy(p => p.Id).ToList();
        Assert.Equal([PaymentTender.Card, PaymentTender.Cash], payments.Select(p => p.Tender));
        Assert.Equal(60.25m, payments[1].Amount);
        Assert.Equal(70m, payments[1].Tendered);
        Assert.Equal(1, ctx.Lots.Single(l => l.Id == box).Quantity);
        Assert.False(ctx.Lots.Any(l => l.Id == single));
        Assert.Equal(ListingStatus.Sold, ctx.Listings.Single().Status);
        Assert.Equal(2, ctx.Movements.Count(m => m.Type == MovementType.Sell));
        Assert.All(ctx.OrderLines.Where(l => l.OrderId == order.Id), l => Assert.NotNull(l.StockRecordedAt));
        Assert.Empty(_checkout.Drafts(Site.DefaultSiteId));
    }

    [Fact]
    public async Task Complete_SellMovements_CarryTheNetPrice_AfterTheCartDiscount()
    {
        var a = SeedSealed("Box A", quantity: 3, shelfPrice: 10m);
        var cart = _checkout.Create(Site.DefaultSiteId, Manager);
        _checkout.Add(cart.Id, a, 3, Manager);
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountAmount = 1m }, Manager);
        Assert.Equal(29m, cart.Total);

        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 29m, Payments = [new CounterPaymentRequest { Tender = "Cash", Amount = 29m }],
        }, Manager);

        using var ctx = new OmniCardDbContext(_opts);
        var sell = ctx.Movements.Single(m => m.Type == MovementType.Sell);
        Assert.Equal(3, sell.Quantity);
        Assert.Equal(9.6667m, sell.UnitValue);
        var line = ctx.OrderLines.Single();
        Assert.Equal(1m, line.CartDiscountShare);
        Assert.Equal(1m, ctx.Orders.Single().DiscountTotal);
    }

    [Fact]
    public async Task Complete_RefusesAMovedTotal_ShortPayment_AndCardOverpayment()
    {
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);

        async Task<int> Fails(decimal expected, params CounterPaymentRequest[] payments) =>
            (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
                new CounterCompleteRequest { ExpectedTotal = expected, Payments = payments }, Clerk))).StatusCode;

        Assert.Equal(409, await Fails(90m, new CounterPaymentRequest { Tender = "Cash", Amount = 100m }));
        Assert.Equal(400, await Fails(100m, new CounterPaymentRequest { Tender = "Cash", Amount = 99m }));
        Assert.Equal(400, await Fails(100m, new CounterPaymentRequest { Tender = "Card", Amount = 120m }));
        Assert.Equal(400, await Fails(100m, new CounterPaymentRequest { Tender = "Gold", Amount = 100m }));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(1, ctx.Lots.Single().Quantity);
        Assert.Empty(ctx.OrderPayments);
    }

    [Fact]
    public async Task StoreCredit_NeedsANamedCustomer_WithTheBalance_AndIsSpentFromTheLedger()
    {
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);
        var credit = new CounterPaymentRequest { Tender = "StoreCredit", Amount = 60m };
        var cash = new CounterPaymentRequest { Tender = "Cash", Amount = 40m };

        Assert.Equal(400, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 100m, Payments = [credit, cash] }, Clerk))).StatusCode);

        int customer;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            customer = ctx.Customers.Add(new Customer { Name = "Sam" }).Entity.Id;
            ctx.SaveChanges();
            customer = ctx.Customers.Single(c => c.Name == "Sam").Id;
        }
        _credit.Adjust(customer, 50m, "trade-in", null, "admin");
        cart = _checkout.SetCustomer(cart.Id, customer);
        Assert.Equal(50m, cart.CustomerCredit);

        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 100m, Payments = [credit, cash] }, Clerk))).StatusCode);

        var result = await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 100m,
            Payments = [new CounterPaymentRequest { Tender = "StoreCredit", Amount = 50m }, new CounterPaymentRequest { Tender = "Cash", Amount = 50m }],
        }, Clerk);

        Assert.Equal(0m, result.CustomerCredit);
        Assert.Equal(0m, _credit.Balance(customer));
        var spend = _credit.Entries(customer).First();
        Assert.Equal((StoreCreditType.OrderRedemption, -50m, 0m), (spend.Type, spend.Amount, spend.BalanceAfter));
        Assert.Equal(cart.Id, spend.OrderId);
    }

    [Fact]
    public void TaxExemptCustomer_MakesTheSaleTaxExempt()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        int customer;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Customers.Add(new Customer { Name = "Reseller", TaxExempt = true });
            ctx.SaveChanges();
            customer = ctx.Customers.Single().Id;
        }
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);
        Assert.Equal(110m, cart.Total);

        cart = _checkout.SetCustomer(cart.Id, customer);
        Assert.True(cart.TaxExempt);
        Assert.Equal(100m, cart.Total);

        cart = _checkout.SetCustomer(cart.Id, null);
        Assert.False(cart.TaxExempt);
        Assert.True(cart.WalkIn);
    }

    [Fact]
    public void TakingTheTaxOffByHand_NeedsTheDiscountPermission()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);

        var refused = Assert.Throws<CheckoutException>(() => _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { TaxExempt = true }, Clerk));
        Assert.Equal(403, refused.StatusCode);
        // Sending the value it already has is not a change.
        Assert.Equal(110m, _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { TaxExempt = false, Note = "Sam" }, Clerk).Total);

        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { TaxExempt = true }, Manager);
        Assert.Equal(100m, cart.Total);
    }

    [Fact]
    public async Task Complete_RefusesACopyTakenSince_AndCompletedSalesCantChange()
    {
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Single().IsMissing = true;
            ctx.SaveChanges();
        }
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 100m, Payments = [new() { Tender = "Cash", Amount = 100m }] }, Clerk))).StatusCode);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Single().IsMissing = false;
            ctx.SaveChanges();
        }
        await _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 100m, Payments = [new() { Tender = "Cash", Amount = 100m }] }, Clerk);

        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _checkout.RemoveLine(cart.Id, cart.Lines[0].Id)).StatusCode);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _checkout.Discard(cart.Id, Clerk)).StatusCode);
        Assert.Equal("Completed", _checkout.Get(cart.Id).Status);
        Assert.Equal(100m, _checkout.Get(cart.Id).Total);
    }

    [Fact]
    public async Task Complete_EndsALiveEbayListing_OfACopySoldAtTheCounter()
    {
        var single = SeedSingle("Sol Ring", listedPrice: 2m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.EbayListings.Add(new EbayListing { LotId = single, EbayItemId = "123", Status = EbayListingStatus.Active });
            ctx.SaveChanges();
        }
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, single, 1, Clerk);

        await _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 2m, Payments = [new() { Tender = "Cash", Amount = 2m }] }, Clerk);

        Assert.Equal(["123"], _ebay.Ended);
    }

    [Fact]
    public void AbandonedCarts_AreDropped_AfterADay()
    {
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Orders.Single(o => o.Id == cart.Id).CreatedAt = DateTime.UtcNow.AddDays(-2);
            ctx.SaveChanges();
        }

        Assert.Equal(1, _checkout.PurgeAbandoned());
        Assert.Single(_checkout.Search("booster", Site.DefaultSiteId));
    }

    [Fact]
    public void CopiesAtAnotherSite_AreNotSoldHere()
    {
        int other;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Sites.Add(new Site { Name = "Shop" });
            ctx.SaveChanges();
            other = ctx.Sites.Single(s => s.Name == "Shop").Id;
        }
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m, siteId: other);

        Assert.Empty(_checkout.Search("booster", Site.DefaultSiteId));
        Assert.Single(_checkout.Search("booster", other));
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _checkout.Add(cart.Id, box, 1, Clerk)).StatusCode);
    }

    [Fact]
    public async Task Receipt_ShowsDiscountTaxTendersAndChange_WithoutAShipToBlock()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m, Label = "Sales tax" });
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Manager).Id, box, 1, Manager);
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountAmount = 10m }, Manager);
        Assert.Equal(99m, cart.Total);
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 99m, Payments = [new() { Tender = "Cash", Amount = 100m }],
        }, Manager);

        var factory = new Factory(_opts);
        var sales = new Moq.Mock<ISalesSettingsService>();
        sales.Setup(x => x.GetCompany()).Returns(new CompanyProfile());
        sales.Setup(x => x.GetReceipt()).Returns(new ReceiptSettings { ShowPrices = false });
        var orders = new OrderService(factory, new ListingService(factory, sales.Object), new FakeEbayListingService(),
            NullLogger<OrderService>.Instance);
        var doc = new ReceiptService(orders, new CustomerService(factory), sales.Object, new DataPath(_dir)).BuildReceipt(cart.Id);

        Assert.True(doc.IsCounterSale);
        Assert.True(doc.ShowPrices); // a counter receipt always shows what was paid
        Assert.Null(doc.CustomerAddressBlock);
        Assert.Equal("manager", doc.CashierName);
        Assert.Equal(99m, doc.GrandTotal);
        var rows = ReceiptTotals.Rows(doc).Select(r => $"{r.Label}: {r.Amount}").ToList();
        Assert.Equal(["Items: $100.00", "Discount: -$10.00", "Sales tax 10%: $9.00", "Total: $99.00", "Cash: $100.00", "Change: $1.00"], rows);
        Assert.DoesNotContain("Ship to", OmniCard.Web.Services.ReceiptHtmlRenderer.Render(doc));
    }

    [Fact]
    public async Task Departments_TaxEachLineAtTheirOwnRate_AndTheSaleKeepsWhatItWasSoldAt()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 8.25m, Label = "Sales tax" });
        SetDepartment(Departments.Events, rate: 0m);        // tax-exempt entries
        SetDepartment(Departments.Concessions, rate: 5m);   // reduced rate
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);   // TCG Sealed: the site's rate
        var entry = SeedSealed("FNM entry", quantity: 5, shelfPrice: 20m, department: Departments.Events);
        var soda = SeedSealed("Soda", quantity: 5, shelfPrice: 10m, department: Departments.Concessions);

        var cart = _checkout.Create(Site.DefaultSiteId, Manager);
        _checkout.Add(cart.Id, box, 1, Manager);
        _checkout.Add(cart.Id, entry, 1, Manager);
        cart = _checkout.Add(cart.Id, soda, 1, Manager);

        // 100 × 8.25 % + 20 × 0 % + 10 × 5 % = 8.25 + 0 + 0.50.
        Assert.Equal(8.75m, cart.Tax);
        Assert.Equal(138.75m, cart.Total);
        Assert.Equal([8.25m, 0m, 5m], cart.Lines.Select(l => l.TaxRatePercent));
        Assert.Equal(["TCG Sealed", "Events & Tournaments", "Snacks & Drinks"], cart.Lines.Select(l => l.Department));
        Assert.Equal([5m, 8.25m], cart.TaxGroups.Select(g => g.RatePercent));

        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 138.75m, Payments = [new() { Tender = "Cash", Amount = 140m }],
        }, Manager);

        // Renaming a department and changing rates later leaves the sale as it was.
        SetDepartment(Departments.Concessions, rate: 10m, name: "Food");
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId].RatePercent = 9m);
        var done = _checkout.Get(cart.Id);
        Assert.Equal(8.75m, done.Tax);
        Assert.Equal(138.75m, done.Total);
        Assert.Equal("Snacks & Drinks", done.Lines[2].Department);

        using var ctx = new OmniCardDbContext(_opts);
        var lines = ctx.OrderLines.Where(l => l.OrderId == cart.Id).OrderBy(l => l.Id).ToList();
        Assert.Equal([Departments.TcgSealedId, 5, 7], lines.Select(l => l.DepartmentId ?? 0));
        Assert.Equal(["TCG Sealed", "Events & Tournaments", "Snacks & Drinks"], lines.Select(l => l.DepartmentNameSnapshot));
        Assert.Equal([8.25m, 0m, 5m], lines.Select(l => l.TaxRatePercent ?? -1m));
        Assert.Equal([8.25m, 0m, 0.50m], lines.Select(l => l.TaxAmount ?? -1m));

        // The receipt shows one tax row per rate.
        var factory = new Factory(_opts);
        var sales = new Moq.Mock<ISalesSettingsService>();
        sales.Setup(x => x.GetCompany()).Returns(new CompanyProfile());
        sales.Setup(x => x.GetReceipt()).Returns(new ReceiptSettings());
        var orders = new OrderService(factory, new ListingService(factory, sales.Object), new FakeEbayListingService(),
            NullLogger<OrderService>.Instance);
        var doc = new ReceiptService(orders, new CustomerService(factory), sales.Object, new DataPath(_dir)).BuildReceipt(cart.Id);
        var rows = ReceiptTotals.Rows(doc).Select(r => $"{r.Label}: {r.Amount}").ToList();
        Assert.Contains("Sales tax 5%: $0.50", rows);
        Assert.Contains("Sales tax 8.25%: $8.25", rows);
    }

    [Fact]
    public void TaxExemptSale_BeatsADepartmentsRate()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 8m });
        SetDepartment(Departments.Concessions, rate: 5m);
        var soda = SeedSealed("Soda", quantity: 1, shelfPrice: 10m, department: Departments.Concessions);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Manager).Id, soda, 1, Manager);
        Assert.Equal(0.50m, cart.Tax);
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { TaxExempt = true }, Manager);
        Assert.Equal(0m, cart.Tax);
    }

    private void SetDepartment(string key, decimal? rate, string? name = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var department = ctx.Departments.Single(d => d.SystemKey == key);
        department.TaxRatePercent = rate;
        if (name is not null) department.Name = name;
        ctx.SaveChanges();
    }

    [Fact]
    public async Task GiftCard_SoldUntaxedAndUndiscounted_IsLoadedOnlyWhenPaid()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Create(Site.DefaultSiteId, Manager);
        _checkout.Add(cart.Id, box, 1, Manager);
        cart = _checkout.AddGiftCard(cart.Id, "gc 1234-5678", 50m, Manager);
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Manager);

        var card = cart.Lines.Single(l => l.Category == "GiftCard");
        Assert.Equal("GC12-3456-78", card.GiftCardCode);
        Assert.False(card.Taxable);
        Assert.Equal(0m, card.CartShare);              // 10 % comes off the box only
        Assert.Equal(10m, cart.CartDiscount);
        Assert.Equal(90m * 1.10m + 50m, cart.Total);   // 99 + 50
        Assert.Equal(400, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, card.Id, new CounterLineUpdateRequest { Discount = 5m }, Manager)).StatusCode);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _checkout.AddGiftCard(cart.Id, "GC12345678", 5m, Manager)).StatusCode);

        var loaded = _giftCards.Find("GC12345678")!;
        Assert.Equal(0m, _giftCards.Balance(loaded.Id)); // not paid for yet

        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 149m, Payments = [new() { Tender = "Card", Amount = 149m }],
        }, Manager);

        Assert.Equal(50m, _giftCards.Balance(loaded.Id));
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Single(ctx.Movements.Where(m => m.Type == MovementType.Sell)); // only the box left stock
    }

    [Fact]
    public async Task GiftCard_PaysUpToItsBalance_AndOnlyItsLastFourGoOnRecord()
    {
        var card = SeedGiftCard("ABCD-EFGH-2345", 30m);
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);

        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 100m,
            Payments = [new() { Tender = "GiftCard", Amount = 40m, Reference = "abcdefgh2345" }, new() { Tender = "Cash", Amount = 60m }],
        }, Clerk))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 100m,
            Payments = [new() { Tender = "GiftCard", Amount = 30m, Reference = "ZZZZZZZZ" }, new() { Tender = "Cash", Amount = 70m }],
        }, Clerk))).StatusCode);

        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 100m,
            Payments = [new() { Tender = "GiftCard", Amount = 30m, Reference = "abcd-efgh-2345" }, new() { Tender = "Cash", Amount = 70m }],
        }, Clerk);

        Assert.Equal(0m, _giftCards.Balance(card));
        Assert.Equal(cart.Id, _giftCards.Entries(card).First().OrderId);
        using var ctx = new OmniCardDbContext(_opts);
        var payment = ctx.OrderPayments.Single(p => p.Tender == PaymentTender.GiftCard);
        Assert.Equal("••••2345", payment.Reference);
        Assert.Equal(card, payment.GiftCardId);
    }

    [Fact]
    public async Task DisabledGiftCard_CantBeSpentOrLoaded()
    {
        var card = SeedGiftCard("LOST12345", 20m);
        _giftCards.SetDisabled(card, true);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _checkout.AddGiftCard(cart.Id, "LOST12345", 5m, Clerk)).StatusCode);

        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 10m);
        _checkout.Add(cart.Id, box, 1, Clerk);
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 10m, Payments = [new() { Tender = "GiftCard", Amount = 10m, Reference = "LOST12345" }],
        }, Clerk))).StatusCode);
    }

    [Fact]
    public void NewGiftCardNumbers_AreSixteenUnambiguousCharacters()
    {
        var cart = _checkout.AddGiftCard(_checkout.Create(Site.DefaultSiteId, Clerk).Id, null, 25m, Clerk);
        var code = cart.Lines.Single().GiftCardCode!;
        Assert.Matches("^[2-9A-HJ-KM-NP-Z]{4}(-[2-9A-HJ-KM-NP-Z]{4}){3}$", code);
        Assert.Null(GiftCards.Normalize("abc"));
        Assert.Null(GiftCards.Normalize("ABCD$EFGH"));
        Assert.Equal("ABCDEFGH", GiftCards.Normalize(" abcd-efgh "));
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

    // ── Seeding ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void PriceOverrides_AreAudited_WithTheApprovingManager()
    {
        var box = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, box, 1, Clerk);
        var line = cart.Lines[0].Id;

        var refused = Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { UnitPrice = 90m }, Clerk));
        Assert.Equal(OmniCard.Shared.Security.Permissions.SalesCounterPrice, refused.Approval);

        var approved = Clerk with
        {
            CanOverridePrice = true,
            Approval = new OmniCard.Web.Services.Staff.StaffApproval(9, "Morgan", OmniCard.Shared.Security.Permissions.SalesCounterPrice),
        };
        _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { UnitPrice = 90m }, approved);
        // A price change by someone who may make it is written down too, without an approver.
        _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { UnitPrice = 85m }, Manager);

        using var ctx = new OmniCardDbContext(_opts);
        var entries = ctx.AuditEvents.OrderBy(a => a.Id).ToList();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal(OmniCard.Shared.Security.AuditKinds.PriceOverride, e.Kind));
        Assert.Equal(("clerk", "Morgan", 90m), (entries[0].UserName, entries[0].ApprovedByName, entries[0].Amount!.Value));
        Assert.Equal(("manager", (string?)null, 85m), (entries[1].UserName, entries[1].ApprovedByName, entries[1].Amount!.Value));
        Assert.Contains("90.00 → 85.00", entries[1].Summary);
    }

    [Fact]
    public async Task DiscountsOverTheLimit_NeedTheRight_AndAreAudited()
    {
        _settings.Update(s => s.DiscountLimitPercent = 15m);
        var box = SeedSealed("Play Booster Box", quantity: 2, shelfPrice: 100m);
        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Manager).Id, box, 2, Manager);
        // 10 % off the cart is within the limit: no event.
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Manager);
        var cashier = Manager with { CanGiveLargeDiscount = false };
        // A line discount on top takes the sale to 20 %: over the limit, so paying is refused for a cashier without the right.
        cart = _checkout.UpdateLine(cart.Id, cart.Lines[0].Id, new CounterLineUpdateRequest { Discount = 22.22m }, Manager);
        var pay = new CounterCompleteRequest { ExpectedTotal = cart.Total, Payments = [new CounterPaymentRequest { Tender = "Cash", Amount = cart.Total }] };
        var refused = await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id, pay, cashier));
        Assert.Equal((403, OmniCard.Shared.Security.Permissions.SalesCounterLargeDiscount), (refused.StatusCode, refused.Approval));

        var approved = cashier with
        {
            CanGiveLargeDiscount = true,
            Approval = new OmniCard.Web.Services.Staff.StaffApproval(9, "Morgan", OmniCard.Shared.Security.Permissions.SalesCounterLargeDiscount),
        };
        await _checkout.Complete(cart.Id, pay, approved);

        using var ctx = new OmniCardDbContext(_opts);
        var entry = Assert.Single(ctx.AuditEvents);
        Assert.Equal((OmniCard.Shared.Security.AuditKinds.Discount, "Morgan", cart.Id), (entry.Kind, entry.ApprovedByName, entry.OrderId!.Value));
        Assert.Equal(cart.LineDiscounts + cart.CartDiscount, entry.Amount);
    }

    [Fact]
    public async Task AdHocItem_RingsUpADepartmentAtATypedPrice_TaxedAtItsRate_AndSellsWithoutStock()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        SetDepartment(Departments.Concessions, rate: 5m);
        var concessions = DepartmentId(Departments.Concessions);
        var accessories = DepartmentId(Departments.Accessories);

        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.AddAdHoc(cart.Id, new CounterAdHocRequest { DepartmentId = concessions, UnitPrice = 2.50m, Quantity = 2, Note = "  Cola  " }, Clerk);
        cart = _checkout.AddAdHoc(cart.Id, new CounterAdHocRequest { DepartmentId = accessories, UnitPrice = 10m }, Clerk);

        Assert.Equal(["Snacks & Drinks: Cola", "Accessories & Supplies"], cart.Lines.Select(l => l.Name));
        Assert.All(cart.Lines, l => { Assert.True(l.AdHoc); Assert.Equal("AdHoc", l.Category); Assert.Null(l.LotId); });
        Assert.Equal(["Snacks & Drinks", "Accessories & Supplies"], cart.Lines.Select(l => l.Department));
        // 5.00 × 5 % + 10.00 × 10 % = 0.25 + 1.00.
        Assert.Equal(1.25m, cart.Tax);
        Assert.Equal(16.25m, cart.Total);

        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 16.25m, Payments = [new() { Tender = "Cash", Amount = 20m }],
        }, Clerk);

        using var ctx = new OmniCardDbContext(_opts);
        var lines = ctx.OrderLines.Where(l => l.OrderId == cart.Id).OrderBy(l => l.Id).ToList();
        Assert.All(lines, l =>
        {
            Assert.True(l.IsAdHoc);
            Assert.Null(l.LotId);
            Assert.Null(l.ProductId);
            Assert.NotNull(l.StockRecordedAt);
        });
        Assert.Equal([concessions, accessories], lines.Select(l => l.DepartmentId ?? 0));
        Assert.Equal([0.25m, 1.00m], lines.Select(l => l.TaxAmount ?? -1m));
        Assert.Empty(ctx.Movements);
        Assert.Equal(OrderStatus.Completed, ctx.Orders.Single(o => o.Id == cart.Id).Status);
    }

    [Fact]
    public void AdHocItem_RefusesNoPrice_BadQuantities_AndUnusableDepartments()
    {
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        var misc = DepartmentId(Departments.Misc);
        CounterAdHocRequest Ask(decimal price, int quantity = 1, int? department = null) =>
            new() { DepartmentId = department ?? misc, UnitPrice = price, Quantity = quantity };

        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _checkout.AddAdHoc(cart.Id, Ask(0m), Clerk)).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _checkout.AddAdHoc(cart.Id, Ask(-5m), Clerk)).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _checkout.AddAdHoc(cart.Id, Ask(1m, quantity: 0), Clerk)).StatusCode);
        Assert.Equal(404, Assert.Throws<CheckoutException>(() => _checkout.AddAdHoc(cart.Id, Ask(1m, department: 9999), Clerk)).StatusCode);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Departments.Single(d => d.Id == misc).IsActive = false;
            ctx.SaveChanges();
        }
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _checkout.AddAdHoc(cart.Id, Ask(1m), Clerk)).StatusCode);
        Assert.Empty(_checkout.Get(cart.Id).Lines);
        Assert.DoesNotContain(_checkout.Departments(), d => d.Id == misc);
    }

    [Fact]
    public void AdHocItem_PriceIsTheCashiersOwn_SoAnyCashierChangesItWithoutAnOverride()
    {
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        cart = _checkout.AddAdHoc(cart.Id, new CounterAdHocRequest { DepartmentId = DepartmentId(Departments.Bulk), UnitPrice = 5m }, Clerk);
        var line = cart.Lines[0].Id;

        cart = _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { UnitPrice = 7.5m, Quantity = 3 }, Clerk);
        Assert.Equal(22.5m, cart.Subtotal);
        Assert.False(cart.Lines[0].PriceOverridden);
        // Discounts still need their permission, and the price stays above 0.
        Assert.Equal(403, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { Discount = 1m }, Clerk)).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { UnitPrice = 0m }, Clerk)).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() =>
            _checkout.UpdateLine(cart.Id, line, new CounterLineUpdateRequest { Quantity = CheckoutService.MaxAdHocQuantity + 1 }, Clerk)).StatusCode);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Empty(ctx.AuditEvents);
    }

    [Fact]
    public void Barcode_FindsALabelledLot_OrEveryLotOfAUpc_PicksOneWithAFreeCopy_AndIsNeverANameSearch()
    {
        var first = SeedSealed("Play Booster Box", quantity: 1, shelfPrice: 100m, upc: "0195166123456");
        int second;
        using (var ctx = new OmniCardDbContext(_opts))
            second = AddLot(ctx, ctx.Lots.Single(l => l.Id == first).ProductId, 2, null);
        var single = SeedSingle("Sol Ring", listedPrice: 2m);

        // Leading zeros don't matter; the oldest lot with a free copy is the one to ring up.
        var scan = _checkout.Barcode("195166123456", Site.DefaultSiteId);
        Assert.Equal(first, scan.LotId);
        Assert.Equal([first, second], scan.Matches.Select(m => m.LotId));

        var cart = _checkout.Add(_checkout.Create(Site.DefaultSiteId, Clerk).Id, first, 1, Clerk);
        Assert.Equal(second, _checkout.Barcode("0195166123456", Site.DefaultSiteId).LotId);
        _checkout.Add(cart.Id, second, 2, Clerk);
        var taken = _checkout.Barcode("0195166123456", Site.DefaultSiteId);
        Assert.Null(taken.LotId);          // every copy is in the cart now
        Assert.Equal(2, taken.Matches.Count);

        Assert.Equal(single, _checkout.Barcode($"https://shop.example/app/card/{single}", Site.DefaultSiteId).LotId);
        Assert.Empty(_checkout.Barcode("Play Booster", Site.DefaultSiteId).Matches);
        Assert.Empty(_checkout.Barcode("99999999", Site.DefaultSiteId).Matches);
        Assert.Empty(_checkout.Barcode("00000000", Site.DefaultSiteId).Matches);
        // Another site's copies are not this site's.
        SeedSealed("Collector Box", quantity: 1, shelfPrice: 200m, siteId: SeedSite(), upc: "12345678");
        Assert.Empty(_checkout.Barcode("12345678", Site.DefaultSiteId).Matches);
    }

    private int SeedSite()
    {
        using var ctx = new OmniCardDbContext(_opts);
        var site = new Site { Name = "Annex" };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    private int DepartmentId(string key)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Departments.Single(d => d.SystemKey == key).Id;
    }

    [Theory]
    [InlineData(10.0, 100.0, 15.0, null)]
    [InlineData(20.0, 100.0, 15.0, 20.0)]
    [InlineData(20.0, 100.0, null, null)]
    [InlineData(0.0, 100.0, 0.0, null)]
    public void OverLimit_ComparesAllDiscountsWithWhatCouldBeDiscounted(double discounts, double discountable, double? limit, double? expected) =>
        Assert.Equal(expected is null ? null : (decimal)expected.Value,
            CheckoutService.OverLimit((decimal)discounts, (decimal)discountable, limit is null ? null : (decimal)limit.Value));

    private int SeedSealed(string name, int quantity, decimal? shelfPrice, decimal? market = null, int? siteId = null, string? department = null,
        string? upc = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Box, Name = name, SellPrice = shelfPrice, LastMarketPrice = market, Upc = upc,
            DepartmentId = department is null ? null : ctx.Departments.Single(d => d.SystemKey == department).Id,
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return AddLot(ctx, product.Id, quantity, siteId);
    }

    private int SeedSingle(string name, decimal? listedPrice)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = name, SetCode = "C21", SetName = "C21" };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = AddLot(ctx, product.Id, 1, null);
        if (listedPrice is decimal price)
        {
            ctx.Listings.Add(new Listing { LotId = lot, Status = ListingStatus.Listed, ListedPrice = price, Quantity = 1 });
            ctx.SaveChanges();
        }
        return lot;
    }

    private static int AddLot(OmniCardDbContext ctx, int productId, int quantity, int? siteId)
    {
        int? locationId = null;
        if (siteId is int site)
        {
            var box = new OmniCard.Shared.Storage.StorageContainer { Name = $"Shelf {site}", SiteId = site };
            ctx.StorageContainers.Add(box);
            ctx.SaveChanges();
            locationId = box.Id;
        }
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, Condition = "NM", LocationId = locationId, UnitCost = 50m };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private sealed class RecordingEbay : FakeEbayListingService
    {
        public List<string> Ended { get; } = [];
        public override Task<bool> EndListingAsync(EbayListing listing)
        {
            Ended.Add(listing.EbayItemId ?? "");
            return Task.FromResult(true);
        }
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
