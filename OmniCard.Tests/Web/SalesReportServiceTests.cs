using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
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
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Reports: sales (before tax, net of returns) agree with realized profit, periods split in the server's
/// time zone, gift cards aren't sales, and the aging, sealed stock and journal reports read the same data.</summary>
public class SalesReportServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-reports-" + Guid.NewGuid().ToString("N"));
    private readonly Factory _factory;
    private readonly CheckoutService _checkout;
    private readonly ReturnService _returns;
    private readonly CounterSettingsService _settings;
    private readonly AnalyticsService _analytics;
    private static readonly Cashier Clerk = new(null, "clerk", CanDiscount: true, CanOverridePrice: true);
    private static readonly Returner Manager = new(null, "manager", CanRefundCounter: true);

    public SalesReportServiceTests()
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
        _analytics = new AnalyticsService(_factory, Array.Empty<ICardGameService>());
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private SalesReportService Reports(TimeProvider? clock = null, params ICardGameService[] games) => new(_factory, games, clock);

    private SalesReportDto Report(string period = "total", string? breakdown = null, SalesReportService? reports = null, DateOnly? from = null, DateOnly? to = null) =>
        (reports ?? Reports()).Sales(new SalesReportRequest(from ?? Today.AddDays(-1), to ?? Today.AddDays(1), period, breakdown, null), null);

    [Fact]
    public async Task CounterSale_WithDiscountTaxAndAReturn_AddsUp_AndAgreesWithRealizedProfit()
    {
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(SeedProduct("Play Booster Box", ProductCategory.Box), 3, shelf, cost: 50m);
        var card = SeedLot(SeedProduct("Sol Ring", ProductCategory.Single), 1, shelf, cost: 3m);

        // 2 boxes at 120 + a single at 10 = 250, 10% off the cart = 225, 10% tax = 22.50 → 247.50 in cash.
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, box, 2, 120m);
        Price(cart.Id, card, 1, 10m);
        _checkout.UpdateCart(cart.Id, new CounterCartUpdateRequest { DiscountPercent = 10m }, Clerk);
        await Pay(cart.Id, ("Cash", 247.50m));

        // One box comes back: it paid 108 + 10.80 tax.
        var line = _returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).Lines.Single(l => l.Name == "Play Booster Box");
        _returns.Return(cart.Id, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = shelf }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 118.80m }],
        }, SiteAccess.Unrestricted, Manager);

        var report = Report();
        var t = report.Totals;
        Assert.Equal(1, t.Orders);
        Assert.Equal(2, t.Items);
        Assert.Equal(250m, t.Gross);
        Assert.Equal(25m, t.Discounts);
        Assert.Equal(108m, t.Returns);
        Assert.Equal(117m, t.NetSales);
        Assert.Equal(11.70m, t.Tax);
        Assert.Equal(53m, t.Cost);
        Assert.Equal(64m, t.Margin);
        Assert.Equal(64m, t.Profit);

        var realized = _analytics.GetRealized();
        Assert.Equal(realized.TotalProceeds, t.NetSales);
        Assert.Equal(realized.TotalCost, t.Cost);
        Assert.Equal(realized.TotalSold, t.Items);

        var cash = Assert.Single(report.Tenders);
        Assert.Equal(("Cash", 1, 247.50m, 118.80m, 128.70m), (cash.Tender, cash.Payments, cash.Taken, cash.Refunded, cash.Net));

        var byCategory = Report(breakdown: "category").Rows.ToDictionary(r => r.Key ?? "—");
        Assert.Equal(108m, byCategory["Box"].NetSales);   // 216 sold − 108 back
        Assert.Equal(9m, byCategory["Single"].NetSales);
        Assert.Equal(1, Report(breakdown: "cashier").Rows.Single(r => r.Key == "clerk").Orders);
        Assert.Equal("Counter", Assert.Single(Report(breakdown: "channel").Rows).Key);
    }

    [Fact]
    public async Task AReturnWithoutRestock_TakesTheMoneyOnly()
    {
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(SeedProduct("Bundle", ProductCategory.Bundle), 1, shelf, cost: 30m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, box, 1, 50m);
        await Pay(cart.Id, ("Card", 55m));
        var line = Assert.Single(_returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).Lines);
        _returns.Return(cart.Id, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, Restock = false }],
            Refunds = [new CounterPaymentRequest { Tender = "Card", Amount = 55m }],
        }, SiteAccess.Unrestricted, Manager);

        var t = Report().Totals;
        Assert.Equal(1, t.Items);      // the copy stayed gone
        Assert.Equal(0m, t.NetSales);
        Assert.Equal(0m, t.Tax);
        Assert.Equal(30m, t.Cost);     // its cost is still spent
        Assert.Equal(_analytics.GetRealized().TotalProceeds, t.NetSales);
        Assert.Equal(_analytics.GetRealized().TotalCost, t.Cost);
    }

    [Fact]
    public async Task GiftCardsSold_AreNotSales()
    {
        var shelf = SeedLocation("Shelf");
        var card = SeedLot(SeedProduct("Sol Ring", ProductCategory.Single), 1, shelf, cost: 3m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, card, 1, 10m);
        _checkout.AddGiftCard(cart.Id, "GC12345678", 25m, Clerk);
        await Pay(cart.Id, ("Cash", 36m));

        var t = Report().Totals;
        Assert.Equal(10m, t.NetSales);
        Assert.Equal(1m, t.Tax);
        Assert.Equal(25m, t.GiftCardsSold);
        Assert.Equal(1, t.Items);
    }

    [Fact]
    public async Task PricesThatIncludeTax_AreReportedBeforeTax()
    {
        _settings.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m, PricesIncludeTax = true });
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(SeedProduct("Box", ProductCategory.Box), 1, shelf, cost: 40m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, box, 1, 110m);
        await Pay(cart.Id, ("Cash", 110m));

        var t = Report().Totals;
        Assert.Equal(10m, t.Tax);
        Assert.Equal(100m, t.NetSales);
        Assert.Equal(100m, t.Gross);
        Assert.Equal(60m, t.Margin);
    }

    [Fact]
    public void Periods_SplitAtMidnightInTheServersTimeZone_WeeksFromMonday()
    {
        // UTC−6: 2026-03-02 03:00 UTC is still Sunday 1 March there.
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test-6", TimeSpan.FromHours(-6), "Test-6", "Test-6");
        var clock = new Clock(new DateTime(2026, 3, 20, 12, 0, 0, DateTimeKind.Utc), zone);
        var single = SeedProduct("Card", ProductCategory.Single);
        SeedShippedSale(single, 10m, new DateTime(2026, 3, 2, 3, 0, 0, DateTimeKind.Utc));   // Sun 1 Mar (local)
        SeedShippedSale(single, 20m, new DateTime(2026, 3, 2, 7, 0, 0, DateTimeKind.Utc));   // Mon 2 Mar
        SeedShippedSale(single, 40m, new DateTime(2026, 3, 9, 15, 0, 0, DateTimeKind.Utc));  // Mon 9 Mar
        SeedShippedSale(single, 80m, new DateTime(2026, 2, 28, 5, 0, 0, DateTimeKind.Utc));  // Fri 27 Feb

        var reports = Reports(clock);
        var from = new DateOnly(2026, 2, 1);
        var to = new DateOnly(2026, 3, 31);
        var days = Report("day", reports: reports, from: from, to: to).Rows.ToDictionary(r => r.Period!.Value, r => r.NetSales);
        Assert.Equal(10m, days[new DateOnly(2026, 3, 1)]);
        Assert.Equal(20m, days[new DateOnly(2026, 3, 2)]);
        Assert.Equal(80m, days[new DateOnly(2026, 2, 27)]);

        var weeks = Report("week", reports: reports, from: from, to: to).Rows.ToDictionary(r => r.Period!.Value, r => r.NetSales);
        Assert.Equal(90m, weeks[new DateOnly(2026, 2, 23)]);   // Fri 27 Feb + Sun 1 Mar
        Assert.Equal(20m, weeks[new DateOnly(2026, 3, 2)]);
        Assert.Equal(40m, weeks[new DateOnly(2026, 3, 9)]);

        var months = Report("month", reports: reports, from: from, to: to).Rows.ToDictionary(r => r.Period!.Value, r => r.NetSales);
        Assert.Equal(80m, months[new DateOnly(2026, 2, 1)]);
        Assert.Equal(70m, months[new DateOnly(2026, 3, 1)]);

        // Only Monday 2 March (local) falls in a one-day range on that day.
        Assert.Equal(20m, Report(reports: reports, from: new DateOnly(2026, 3, 2), to: new DateOnly(2026, 3, 2)).Totals.NetSales);
    }

    [Fact]
    public void ImportedOrders_ShippingFees_AndSalesWithoutAnOrder_Count()
    {
        var now = DateTime.UtcNow;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var customer = new Customer { Name = "Buyer" };
            ctx.Customers.Add(customer);
            ctx.SaveChanges();
            ctx.Orders.Add(new Order
            {
                CustomerId = customer.Id, Channel = SalesChannel.TcgPlayer, Status = OrderStatus.Shipped, ShippedAt = now,
                ImportedItemCount = 3, ImportedProductValue = 45m, ShippingChargedToBuyer = 5m, MarketplaceFees = 6m, ShippingCost = 4m,
            });
            var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Old eBay sale" };
            ctx.Products.Add(product);
            ctx.SaveChanges();
            ctx.Movements.Add(new InventoryMovement { ProductId = product.Id, Type = MovementType.Sell, Quantity = 1, UnitValue = 12m, Timestamp = now });
            ctx.SaveChanges();
        }

        var report = Report(breakdown: "channel");
        var tcg = report.Rows.Single(r => r.Key == "TcgPlayer");
        Assert.Equal((1, 3, 45m, 5m, 6m, 4m), (tcg.Orders, tcg.Items, tcg.NetSales, tcg.Shipping, tcg.Fees, tcg.ShippingCost));
        Assert.Equal(40m, tcg.Profit);   // 45 + 5 − 6 − 4
        var noOrder = report.Rows.Single(r => r.Key is null);
        Assert.Equal((0, 1, 12m), (noOrder.Orders, noOrder.Items, noOrder.NetSales));
        Assert.Equal(57m, report.Totals.NetSales);
    }

    [Fact]
    public void Aging_CountsUnlistedCopiesByAge_AndListsTheOldest()
    {
        var zone = TimeZoneInfo.Utc;
        var now = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var shelf = SeedLocation("Shelf");
        var a = SeedLot(SeedProduct("Fresh", ProductCategory.Single), 2, shelf, cost: 1m, acquired: now.AddDays(-10));
        var b = SeedLot(SeedProduct("Middle", ProductCategory.Single), 4, shelf, cost: 2m, acquired: now.AddDays(-100));
        var c = SeedLot(SeedProduct("Ancient", ProductCategory.Box), 1, shelf, cost: 80m, acquired: now.AddDays(-400));
        var traded = SeedLot(SeedProduct("Gone", ProductCategory.Single), 1, shelf, cost: 5m, acquired: now.AddDays(-400));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing { LotId = b, Channel = SalesChannel.Manual, Status = ListingStatus.Listed, Quantity = 3, ListedPrice = 4m });
            ctx.Listings.Add(new Listing { LotId = a, Channel = SalesChannel.Manual, Status = ListingStatus.Sold, Quantity = 2, ListedPrice = 4m });
            ctx.Lots.Find(traded)!.IsTraded = true;
            ctx.Products.Find(ctx.Lots.Find(c)!.ProductId)!.LastMarketPrice = 120m;
            ctx.SaveChanges();
        }

        var aging = Reports(new Clock(now, zone)).Aging(null, null);
        var rows = aging.Rows.ToDictionary(r => r.Bucket);
        Assert.Equal((2, 2m), (rows[0].Copies, rows[0].Cost));   // a sold listing doesn't hold copies back
        Assert.Equal((1, 2m), (rows[2].Copies, rows[2].Cost));   // 4 copies − 3 listed
        Assert.Equal((1, 80m, 120m), (rows[4].Copies, rows[4].Cost, rows[4].Market));
        Assert.Equal(3, rows.Count);
        Assert.Equal(["Ancient", "Middle", "Fresh"], aging.Oldest.Select(i => i.Name));
        Assert.Equal(400, aging.Oldest[0].Days);
    }

    [Fact]
    public async Task SealedStock_ShowsWhatIsHeld_AndWhatSoldOutLately()
    {
        var shelf = SeedLocation("Shelf");
        var held = SeedProduct("Held Box", ProductCategory.Box);
        SeedLot(held, 3, shelf, cost: 50m);
        var soldOut = SeedProduct("Sold-out Bundle", ProductCategory.Bundle);
        var lot = SeedLot(soldOut, 1, shelf, cost: 20m);
        SeedLot(SeedProduct("A single", ProductCategory.Single), 1, shelf, cost: 1m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, lot, 1, 40m);
        await Pay(cart.Id, ("Cash", 44m));

        var rows = Reports().Sealed(null, null).ToDictionary(r => r.Name);
        Assert.Equal(2, rows.Count);
        Assert.Equal((3, 150m, 0), (rows["Held Box"].Copies, rows["Held Box"].Cost, rows["Held Box"].Sold30));
        Assert.Equal((0, 1), (rows["Sold-out Bundle"].Copies, rows["Sold-out Bundle"].Sold30));
        Assert.NotNull(rows["Sold-out Bundle"].LastSold);
    }

    [Fact]
    public async Task Journal_HasARowPerSaleReturnPaymentAndRefund()
    {
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(SeedProduct("Box", ProductCategory.Box), 2, shelf, cost: 50m);
        var cart = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(cart.Id, box, 2, 100m);
        await Pay(cart.Id, ("Cash", 220m));
        var line = Assert.Single(_returns.Preview(cart.Id, SiteAccess.Unrestricted, Manager).Lines);
        _returns.Return(cart.Id, new ReturnRequest
        {
            Lines = [new ReturnLineRequest { OrderLineId = line.OrderLineId, Quantity = 1, LocationId = shelf }],
            Refunds = [new CounterPaymentRequest { Tender = "Cash", Amount = 110m }],
        }, SiteAccess.Unrestricted, Manager);

        var csv = Reports().JournalCsv(Today.AddDays(-1), Today.AddDays(1), null);
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        Assert.StartsWith("Date,Time,Type,Order", lines[0]);
        var types = lines.Skip(1).Select(l => l.Split(',')[2]).ToList();
        Assert.Equal(["Sale", "Payment", "Return", "Refund"], types);
        var sale = lines[1].Split(',');
        Assert.Equal(["200.00", "20.00", "0.00", "220.00"], sale[9..13]);
        var ret = lines[3].Split(',');
        Assert.Equal(["-100.00", "-10.00", "0.00", "-110.00"], ret[9..13]);
        Assert.Equal("-110.00", lines[4].Split(',')[14]);
        Assert.Equal(["", "", "", "", ""], lines[2].Split(',')[8..13]);   // a payment isn't a sale
        Assert.Equal("clerk", sale[7]);
        Assert.Equal("manager", ret[7]);                                    // who gave the money back
    }

    [Fact]
    public void Journal_ListsWriteOffs_AtCostAndMarket_InTheirSite()
    {
        var box = SeedProduct("Play Booster Display", ProductCategory.Box);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var other = new Site { Name = "Annex" };
            ctx.Sites.Add(other);
            ctx.SaveChanges();
            ctx.InventoryWriteOffs.AddRange(
                new InventoryWriteOff
                {
                    ProductId = box, ProductName = "Play Booster Display", Category = ProductCategory.Box, Quantity = 2,
                    Reason = WriteOffReason.Gift, UnitCost = 100.125m, UnitMarket = 140m, RecipientName = "Walk-in",
                    Note = "birthday, staff", SiteId = Site.DefaultSiteId, CreatedAt = DateTime.UtcNow, OccurredAt = DateTime.UtcNow,
                    CreatedByName = "manager",
                },
                new InventoryWriteOff
                {
                    ProductId = box, ProductName = "Play Booster Display", Category = ProductCategory.Box, Quantity = 1,
                    Reason = WriteOffReason.Damaged, UnitCost = null, SiteId = other.Id, CreatedAt = DateTime.UtcNow,
                    OccurredAt = DateTime.UtcNow, CreatedByName = "clerk",
                },
                new InventoryWriteOff // voided: it never happened
                {
                    ProductId = box, ProductName = "Play Booster Display", Category = ProductCategory.Box, Quantity = 1,
                    Reason = WriteOffReason.Stolen, UnitCost = 100m, SiteId = Site.DefaultSiteId, CreatedAt = DateTime.UtcNow,
                    OccurredAt = DateTime.UtcNow, CreatedByName = "clerk", VoidedAt = DateTime.UtcNow, VoidReason = "found",
                });
            ctx.SaveChanges();
        }

        var all = Rows(Reports().JournalCsv(Today.AddDays(-1), Today.AddDays(1), null));
        Assert.Equal("Date,Time,Type,Order,Site,Channel,Customer,Cashier,Items,Net sales,Tax,Shipping,Total,Tender,Amount,Reference,Cost,Market value",
            all[0]);
        Assert.Equal(1, all.Count(l => l.Contains(",Write-off,")));
        Assert.Equal(1, all.Count(l => l.Contains(",Shrinkage,"))); // damage is shrinkage

        var mine = Rows(Reports().JournalCsv(Today.AddDays(-1), Today.AddDays(1), [Site.DefaultSiteId]));
        var gift = Assert.Single(mine.Skip(1));
        Assert.Contains(",Write-off,,", gift);
        Assert.Contains(",Walk-in,manager,2,", gift);
        Assert.EndsWith("\"Gift: 2 × Play Booster Display (birthday, staff)\",200.25,280.00", gift);   // cost × copies, rounded to cents

        static List<string> Rows(string csv) =>
            csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
    }

    [Fact]
    public void SalesProfit_IsNetOfShrinkage_ByWhenItHappened_VoidsAndGiftsLeftOut()
    {
        var box = SeedProduct("Play Booster Display", ProductCategory.Box);
        var now = DateTime.UtcNow;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            InventoryWriteOff W(WriteOffReason reason, decimal? cost, DateTime occurred, bool voided = false) => new()
            {
                ProductId = box, ProductName = "Play Booster Display", Category = ProductCategory.Box, Game = CardGame.Mtg,
                Quantity = 2, Reason = reason, UnitCost = cost, SiteId = Site.DefaultSiteId, CreatedAt = now,
                OccurredAt = occurred, VoidedAt = voided ? now : null,
            };
            ctx.InventoryWriteOffs.AddRange(
                W(WriteOffReason.Stolen, 30m, now),                     // 60
                W(WriteOffReason.Damaged, null, now),                   // no cost: 0
                W(WriteOffReason.Lost, 10m, now, voided: true),         // voided
                W(WriteOffReason.Gift, 50m, now),                       // not shrinkage
                W(WriteOffReason.Stolen, 30m, now.AddDays(-30)));       // happened before the range
            ctx.SaveChanges();
        }

        var report = Report(breakdown: "category");
        Assert.Equal(60m, report.Totals.Shrinkage);
        Assert.Equal(-60m, report.Totals.Profit);
        var row = Assert.Single(report.Rows);
        Assert.Equal(("Box", 0, 0, 60m), (row.Key, row.Orders, row.Items, row.Shrinkage));
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("-12.50", "-12.50")]
    [InlineData("a, b", "\"a, b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    public void CsvCells_AreEscaped(string value, string expected) => Assert.Equal(expected, SalesReportService.Escape(value));

    [Fact]
    public void BadRequests_AreRefused()
    {
        var reports = Reports();
        Assert.Throws<ReportRequestException>(() => reports.Sales(new SalesReportRequest(Today, Today.AddDays(-1), "day", null, null), null));
        Assert.Throws<ReportRequestException>(() => reports.Sales(new SalesReportRequest(Today, Today, "year", null, null), null));
        Assert.Throws<ReportRequestException>(() => reports.Sales(new SalesReportRequest(Today, Today, "day", "colour", null), null));
        Assert.Throws<ReportRequestException>(() => reports.Aging(null, "Chess"));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(30, 0)]
    [InlineData(31, 1)]
    [InlineData(180, 2)]
    [InlineData(365, 3)]
    [InlineData(366, 4)]
    public void AgingBuckets(int days, int bucket) => Assert.Equal(bucket, SalesReportService.BucketOf(days));

    // ── Seeding ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task DepartmentsReport_SplitsSalesTaxAndUnits_KeepsArchivedDepartments_AndFiltersByTender()
    {
        var shelf = SeedLocation("Shelf");
        var box = SeedLot(SeedProduct("Play Booster Box", ProductCategory.Box), 2, shelf, cost: 50m);
        var sleeves = SeedLot(SeedProduct("Sleeves", ProductCategory.Other, Departments.Accessories), 5, shelf, cost: 4m);
        var card = SeedLot(SeedProduct("Sol Ring", ProductCategory.Single), 1, shelf, cost: 1m);

        // Sale 1 (cash): a box at 120 and two sleeves at 10, 10 % tax → 140 + 14.
        var first = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(first.Id, box, 1, 120m);
        Price(first.Id, sleeves, 2, 10m);
        await Pay(first.Id, ("Cash", 154m));
        // Sale 2 (card): a single at 30 → 33.
        var second = _checkout.Create(Site.DefaultSiteId, Clerk);
        Price(second.Id, card, 1, 30m);
        await Pay(second.Id, ("Card", 33m));

        // Accessories is archived afterwards: its sales still show.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Departments.Single(d => d.SystemKey == Departments.Accessories).IsActive = false;
            ctx.SaveChanges();
        }

        DepartmentReportDto Run(string? status = null, string? tender = null) =>
            Reports().Departments(new DepartmentReportRequest(Today.AddDays(-1), Today.AddDays(1), null, status, tender), null);

        var all = Run();
        var rows = all.Rows.ToDictionary(r => r.Name ?? "—");
        Assert.Equal((1, 1, 120m, 12m), (rows["TCG Sealed"].Transactions, rows["TCG Sealed"].Units, rows["TCG Sealed"].NetSales, rows["TCG Sealed"].Tax));
        Assert.Equal((1, 2, 20m, 2m), (rows["Accessories & Supplies"].Transactions, rows["Accessories & Supplies"].Units,
            rows["Accessories & Supplies"].NetSales, rows["Accessories & Supplies"].Tax));
        Assert.False(rows["Accessories & Supplies"].IsActive);
        Assert.Equal((1, 30m, 3m), (rows["TCG Singles"].Transactions, rows["TCG Singles"].NetSales, rows["TCG Singles"].Tax));
        Assert.Equal(0m, rows["Events & Tournaments"].NetSales);   // active departments show with nothing sold
        Assert.Equal((2, 4, 170m, 17m, 1m), (all.Totals.Transactions, all.Totals.Units, all.Totals.NetSales, all.Totals.Tax, all.Totals.Share));
        Assert.Equal(0.1176m, rows["Accessories & Supplies"].Share);

        Assert.DoesNotContain(Run("active").Rows, r => r.Name == "Accessories & Supplies");
        Assert.Equal(["Accessories & Supplies"], Run("archived").Rows.Select(r => r.Name));
        var card30 = Run(tender: "Card");
        Assert.Equal(["TCG Singles"], card30.Rows.Select(r => r.Name));
        Assert.Equal(30m, card30.Totals.NetSales);
        Assert.Throws<ReportRequestException>(() => Run(tender: "Barter"));

        // The Sales report's department breakdown agrees.
        var byDepartment = Report(breakdown: "department").Rows.ToDictionary(r => r.Key ?? "—");
        Assert.Equal(120m, byDepartment["TCG Sealed"].NetSales);
        Assert.Equal(20m, byDepartment["Accessories & Supplies"].NetSales);

        var csv = Reports().DepartmentsCsv(new DepartmentReportRequest(Today.AddDays(-1), Today.AddDays(1), null, null, null), null);
        Assert.StartsWith("Department,Status,Transactions,Units,Gross sales", csv);
        Assert.Contains("Accessories & Supplies,Archived,1,2,20.00,0.00,0.00,20.00,2.00,11.76%", csv);
        Assert.Contains("Total,,2,4,170.00,0.00,0.00,170.00,17.00,100%", csv);
    }

    private void Price(int cartId, int lot, int quantity, decimal price)
    {
        var added = _checkout.Add(cartId, lot, quantity, Clerk);
        _checkout.UpdateLine(cartId, added.Lines.Last().Id, new CounterLineUpdateRequest { UnitPrice = price }, Clerk);
    }

    private async Task Pay(int cartId, (string Tender, decimal Amount) payment) =>
        await _checkout.Complete(cartId, new CounterCompleteRequest
        {
            ExpectedTotal = _checkout.Get(cartId).Total,
            Payments = [new CounterPaymentRequest { Tender = payment.Tender, Amount = payment.Amount }],
        }, Clerk);

    private void SeedShippedSale(int productId, decimal price, DateTime at)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = "Buyer" };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Manual, Status = OrderStatus.Shipped, ShippedAt = at, OrderDate = at };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, ProductId = productId, NameSnapshot = "Card", Quantity = 1, UnitSalePrice = price, StockRecordedAt = at });
        ctx.SaveChanges();
    }

    private int SeedLocation(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int SeedProduct(string name, ProductCategory category, string? department = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product
        {
            Game = CardGame.Mtg, Category = category, Name = name, SetCode = "C21", SetName = "C21",
            DepartmentId = department is null ? null : ctx.Departments.Single(d => d.SystemKey == department).Id,
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int SeedLot(int productId, int quantity, int locationId, decimal cost, DateTime? acquired = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, Condition = "NM", LocationId = locationId, UnitCost = cost };
        if (acquired is DateTime when) lot.AcquisitionDate = when;
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        ctx.Movements.Add(new InventoryMovement { ProductId = productId, LotId = lot.Id, Type = MovementType.Acquire, Quantity = quantity, UnitValue = cost });
        ctx.SaveChanges();
        return lot.Id;
    }

    private sealed class Clock(DateTime utcNow, TimeZoneInfo zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => zone;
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
