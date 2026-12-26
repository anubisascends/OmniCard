using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Rewards;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Tabs: a counter cart paid bit by bit over several visits, in any tender, each payment in the shift it was
/// taken in; items changed after a payment; voids; and two registers on one ticket.</summary>
public class TabPaymentTests : IDisposable
{
    private const int Supplies = 3;

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-tabs-" + Guid.NewGuid().ToString("N"));
    private readonly MovingClock _clock = new();
    private readonly CounterSettingsService _counter;
    private readonly RewardService _rewards;
    private readonly StoreCreditService _credit;
    private readonly GiftCardService _giftCards;
    private readonly CheckoutService _checkout;
    private readonly ReturnService _returns;
    private readonly RegisterShiftService _shifts;
    private readonly ReceiptService _receipts;
    private readonly OrderService _orders;
    private readonly int _alex;
    private static readonly Cashier Clerk = new(7, "clerk", CanDiscount: true, CanOverridePrice: true);
    private static readonly Cashier Boss = new(8, "boss", CanDiscount: true, CanOverridePrice: true, CanRefund: true);
    private static readonly Returner Manager = new(8, "boss", CanRefundCounter: true);

    public TabPaymentTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();

        var factory = new Factory(_opts);
        var data = new DataPath(_dir);
        _counter = new CounterSettingsService(data);
        var program = new RewardProgramService(factory, data, _clock);
        _rewards = new RewardService(factory, program, _counter, _clock);
        _credit = new StoreCreditService(factory);
        _giftCards = new GiftCardService(factory);
        var sales = new SalesSettingsService(data);
        var listings = new ListingService(factory, sales);
        var ebay = new FakeEbayListingService();
        _checkout = new CheckoutService(factory, new SellableStockService(factory), _counter, _credit, _giftCards, listings, ebay,
            NullLogger<CheckoutService>.Instance, _clock, _rewards);
        _returns = new ReturnService(factory, _credit, _giftCards, _counter, new IntakeSettingsService(data), clock: _clock, rewards: _rewards);
        _orders = new OrderService(factory, listings, ebay, NullLogger<OrderService>.Instance, _rewards);
        _receipts = new ReceiptService(_orders, new CustomerService(factory), sales, data);
        _shifts = new RegisterShiftService(factory, new SalesReportService(factory, []), _receipts, _clock);

