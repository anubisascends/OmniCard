using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Fakes;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Returns, refunds and voids: copies go back where they came from (or a new lot at their cost), money goes
/// back by tender, and realized profit loses what was refunded.</summary>
public class ReturnServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-returns-" + Guid.NewGuid().ToString("N"));
    private readonly CheckoutService _checkout;
    private readonly ReturnService _returns;
    private readonly CounterSettingsService _settings;
    private readonly IntakeSettingsService _intake;
    private readonly StoreCreditService _credit;
    private readonly GiftCardService _giftCards;
    private readonly AnalyticsService _analytics;
    private static readonly Cashier Clerk = new(null, "clerk", CanDiscount: true, CanOverridePrice: true);
    private static readonly Returner Manager = new(null, "manager", CanRefundCounter: true);
    private static readonly Returner NoRefunds = new(null, "clerk", CanRefundCounter: false);

    public ReturnServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();

        var factory = new Factory(_opts);
        var data = new DataPath(_dir);
        _settings = new CounterSettingsService(data);
        _intake = new IntakeSettingsService(data);
        _credit = new StoreCreditService(factory);
        _giftCards = new GiftCardService(factory);
        var listings = new ListingService(factory, new Moq.Mock<ISalesSettingsService>().Object);
        _checkout = new CheckoutService(factory, new SellableStockService(factory), _settings, _credit, _giftCards, listings,
            new FakeEbayListingService(), NullLogger<CheckoutService>.Instance);
        _returns = new ReturnService(factory, _credit, _giftCards, _settings, _intake);
        _analytics = new AnalyticsService(factory, Array.Empty<ICardGameService>());
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task PartialReturn_RejoinsItsLot_RefundsItsShareWithTax_AndRealizedProfitFollows()
    {
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(Sealed("Play Booster Box"), 3, shelf, cost: 50m);
        var order = await Sell([(box, 2, 120m)], ("Cash", 264m));

        var preview = _returns.Preview(order, SiteAccess.Unrestricted, Manager);
        var line = Assert.Single(preview.Lines);
        Assert.Equal(2, line.Returnable);
        Assert.Equal([132m, 264m], line.RefundSteps);
        Assert.Equal(shelf, line.LocationId);
        Assert.Equal(264m, preview.MaxRefund);

        var ret = _returns.Return(order, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = shelf }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 132m }],
            Reason = "Changed mind",
        }, SiteAccess.Unrestricted, Manager);

        Assert.Equal(132m, ret.RefundTotal);
        Assert.Equal("Shelf", Assert.Single(ret.Lines).LocationName);
        Assert.Equal(-132m, Assert.Single(ret.Refunds).Amount);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            Assert.Equal(2, ctx.Lots.Single(l => l.Id == box).Quantity); // back in its own lot
            var back = ctx.Movements.Single(m => m.Type == MovementType.Return);
            Assert.Equal(box, back.LotId);
            Assert.Equal(120m, back.UnitValue); // before tax, like the sale
            // What's due on the order doesn't move: the total and what was paid both lose the refund.
            var (total, paid) = OrderPaymentService.Totals(ctx, ctx.Orders.Single(o => o.Id == order));
            Assert.Equal(132m, total);
            Assert.Equal(132m, paid);
        }

        var realized = _analytics.GetRealized();
        Assert.Equal(1, realized.TotalSold);
        Assert.Equal(120m, realized.TotalProceeds);
        Assert.Equal(50m, realized.TotalCost);

        // Only one copy is left to return, and the refund can't be more than it paid.
        var again = Assert.Single(_returns.Preview(order, SiteAccess.Unrestricted, Manager).Lines);
        Assert.Equal(1, again.Returnable);
        Assert.Equal(1, again.Returned);
        var tooMuch = Assert.Throws<CheckoutException>(() => _returns.Return(order, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = shelf }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 133m }],
        }, SiteAccess.Unrestricted, Manager));
        Assert.Equal(409, tooMuch.StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _returns.Return(order, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 2, LocationId = shelf }],
        }, SiteAccess.Unrestricted, Manager)).StatusCode);
    }

    [Fact]
    public async Task ACopyWhoseLotIsGone_ComesBackAsANewLot_InItsLane_AtItsCost()
    {
        var box = SeedLocation("Red Box");
        SeedLanes(box, ("A", CardGame.Mtg), ("B", CardGame.Mtg));
        var card = SeedLot(Single("Sol Ring"), 1, box, cost: 2m, section: "B");
        var order = await Sell([(card, 1, 5m)], ("Card", 5.5m));
        using (var ctx = new OmniCardDbContext(_opts))
            Assert.False(ctx.Lots.Any(l => l.Id == card)); // sold out: the lot is gone

        var line = Assert.Single(_returns.Preview(order, SiteAccess.Unrestricted, Manager).Lines);
        Assert.Equal(box, line.LocationId); // where it was sold from

        // A location fixed to another game won't take it.
        var pokemon = SeedLocation("Pokémon binder", CardGame.Pokemon);
        var wrongGame = Assert.Throws<CheckoutException>(() => _returns.Return(order, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = pokemon }],
        }, SiteAccess.Unrestricted, Manager));
        Assert.Equal(409, wrongGame.StatusCode);

        var ret = _returns.Return(order, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = box }],
            Refunds = [new CounterPaymentRequest { Tender = "Card", Amount = 5.5m }],
        }, SiteAccess.Unrestricted, Manager);
        Assert.Equal("Red Box ▸ B", Assert.Single(ret.Lines).LocationName);

        using var read = new OmniCardDbContext(_opts);
        var lot = read.Lots.Single();
        Assert.Equal("B", lot.Section);
        Assert.Equal(2m, lot.UnitCost);
        Assert.Equal("NM", lot.Condition);
        var acquire = read.Movements.Single(m => m.LotId == lot.Id);
        Assert.Equal(MovementType.Acquire, acquire.Type);
        Assert.Equal(2m, acquire.UnitValue);

        var realized = _analytics.GetRealized();
        Assert.Equal(0, realized.TotalSold);
        Assert.Equal(0m, realized.TotalProceeds);
        Assert.Equal(0m, realized.TotalCost);
    }

    [Fact]
    public async Task ASlab_ComesBackAsASlab_NotIntoARawStack()
    {
        var box = SeedLocation("Red Box");
        var product = Single("Sol Ring");
        var raw = SeedLot(product, 3, box, cost: 1m);
        var slab = _opts.Slab(SeedLot(product, 1, box, cost: 80m));
        var order = await Sell([(slab, 1, 200m)], ("Card", 220m));
        using (var ctx = new OmniCardDbContext(_opts))
            Assert.Contains("PSA 10 #12345678", ctx.OrderLines.Single().NameSnapshot);

        var line = Assert.Single(_returns.Preview(order, SiteAccess.Unrestricted, Manager).Lines);
        _returns.Return(order, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = box }],
            Refunds = [new CounterPaymentRequest { Tender = "Card", Amount = 220m }],
        }, SiteAccess.Unrestricted, Manager);

        using var read = new OmniCardDbContext(_opts);
        Assert.Equal(3, read.Lots.Single(l => l.Id == raw).Quantity);
        var back = read.Lots.Single(l => l.Id != raw);
        Assert.Equal((GradingCompany.Psa, "12345678", "10"), back.Label());
        Assert.Equal((1, 10d, 80m), (back.Quantity, back.GradeValue, back.UnitCost));
    }

    [Fact]
    public async Task ABinderCopy_GoesBackIntoItsPocket_ThatFollowsPageEdits_UnlessTheSpotIsTaken()
    {
        int binder;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var c = new StorageContainer { Name = "Red Binder", ContainerType = ContainerType.Binder, TotalPages = 2, SlotsPerPage = 9 };
            ctx.StorageContainers.Add(c);
            ctx.SaveChanges();
            binder = c.Id;
        }
        // A scanned copy has no Acquire movement: its cost comes from the order line.
        var tithe = SeedPlacedLot(Single("Smothering Tithe"), binder, page: 2, slot: 1, cost: 40.13m, acquire: false);
        var ring = SeedPlacedLot(Single("Sol Ring"), binder, page: 2, slot: 2, cost: 10m, acquire: true);
        var order = await Sell([(tithe, 1, 100m), (ring, 1, 20m)], ("Cash", 132m));

        var sold = _analytics.GetRealized();
        Assert.Equal(2, sold.TotalSold);
        Assert.Equal(50.13m, sold.TotalCost);

        // A sheet goes in at the front: page 2 is now page 4, and the sold pockets move with it.
        new StorageContainerService(new Factory(_opts)).InsertBinderSheet(binder, 0, doubleSided: true);
        var taken = SeedPlacedLot(Single("Arcane Signet"), binder, page: 4, slot: 2, cost: 1m, acquire: true);

        var lines = _returns.Preview(order, SiteAccess.Unrestricted, Manager).Lines;
        _returns.Return(order, new ReturnRequest
        {
            Lines = [.. lines.Select(l => new ReturnLineRequest { OrderLineId = l.OrderLineId, Quantity = 1, LocationId = binder })],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 132m }],
        }, SiteAccess.Unrestricted, Manager);

        using (var read = new OmniCardDbContext(_opts))
        {
            var back = read.Lots.Include(l => l.Product).Where(l => l.Id != taken).ToList();
            var titheBack = back.Single(l => l.Product.Name == "Smothering Tithe");
            Assert.Equal((4, 1), (titheBack.Page, titheBack.Slot));
            Assert.Equal(40.13m, titheBack.UnitCost);
            var ringBack = back.Single(l => l.Product.Name == "Sol Ring");
            Assert.Null(ringBack.Page); // its pocket has another card in it now
            Assert.Null(ringBack.Slot);
        }

        var returned = _analytics.GetRealized();
        Assert.Equal(0, returned.TotalSold);
        Assert.Equal(0m, returned.TotalCost);
    }

    [Fact]
    public async Task NotRestocked_TakesOnlyTheMoneyBack_SoTheCostStaysRealized()
    {
        var shelf = SeedLocation("Shelf");
        var card = SeedLot(Single("Black Lotus"), 1, shelf, cost: 40m);
        var order = await Sell([(card, 1, 100m)], ("Cash", 110m));
        var line = Assert.Single(_returns.Preview(order, SiteAccess.Unrestricted, Manager).Lines);

        var ret = _returns.Return(order, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = false }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 110m }],
            Reason = "Arrived damaged",
        }, SiteAccess.Unrestricted, Manager);

        Assert.False(Assert.Single(ret.Lines).Restocked);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            Assert.Empty(ctx.Lots);
            Assert.Equal(110m / 1.1m, ctx.Movements.Single(m => m.Type == MovementType.Refund).UnitValue);
            Assert.DoesNotContain(ctx.Movements, m => m.Type == MovementType.Return);
        }
        var realized = _analytics.GetRealized();
        Assert.Equal(1, realized.TotalSold);
        Assert.Equal(0m, realized.TotalProceeds);
        Assert.Equal(40m, realized.TotalCost);
    }

    [Fact]
    public async Task Refunds_ToStoreCredit_NeedACustomer_AndCounterRefundsNeedTheRight()
    {
        var shelf = SeedLocation("Shelf");
        var a = SeedLot(Sealed("Bundle"), 2, shelf, cost: 20m);
        var customer = SeedCustomer("Riley");
        var order = await Sell([(a, 1, 40m)], ("Cash", 44m), customer);
        var line = Assert.Single(_returns.Preview(order, SiteAccess.Unrestricted, Manager).Lines);
        ReturnRequest ToCredit(decimal amount) => new()
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = shelf }],
            Refunds = [new CounterPaymentRequest { Tender = "StoreCredit", Amount = amount }],
        };

        Assert.Equal(403, Assert.Throws<CheckoutException>(() => _returns.Return(order, ToCredit(44m), SiteAccess.Unrestricted, NoRefunds)).StatusCode);
        Assert.False(_returns.Preview(order, SiteAccess.Unrestricted, NoRefunds).CanRefund);

        _returns.Return(order, ToCredit(44m), SiteAccess.Unrestricted, Manager);
        Assert.Equal(44m, _credit.Balance(customer));
        Assert.Equal((order, StoreCreditType.ReturnRefund), (_credit.Entries(customer).First().OrderId, _credit.Entries(customer).First().Type));

        // A walk-in sale has no one to give credit to.
        var walkIn = await Sell([(a, 1, 40m)], ("Cash", 44m));
        var walkInLine = Assert.Single(_returns.Preview(walkIn, SiteAccess.Unrestricted, Manager).Lines);
        Assert.Null(_returns.Preview(walkIn, SiteAccess.Unrestricted, Manager).CustomerCredit);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _returns.Return(walkIn, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = walkInLine.OrderLineId, Quantity = 1, LocationId = shelf }],
            Refunds = [new CounterPaymentRequest { Tender = "StoreCredit", Amount = 44m }],
        }, SiteAccess.Unrestricted, Manager)).StatusCode);
    }

    [Fact]
    public async Task Void_TakesTheWholeSameDaySaleBack_TheWayItWasPaid()
    {
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(Sealed("Collector Box"), 1, shelf, cost: 150m);
        var customer = SeedCustomer("Sam");
        _credit.Adjust(customer, 50m, "trade-in", null, "test");

        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.SetCustomer(cart.Id, customer);
        _checkout.Add(cart.Id, box, 1, Clerk);
        _checkout.UpdateLine(cart.Id, _checkout.Get(cart.Id).Lines.Single().Id, new CounterLineUpdateRequest { UnitPrice = 200m }, Clerk);
        var loaded = _checkout.AddGiftCard(cart.Id, "GIFT-2222-3333", 25m, Clerk);
        // 200 + 10% tax + a 25 gift card = 245: 50 credit, 195 card.
        Assert.Equal(245m, loaded.Total);
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 245m,
            Payments = [new CounterPaymentRequest { Tender = "StoreCredit", Amount = 50m }, new CounterPaymentRequest { Tender = "Card", Amount = 195m }],
        }, Clerk);
        var card = _giftCards.Find("GIFT22223333")!.Id;
        Assert.Equal(25m, _giftCards.Balance(card));
        Assert.True(_returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).CanVoid);
        Assert.False(_returns.Preview(cart.Id, SiteAccess.Unrestricted, NoRefunds).CanVoid);
        // At a register a manager could approve it.
        var atRegister = _returns.Preview(cart.Id, SiteAccess.Unrestricted, NoRefunds with { AtRegister = true });
        Assert.True(atRegister.CanVoid && atRegister.RefundNeedsApproval);
        Assert.Equal(403, Assert.Throws<CheckoutException>(() => _returns.Void(cart.Id, null, SiteAccess.Unrestricted, NoRefunds)).StatusCode);

        // A cashier without the right voids on a manager's approval; the audit log names both.
        var approved = NoRefunds with
        {
            CanRefundCounter = true,
            Approval = new OmniCard.Web.Services.Staff.StaffApproval(7, "Morgan", OmniCard.Shared.Security.Permissions.SalesCounterRefund),
        };
        var voided = _returns.Void(cart.Id, "Rang up the wrong box", SiteAccess.Unrestricted, approved);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var entry = ctx.AuditEvents.Single(a => a.Kind == OmniCard.Shared.Security.AuditKinds.Void);
            Assert.Equal(("clerk", "Morgan", cart.Id, 245m), (entry.UserName, entry.ApprovedByName, entry.OrderId!.Value, entry.Amount!.Value));
            Assert.Equal("Rang up the wrong box", entry.Reason);
        }

        Assert.True(voided.IsVoid);
        Assert.Equal(245m, voided.RefundTotal);
        Assert.Equal(50m, _credit.Balance(customer));
        Assert.Equal(StoreCreditType.OrderVoidReversal, _credit.Entries(customer).First().Type);
        Assert.Equal(0m, _giftCards.Balance(card));
        Assert.Equal([-50m, -195m], voided.Refunds.Select(r => r.Amount));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            // The sold-out lot is gone: the box is back on its shelf as a new lot at its cost.
            var back = ctx.Lots.Single();
            Assert.Equal((shelf, 1, 150m), (back.LocationId!.Value, back.Quantity, back.UnitCost!.Value));
        }
        var realized = _analytics.GetRealized();
        Assert.Equal((0, 0m, 0m), (realized.TotalSold, realized.TotalProceeds, realized.TotalCost));

        // Once is enough, and only on the day of the sale.
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _returns.Void(cart.Id, null, SiteAccess.Unrestricted, Manager)).StatusCode);
        var other = SeedLot(Sealed("Booster"), 1, shelf, cost: 3m);
        var yesterday = await Sell([(other, 1, 5m)], ("Cash", 5.5m));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Orders.Single(o => o.Id == yesterday).CompletedAt = DateTime.UtcNow.AddDays(-2);
            ctx.SaveChanges();
        }
        Assert.False(_returns.Preview(yesterday, SiteAccess.Unrestricted, Manager).CanVoid);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _returns.Void(yesterday, null, SiteAccess.Unrestricted, Manager)).StatusCode);
    }

    [Fact]
    public async Task OnlyShippedOrCompletedOrders_TakeReturns_AndGiftCardsDont()
    {
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(Sealed("Box"), 1, shelf, cost: 1m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        _checkout.Add(cart.Id, box, 1, Clerk);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager)).StatusCode);

        _checkout.AddGiftCard(cart.Id, "GIFT-4444-5555", 10m, Clerk);
        _checkout.RemoveLine(cart.Id, _checkout.Get(cart.Id).Lines.First(l => l.GiftCardCode is null).Id);
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 10m,
            Payments = [new CounterPaymentRequest { Tender = "Cash", Amount = 10m }],
        }, Clerk);
        var line = Assert.Single(_returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).Lines);
        Assert.Equal(0, line.Returnable);
        Assert.NotNull(line.NotReturnable);
    }

    // ── Seeding ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AdHocItems_AreRefundedButNeverRestocked_AndAVoidGivesTheirMoneyBack()
    {
        int accessories;
        using (var c = new OmniCardDbContext(_opts))
            accessories = c.Departments.Single(d => d.SystemKey == Departments.Accessories).Id;
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        cart = _checkout.AddAdHoc(cart.Id, new CounterAdHocRequest { DepartmentId = accessories, UnitPrice = 5m, Quantity = 2, Note = "Sleeves" }, Clerk);
        Assert.Equal(11m, cart.Total);   // 10 + 10 % tax
        await _checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = 11m, Payments = [new() { Tender = "Cash", Amount = 11m }] }, Clerk);

        var line = Assert.Single(_returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).Lines);
        Assert.True(line.RefundOnly);
        Assert.Null(line.NotReturnable);
        Assert.Null(line.LocationId);
        Assert.Equal([5.5m, 11m], line.RefundSteps);

        var restock = Assert.Throws<CheckoutException>(() => _returns.Return(cart.Id, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = true, LocationId = SeedLocation("Shelf") }],
        }, SiteAccess.Unrestricted, Manager));
        Assert.Equal(409, restock.StatusCode);

        var ret = _returns.Return(cart.Id, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = false }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 5.5m }],
        }, SiteAccess.Unrestricted, Manager);
        Assert.False(Assert.Single(ret.Lines).Restocked);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            Assert.Empty(ctx.Lots);
            Assert.Empty(ctx.Movements);
        }

        // A same-day void of another ad-hoc sale gives all the money back.
        var other = _checkout.Create(Site.DefaultSiteId, Clerk);
        other = _checkout.AddAdHoc(other.Id, new CounterAdHocRequest { DepartmentId = accessories, UnitPrice = 20m }, Clerk);
        await _checkout.Complete(other.Id, new CounterCompleteRequest { ExpectedTotal = 22m, Payments = [new() { Tender = "Card", Amount = 22m }] }, Clerk);
        var voided = _returns.Void(other.Id, "Rang up wrong", SiteAccess.Unrestricted, Manager);
        Assert.True(voided.IsVoid);
        Assert.Equal(22m, voided.RefundTotal);
    }

    private async Task<int> Sell(IReadOnlyList<(int Lot, int Quantity, decimal Price)> items, (string Tender, decimal Amount) payment, int? customer = null)
    {
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        if (customer is int c) _checkout.SetCustomer(cart.Id, c);
        foreach (var (lot, quantity, price) in items)
        {
            var added = _checkout.Add(cart.Id, lot, quantity, Clerk);
            _checkout.UpdateLine(cart.Id, added.Lines.Last().Id, new CounterLineUpdateRequest { UnitPrice = price }, Clerk);
        }
        var total = _checkout.Get(cart.Id).Total;
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = total,
            Payments = [new CounterPaymentRequest { Tender = payment.Tender, Amount = payment.Amount }],
        }, Clerk);
        return cart.Id;
    }

    private int SeedLocation(string name, CardGame? game = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box, Game = game };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private void SeedLanes(int containerId, params (string Name, CardGame Game)[] lanes)
    {
        using var ctx = new OmniCardDbContext(_opts);
        for (var i = 0; i < lanes.Length; i++)
            ctx.StorageLanes.Add(new StorageLane { ContainerId = containerId, Position = i, Name = lanes[i].Name, Game = lanes[i].Game });
        ctx.SaveChanges();
    }

    private int Sealed(string name) => SeedProduct(new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = name });

    private int Single(string name) => SeedProduct(new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = name, SetCode = "C21", SetName = "C21" });

    private int SeedProduct(Product product)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int SeedLot(int productId, int quantity, int locationId, decimal cost, string? section = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, Condition = "NM", LocationId = locationId, UnitCost = cost, Section = section };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        ctx.Movements.Add(new InventoryMovement { ProductId = productId, LotId = lot.Id, Type = MovementType.Acquire, Quantity = quantity, UnitValue = cost });
        ctx.SaveChanges();
        return lot.Id;
    }

    private int SeedPlacedLot(int productId, int locationId, int page, int slot, decimal cost, bool acquire)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = 1, Condition = "NM", LocationId = locationId, UnitCost = cost, Page = page, Slot = slot };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        if (acquire)
        {
            ctx.Movements.Add(new InventoryMovement { ProductId = productId, LotId = lot.Id, Type = MovementType.Acquire, Quantity = 1, UnitValue = cost });
            ctx.SaveChanges();
        }
        return lot.Id;
    }

    private int SeedCustomer(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = name };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        return customer.Id;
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
