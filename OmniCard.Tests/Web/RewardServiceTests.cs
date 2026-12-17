using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Rewards;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Rewards;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>The reward program: what sales earn, levels, points paying at the counter, on manual orders and at a
/// pre-order's pickup, and everything taken back when a sale is.</summary>
public class RewardServiceTests : IDisposable
{
    private const int Accessories = 3, Graded = 4, Events = 5;

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-rewards-" + Guid.NewGuid().ToString("N"));
    private readonly MovingClock _clock = new();
    private readonly CounterSettingsService _counter;
    private readonly RewardProgramService _program;
    private readonly RewardService _rewards;
    private readonly CheckoutService _checkout;
    private readonly ReturnService _returns;
    private readonly OrderPaymentService _payments;
    private readonly PreOrderService _preOrders;
    private readonly OrderService _orders;
    private readonly int _alex;
    private static readonly Cashier Clerk = new(null, "clerk", CanDiscount: true, CanOverridePrice: true);
    private static readonly Returner Manager = new(null, "manager", CanRefundCounter: true);
    private static readonly RewardActor Boss = new(7, "boss");

    public RewardServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Database.EnsureCreated();
            Assert.Equal([Departments.Accessories, Departments.Graded, Departments.Events],
                ctx.Departments.Where(d => d.Id >= Accessories && d.Id <= Events).OrderBy(d => d.Id).Select(d => d.SystemKey));
        }

        var factory = new Factory(_opts);
        var data = new DataPath(_dir);
        _counter = new CounterSettingsService(data);
        _program = new RewardProgramService(factory, data, _clock);
        _rewards = new RewardService(factory, _program, _counter, _clock);
        var credit = new StoreCreditService(factory);
        var giftCards = new GiftCardService(factory);
        var listings = new ListingService(factory, new Moq.Mock<ISalesSettingsService>().Object);
        var stock = new SellableStockService(factory);
        var ebay = new FakeEbayListingService();
        _checkout = new CheckoutService(factory, stock, _counter, credit, giftCards, listings, ebay,
            NullLogger<CheckoutService>.Instance, _clock, _rewards);
        _returns = new ReturnService(factory, credit, giftCards, _counter, new IntakeSettingsService(data), clock: _clock, rewards: _rewards);
        _payments = new OrderPaymentService(factory, credit, giftCards, _counter, _rewards);
        _preOrders = new PreOrderService(factory, stock, _counter, credit, giftCards, listings, ebay,
            NullLogger<PreOrderService>.Instance, _clock, _rewards);
        _orders = new OrderService(factory, listings, ebay, NullLogger<OrderService>.Instance, _rewards);

        // $5 a point on accessories, $15 on graded, events earn nothing, the rest $1; 100 points = $1.
        _program.Update(Program());
        _alex = Customer("Alex");
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static RewardProgramSaveRequest Program() => new()
    {
        Enabled = true, DefaultDollarsPerPoint = 1m, AllowRedemption = true, PointsPerDollar = 100m,
        Departments = [new(Accessories, 5m, true), new(Graded, 15m, true), new(Events, null, false)],
    };

    // ── Earning ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ASale_EarnsPerDepartment_OnWhatWasPaidBeforeTax()
    {
        _counter.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        var cart = Cart(_alex, (Accessories, 30m), (Graded, 50m), (Events, 100m));
        // 10% off the cart: 27 → 5, 45 → 3, events nothing.
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Clerk);
        Assert.Equal(8, cart.Rewards!.EstimatedPoints);

        var result = await Pay(cart);
        Assert.Equal((8, 8, null), (result.PointsEarned, result.PointsBalance, result.NewLevel));

        var entry = Assert.Single(Entries());
        Assert.Equal((RewardTransactionType.Earned, 8, 8, 72m, cart.Id), (entry.Type, entry.PointsDelta, entry.BalanceAfter, entry.QualifyingSpend, entry.OrderId));
        Assert.Equal((8, 8), (Alex().PointsBalance, Alex().LifetimePointsEarned));
        Assert.Equal(new OrderRewardPoints(8, 8), _orders.GetRewardPoints(cart.Id));
    }

    [Fact]
    public async Task AWalkIn_OrAProgramThatIsOff_SellsWithoutPoints()
    {
        var walkIn = _checkout.Create(Site.DefaultSiteId, Clerk);
        walkIn = _checkout.AddAdHoc(walkIn.Id, new CounterAdHocRequest { DepartmentId = Accessories, UnitPrice = 50m, Quantity = 1 }, Clerk);
        Assert.Null(walkIn.Rewards);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => _checkout.SetPoints(walkIn.Id, new CounterPointsRequest { Points = 100 })).StatusCode);
        Assert.Null((await Pay(walkIn)).PointsEarned);

        _program.Update(Program() with { Enabled = false });
        var cart = Cart(_alex, (Accessories, 50m));
        Assert.Null(cart.Rewards);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _checkout.SetPoints(cart.Id, new CounterPointsRequest { Points = 100 })).StatusCode);
        Assert.Null((await Pay(cart)).PointsEarned);
        Assert.Empty(Entries());
    }

    [Fact]
    public async Task ALevel_MultipliesPoints_AndAddsItsBonusToEachSale()
    {
        Level("Gold", "LifetimePoints", 1000, multiplier: 1.5m, perOrder: 10);
        _rewards.SetLevel(_alex, _program.Levels()[0].Id, locked: false, Boss);

        var cart = Cart(_alex, (Accessories, 25m));
        Assert.Equal(("Gold", 1.5m, 17), (cart.Rewards!.Level!.Name, cart.Rewards.Multiplier, cart.Rewards.EstimatedPoints)); // 5 × 1.5 = 7, + 10
        Assert.Equal(17, (await Pay(cart)).PointsEarned);
        Assert.Equal([(RewardTransactionType.Earned, 7), (RewardTransactionType.OrderBonus, 10)], Entries().Select(e => (e.Type, e.PointsDelta)));

        // Too little for a point: no bonus, but the spend is on record.
        Assert.Equal(0, (await Pay(Cart(_alex, (Accessories, 4m)))).PointsEarned);
        Assert.Equal((RewardTransactionType.Earned, 0, 4m), (Entries()[^1].Type, Entries()[^1].PointsDelta, Entries()[^1].QualifyingSpend));
    }

    // ── Levels ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ASale_CanPassSeveralLevels_EachBonusOnce_AndBonusesDontLeadToTheNext()
    {
        Level("Member", "LifetimePoints", 0);
        Level("Silver", "LifetimePoints", 50, levelUp: 60);
        Level("Gold", "LifetimePoints", 100, levelUp: 500);
        Level("Platinum", "LifetimePoints", 500);

        var result = await Pay(Cart(_alex, (1, 120m)));
        Assert.Equal((120, 680, "Gold"), (result.PointsEarned, result.PointsBalance, result.NewLevel));
        // 680 points in hand, but only the 120 earned count: not Platinum.
        Assert.Equal(("Gold", 120), (LevelName(), Alex().LifetimePointsEarned));
        Assert.Equal(["Reached Member", "Reached Silver", "Reached Gold"],
            Entries().Where(e => e.Type == RewardTransactionType.LevelUpBonus).Select(e => e.Description));

        // Put back on Member by hand: the next sale takes them up again, without paying the bonuses twice.
        _rewards.SetLevel(_alex, _program.Levels()[0].Id, locked: false, Boss);
        Assert.Equal("Gold", (await Pay(Cart(_alex, (1, 10m)))).NewLevel);
        Assert.Equal(690, Alex().PointsBalance);
        var view = _rewards.Get(_alex);
        Assert.Equal(("Platinum", 130m, 500m), (view.Next!.Level.Name, view.Next.Current, view.Next.Threshold));
        Assert.Equal(6.90m, view.CreditValue);
        Assert.Equal(690, view.Entries[0].BalanceAfter);
    }

    [Fact]
    public async Task ALockedLevel_NeverChanges_AndUsingPointsNeverCostsALevel()
    {
        Level("Silver", "LifetimePoints", 50);
        Level("Gold", "LifetimePoints", 100);
        await Pay(Cart(_alex, (1, 60m)));
        Assert.Equal("Silver", LevelName());

        _rewards.SetLevel(_alex, _program.Levels()[0].Id, locked: true, Boss);
        await Pay(Cart(_alex, (1, 60m)));
        Assert.Equal(("Silver", 120), (LevelName(), Alex().LifetimePointsEarned));

        _rewards.SetLevel(_alex, _program.Levels()[0].Id, locked: false, Boss);
        await Pay(WithPoints(Cart(_alex, (Events, 60m)), 120));
        Assert.Equal((0, "Gold"), (Alex().PointsBalance, LevelName()));
        await Pay(Cart(_alex, (Events, 5m)));
        Assert.Equal("Gold", LevelName());

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(2, ctx.AuditEvents.Count(a => a.Kind == AuditKinds.RewardLevel && a.UserName == "boss"));
    }

    [Fact]
    public async Task ASpendLevel_LooksBackOverItsDays()
    {
        Level("Regular", "RollingSpend", 100, days: 30);
        await Pay(Cart(_alex, (1, 60m)));
        _clock.Now = _clock.Now.AddDays(31);
        await Pay(Cart(_alex, (1, 60m)));
        Assert.Null(LevelName());
        Assert.Equal(60m, _rewards.Get(_alex).Next!.Current);

        _clock.Now = _clock.Now.AddDays(10);
        Assert.Equal("Regular", (await Pay(Cart(_alex, (1, 40m)))).NewLevel);
        // Levels are kept once reached.
        _clock.Now = _clock.Now.AddDays(90);
        await Pay(Cart(_alex, (1, 1m)));
        Assert.Equal("Regular", LevelName());
    }

    [Fact]
    public async Task DeletingALevel_MovesItsCustomers_ToTheBestOneLeft()
    {
        Level("Silver", "LifetimeSpend", 50);
        Level("Gold", "LifetimeSpend", 100, levelUp: 10);
        await Pay(Cart(_alex, (1, 120m)));
        _rewards.SetLevel(_alex, _program.Levels()[1].Id, locked: true, Boss);

        _rewards.DeleteLevel(_program.Levels()[1].Id);
        Assert.Equal(("Silver", false, 130), (LevelName(), Alex().RewardLevelLocked, Alex().PointsBalance));
        _rewards.DeleteLevel(_program.Levels()[0].Id);
        Assert.Null(LevelName());
        Assert.Empty(_program.Levels());
    }

    // ── Paying with points ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Points_PayPartOfASale_AndTheRestEarns()
    {
        _rewards.Adjust(_alex, 1500, "Welcome", Boss);
        var cart = WithPoints(Cart(_alex, (1, 27m)), 1000);
        Assert.Equal((1500, 15m, 1500, 15m, 1000, 10m, 17),
            (cart.Rewards!.Balance, cart.Rewards.CreditValue, cart.Rewards.MaxPoints, cart.Rewards.MaxCredit, cart.Rewards.RedeemPoints,
                cart.Rewards.RedeemCredit, cart.Rewards.EstimatedPoints));
        Assert.Equal(27m, cart.Total);

        var result = await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 27m, PointsCredit = 10m,
            Payments = [new() { Tender = "Card", Amount = 7m }, new() { Tender = "Cash", Amount = 20m }],
        }, Clerk);
        Assert.Equal((10m, 17, 517), (result.Change, result.PointsEarned, result.PointsBalance));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal([(PaymentTender.RewardPoints, 10m, "1000 points"), (PaymentTender.Card, 7m, null), (PaymentTender.Cash, 10m, (string?)null)],
            ctx.OrderPayments.Where(p => p.OrderId == cart.Id).OrderBy(p => p.Id).AsEnumerable().Select(p => (p.Tender, p.Amount, p.Reference)));
        var order = ctx.Orders.Single(o => o.Id == cart.Id);
        Assert.Equal((1000, 10m), (order.PointsRedeemed, order.StoreCreditApplied));
        Assert.Equal([1500, 500, 517], Entries().Select(e => e.BalanceAfter));
        Assert.Equal(17, _orders.GetRewardPoints(cart.Id)!.Earned);
    }

    [Fact]
    public async Task Points_StopAtTheTotal_AndCanPayAllOfIt()
    {
        _rewards.Adjust(_alex, 5000, "Welcome", Boss);
        var cart = Cart(_alex, (1, 12.34m));
        cart = _checkout.SetPoints(cart.Id, new CounterPointsRequest { Credit = 50m });
        Assert.Equal((1234, 12.34m, 0), (cart.Rewards!.RedeemPoints, cart.Rewards.RedeemCredit, cart.Rewards.EstimatedPoints));
        var result = await _checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = 12.34m, PointsCredit = 12.34m }, Clerk);
        Assert.Equal((0, 3766), (result.PointsEarned, result.PointsBalance));
    }

    [Fact]
    public async Task MorePointsThanTheCustomerHas_AreRefused_AlsoWhenAnotherSaleGotThereFirst()
    {
        _program.Update(Program() with { MinimumRedemptionPoints = 200 });
        _rewards.Adjust(_alex, 1000, "Welcome", Boss);
        var first = Cart(_alex, (Events, 20m));
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => WithPoints(first, 1001)).StatusCode);
        Assert.Equal(400, Assert.Throws<CheckoutException>(() => WithPoints(first, 199)).StatusCode);
        first = WithPoints(first, 1000);
        var second = WithPoints(Cart(_alex, (Events, 20m)), 1000);

        await Pay(first);
        var refused = await Assert.ThrowsAsync<CheckoutException>(() => Pay(second));
        Assert.Equal(409, refused.StatusCode);
        Assert.Contains("only has 0 points", refused.Message);
        Assert.Equal(0, Alex().PointsBalance);
        // Nothing of the refused sale was written: it can be paid another way.
        second = _checkout.Get(second.Id);
        Assert.Equal(0m, second.Rewards!.RedeemCredit);
        await Pay(second);
        Assert.Equal(0, Alex().PointsBalance);
    }

    [Fact]
    public async Task TheRate_IsCheckedAgain_WhenTheSaleCompletes()
    {
        _rewards.Adjust(_alex, 1000, "Welcome", Boss);
        var cart = WithPoints(Cart(_alex, (Events, 20m)), 1000);
        _program.Update(Program() with { PointsPerDollar = 200m });
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => Pay(cart))).StatusCode);
        // Forgetting the points is refused too, and they can't be sent as a payment beside the cart's.
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 20m, Payments = [new() { Amount = 20m }] }, Clerk))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 20m, Payments = [new() { Tender = "RewardPoints", Amount = 20m }] }, Clerk))).StatusCode);

        // Another customer doesn't inherit the points on the cart.
        Assert.Equal(0, _checkout.SetCustomer(cart.Id, Customer("Blake")).Rewards!.RedeemPoints);
        Assert.Equal(0, _checkout.SetCustomer(cart.Id, _alex).Rewards!.RedeemPoints);
    }

    [Fact]
    public async Task Points_NeverPayTax()
    {
        _counter.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m, TaxSealed = true });
        _rewards.Adjust(_alex, 100_000, "Welcome", Boss);
        var cart = _checkout.SetPoints(Cart(_alex, (1, 60m), (Events, 40m)).Id, new CounterPointsRequest { Credit = 500m });
        Assert.Equal((110m, 10m, 100m, 10_000, 100m), (cart.Total, cart.Tax, cart.Rewards!.MaxCredit, cart.Rewards.RedeemPoints, cart.Rewards.RedeemCredit));
        Assert.Equal(400, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 110m, PointsCredit = 100m }, Clerk))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 110m, PointsCredit = 110m }, Clerk))).StatusCode);
        Assert.Equal(90_000, (await Pay(cart)).PointsBalance);

        // At a pickup: a deposit can cover the tax, so points can pay all that's still due, or else all but the tax.
        var clerk = new PreOrderClerk(null, "clerk", false, false);
        PreOrderDto Book(decimal deposit)
        {
            var booked = _preOrders.Create(new PreOrderCreateRequest { CustomerId = _alex, Items = [new PreOrderItemRequest(Stock(100m, 1), 1, null)] },
                SiteAccess.Unrestricted, clerk);
            if (deposit > 0) _payments.Add(booked.Id, "Cash", deposit, null, null, "clerk");
            return _preOrders.Get(booked.Id, SiteAccess.Unrestricted);
        }
        Assert.Equal((60m, 110m), Book(50m) is var a ? (a.Rewards!.MaxCredit, a.PickUp!.Total) : default);
        var pickup = Book(0m);
        Assert.Equal(100m, pickup.Rewards!.MaxCredit);
        PreOrderPickUpRequest With(decimal points) => new()
        {
            ExpectedTotal = 110m,
            Payments = new[] { ("RewardPoints", points), ("Cash", 110m - points) }.Where(p => p.Item2 > 0)
                .Select(p => new CounterPaymentRequest { Tender = p.Item1, Amount = p.Item2 }).ToList(),
        };
        foreach (var tooMuch in new[] { 110m, 100.01m })
            Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() =>
                _preOrders.PickUp(pickup.Id, With(tooMuch), SiteAccess.Unrestricted, clerk))).StatusCode);
        Assert.Equal(80_000, (await _preOrders.PickUp(pickup.Id, With(100m), SiteAccess.Unrestricted, clerk)).PointsBalance);

        // On a manual order, over several payments.
        var order = ManualOrder(_alex, 40m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Orders.Single(o => o.Id == order).TaxTotal = 4m;
            ctx.SaveChanges();
        }
        _payments.Add(order, "RewardPoints", 30m, null, null, "clerk");
        Assert.Equal(10m, _payments.Rewards(order)!.MaxCredit);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "RewardPoints", 14m, null, null, "clerk")).StatusCode);
        _payments.Add(order, "RewardPoints", 10m, null, null, "clerk");
        Assert.Equal(0m, _payments.Rewards(order)!.MaxCredit);
        _payments.Add(order, "Cash", 4m, null, null, "clerk");
    }

    [Fact]
    public async Task Points_NeverPayTax_WhenPricesIncludeIt()
    {
        _counter.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m, PricesIncludeTax = true });
        _rewards.Adjust(_alex, 5000, "Welcome", Boss);
        var cart = WithPoints(Cart(_alex, (Events, 11m)), 5000);
        Assert.Equal((11m, 1m, 10m), (cart.Total, cart.Tax, cart.Rewards!.RedeemCredit));
        Assert.Equal(4000, (await Pay(cart)).PointsBalance);
    }

    [Fact]
    public async Task AReturn_KeepsTheMoneyForTheTax_OnWhatTheCustomerKeeps()
    {
        _counter.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        _rewards.Adjust(_alex, 10_000, "Welcome", Boss);
        var cart = WithPoints(Cart(_alex, (Events, 50m), (Events, 50m)), 10_000);
        await Pay(cart); // 100 in points, the 10 of tax in cash
        var preview = _returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager);
        Assert.Equal((10m, 5m, 55m), (preview.TaxKept, preview.Lines[0].TaxSteps.Single(), preview.Lines[0].RefundSteps.Single()));

        var (a, b) = (cart.Lines[0].Id, cart.Lines[1].Id);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() =>
            _returns.Return(cart.Id, Back(a, ("Cash", 10m), ("RewardPoints", 45m)), SiteAccess.Unrestricted, Manager)).StatusCode);
        _returns.Return(cart.Id, Back(a, ("Cash", 5m), ("RewardPoints", 50m)), SiteAccess.Unrestricted, Manager);
        Assert.Equal(5m, _returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).TaxKept);
        _returns.Return(cart.Id, Back(b, ("Cash", 5m), ("RewardPoints", 50m)), SiteAccess.Unrestricted, Manager);
        Assert.Equal(10_000, Alex().PointsBalance);
    }

    // ── Taking sales back ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AVoid_GivesPointsBack_TakesEarnedOnesAway_AndUndoesTheLevel()
    {
        Level("Silver", "LifetimePoints", 50);
        Level("Gold", "LifetimePoints", 1100, levelUp: 25);
        _rewards.Adjust(_alex, 1000, "Welcome", Boss);
        Assert.Equal("Silver", LevelName());
        var cart = WithPoints(Cart(_alex, (1, 110m)), 1000);
        Assert.Equal((100, 125, "Gold"), ((await Pay(cart)) is var r ? (r.PointsEarned, r.PointsBalance, r.NewLevel) : default));

        _returns.Void(cart.Id, "Wrong customer", SiteAccess.Unrestricted, Manager);
        Assert.Equal((1000, 1000, "Silver"), (Alex().PointsBalance, Alex().LifetimePointsEarned, LevelName()));
        Assert.Equal([(RewardTransactionType.RedemptionReversal, 1000), (RewardTransactionType.EarnedReversal, -100), (RewardTransactionType.EarnedReversal, -25)],
            Entries().TakeLast(3).Select(e => (e.Type, e.PointsDelta)));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var order = ctx.Orders.Single(o => o.Id == cart.Id);
            Assert.Equal((0, 0m), (order.PointsRedeemed, order.StoreCreditApplied));
            Assert.Equal(0m, ctx.OrderPayments.Where(p => p.OrderId == cart.Id).AsEnumerable().Sum(p => p.Amount));
        }

        // Reaching Gold again later pays its bonus again: the first was taken back.
        Assert.Equal((1125, "Gold"), ((await Pay(Cart(_alex, (1, 100m)))) is var again ? (again.PointsBalance, again.NewLevel) : default));
    }

    [Fact]
    public async Task AReturn_TakesBackWhatTheItemsEarned_AndCantTurnPointsIntoMoney()
    {
        _counter.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        _rewards.Adjust(_alex, 2000, "Welcome", Boss);
        // 60 + 40 = 100, tax 10; $20 in points, $90 in money. Earns on 80: 48 → 9 and 32 → 2.
        var cart = WithPoints(Cart(_alex, (Accessories, 60m), (Graded, 40m)), 2000);
        Assert.Equal((11, 11), ((await Pay(cart)) is var r ? (r.PointsEarned, r.PointsBalance) : default));
        _program.Update(Program() with { Departments = [], DefaultDollarsPerPoint = 50m }); // later rates don't matter

        var preview = _returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager);
        Assert.Equal((20m, 2000, 110m), (preview.PointsCredit, preview.PointsRedeemed, preview.MaxRefund));
        var (a, b) = (cart.Lines[0].Id, cart.Lines[1].Id);

        // The 66 the accessories paid back: 11 of it as points, 55 in cash. 60 before tax less 11 → 49 of spend off the 48.
        _returns.Return(cart.Id, Back(a, ("Cash", 55m), ("RewardPoints", 11m)), SiteAccess.Unrestricted, Manager);
        Assert.Equal(11 + 1100 - 9, Alex().PointsBalance);
        // 35 of money is left on the order: the last 44 can't all be cash.
        Assert.Equal(409, Assert.Throws<CheckoutException>(() =>
            _returns.Return(cart.Id, Back(b, ("Cash", 44m)), SiteAccess.Unrestricted, Manager)).StatusCode);
        Assert.Equal(409, Assert.Throws<CheckoutException>(() =>
            _returns.Return(cart.Id, Back(b, ("RewardPoints", 10m)), SiteAccess.Unrestricted, Manager)).StatusCode);
        _returns.Return(cart.Id, Back(b, ("Cash", 35m), ("RewardPoints", 9m)), SiteAccess.Unrestricted, Manager);
        Assert.Equal((2000, 2000), (Alex().PointsBalance, Alex().LifetimePointsEarned));
    }

    [Fact]
    public async Task ARefund_OfPointsAlreadySpent_LeavesTheBalanceBelowZero()
    {
        var cart = Cart(_alex, (1, 500m));
        await Pay(cart);
        await Pay(WithPoints(Cart(_alex, (Events, 5m)), 500));
        _returns.Return(cart.Id, Back(cart.Lines[0].Id, ("Cash", 500m)), SiteAccess.Unrestricted, Manager);
        Assert.Equal(-500, Alex().PointsBalance);

        var next = Cart(_alex, (Events, 5m));
        Assert.Equal((-500, 0, 0m), (next.Rewards!.Balance, next.Rewards.MaxPoints, next.Rewards.CreditValue));
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => WithPoints(next, 1)).StatusCode);
    }

    [Fact]
    public async Task WithoutNegativeBalances_ARefundLetsSpentPointsGo_ButStillUndoesTheSale()
    {
        _program.Update(Program() with { AllowNegativeBalance = false });
        Assert.False(_program.Program().AllowNegativeBalance);
        Level("Silver", "LifetimePoints", 400, levelUp: 100);
        var cart = Cart(_alex, (1, 500m));
        Assert.Equal((500, 600, "Silver"), (await Pay(cart)) is var r ? (r.PointsEarned, r.PointsBalance, r.NewLevel) : default);
        await Pay(WithPoints(Cart(_alex, (Events, 5m)), 450));

        _returns.Return(cart.Id, Back(cart.Lines[0].Id, ("Cash", 500m)), SiteAccess.Unrestricted, Manager);
        Assert.Equal((0, 0, null), (Alex().PointsBalance, Alex().LifetimePointsEarned, LevelName()));
        // 150 were left: the rest is let go, and no balance in the history is below zero.
        Assert.Equal([(RewardTransactionType.ReversalWaived, 350, 500), (RewardTransactionType.EarnedReversal, -500, 0),
                (RewardTransactionType.ReversalWaived, 100, 100), (RewardTransactionType.EarnedReversal, -100, 0)],
            Entries().TakeLast(4).Select(e => (e.Type, e.PointsDelta, e.BalanceAfter)));

        // Back on Silver: the bonus they kept isn't paid a second time.
        Assert.Equal((400, 400, "Silver"), (await Pay(Cart(_alex, (1, 400m)))) is var again ? (again.PointsEarned, again.PointsBalance, again.NewLevel) : default);
    }

    [Fact]
    public async Task WithoutNegativeBalances_ShippingAnOrderAgain_DoesntEarnTwice()
    {
        _program.Update(Program() with { AllowNegativeBalance = false });
        _rewards.Adjust(_alex, 1000, "Welcome", Boss);
        var order = ManualOrder(_alex, 110m);
        _payments.Add(order, "RewardPoints", 10m, null, null, "clerk");
        await _orders.SetStatusAsync(order, OrderStatus.Shipped); // earns 100
        await Pay(WithPoints(Cart(_alex, (Events, 1m)), 80));
        Assert.Equal(20, Alex().PointsBalance);

        for (var i = 0; i < 2; i++)
        {
            await _orders.SetStatusAsync(order, OrderStatus.Packed);
            Assert.Equal(0, Alex().PointsBalance);
            await _orders.SetStatusAsync(order, OrderStatus.Shipped);
            Assert.Equal((20, 1100), (Alex().PointsBalance, Alex().LifetimePointsEarned));
        }
        // Cancelled: the 1,000 that paid come back first and cover the 100 it earned.
        await _orders.SetStatusAsync(order, OrderStatus.Cancelled);
        Assert.Equal((920, 1000), (Alex().PointsBalance, Alex().LifetimePointsEarned));
        Assert.Equal(1000 - 80, Entries().Sum(e => e.PointsDelta));
        Assert.DoesNotContain(Entries(), e => e.BalanceAfter < 0);
    }

    // ── Manual orders and pre-orders ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AManualOrder_EarnsOnceWhenItShips_AndCancellingTakesItBack()
    {
        _rewards.Adjust(_alex, 1000, "Welcome", Boss);
        var order = ManualOrder(_alex, 40m);
        Assert.Equal((1000, 10m, 40), _payments.Rewards(order) is { } p ? (p.MaxPoints, p.MaxCredit, p.EstimatedPoints) : default);

        // A payment taken off gives its points back.
        var payment = _payments.Add(order, "RewardPoints", 10m, null, null, "clerk");
        Assert.Equal(("1000 points", 0), (payment.Reference, Alex().PointsBalance));
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "RewardPoints", 1m, null, null, "clerk")).StatusCode);
        _payments.Remove(order, payment.Id, null, "clerk");
        Assert.Equal(1000, Alex().PointsBalance);

        _payments.Add(order, "RewardPoints", 4m, null, null, "clerk");
        await _orders.SetStatusAsync(order, OrderStatus.Packed);
        Assert.Equal(600, Alex().PointsBalance);
        await _orders.SetStatusAsync(order, OrderStatus.Shipped);
        Assert.Equal(636, Alex().PointsBalance); // 40 − 4
        await _orders.SetStatusAsync(order, OrderStatus.Completed);
        Assert.Equal(636, Alex().PointsBalance);
        Assert.Null(_payments.Rewards(order));
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(order, "RewardPoints", 1m, null, null, "clerk")).StatusCode);

        // Moved back by mistake and shipped again: earned once in the end.
        await _orders.SetStatusAsync(order, OrderStatus.Packed);
        Assert.Equal(600, Alex().PointsBalance);
        await _orders.SetStatusAsync(order, OrderStatus.Shipped);
        Assert.Equal(636, Alex().PointsBalance);

        await _orders.SetStatusAsync(order, OrderStatus.Cancelled);
        Assert.Equal((1000, 1000), (Alex().PointsBalance, Alex().LifetimePointsEarned));
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(0m, ctx.OrderPayments.Where(x => x.OrderId == order).AsEnumerable().Sum(x => x.Amount));
        Assert.Equal((0, 0m), ctx.Orders.Single(o => o.Id == order) is var o ? (o.PointsRedeemed, o.StoreCreditApplied) : default);
    }

    [Fact]
    public async Task AMarketplaceOrder_EarnsNothing()
    {
        var order = ManualOrder(_alex, 40m, SalesChannel.TcgPlayer);
        await _orders.SetStatusAsync(order, OrderStatus.Shipped);
        Assert.Empty(Entries());
    }

    [Fact]
    public async Task APreOrder_TakesPointsAtPickUp_NotAsADeposit()
    {
        _rewards.Adjust(_alex, 1000, "Welcome", Boss);
        var booked = _preOrders.Create(new PreOrderCreateRequest { CustomerId = _alex, Items = [new PreOrderItemRequest(Stock(120m, 1), 1, null)] },
            SiteAccess.Unrestricted, new PreOrderClerk(null, "clerk", false, false));
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _payments.Add(booked.Id, "RewardPoints", 5m, null, null, "clerk")).StatusCode);
        _payments.Add(booked.Id, "Cash", 50m, null, null, "clerk");
        Assert.Equal((10m, 120), _preOrders.Get(booked.Id, SiteAccess.Unrestricted).Rewards is { } p ? (p.MaxCredit, p.EstimatedPoints) : default);

        var result = await _preOrders.PickUp(booked.Id, new PreOrderPickUpRequest
        {
            ExpectedTotal = 120m, Payments = [new() { Tender = "RewardPoints", Amount = 10m }, new() { Tender = "Card", Amount = 60m }],
        }, SiteAccess.Unrestricted, new PreOrderClerk(null, "clerk", false, false));
        Assert.Equal((110, 110), (result.PointsEarned, result.PointsBalance));
    }

    // ── By hand, and the settings ────────────────────────────────────────────────────────────────────

    [Fact]
    public void AnAdjustment_NeedsAReasonAndEnoughPoints_AndIsAudited()
    {
        Level("Silver", "LifetimePoints", 50, levelUp: 5);
        Assert.Equal(400, Assert.Throws<RewardException>(() => _rewards.Adjust(_alex, 10, " ", Boss)).StatusCode);
        Assert.Equal(400, Assert.Throws<RewardException>(() => _rewards.Adjust(_alex, 0, "x", Boss)).StatusCode);
        Assert.Equal(409, Assert.Throws<RewardException>(() => _rewards.Adjust(_alex, -1, "x", Boss)).StatusCode);
        Assert.Equal(404, Assert.Throws<RewardException>(() => _rewards.Adjust(9999, 1, "x", Boss)).StatusCode);

        var after = _rewards.Adjust(_alex, 50, "Birthday", Boss);
        Assert.Equal((55, "Silver", 50), (after.Balance, after.Level!.Name, after.LifetimePoints));
        using var ctx = new OmniCardDbContext(_opts);
        var audit = Assert.Single(ctx.AuditEvents.Where(a => a.Kind == AuditKinds.PointsAdjust));
        Assert.Equal(("Birthday", 7, _alex), (audit.Reason, audit.UserId, audit.CustomerId));
    }

    [Fact]
    public void Settings_KeepOnlyTheRulesThatDiffer_AndLevelsAreChecked()
    {
        var saved = _program.Update(Program() with { Departments = [new(Accessories, null, true), new(Graded, 15m, true), new(Events, null, false)] });
        Assert.Equal((null, true), saved.Departments.Single(d => d.DepartmentId == Accessories) is var a ? (a.DollarsPerPoint, a.IsEligible) : default);
        using (var ctx = new OmniCardDbContext(_opts))
            Assert.Equal([Graded, Events], ctx.RewardDepartmentRules.Select(r => r.DepartmentId).OrderBy(id => id));
        Assert.Equal(400, Assert.Throws<RewardException>(() => _program.Update(Program() with { PointsPerDollar = 0m })).StatusCode);
        Assert.Equal(400, Assert.Throws<RewardException>(() => _program.Update(Program() with { Departments = [new(Accessories, 0m, true)] })).StatusCode);

        Level("Silver", "LifetimePoints", 50);
        Level("Gold", "RollingSpend", 100, days: 365);
        Assert.Equal(409, Assert.Throws<RewardException>(() => Level("silver", "LifetimePoints", 1)).StatusCode);
        Assert.Equal(400, Assert.Throws<RewardException>(() => Level("Bronze", "RollingSpend", 1)).StatusCode);
        Assert.Equal(400, Assert.Throws<RewardException>(() => _program.CreateLevel(new() { Name = "Bronze", BadgeColor = "red" })).StatusCode);
        var ids = _program.Levels().Select(l => l.Id).ToList();
        Assert.Equal(["Gold", "Silver"], _program.ReorderLevels([ids[1], ids[0]]).Select(l => l.Name));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private void Level(string name, string type, decimal threshold, decimal multiplier = 1m, int levelUp = 0, int perOrder = 0, int? days = null) =>
        _program.CreateLevel(new RewardLevelSaveRequest
        {
            Name = name, BadgeColor = "#C0C0C0", QualificationType = type, QualificationThreshold = threshold, QualificationDays = days,
            PointMultiplier = multiplier, LevelUpBonusPoints = levelUp, PerOrderBonusPoints = perOrder,
        });

    private CounterCartDto Cart(int customerId, params (int Department, decimal Price)[] items)
    {
        var cart = _checkout.SetCustomer(_checkout.Create(Site.DefaultSiteId, Clerk).Id, customerId);
        foreach (var (department, price) in items)
            cart = _checkout.AddAdHoc(cart.Id, new CounterAdHocRequest { DepartmentId = department, UnitPrice = price, Quantity = 1 }, Clerk);
        return cart;
    }

    private CounterCartDto WithPoints(CounterCartDto cart, int points) => _checkout.SetPoints(cart.Id, new CounterPointsRequest { Points = points });

    private Task<CounterCompleteResultDto> Pay(CounterCartDto cart)
    {
        var credit = cart.Rewards?.RedeemCredit ?? 0m;
        return _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = cart.Total, PointsCredit = credit,
            Payments = cart.Total == credit ? [] : [new CounterPaymentRequest { Tender = "Cash", Amount = cart.Total - credit }],
        }, Clerk);
    }

    private static ReturnRequest Back(int lineId, params (string Tender, decimal Amount)[] refunds) => new()
    {
        Lines = [new ReturnLineRequest { OrderLineId = lineId, Quantity = 1, Restock = false }],
        Refunds = refunds.Select(r => new CounterPaymentRequest { Tender = r.Tender, Amount = r.Amount }).ToList(),
    };

    private Customer Alex()
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Customers.Single(c => c.Id == _alex);
    }

    private string? LevelName() => _rewards.Get(_alex).Level?.Name;

    private List<RewardPointTransaction> Entries()
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.RewardPointTransactions.OrderBy(t => t.CreatedAt).ToList();
    }

    private int Customer(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = name };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        return customer.Id;
    }

    /// <summary>A sealed product with copies on the shelf; returns its id.</summary>
    private int Stock(decimal price, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var box = new StorageContainer { Name = "Shelf", SiteId = Site.DefaultSiteId };
        var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Play Booster Box", SellPrice = price };
        ctx.AddRange(box, product);
        ctx.SaveChanges();
        ctx.Lots.Add(new InventoryLot { ProductId = product.Id, Quantity = quantity, LocationId = box.Id, UnitCost = 5m });
        ctx.SaveChanges();
        return product.Id;
    }

    private int ManualOrder(int customerId, decimal price, SalesChannel channel = SalesChannel.Manual)
    {
        var product = Stock(price, 1);
        var order = _orders.CreateOrder(customerId, channel, null);
        using var ctx = new OmniCardDbContext(_opts);
        _orders.AddLine(order.Id, ctx.Lots.Single(l => l.ProductId == product).Id, price);
        return order.Id;
    }

    /// <summary>Noon UTC today, moved by hand (a void needs a sale of the same day).</summary>
    private sealed class MovingClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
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