        // $1 a point, 100 points = $1.
        program.Update(new RewardProgramSaveRequest
        {
            Enabled = true, DefaultDollarsPerPoint = 1m, AllowRedemption = true, PointsPerDollar = 100m, Departments = [],
        });
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Customers.Add(new Customer { Name = "Alex" });
            ctx.SaveChanges();
            _alex = ctx.Customers.Single().Id;
        }
        _credit.Adjust(_alex, 100m, "Start", null, "boss");
        _rewards.Adjust(_alex, 10_000, "Start", new RewardActor(null, "boss"));
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    // ── Paying bit by bit ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ATab_IsPaidOffOverSeveralVisits_InEveryTender_AndThenCompleted()
    {
        var box = Stock(300m, 1);
        var cart = Tab((Supplies, 100m));
        cart = _checkout.Add(cart.Id, box, 1, Clerk);
        Assert.Equal(("Unpaid", 0m, 400m), (cart.PaymentStatus, cart.Paid, cart.BalanceDue));
        _checkout.Park(cart.Id, "Alex's box");

        // A new day, a new register shift for each visit; the sale itself isn't anywhere yet.
        var card = GiftCardWith(30m);
        (string Tender, decimal Amount, string? Reference)[] visits =
            [("Cash", 50m, null), ("Card", 60m, "4242"), ("Check", 40m, "#1001"), ("StoreCredit", 70m, null), ("RewardPoints", 25m, null), ("GiftCard", 30m, card), ("Other", 5m, "IOU")];
        var paid = 0m;
        foreach (var (tender, amount, reference) in visits)
        {
            _clock.Now = _clock.Now.AddDays(2);
            cart = _checkout.AddPayment(cart.Id, Payment(tender, amount, reference), Clerk).Cart;
            paid += amount;
            Assert.Equal(("PartiallyPaid", paid, 400m - paid, 400m), (cart.PaymentStatus, cart.Paid, cart.BalanceDue, cart.Total));
            _checkout.Park(cart.Id);
        }
        Assert.Equal("Cart", cart.Status);
        Assert.Equal(30m, _credit.Balance(_alex));
        Assert.Equal(7_500, Alex().PointsBalance);
        Assert.Equal(2500, cart.Payments.Single(p => p.Tender == "RewardPoints").PointsRedeemed);
        Assert.Equal("clerk", cart.Payments[0].CreatedByName);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            Assert.Equal(1, ctx.Lots.Single().Quantity);
            Assert.DoesNotContain(ctx.Movements, m => m.Type == MovementType.Sell);
        }

        // In the parked list, with its name and what's left.
        var parked = Assert.Single(_checkout.Drafts(Site.DefaultSiteId));
        Assert.Equal(("Alex", "Alex's box", 280m, 120m, "PartiallyPaid"), (parked.CustomerName, parked.Note, parked.Paid, parked.BalanceDue, parked.PaymentStatus));
        Assert.Equal(_clock.Now.UtcDateTime, parked.ParkedAt);
        // Times say they're UTC, or a browser shows them as its own local time.
        Assert.Equal((DateTimeKind.Utc, DateTimeKind.Utc), (parked.ParkedAt!.Value.Kind, _checkout.Get(cart.Id).Payments[0].CreatedAt.Kind));

        // The rest: cash with change, on the spot.
        var done = await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 400m, PaidBefore = 280m, Payments = [new() { Tender = "Cash", Amount = 150m }],
        }, Clerk);
        Assert.Equal(30m, done.Change);
        // 400 less the 25 paid with points, whole points per department: 93 + 281.
        Assert.Equal(374, done.PointsEarned);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var order = ctx.Orders.Single();
            Assert.Equal((OrderStatus.Completed, 2500, 25m), (order.Status, order.PointsRedeemed, order.StoreCreditApplied));
            Assert.Equal(400m, ctx.OrderPayments.AsEnumerable().Sum(p => p.Amount));
            Assert.DoesNotContain(ctx.Lots, l => l.Quantity > 0); // the last copy went out
            Assert.Single(ctx.Movements, m => m.Type == MovementType.Sell);
        }
        Assert.Empty(_checkout.Drafts(Site.DefaultSiteId));
    }

    [Fact]
    public async Task ATabPaidInFull_CompletesWithoutAnotherPayment()
    {
        var cart = Tab((Supplies, 40m));
        cart = _checkout.AddPayment(cart.Id, Payment("Card", 40m), Clerk).Cart;
        Assert.Equal(("Paid", 0m), (cart.PaymentStatus, cart.BalanceDue));
        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("Cash", 1m), Clerk)));

        // The cashier's screen didn't show that payment yet.
        var stale = await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = 40m }, Clerk));
        Assert.Equal(409, stale.StatusCode);

        var done = await _checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = 40m, PaidBefore = 40m }, Clerk);
        Assert.Equal((40m, 0m), (done.Paid, done.Change));
        var sale = _checkout.Get(cart.Id);
        Assert.Equal(("Completed", "Paid", 0m), (sale.Status, sale.PaymentStatus, sale.BalanceDue));
    }

    [Fact]
    public void Cash_GivesChange_AndNothingElseOverpays()
    {
        var cart = Tab((Supplies, 30m));
        // 10 toward the ticket out of a 20.
        var part = _checkout.AddPayment(cart.Id, Payment("Cash", 10m) with { Tendered = 20m }, Clerk);
        Assert.Equal((10m, 20m), (part.Change, part.Cart.BalanceDue));
        Assert.Equal((10m, 20m), (part.Cart.Payments[0].Amount, part.Cart.Payments[0].Tendered));
        Assert.Equal(400, Refused(() => _checkout.AddPayment(cart.Id, Payment("Cash", 10m) with { Tendered = 5m }, Clerk)));
        Assert.Equal(400, Refused(() => _checkout.AddPayment(cart.Id, Payment("Cash", 0m), Clerk)));

        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("Card", 20.01m), Clerk)));
        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("Check", 50m), Clerk)));

        // More cash than is due: only the balance is recorded.
        var rest = _checkout.AddPayment(cart.Id, Payment("Cash", 50m), Clerk);
        Assert.Equal((30m, 0m, 30m), (rest.Change, rest.Cart.BalanceDue, rest.Cart.Paid));
    }

    [Fact]
    public void Points_NeverPayTheTax_NorMoreThanTheCustomerHas()
    {
        Tax(10m);
        var cart = Tab((Supplies, 50m)); // 55 with tax
        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("RewardPoints", 51m), Clerk)));
        cart = _checkout.SetPoints(cart.Id, new CounterPointsRequest { Points = 1000 });
        cart = _checkout.AddPayment(cart.Id, Payment("RewardPoints", 50m), Clerk).Cart;
        // The points asked for at the checkout were part of these.
        Assert.Equal((5m, 0, 0m), (cart.BalanceDue, cart.Rewards!.RedeemPoints, cart.Rewards.MaxCredit));
        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("RewardPoints", 1m), Clerk)));

        var other = Tab((Supplies, 500m));
        Assert.Equal(409, Refused(() => _checkout.AddPayment(other.Id, Payment("RewardPoints", 50.01m), Clerk)));
        Assert.Equal(409, Refused(() => _checkout.AddPayment(other.Id, Payment("StoreCredit", 100.01m), Clerk)));
        Assert.Equal(400, Refused(() => _checkout.AddPayment(other.Id, Payment("GiftCard", 5m), Clerk)));
    }

    [Fact]
    public async Task PointsOnTheCart_PayWhatEarlierPaymentsLeft()
    {
        var cart = Tab((Supplies, 50m));
        cart = _checkout.AddPayment(cart.Id, Payment("Card", 30m), Clerk).Cart;
        cart = _checkout.SetPoints(cart.Id, new CounterPointsRequest { Points = 5000 });
        // Only 20 is left to pay.
        Assert.Equal((2000, 20m), (cart.Rewards!.RedeemPoints, cart.Rewards.RedeemCredit));
        var done = await _checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = 50m, PaidBefore = 30m, PointsCredit = 20m }, Clerk);
        Assert.Equal((0m, 30), (done.Change, done.PointsEarned));
        Assert.Equal(8_030, Alex().PointsBalance);
    }

    // ── Changing the ticket after a payment ──────────────────────────────────────────────────────────

    [Fact]
    public void ItemsCanChange_PaymentsStay()
    {
        var cart = Tab((Supplies, 30m), (Supplies, 20m));
        cart = _checkout.AddPayment(cart.Id, Payment("Card", 25m), Clerk).Cart;
        cart = _checkout.AddAdHoc(cart.Id, Item(Supplies, 10m), Clerk);
        Assert.Equal((60m, 25m, 35m), (cart.Total, cart.Paid, cart.BalanceDue));
        cart = _checkout.RemoveLine(cart.Id, cart.Lines[0].Id);
        Assert.Equal((30m, 25m, 5m, 0m), (cart.Total, cart.Paid, cart.BalanceDue, cart.Overpaid));
    }

    [Fact]
    public async Task PaidMoreThanWhatsLeft_CantBeParkedOrFinished_UntilItGoesBack()
    {
        var cart = Tab((Supplies, 30m), (Supplies, 20m));
        cart = _checkout.AddPayment(cart.Id, Payment("Cash", 45m), Clerk).Cart;
        cart = _checkout.RemoveLine(cart.Id, cart.Lines[0].Id);
        Assert.Equal((20m, 0m, 25m, "Paid"), (cart.Total, cart.BalanceDue, cart.Overpaid, cart.PaymentStatus));
        Assert.Equal(409, Refused(() => _checkout.Park(cart.Id)));
        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("Cash", 5m), Clerk)));
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() =>
            _checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = 20m, PaidBefore = 45m }, Clerk))).StatusCode);

        // More items cover it…
        var covered = _checkout.AddAdHoc(cart.Id, Item(Supplies, 25m), Clerk);
        Assert.Equal(0m, covered.Overpaid);
        _checkout.Park(cart.Id);
        cart = _checkout.RemoveLine(cart.Id, covered.Lines[^1].Id);

        // …or the money goes back, which needs the refund right (a manager can approve it).
        var denied = Assert.Throws<CheckoutException>(() => _checkout.RefundExcess(cart.Id, new CounterRefundExcessRequest { Tender = "StoreCredit" }, Clerk));
        Assert.Equal((403, Permissions.SalesCounterRefund), (denied.StatusCode, denied.Approval));
        cart = _checkout.RefundExcess(cart.Id, new CounterRefundExcessRequest { Tender = "StoreCredit" }, Boss);
        Assert.Equal((20m, 0m, 0m), (cart.Paid, cart.Overpaid, cart.BalanceDue));
        Assert.Equal(125m, _credit.Balance(_alex));
        Assert.Equal(409, Refused(() => _checkout.RefundExcess(cart.Id, new CounterRefundExcessRequest(), Boss)));
        _checkout.Park(cart.Id);
        Assert.Equal((AuditKinds.Refund, 25m), (Audit().Single().Kind, Audit().Single().Amount!.Value));
    }

    [Fact]
    public void PointsThatNowCoverTheTax_GoBackAsPoints()
    {
        Tax(10m);
        var cart = Tab((Supplies, 50m), (Supplies, 30m)); // 88
        cart = _checkout.AddPayment(cart.Id, Payment("RewardPoints", 40m), Clerk).Cart;
        cart = _checkout.AddPayment(cart.Id, Payment("Cash", 8m), Clerk).Cart;
        cart = _checkout.RemoveLine(cart.Id, cart.Lines[0].Id); // 30 + 3 tax, 48 paid
        Assert.Equal((15m, 10m), (cart.Overpaid, cart.OverpaidPoints));
        cart = _checkout.RefundExcess(cart.Id, new CounterRefundExcessRequest { Tender = "Cash" }, Boss);
        Assert.Equal((33m, 0m, 0m), (cart.Paid, cart.Overpaid, cart.BalanceDue));
        Assert.Equal(7_000, Alex().PointsBalance);
    }

    [Fact]
    public void TheCustomer_CantChange_WhileTheirCreditOrPointsPaid()
    {
        var cart = Tab((Supplies, 50m));
        cart = _checkout.AddPayment(cart.Id, Payment("StoreCredit", 10m), Clerk).Cart;
        Assert.Equal(409, Refused(() => _checkout.SetCustomer(cart.Id, null)));
        cart = _checkout.VoidPayment(cart.Id, cart.Payments[0].Id, null, Boss);
        Assert.True(_checkout.SetCustomer(cart.Id, null).WalkIn);
    }

    // ── Two registers ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ARegisterWithAnOlderCopy_IsRefused()
    {
        var cart = Tab((Supplies, 50m));
        // Both registers opened the ticket; the first takes 20.
        var first = _checkout.AddPayment(cart.Id, Payment("Cash", 20m), Clerk, cart.Revision).Cart;
        Assert.True(first.Revision > cart.Revision);

        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("Cash", 20m), Clerk, cart.Revision)));
        Assert.Equal(409, Refused(() => _checkout.RemoveLine(cart.Id, cart.Lines[0].Id, cart.Revision)));
        Assert.Equal(409, Refused(() => _checkout.Park(cart.Id, null, cart.Revision)));
        Assert.Equal(409, Refused(() => _checkout.Discard(cart.Id, Boss, voidPayments: true, revision: cart.Revision)));
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _checkout.Complete(cart.Id,
            new CounterCompleteRequest { ExpectedTotal = 50m, PaidBefore = 20m, Payments = [new() { Tender = "Cash", Amount = 30m }] }, Clerk, cart.Revision))).StatusCode);

        // A refused change leaves the revision alone: the first register goes on.
        Assert.Equal(first.Revision, _checkout.Get(cart.Id).Revision);
        Assert.Equal(40m, _checkout.AddPayment(cart.Id, Payment("Cash", 20m), Clerk, first.Revision).Cart.Paid);
    }

    [Fact]
    public void EveryChange_ReturnsTheRevisionThatWasSaved()
    {
        var cart = Tab((Supplies, 50m));
        cart = _checkout.RemoveLine(cart.Id, 9999, cart.Revision); // already gone
        Assert.Equal(cart.Revision, _checkout.Get(cart.Id).Revision);
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { Note = "Sam" }, Clerk, cart.Revision);
        Assert.Equal(cart.Revision, _checkout.Get(cart.Id).Revision);
    }

    // ── Shifts ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EachPayment_BelongsToTheShiftItWasTakenIn()
    {
        _counter.Update(s => s.ShiftRequiredSiteIds.Add(Site.DefaultSiteId));
        var cart = Tab((Supplies, 100m));
        Assert.Equal(409, Refused(() => _checkout.AddPayment(cart.Id, Payment("Cash", 40m), Clerk)));

        var monday = _shifts.Open(Site.DefaultSiteId, 100m, 7, "clerk");
        cart = _checkout.AddPayment(cart.Id, Payment("Cash", 40m) with { Tendered = 50m }, Clerk).Cart;
        var z = _shifts.Close(monday.Id, 140m, null, 7, "clerk");
        // The money is in Monday's drawer; the sale isn't made yet.
        Assert.Equal((140m, 40m, 0m), (z.ExpectedCash, z.CashSales, z.Gross));

        // Voiding Monday's payment on Tuesday takes it out of Tuesday's drawer: Monday's figures stand.
        _clock.Now = _clock.Now.AddDays(1);
        Assert.Equal(409, Refused(() => _checkout.VoidPayment(cart.Id, cart.Payments[0].Id, null, Boss)));
        var tuesday = _shifts.Open(Site.DefaultSiteId, 100m, 7, "clerk");
        cart = _checkout.AddPayment(cart.Id, Payment("Cash", 25m), Clerk).Cart;
        cart = _checkout.VoidPayment(cart.Id, cart.Payments[0].Id, "Wrong ticket", Boss);
        Assert.Equal(25m, cart.Paid);
        _clock.Now = _clock.Now.AddMinutes(5);
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 100m, PaidBefore = 25m, Payments = [new() { Tender = "Card", Amount = 75m }],
        }, Clerk);
        _clock.Now = _clock.Now.AddMinutes(5);

        var report = _shifts.Report(tuesday.Id, showExpected: true);
        Assert.Equal((85m, 25m, 40m, 100m), (report.ExpectedCash, report.CashSales, report.CashRefunds, report.Gross));
        Assert.Equal(75m, report.Tenders.Single(t => t.Tender == "Card").Net);
        Assert.Equal((140m, 40m), (_shifts.Report(monday.Id, showExpected: true).ExpectedCash, _shifts.Report(monday.Id, showExpected: true).CashSales));
    }

    // ── Voiding ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void VoidingAPayment_GivesBackWhatItTook()
    {
        var code = GiftCardWith(30m);
        var cart = Tab((Supplies, 200m));
        foreach (var payment in new[] { Payment("StoreCredit", 40m), Payment("RewardPoints", 15m), Payment("GiftCard", 30m, code), Payment("Check", 12m, "#7") })
            cart = _checkout.AddPayment(cart.Id, payment, Clerk).Cart;
        Assert.Equal((60m, 8_500, 0m), (_credit.Balance(_alex), Alex().PointsBalance, GiftCardBalance(code)));

        var denied = Assert.Throws<CheckoutException>(() => _checkout.VoidPayment(cart.Id, cart.Payments[0].Id, null, Clerk));
        Assert.Equal((403, Permissions.SalesCounterRefund), (denied.StatusCode, denied.Approval));

        foreach (var payment in cart.Payments)
            cart = _checkout.VoidPayment(cart.Id, payment.Id, "Changed their mind", Boss);
        Assert.Equal(("Unpaid", 0m, 200m), (cart.PaymentStatus, cart.Paid, cart.BalanceDue));
        Assert.Equal((100m, 10_000, 30m), (_credit.Balance(_alex), Alex().PointsBalance, GiftCardBalance(code)));

        Assert.Equal([(StoreCreditType.OrderVoidReversal, 40m, 100m), (StoreCreditType.OrderRedemption, -40m, 60m)],
            _credit.Entries(_alex).Where(e => e.OrderId == cart.Id).Select(e => (e.Type, e.Amount, e.BalanceAfter)));

        // The ledger keeps both sides; the payment says who voided it.
        Assert.Equal(8, cart.Payments.Count);
        var check = cart.Payments.Single(p => p.Tender == "Check" && p.Amount > 0);
        Assert.Equal(("boss", true), (check.VoidedByName, check.VoidedAt is not null));
        Assert.Equal(check.Id, cart.Payments.Single(p => p.Tender == "Check" && p.Amount < 0).ReversesPaymentId);
        Assert.Equal(409, Refused(() => _checkout.VoidPayment(cart.Id, check.Id, null, Boss)));
        Assert.Equal(4, Audit().Count(e => e.Kind == AuditKinds.Refund && e.Reason == "Changed their mind"));
    }

    [Fact]
    public void VoidingATicket_NeedsConfirmation_GivesEverythingBack_AndFreesItsCopies()
    {
        Tax(10m);
        var box = Stock(100m, 1);
        var cart = Tab((Supplies, 20m));
        cart = _checkout.Add(cart.Id, box, 1, Clerk); // 132 with tax
        cart = _checkout.AddPayment(cart.Id, Payment("StoreCredit", 40m), Clerk).Cart;
        cart = _checkout.AddPayment(cart.Id, Payment("RewardPoints", 10m), Clerk).Cart;
        cart = _checkout.AddPayment(cart.Id, Payment("Cash", 5m), Clerk).Cart;

        Assert.Equal(409, Refused(() => _checkout.Discard(cart.Id, Boss)));
        Assert.Equal(403, Refused(() => _checkout.Discard(cart.Id, Clerk, voidPayments: true)));
        Assert.Equal(55m, _checkout.Get(cart.Id).Paid);

        _checkout.Discard(cart.Id, Boss, voidPayments: true, reason: "Moved away");
        Assert.Equal((100m, 10_000), (_credit.Balance(_alex), Alex().PointsBalance));
        Assert.Empty(_checkout.Drafts(Site.DefaultSiteId));
        Assert.Single(_checkout.Search("booster", Site.DefaultSiteId));
        using var ctx = new OmniCardDbContext(_opts);
        var order = ctx.Orders.Single();
        Assert.Equal((OrderStatus.Cancelled, "cancelled", 12m, 0, 0m), (order.Status, order.StageKey, order.TaxTotal, order.PointsRedeemed, order.StoreCreditApplied));
        Assert.Contains("Moved away", order.Notes);
        Assert.Equal(0m, ctx.OrderPayments.AsEnumerable().Sum(p => p.Amount));
        Assert.Equal(2, ctx.OrderLines.Count());
        Assert.Equal((AuditKinds.Void, 55m, "Moved away"), (Audit().Single().Kind, Audit().Single().Amount!.Value, Audit().Single().Reason));
        Assert.Equal(409, Refused(() => _checkout.AddAdHoc(cart.Id, Item(Supplies, 1m), Clerk)));
    }

    [Fact]
    public async Task VoidingTheFinishedSale_GivesBackOnlyWhatStillStands()
    {
        var cart = Tab((Supplies, 50m), (Supplies, 10m));
        cart = _checkout.AddPayment(cart.Id, Payment("Cash", 20m), Clerk).Cart;
        cart = _checkout.VoidPayment(cart.Id, cart.Payments[0].Id, null, Boss);
        cart = _checkout.AddPayment(cart.Id, Payment("Card", 55m), Clerk).Cart;
        cart = _checkout.RemoveLine(cart.Id, cart.Lines[1].Id);
        cart = _checkout.RefundExcess(cart.Id, new CounterRefundExcessRequest { Tender = "Cash" }, Boss); // 5
        await _checkout.Complete(cart.Id, new CounterCompleteRequest { ExpectedTotal = 50m, PaidBefore = 50m }, Clerk);

        var shown = Assert.Single(_returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).Payments);
        Assert.Equal(("Card", 50m), (shown.Tender, shown.Amount));
        var back = _returns.Void(cart.Id, null, SiteAccess.Unrestricted, Manager);
        Assert.Equal(50m, back.RefundTotal);
        Assert.Equal(("Card", -50m), (Assert.Single(back.Refunds).Tender, back.Refunds[0].Amount));
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(0m, ctx.OrderPayments.AsEnumerable().Sum(p => p.Amount));
    }

    // ── Waiting ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AForgottenCart_IsDropped_ButATabWaits()
    {
        var forgotten = Tab((Supplies, 5m));
        var tab = Tab((Supplies, 50m));
        _checkout.AddPayment(tab.Id, Payment("Cash", 10m), Clerk);
        var refunded = Tab((Supplies, 60m));
        refunded = _checkout.AddPayment(refunded.Id, Payment("Cash", 10m), Clerk).Cart;
        _checkout.VoidPayment(refunded.Id, refunded.Payments[0].Id, null, Boss);

        _clock.Now = _clock.Now.AddHours(20);
        var parked = Tab((Supplies, 70m));
        _clock.Now = _clock.Now.AddHours(10);
        Assert.Equal([parked.Id, tab.Id], _checkout.Drafts(Site.DefaultSiteId).Select(d => d.Id));
        _checkout.Park(parked.Id);
        _clock.Now = _clock.Now.AddHours(20); // made 30 hours ago, parked 20 hours ago
        Assert.Equal([parked.Id, tab.Id], _checkout.Drafts(Site.DefaultSiteId).Select(d => d.Id));
        _clock.Now = _clock.Now.AddDays(90);
        Assert.Equal([tab.Id], _checkout.Drafts(Site.DefaultSiteId).Select(d => d.Id));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.False(ctx.Orders.Any(o => o.Id == forgotten.Id));
        Assert.Equal(OrderStatus.Cancelled, ctx.Orders.Single(o => o.Id == refunded.Id).Status);
        Assert.Equal(400, Refused(() => _checkout.Park(_checkout.Create(Site.DefaultSiteId, Clerk).Id)));
    }

    // ── Slips ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheTabSlip_ListsItsPayments_AndTheFinalReceiptDatesThem()
    {
        Tax(10m);
        var cart = Tab((Supplies, 100m));
        cart = _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Clerk); // 90 + 9
        cart = _checkout.AddPayment(cart.Id, Payment("Check", 30m, "#1001"), Clerk).Cart;
        var wrong = _checkout.AddPayment(cart.Id, Payment("Card", 12m), Clerk).Cart;
        cart = _checkout.VoidPayment(cart.Id, wrong.Payments[^1].Id, null, Boss);

        var slip = TabReceipt.Build(_receipts.BuildReceipt(cart.Id), cart, _orders.GetPayments(cart.Id), _clock.Now.UtcDateTime);
        Assert.Equal("OPEN TAB / PARTIALLY PAID", slip.Title);
        var rows = ReceiptTotals.Rows(slip).Select(r => (r.Label, r.Amount)).ToList();
        Assert.Contains(("Discount", "-$10.00"), rows);
        Assert.Contains(("Sales tax 10%", "$9.00"), rows);
        Assert.Contains(("Total", "$99.00"), rows);
        Assert.Contains(rows, r => r.Label.EndsWith("Check (#1001)") && r.Label.StartsWith("2026-06-01") && r.Amount == "$30.00");
        Assert.DoesNotContain(rows, r => r.Label.Contains("Card"));
        Assert.Contains(("Total paid to date", "$30.00"), rows);
        Assert.Contains(("Remaining balance due", "$69.00"), rows);
        Assert.Contains("OPEN TAB / PARTIALLY PAID", ReceiptHtmlRenderer.Render(slip));

        _clock.Now = _clock.Now.AddDays(3);
        await _checkout.Complete(cart.Id, new CounterCompleteRequest
        {
            ExpectedTotal = 99m, PaidBefore = 30m, Payments = [new() { Tender = "Cash", Amount = 70m }],
        }, Clerk);
        rows = ReceiptTotals.Rows(_receipts.BuildReceipt(cart.Id)).Select(r => (r.Label, r.Amount)).ToList();
        Assert.Contains(rows, r => r.Label.StartsWith("2026-06-01") && r.Label.EndsWith("Check (#1001)"));
        Assert.Contains(("Cash", "$70.00"), rows);
        Assert.Contains(("Change", "$1.00"), rows);
        Assert.DoesNotContain(rows, r => r.Label.Contains("balance due", StringComparison.OrdinalIgnoreCase));
    }

    // ── The ledger math ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Left_TakesVoidsOffTheirPayment_AndOtherRefundsOffTheirTender()
    {
        OrderPayment P(int id, PaymentTender tender, decimal amount, int? reverses = null) =>
            new() { Id = id, Tender = tender, Amount = amount, ReversesPaymentId = reverses };
        var left = PaymentLedger.Left(
        [
            P(1, PaymentTender.Cash, 20m), P(2, PaymentTender.Cash, 30m), P(3, PaymentTender.Card, 10m), P(4, PaymentTender.RewardPoints, 15m),
            P(5, PaymentTender.Cash, -20m, reverses: 1), // void
            P(6, PaymentTender.Cash, -35m),              // 30 of the other cash, then 5 of the card
            P(7, PaymentTender.RewardPoints, -4m),
        ]);
        Assert.Equal([(1, 0m), (2, 0m), (3, 5m), (4, 11m)], left.OrderBy(l => l.Key).Select(l => (l.Key, l.Value)));
    }

    [Theory]
    [InlineData(100, 0, 0, 0, 100, 0, 0, OrderPaymentStatus.Unpaid)]
    [InlineData(100, 10, 40, 0, 60, 0, 0, OrderPaymentStatus.PartiallyPaid)]
    [InlineData(100, 10, 100, 90, 0, 0, 0, OrderPaymentStatus.Paid)]
    [InlineData(100, 10, 130, 90, 0, 0, 30, OrderPaymentStatus.Paid)]
    [InlineData(33, 3, 48, 40, 0, 10, 5, OrderPaymentStatus.Paid)]
    [InlineData(11, 1, 10.5, 10.5, 0.5, 0.5, 0, OrderPaymentStatus.PartiallyPaid)] // points over, money still due
    public void Balance_SplitsWhatsOverIntoPointsAndMoney(decimal total, decimal tax, decimal paid, decimal points,
        decimal due, decimal pointsOver, decimal moneyOver, OrderPaymentStatus status)
    {
        var b = new TabBalance(total, tax, paid, points);
        Assert.Equal((due, pointsOver, moneyOver, status), (b.Due, b.PointsOver, b.MoneyOver, b.Status));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private CounterCartDto Tab(params (int Department, decimal Price)[] items)
    {
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        cart = _checkout.SetCustomer(cart.Id, _alex);
        foreach (var (department, price) in items)
            cart = _checkout.AddAdHoc(cart.Id, Item(department, price), Clerk);
        return cart;
    }

    private static CounterAdHocRequest Item(int department, decimal price) => new() { DepartmentId = department, UnitPrice = price, Quantity = 1 };

    private static CounterPartialPaymentRequest Payment(string tender, decimal amount, string? reference = null) =>
        new() { Tender = tender, Amount = amount, Reference = reference };

    private static int Refused(Action action) => Assert.Throws<CheckoutException>(action).StatusCode;

    private void Tax(decimal percent) => _counter.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = percent });

    private Customer Alex()
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Customers.Single(c => c.Id == _alex);
    }

    private List<AuditEvent> Audit()
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.AuditEvents.Where(e => e.Kind != AuditKinds.PointsAdjust && e.Kind != AuditKinds.StoreCreditAdjust).OrderBy(e => e.Id).ToList();
    }

    private string GiftCardWith(decimal amount)
    {
        const string code = "GIFT12345678";
        using var ctx = new OmniCardDbContext(_opts);
        var card = new GiftCard { Code = code, CreatedAt = _clock.Now.UtcDateTime, CreatedByName = "boss" };
        ctx.GiftCards.Add(card);
        ctx.SaveChanges();
        ctx.GiftCardEntries.Add(GiftCardService.NewEntry(card.Id, amount, "Start", null, "boss", null));
        ctx.SaveChanges();
        return code;
    }

    private decimal GiftCardBalance(string code) => _giftCards.Balance(_giftCards.Find(code)!.Id);

    /// <summary>A sealed product with copies on the shelf; returns its lot.</summary>
    private int Stock(decimal price, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var shelf = new StorageContainer { Name = "Shelf", SiteId = Site.DefaultSiteId };
        var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Play Booster Box", SellPrice = price };
        ctx.AddRange(shelf, product);
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = product.Id, Quantity = quantity, LocationId = shelf.Id, UnitCost = 5m };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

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
