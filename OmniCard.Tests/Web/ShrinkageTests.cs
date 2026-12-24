using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Fakes;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Shrinkage (stolen, lost, damaged copies): recording takes copies out at cost with when it happened and
/// where they were, guards free copies, voids put the copies back, the realized P&amp;L subtracts it, and Reports ▸
/// Shrinkage follows it over time.</summary>
public class ShrinkageTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);
    private static readonly SiteAccess All = SiteAccess.Unrestricted;
    private static readonly InventoryActor Me = new(7, "andrew");

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly InventoryWriteOffService _writeOffs;
    private readonly ShrinkageReportService _report;

    public ShrinkageTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        var clock = new Clock(Now);
        _writeOffs = new InventoryWriteOffService(_factory, new SellableStockService(_factory), clock);
        _report = new ShrinkageReportService(_factory, new SalesReportService(_factory, [], clock), null, clock);
    }

    public void Dispose() => _conn.Dispose();

    // ── Recording ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Stolen_TakesTheCopiesOut_AtCost_WithWhenAndWhere()
    {
        var shelf = Location("Display case");
        var lot = Lot(Product("Lightning Bolt", ProductCategory.Single), shelf, quantity: 3, cost: 2.5m);
        var lastWeekend = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);

        var stolen = _writeOffs.WriteOff(new WriteOffRequest(lot, 2, "Stolen", null, null, "Missing after the weekend event", lastWeekend), All, Me);

        Assert.Equal(("Stolen", 2, 5m, true, false), (stolen.Reason, stolen.Quantity, stolen.TotalCost, stolen.IsShrinkage, stolen.MissingCost));
        Assert.Equal((lastWeekend, Now), (stolen.OccurredAt, stolen.CreatedAt));
        Assert.Equal(("Display case", "TMT"), (stolen.LocationName, stolen.SetCode));
        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(1, check.Lots.Single(l => l.Id == lot).Quantity);
        var row = check.InventoryWriteOffs.Single();
        Assert.Equal(shelf, row.LocationId);
        Assert.NotNull(row.LotSnapshot);
        Assert.Equal(AuditKinds.WriteOff, check.AuditEvents.Single().Kind);
    }

    [Fact]
    public void Recording_IsRefused_ForTooManyCopies_ABadDate_OrListedAndOrderedCopies()
    {
        var product = Product("Sol Ring", ProductCategory.Single);
        var lot = Lot(product, Location("Binder"), quantity: 2, cost: 1m);

        Assert.Equal(409, Code(() => _writeOffs.WriteOff(new WriteOffRequest(lot, 3, "Lost", null, null, null), All, Me)));
        Assert.Equal(400, Code(() => _writeOffs.WriteOff(new WriteOffRequest(lot, 0, "Lost", null, null, null), All, Me)));
        Assert.Equal(400, Code(() => _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Lost", null, null, null, Now.AddDays(1)), All, Me)));
        Assert.Equal(400, Code(() => _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Eaten", null, null, null), All, Me)));

        // One copy is on an open order, one is listed: nothing is free.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var customer = new Customer { Name = "Buyer" };
            ctx.Customers.Add(customer);
            ctx.SaveChanges();
            var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Manual, Status = OrderStatus.Created, OrderDate = Now };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, LotId = lot, ProductId = product, NameSnapshot = "Sol Ring", Quantity = 1, UnitSalePrice = 2m });
            ctx.Listings.Add(new Listing { LotId = lot, Channel = SalesChannel.Manual, Status = ListingStatus.Listed, ListedPrice = 2m });
            ctx.SaveChanges();
        }
        Assert.Equal(0, _writeOffs.Target(lot, All).Free);
        var ex = Assert.Throws<InventoryActionException>(() => _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Damaged", null, null, null), All, Me));
        Assert.Equal(409, ex.StatusCode);

        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(2, check.Lots.Single(l => l.Id == lot).Quantity);
        Assert.Empty(check.InventoryWriteOffs);
    }

    [Fact]
    public void ABatch_IsAllOrNothing()
    {
        var shelf = Location("Shelf");
        var first = Lot(Product("Booster Pack", ProductCategory.Pack), shelf, quantity: 5, cost: 4m);
        var second = Lot(Product("Collector Booster", ProductCategory.Pack), shelf, quantity: 1, cost: 20m);

        Assert.Equal(409, Code(() => _writeOffs.WriteOff(new WriteOffBatchRequest([new(first, 2), new(second, 2)], "Damaged", null, null, "Water damage"), All, Me)));
        Assert.Equal(400, Code(() => _writeOffs.WriteOff(new WriteOffBatchRequest([new(first, 1), new(first, 1)], "Damaged", null, null, null), All, Me)));
        using (var check = new OmniCardDbContext(_opts))
        {
            Assert.Equal(5, check.Lots.Single(l => l.Id == first).Quantity);
            Assert.Empty(check.InventoryWriteOffs);
        }

        var done = _writeOffs.WriteOff(new WriteOffBatchRequest([new(first, 2), new(second, 1)], "Damaged", null, null, "Water damage"), All, Me);
        Assert.Equal([8m, 20m], done.Select(d => d.TotalCost));
        using var after = new OmniCardDbContext(_opts);
        Assert.Equal(3, after.Lots.Single(l => l.Id == first).Quantity);
        Assert.False(after.Lots.Any(l => l.Id == second));
    }

    [Fact]
    public void NoCost_RecordsAZeroLoss_Flagged()
    {
        var lot = Lot(Product("Bulk common", ProductCategory.Single), Location("Bulk box"), quantity: 10, cost: null);
        var lost = _writeOffs.WriteOff(new WriteOffRequest(lot, 4, "Lost", null, null, null), All, Me);
        Assert.Equal((0m, true, (decimal?)null), (lost.TotalCost, lost.MissingCost, lost.UnitCost));
        Assert.Equal(0m, Analytics().GetRealized().TotalShrinkage);
        Assert.Equal(4, Analytics().GetRealized().ShrinkageUnits);
    }

    // ── Voiding ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Void_PutsTheCopiesBackIntoTheirLot_AndKeepsTheRecord()
    {
        var lot = Lot(Product("Booster Box", ProductCategory.Box), Location("Back room"), quantity: 2, cost: 100m);
        var w = _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Stolen", null, null, null), All, Me);

        Assert.Equal(400, Code(() => _writeOffs.Void(w.Id, " ", All, Me)));
        var voided = _writeOffs.Void(w.Id, "Found it behind the counter", All, Me);

        Assert.NotNull(voided.VoidedAt);
        Assert.Equal(("andrew", "Found it behind the counter"), (voided.VoidedByName, voided.VoidReason));
        Assert.Equal(409, Code(() => _writeOffs.Void(w.Id, "again", All, Me)));
        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(2, check.Lots.Single(l => l.Id == lot).Quantity);
        var restore = check.Movements.Single(m => m.Type == MovementType.Restore);
        Assert.Equal((lot, 1, w.Id), (restore.LotId!.Value, restore.Quantity, restore.WriteOffId!.Value));
        Assert.Contains(check.AuditEvents, a => a.Kind == AuditKinds.WriteOffVoid);
        Assert.Single(check.InventoryWriteOffs); // still on record
        Assert.Equal(0m, Analytics().GetRealized().TotalShrinkage);
    }

    [Fact]
    public void Void_RemakesAGoneLot_WithItsDetails_InItsPocket()
    {
        var binder = Location("Trade binder", ContainerType.Binder);
        int lot, tag;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var t = new Tag { Name = "graded" };
            ctx.Tags.Add(t);
            var l = new InventoryLot
            {
                ProductId = Product("Black Lotus", ProductCategory.Single), Quantity = 1, UnitCost = 900m, LocationId = binder,
                Condition = "LP", Language = "ja", Page = 1, Slot = 4,
            };
            ctx.Lots.Add(l);
            ctx.SaveChanges();
            ctx.LotTags.Add(new LotTag { LotId = l.Id, TagId = t.Id });
            ctx.SaveChanges();
            (lot, tag) = (l.Id, t.Id);
        }

        var w = _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Damaged", null, null, "Coffee"), All, Me);
        using (var gone = new OmniCardDbContext(_opts))
            Assert.False(gone.Lots.Any(l => l.Id == lot));

        _writeOffs.Void(w.Id, "Wrong card", All, Me);

        using var check = new OmniCardDbContext(_opts);
        var back = check.Lots.Single();
        Assert.NotEqual(lot, back.Id);
        Assert.Equal((binder, 1, 4, "LP", "ja", 900m), (back.LocationId!.Value, back.Page!.Value, back.Slot!.Value, back.Condition, back.Language, back.UnitCost!.Value));
        Assert.Equal(tag, check.LotTags.Single(t => t.LotId == back.Id).TagId);
        Assert.Equal(back.Id, check.InventoryWriteOffs.Single().RestoredLotId);
    }

    [Fact]
    public void Void_OfASlab_BringsTheSlabBack()
    {
        var product = Product("Black Lotus", ProductCategory.Single);
        var shelf = Location("Case");
        var raw = Lot(product, shelf, quantity: 1, cost: 900m);
        var slab = _opts.Slab(Lot(product, shelf, quantity: 1, cost: 9000m), grade: "8.5");
        var w = _writeOffs.WriteOff(new WriteOffRequest(slab, 1, "Stolen", null, null, null), All, Me);
        _writeOffs.Void(w.Id, "Found it", All, Me);

        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(1, check.Lots.Single(l => l.Id == raw).Quantity);
        var back = check.Lots.Single(l => l.Id != raw);
        Assert.Equal((GradingCompany.Psa, "12345678", "8.5"), back.Label());
        Assert.Equal(8.5, back.GradeValue);
    }

    [Fact]
    public void Void_AtASiteTheCallerCantChange_IsRefused()
    {
        var site = NewSite("Shop");
        var lot = Lot(Product("Pack", ProductCategory.Pack), Location("Shop shelf", siteId: site), quantity: 1, cost: 4m);
        var w = _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Lost", null, null, null), All, Me);
        var readOnly = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [site] = SiteAccessLevel.Read });
        Assert.Equal(403, Code(() => _writeOffs.Void(w.Id, "oops", readOnly, Me)));
    }

    // ── P&L ──────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void RealizedPnl_SubtractsShrinkage_InThePeriodItOccurred_ButNeverGiftsOrVoids()
    {
        var shop = NewSite("Shop");
        var home = Lot(Product("Box", ProductCategory.Box), Location("Home shelf"), quantity: 10, cost: 50m);
        var away = Lot(Product("Pack", ProductCategory.Pack), Location("Shop shelf", siteId: shop), quantity: 10, cost: 5m);

        _writeOffs.WriteOff(new WriteOffRequest(home, 1, "Stolen", null, null, null, new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc)), All, Me);
        _writeOffs.WriteOff(new WriteOffRequest(home, 2, "Damaged", null, null, null), All, Me);
        _writeOffs.WriteOff(new WriteOffRequest(away, 3, "Lost", null, null, null), All, Me);
        _writeOffs.WriteOff(new WriteOffRequest(home, 1, "Giveaway", null, null, "League prize"), All, Me);
        var voided = _writeOffs.WriteOff(new WriteOffRequest(home, 1, "Stolen", null, null, null), All, Me);
        _writeOffs.Void(voided.Id, "Mistake", All, Me);

        var all = Analytics().GetRealized();
        Assert.Equal((50m + 100m + 15m, 6), (all.TotalShrinkage, all.ShrinkageUnits));
        Assert.Equal(-165m, all.NetProfit); // no sales: the loss is the bottom line

        var since2026 = Analytics().GetRealized(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(115m, since2026.TotalShrinkage); // last year's theft belongs to last year
        Assert.Equal(15m, Analytics().GetRealized(siteIds: [shop]).TotalShrinkage);
    }

    [Fact]
    public void Personal_LeavesShrinkageAndWriteOffs_OutOfProfitAndReports()
    {
        var home = Lot(Product("Box", ProductCategory.Box), Location("Home shelf"), quantity: 10, cost: 50m);
        _writeOffs.WriteOff(new WriteOffRequest(home, 2, "Damaged", null, null, null), All, Me);
        _writeOffs.WriteOff(new WriteOffRequest(home, 1, "Giveaway", null, null, "League prize"), All, Me);

        var realized = new AnalyticsService(_factory, [], countShrinkage: false).GetRealized();
        Assert.Equal((0m, 0, 0m), (realized.TotalShrinkage, realized.ShrinkageUnits, realized.NetProfit));

        var day = new DateOnly(2026, 12, 20);
        var request = new SalesReportRequest(day.AddDays(-1), day.AddDays(1), "total", null, null);
        SalesReportService Reports(OmniCard.Web.Data.Edition edition) =>
            new(_factory, [], new Clock(Now), edition: new OmniCard.Web.Data.AppEdition(edition));
        var personal = Reports(OmniCard.Web.Data.Edition.Personal);
        var server = Reports(OmniCard.Web.Data.Edition.Server);
        Assert.Equal((0m, 0m), (personal.Sales(request, null).Totals.Shrinkage, personal.Sales(request, null).Totals.Profit));
        Assert.Equal((100m, -100m), (server.Sales(request, null).Totals.Shrinkage, server.Sales(request, null).Totals.Profit));
        Assert.Contains("League prize", server.JournalCsv(day.AddDays(-1), day.AddDays(1), null));
        var journal = personal.JournalCsv(day.AddDays(-1), day.AddDays(1), null);
        Assert.DoesNotContain("League prize", journal);
        Assert.DoesNotContain("Damaged", journal);
    }

    // ── Over time ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Math_PeriodsStartOnMondaysAndFirsts_AndTheTrendKeepsQuietPeriods()
    {
        Assert.Equal(new DateOnly(2026, 12, 14), ShrinkageMath.PeriodStart(new DateOnly(2026, 12, 20), "week")); // Sunday → Monday
        Assert.Equal(new DateOnly(2026, 12, 1), ShrinkageMath.PeriodStart(new DateOnly(2026, 12, 20), "month"));
        Assert.Equal(1.67m, ShrinkageMath.Loss(1, 1.665m));
        Assert.True(ShrinkageMath.MissingCost(0m));

        var trend = ShrinkageMath.Trend(
        [
            new(new DateOnly(2026, 10, 3), WriteOffReason.Stolen, 2, 10m),
            new(new DateOnly(2026, 10, 9), WriteOffReason.Damaged, 1, 4m),
            new(new DateOnly(2026, 12, 1), WriteOffReason.Lost, 1, 1m),
            new(new DateOnly(2026, 12, 2), WriteOffReason.Gift, 5, 50m), // not shrinkage
        ], new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31), "month");

        Assert.Equal([new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 1)], trend.Select(p => p.Period));
        Assert.Equal([14m, 0m, 1m], trend.Select(p => p.Cost));
        Assert.Equal([10m, 0m, 4m], trend[0].ByReason.Select(r => r.Cost)); // Stolen, Lost, Damaged
    }

    [Fact]
    public void Report_TotalsLeaveOutVoids_AndFiltersByReasonTypeAndLocation()
    {
        var caseLoc = Location("Display case");
        var single = Lot(Product("Card", ProductCategory.Single), caseLoc, quantity: 10, cost: 1m);
        var pack = Lot(Product("Pack", ProductCategory.Pack, game: CardGame.Pokemon), Location("Back room"), quantity: 10, cost: 5m);
        _writeOffs.WriteOff(new WriteOffRequest(single, 2, "Stolen", null, null, null, new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc)), All, Me);
        _writeOffs.WriteOff(new WriteOffRequest(pack, 1, "Damaged", null, null, null, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc)), All, Me);
        _writeOffs.WriteOff(new WriteOffRequest(pack, 1, "Giveaway", null, null, null), All, Me);
        var mistake = _writeOffs.WriteOff(new WriteOffRequest(single, 1, "Lost", null, null, null), All, Me);
        _writeOffs.Void(mistake.Id, "Miscounted", All, Me);

        var range = new ShrinkageReportRequest(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31));
        var report = _report.Report(range, null);
        Assert.Equal((2, 3, 7m), (report.Totals.Records, report.Totals.Units, report.Totals.Cost));
        Assert.Equal([2m, 0m, 5m], report.ByReason.Select(r => r.Cost));
        Assert.Equal([2m, 5m], report.Periods.Select(p => p.Cost));
        Assert.Equal(2, report.Rows.Count);
        Assert.Equal(["Pokemon", "Mtg"], report.ByGame.Select(g => g.Key));
        Assert.Equal(["Back room", "Display case"], report.Locations);

        Assert.Equal(3, _report.Report(range with { IncludeVoided = true }, null).Rows.Count);
        Assert.Equal(2m, _report.Report(range with { ItemType = "card" }, null).Totals.Cost);
        Assert.Equal(5m, _report.Report(range with { Reason = "Damaged" }, null).Totals.Cost);
        Assert.Equal(2m, _report.Report(range with { Location = "display CASE" }, null).Totals.Cost);
        Assert.Throws<ReportRequestException>(() => _report.Report(range with { Reason = "Gift" }, null));

        var csv = _report.Csv(range with { IncludeVoided = true }, null).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, csv.Length);
        Assert.StartsWith("Occurred,Recorded,Reason", csv[0]);
        Assert.Contains(csv, l => l.Contains("Miscounted"));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private AnalyticsService Analytics() => new(_factory, []);

    private static int Code(Action action) => Assert.Throws<InventoryActionException>(action).StatusCode;

    private int NewSite(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var site = new Site { Name = name };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    private int Location(string name, ContainerType type = ContainerType.Box, int siteId = Site.DefaultSiteId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = type, SiteId = siteId, TotalPages = 10 };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int Product(string name, ProductCategory category, CardGame game = CardGame.Mtg)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = game, Category = category, Name = name, SetCode = "TMT" };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int Lot(int productId, int locationId, int quantity, decimal? cost)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, LocationId = locationId, UnitCost = cost };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private sealed class Clock(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
