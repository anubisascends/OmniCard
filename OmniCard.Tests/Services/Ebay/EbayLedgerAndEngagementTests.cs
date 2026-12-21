using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Sales.Ebay;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;

namespace OmniCard.Tests.Services.Ebay;

/// <summary>Buyers → customers without losing data to eBay's masking, payouts + transactions → order money,
/// watchers/traffic → listings, the oversold backstop and tracking candidates (issue #308).</summary>
public sealed class EbayLedgerAndEngagementTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;

    public EbayLedgerAndEngagementTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _conn.Dispose();

    private OmniCardDbContext Ctx() => new(_opts);

    // ── Masked PII ──

    [Theory]
    [InlineData(null, true)]
    [InlineData("  ", true)]
    [InlineData("********", true)]
    [InlineData("Pa** B****", true)]
    [InlineData("xxx", true)]
    [InlineData("Redacted by eBay", true)]
    [InlineData("Pat Buyer", false)]
    [InlineData("1 Main St", false)]
    public void IsMasked(string? value, bool masked) => Assert.Equal(masked, EbayPii.IsMasked(value));

    private static EbayOrderSnapshot Buyer(DateTime created, string? name, string? email, string? address, string user = "fan") => new()
    {
        OrderId = "o-" + created.Ticks,
        CreationDate = created,
        Buyer = new EbayBuyerSnapshot { Username = user, FullName = name, Email = email, AddressLine1 = address, City = address is null ? null : "Town" },
    };

    [Fact]
    public void MaskedOrder_NeverWipesKeptDetails()
    {
        using var ctx = Ctx();
        var customer = EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now.AddDays(-1), "Pat Buyer", "pat@example.test", "1 Main St"));
        ctx.SaveChanges();

        // A newer look at an order, after eBay masked it.
        EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now, "********", "****@****", "*****"));
        ctx.SaveChanges();

        var saved = ctx.Customers.Single();
        Assert.Same(customer, saved);
        Assert.Equal("Pat Buyer", saved.Name);
        Assert.Equal("pat@example.test", saved.Email);
        Assert.Equal("1 Main St", saved.AddressLine1);
        Assert.Equal("Town", saved.City);
    }

    [Fact]
    public void OlderOrder_DoesNotOverwriteNewerDetails()
    {
        using var ctx = Ctx();
        EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now, "Pat Buyer", "new@example.test", "2 New Rd"));
        ctx.SaveChanges();
        EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now.AddDays(-30), "Pat Buyer", "old@example.test", "1 Old Rd"));
        ctx.SaveChanges();

        var c = ctx.Customers.Single();
        Assert.Equal("new@example.test", c.Email);
        Assert.Equal("2 New Rd", c.AddressLine1);
    }

    [Fact]
    public void NameTypedByStaff_IsKept()
    {
        using var ctx = Ctx();
        var c = EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now.AddDays(-1), null, null, null));
        Assert.Equal("fan", c.Name); // only the user name so far
        ctx.SaveChanges();
        EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now, "Pat Buyer", null, null));
        Assert.Equal("Pat Buyer", c.Name); // the real name replaces the user name
        c.Name = "Patricia (regular)";
        ctx.SaveChanges();
        EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now.AddHours(1), "Pat Buyer", null, null));
        Assert.Equal("Patricia (regular)", c.Name);
    }

    [Fact]
    public void Username_MatchesIgnoringCase_AcrossContexts()
    {
        using (var ctx = Ctx())
        {
            EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now, "Pat", null, null, user: "Card_Fan"));
            ctx.SaveChanges();
        }
        using (var ctx = Ctx())
        {
            EbayCustomerMatcher.FindOrCreate(ctx, Buyer(Now, "Pat", null, null, user: "card_fan"));
            ctx.SaveChanges();
            Assert.Single(ctx.Customers.ToList());
        }
    }

    // ── Finances ──

    private (int OrderId, string EbayOrderId) SeedEbayOrder(decimal fee = 3m)
    {
        using var ctx = Ctx();
        var customer = new Customer { Name = "Pat", CreatedAt = Now };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        var order = new Order
        {
            CustomerId = customer.Id, Channel = SalesChannel.Ebay, OrderNumber = "E-1", OrderDate = Now, Status = OrderStatus.Shipped,
            MarketplaceFees = fee, CreatedAt = Now,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.EbayOrders.Add(new EbayOrder
        {
            EbayOrderId = "E-1", OrderId = order.Id, OrderCreatedAt = Now, TotalMarketplaceFee = fee, FeesApplied = fee,
            CreationDate = Now, LastModifiedDate = Now,
        });
        ctx.SaveChanges();
        return (order.Id, "E-1");
    }

    private static EbayTransactionSnapshot Tx(string id, string type, decimal amount, decimal fee = 0, string? order = "E-1",
        string? payout = null, string status = "PAYOUT") =>
        new(id, type, status, Now, amount, fee, "USD", order, payout, null);

    [Fact]
    public void Money_NetsFeesChargesRefundsAndLabels()
    {
        var txs = new[]
        {
            new EbayFinanceTransaction { TransactionId = "1", TransactionType = "SALE", Amount = 17m, FeeAmount = 3m, PayoutId = "P1" },
            new EbayFinanceTransaction { TransactionId = "2", TransactionType = "NON_SALE_CHARGE", Amount = -1.10m },
            new EbayFinanceTransaction { TransactionId = "3", TransactionType = "SHIPPING_LABEL", Amount = -4.25m },
            new EbayFinanceTransaction { TransactionId = "4", TransactionType = "REFUND", Amount = -5m, FeeAmount = 0.60m },
            new EbayFinanceTransaction { TransactionId = "5", TransactionType = "SALE", Amount = 99m, FeeAmount = 9m, TransactionStatus = "FAILED" },
        };
        var money = EbayFinanceLedger.Money(txs);

        Assert.Equal(6.65m, money.Net);
        Assert.Equal(3.50m, money.Fees); // 3 + 1.10 − 0.60
        Assert.Equal(4.25m, money.Labels);
        Assert.Equal("P1", money.PayoutId);
    }

    [Fact]
    public void Transactions_ReplaceTheOrdersFees_AndAddTheLabel()
    {
        var (orderId, _) = SeedEbayOrder(fee: 3m);
        using (var ctx = Ctx())
        {
            EbayFinanceLedger.Apply(ctx, [],
                [Tx("T1", "SALE", 17m, fee: 3.20m, payout: "P1"), Tx("T2", "NON_SALE_CHARGE", -0.80m), Tx("T3", "SHIPPING_LABEL", -4m)], Now);
        }

        using var check = Ctx();
        var order = check.Orders.Single(o => o.Id == orderId);
        Assert.Equal(4.00m, order.MarketplaceFees);
        Assert.Equal(4m, order.ShippingCost);
        var row = check.EbayOrders.Single();
        Assert.Equal(12.20m, row.NetProceeds);
        Assert.Equal("P1", row.PayoutId);
    }

    [Fact]
    public void HandTypedFees_AreKept()
    {
        var (orderId, _) = SeedEbayOrder(fee: 3m);
        using (var ctx = Ctx())
        {
            ctx.Orders.Single().MarketplaceFees = 10m;
            ctx.SaveChanges();
            EbayFinanceLedger.Apply(ctx, [], [Tx("T1", "SALE", 17m, fee: 3.20m)], Now);
        }
        using var check = Ctx();
        Assert.Equal(10m, check.Orders.Single(o => o.Id == orderId).MarketplaceFees);
    }

    [Fact]
    public void SameTransactionsTwice_AreStoredOnce()
    {
        SeedEbayOrder();
        using var ctx = Ctx();
        var first = EbayFinanceLedger.Apply(ctx, [], [Tx("T1", "SALE", 17m, fee: 3m)], Now);
        var second = EbayFinanceLedger.Apply(ctx, [], [Tx("T1", "SALE", 17m, fee: 3m)], Now);
        Assert.Equal(1, first.NewTransactions);
        Assert.Equal(0, second.NewTransactions);
        Assert.Single(ctx.EbayFinanceTransactions.ToList());
    }

    [Fact]
    public void Payouts_NotifyEachStatusOnce_AndHistoryQuietly()
    {
        using var ctx = Ctx();
        EbayFinanceLedger.Apply(ctx,
        [
            new EbayPayoutSnapshot("P1", "INITIATED", Now, 50m, "USD", 2, null, "BANK"),
            new EbayPayoutSnapshot("P0", "SUCCEEDED", Now.AddDays(-20), 70m, "USD", 3, "BR0", "BANK"),
        ], [], Now);
        Assert.Equal([NotificationKinds.EbayPayoutInitiated], ctx.Notifications.Select(n => n.Kind).ToList());

        EbayFinanceLedger.Apply(ctx, [new EbayPayoutSnapshot("P1", "INITIATED", Now, 50m, "USD", 2, null, "BANK")], [], Now);
        Assert.Single(ctx.Notifications.ToList());

        EbayFinanceLedger.Apply(ctx, [new EbayPayoutSnapshot("P1", "SUCCEEDED", Now, 50m, "USD", 2, "BR1", null)], [], Now.AddDays(1));
        Assert.Contains(ctx.Notifications.ToList(), n => n.Kind == NotificationKinds.EbayPayoutSucceeded);
        var p1 = ctx.EbayPayouts.Single(p => p.PayoutId == "P1");
        Assert.Equal("BR1", p1.BankReference);
        Assert.Equal("BANK", p1.Instrument); // kept when a later read leaves it out

        EbayFinanceLedger.Apply(ctx, [new EbayPayoutSnapshot("P2", "TERMINAL_FAILED", Now, 9m, "USD", 1, null, null)], [], Now);
        Assert.Contains(ctx.Notifications.ToList(), n => n.Kind == NotificationKinds.EbayPayoutFailed && n.IsWarning);
    }

    // ── Engagement ──

    private int SeedListing(int quantity, EbayListingStatus status = EbayListingStatus.Active, string itemId = "2200", DateTime? created = null)
    {
        using var ctx = Ctx();
        var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring", SetCode = "C21", SetName = "C21" };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = product.Id, Quantity = quantity };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        ctx.EbayListings.Add(new EbayListing { LotId = lot.Id, EbayItemId = itemId, Status = status, CreatedAt = created ?? Now.AddDays(-5) });
        ctx.SaveChanges();
        return lot.Id;
    }

    [Fact]
    public void ActiveList_WritesWatchers_EndsMissing_AndRelistsSoldStillOffered()
    {
        var live = SeedListing(1, itemId: "A");
        var gone = SeedListing(1, itemId: "B");
        var young = SeedListing(1, itemId: "C", created: Now.AddMinutes(-30));
        var sold = SeedListing(1, EbayListingStatus.Sold, itemId: "D");

        using var ctx = Ctx();
        var result = EbayEngagementUpdater.ApplyActive(ctx, [new EbayActiveItem("A", 6, 1), new EbayActiveItem("D", 1, 1)], Now);

        Assert.Equal([gone], result.EndedLotIds);
        Assert.Equal(1, result.Relisted);
        var byLot = ctx.EbayListings.ToDictionary(e => e.LotId);
        Assert.Equal(6, byLot[live].WatchCount);
        Assert.Equal(EbayListingStatus.Ended, byLot[gone].Status);
        Assert.Equal(EbayListingStatus.Active, byLot[young].Status); // too new to be missing for real
        Assert.Equal(EbayListingStatus.Active, byLot[sold].Status);
    }

    [Fact]
    public void Traffic_IsWrittenWithItsSources()
    {
        var lot = SeedListing(1, itemId: "A");
        using var ctx = Ctx();
        EbayEngagementUpdater.ApplyTraffic(ctx, [new EbayTrafficSnapshot("A", 20, 400, 0.05m, 10, 4, 3, 2, 1)], Now);

        var e = ctx.EbayListings.Single(x => x.LotId == lot);
        Assert.Equal(20, e.ViewCount);
        Assert.Equal(400, e.ImpressionCount);
        Assert.Equal(0.05m, e.ConversionRate);
        Assert.Contains("\"search\":10", e.ViewSourcesJson);
    }

    [Fact]
    public void OfferEligibility_FollowsEbaysList()
    {
        var a = SeedListing(1, itemId: "A");
        var b = SeedListing(1, itemId: "B");
        using var ctx = Ctx();
        EbayEngagementUpdater.ApplyOfferEligibility(ctx, ["A"]);
        Assert.True(ctx.EbayListings.Single(e => e.LotId == a).OfferEligible);
        Assert.False(ctx.EbayListings.Single(e => e.LotId == b).OfferEligible);
        EbayEngagementUpdater.ApplyOfferEligibility(ctx, []);
        Assert.False(ctx.EbayListings.AsNoTracking().Single(e => e.LotId == a).OfferEligible);
    }

    [Fact]
    public void Oversold_FindsListingsOfferingMoreThanTheLotHas()
    {
        var fine = SeedListing(3, itemId: "A");
        var shrunk = SeedListing(1, itemId: "B");
        var empty = SeedListing(2, itemId: "C");
        using var ctx = Ctx();
        ctx.Lots.Single(l => l.Id == empty).IsMissing = true;
        ctx.SaveChanges();

        var oversold = EbayEngagementUpdater.Oversold(ctx,
            [new EbayActiveItem("A", 0, 2), new EbayActiveItem("B", 0, 2), new EbayActiveItem("C", 0, 1)],
            new Dictionary<int, int> { [fine] = 1 });

        Assert.DoesNotContain(oversold, o => o.LotId == fine); // 3 − 1 reserved = 2 = eBay's 2
        Assert.Contains(new EbayOversold(shrunk, "B", 2, 1), oversold);
        Assert.Contains(new EbayOversold(empty, "C", 1, 0), oversold);
    }

    // ── Tracking ──

    [Theory]
    [InlineData("USPS", null, "USPS")]
    [InlineData("U.S. Postal Service", null, "USPS")]
    [InlineData("Purolator", null, "PUROLATOR")] // unknown carriers go as typed
    [InlineData("FedEx Ground", null, "FEDEX")]
    [InlineData("Canada Post", null, "CANADA_POST")]
    [InlineData("", "1Z999AA10123456784", "UPS")]
    [InlineData(null, "9400111899223817211111", "USPS")]
    [InlineData(null, "123456789012", "FEDEX")]
    [InlineData(null, "ABC", null)]
    public void CarrierCode(string? carrier, string? tracking, string? expected)
    {
        Assert.Equal(expected, EbayTracking.CarrierCode(carrier, tracking));
    }

    [Fact]
    public void TrackingCandidates_SkipPushedFulfilledAndFailing()
    {
        var (orderId, _) = SeedEbayOrder();
        using var ctx = Ctx();
        var order = ctx.Orders.Single(o => o.Id == orderId);
        order.TrackingNumber = "1Z999AA10123456784";
        var row = ctx.EbayOrders.Single();
        row.Lines.Add(new EbayOrderLine { LineItemId = "L1", Quantity = 2, Title = "x" });
        ctx.SaveChanges();

        var candidate = Assert.Single(EbayTracking.Candidates(ctx));
        Assert.Equal("UPS", candidate.CarrierCode);
        Assert.Equal([("L1", 2)], candidate.Lines);

        EbayTracking.Record(ctx, candidate, null, Now);
        Assert.Empty(EbayTracking.Candidates(ctx)); // already pushed

        order.TrackingNumber = "1Z999AA10123456785";
        ctx.SaveChanges();
        Assert.Single(EbayTracking.Candidates(ctx)); // a new number goes again

        for (var i = 0; i < EbayTracking.MaxAttempts; i++)
            EbayTracking.Record(ctx, candidate with { TrackingNumber = "1Z999AA10123456785" }, "eBay said no", Now);
        Assert.Empty(EbayTracking.Candidates(ctx));
        Assert.Single(EbayTracking.Candidates(ctx, orderId, ignoreAttempts: true)); // Push now still can
    }

    [Fact]
    public void TrackingCandidates_LeaveOrdersEbayAlreadyShipped()
    {
        var (orderId, _) = SeedEbayOrder();
        using var ctx = Ctx();
        ctx.Orders.Single(o => o.Id == orderId).TrackingNumber = "1Z999AA10123456784";
        var row = ctx.EbayOrders.Single();
        row.FulfillmentStatus = "FULFILLED";
        row.Lines.Add(new EbayOrderLine { LineItemId = "L1", Quantity = 1, Title = "x" });
        ctx.SaveChanges();

        Assert.Empty(EbayTracking.Candidates(ctx));
        Assert.Single(EbayTracking.Candidates(ctx, orderId)); // asked for by hand
    }
}
