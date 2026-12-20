using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Reports ▸ Customer purchases: search by customer or product (each word, any case), every kind of line
/// (single, sealed, ad-hoc, gift card, a line known only by its lot, an imported order with no lines), cancelled and
/// open-cart orders, returns and voids, the walk-in, sites, dates, sorting and paging with totals over everything.</summary>
public class CustomerPurchaseReportServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-purchases-" + Guid.NewGuid().ToString("N"));
    private readonly CounterSettingsService _settings;
    private readonly CustomerPurchaseReportService _report;

    public CustomerPurchaseReportServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        var factory = new Factory(_opts);
        _settings = new CounterSettingsService(new DataPath(_dir));
        _report = new CustomerPurchaseReportService(factory, new SalesReportService(factory, []), _settings);
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private CustomerPurchaseReportDto Search(CustomerPurchaseRequest request, IReadOnlyCollection<int>? sites = null) =>
        _report.Search(request, sites);

    [Fact]
    public void SearchByCustomer_FindsEveryKindOfLine_TheyBought()
    {
        var alice = SeedCustomer("Alice Archer", "alice@example.com", tcgplayer: "archerA");
        var bob = SeedCustomer("Bob Builder", "bob@example.com");
        var single = SeedProduct("Sol Ring", ProductCategory.Single);
        var box = SeedProduct("Play Booster Box", ProductCategory.Box, upc: "195166123456");
        var lotOnly = SeedProduct("Lightning Bolt", ProductCategory.Single);
        var lot = SeedLot(lotOnly);

        SeedOrder(alice, OrderStatus.Completed, lines:
        [
            Line("Sol Ring", single, qty: 2, price: 3m),
            Line("Play Booster Box", box, qty: 1, price: 120m, discount: 10m),
            new OrderLine { NameSnapshot = "Lightning Bolt", LotId = lot, Quantity = 1, UnitSalePrice = 1m },
            new OrderLine { NameSnapshot = "Snacks: soda", IsAdHoc = true, Quantity = 1, UnitSalePrice = 2m },
            new OrderLine { NameSnapshot = "Gift card", GiftCardId = SeedGiftCard(), Quantity = 1, UnitSalePrice = 25m },
            new OrderLine { NameSnapshot = "Mystery item", Quantity = 1, UnitSalePrice = 4m },
        ]);
        SeedOrder(bob, OrderStatus.Completed, lines: [Line("Sol Ring", single, qty: 1, price: 3m)]);

        var report = Search(new CustomerPurchaseRequest(Customer: "ALICE"));

        Assert.All(report.Rows, r => Assert.Equal(alice, r.CustomerId));
        Assert.Equal(6, report.Rows.Count);
        var kinds = report.Rows.ToDictionary(r => r.ProductName!, r => r.Kind);
        Assert.Equal("Single", kinds["Sol Ring"]);
        Assert.Equal("Sealed", kinds["Play Booster Box"]);
        Assert.Equal("Single", kinds["Lightning Bolt"]); // the product of the lot the line sold
        Assert.Equal("AdHoc", kinds["Snacks: soda"]);
        Assert.Equal("GiftCard", kinds["Gift card"]);
        Assert.Equal("Other", kinds["Mystery item"]);
        Assert.Equal(110m, report.Rows.Single(r => r.ProductName == "Play Booster Box").LineTotal);
        Assert.Equal(6 + 110 + 1 + 2 + 25 + 4, report.Summary.Total);
        Assert.Equal(7, report.Summary.Quantity);
        Assert.Equal(1, report.Summary.Customers);
        Assert.Equal(1, report.Summary.Orders);

        // Email and TCGplayer username find her too; words may come in any order.
        Assert.Equal(6, Search(new CustomerPurchaseRequest(Customer: "example.com alice")).Summary.Lines);
        Assert.Equal(6, Search(new CustomerPurchaseRequest(Customer: "archera")).Summary.Lines);
        Assert.Empty(Search(new CustomerPurchaseRequest(Customer: "carol")).Rows);
    }

    [Fact]
    public void SearchByProduct_ShowsWhoBoughtIt()
    {
        var alice = SeedCustomer("Alice");
        var bob = SeedCustomer("Bob");
        var carol = SeedCustomer("Carol");
        var sol = SeedProduct("Sol Ring", ProductCategory.Single);
        var box = SeedProduct("Play Booster Box", ProductCategory.Box, upc: "195166123456");
        SeedOrder(alice, OrderStatus.Completed, lines: [Line("Sol Ring", sol, set: "Commander 2021")]);
        SeedOrder(bob, OrderStatus.Shipped, lines: [Line("Sol Ring", sol, set: "Commander Masters"), Line("Play Booster Box", box)]);
        SeedOrder(carol, OrderStatus.Completed, lines: [Line("Play Booster Box", box)]);

        var buyers = Search(new CustomerPurchaseRequest(Product: "sol ring")).Rows.Select(r => r.CustomerName).Order().ToList();
        Assert.Equal(["Alice", "Bob"], buyers);

        // Words match the name or the set.
        Assert.Equal("Bob", Assert.Single(Search(new CustomerPurchaseRequest(Product: "ring masters")).Rows).CustomerName);
        // A whole UPC finds the product.
        Assert.Equal(2, Search(new CustomerPurchaseRequest(Product: "195166123456")).Summary.Customers);
        // Customer and product together.
        Assert.Single(Search(new CustomerPurchaseRequest(Customer: "carol", Product: "booster")).Rows);
        Assert.Empty(Search(new CustomerPurchaseRequest(Customer: "carol", Product: "sol")).Rows);
    }

    [Fact]
    public void CancelledOrders_HiddenByDefault_OpenCartsNever_AndVoidsAndReturnsMarked()
    {
        var alice = SeedCustomer("Alice");
        var sol = SeedProduct("Sol Ring", ProductCategory.Single);
        var kept = SeedOrder(alice, OrderStatus.Completed, lines: [Line("Kept", sol, qty: 3)]);
        SeedOrder(alice, OrderStatus.Cancelled, lines: [Line("Cancelled", sol)]);
        SeedOrder(alice, OrderStatus.Created, channel: SalesChannel.Counter, lines: [Line("Open cart", sol)]);
        SeedOrder(alice, OrderStatus.Created, channel: SalesChannel.Counter, preOrder: true, lines: [Line("Pre-ordered", sol)]);
        SeedOrder(alice, OrderStatus.Packed, lines: [Line("Packing", sol)]);
        var voided = SeedOrder(alice, OrderStatus.Completed, channel: SalesChannel.Counter, completed: true, lines: [Line("Voided", sol)]);
        SeedReturn(kept, "Kept", 1, isVoid: false);
        SeedReturn(voided, "Voided", 1, isVoid: true);

        string[] Names(string? status) =>
            Search(new CustomerPurchaseRequest(CustomerId: alice, Status: status)).Rows.Select(r => r.ProductName!).Order().ToArray();

        Assert.Equal(["Kept", "Packing", "Pre-ordered", "Voided"], Names(null));
        Assert.Equal(["Kept", "Voided"], Names("sold"));
        Assert.Equal(["Packing", "Pre-ordered"], Names("open"));
        Assert.Equal(["Cancelled"], Names("cancelled"));
        Assert.Equal(["Cancelled", "Kept", "Packing", "Pre-ordered", "Voided"], Names("all"));

        var report = Search(new CustomerPurchaseRequest(CustomerId: alice, Status: "sold"));
        var keptRow = report.Rows.Single(r => r.ProductName == "Kept");
        Assert.Equal(1, keptRow.ReturnedQuantity);
        Assert.False(keptRow.Voided);
        Assert.True(report.Rows.Single(r => r.ProductName == "Voided").Voided);
        Assert.Equal(2, report.Summary.Returned);
        Assert.True(Search(new CustomerPurchaseRequest(Product: "pre-ordered")).Rows.Single().IsPreOrder);
        Assert.Equal("Alice", report.CustomerName);
    }

    [Fact]
    public void ImportedOrderWithoutLines_IsOneRow_AndTheWalkInIsMarked()
    {
        var buyer = SeedCustomer("TCG Buyer", tcgplayer: "buyer123");
        var walkIn = SeedCustomer(CounterSettingsService.WalkInName);
        using (var ctx = new OmniCardDbContext(_opts))
            _settings.SetWalkIn(ctx.Customers.Single(c => c.Id == walkIn));
        var imported = SeedOrder(buyer, OrderStatus.Shipped, channel: SalesChannel.TcgPlayer, lines: [],
            importedItems: 4, importedValue: 37.5m, number: "ABC-123");
        SeedOrder(buyer, OrderStatus.Created, lines: []); // an empty manual order: nothing bought
        SeedOrder(walkIn, OrderStatus.Completed, channel: SalesChannel.Counter, completed: true,
            lines: [Line("Sol Ring", SeedProduct("Sol Ring", ProductCategory.Single))]);

        var row = Assert.Single(Search(new CustomerPurchaseRequest(Customer: "buyer123")).Rows);
        Assert.Equal(imported, row.OrderId);
        Assert.Null(row.LineId);
        Assert.Equal("Imported", row.Kind);
        Assert.Equal(4, row.Quantity);
        Assert.Equal(37.5m, row.LineTotal);
        Assert.Equal("ABC-123", row.OrderNumber);
        Assert.Equal("TcgPlayer", row.Channel);
        Assert.Empty(Search(new CustomerPurchaseRequest(Product: "ABC")).Rows); // no product to match

        var sale = Assert.Single(Search(new CustomerPurchaseRequest(Product: "sol")).Rows);
        Assert.True(sale.IsWalkIn);
        Assert.False(row.IsWalkIn);
    }

    [Fact]
    public void Pages_Sorts_AndTotalsCoverEveryPage()
    {
        var alice = SeedCustomer("Alice");
        var bob = SeedCustomer("Bob");
        var sol = SeedProduct("Sol Ring", ProductCategory.Single);
        var start = DateTime.UtcNow.AddDays(-30);
        for (var i = 0; i < 25; i++)
            SeedOrder(i % 2 == 0 ? alice : bob, OrderStatus.Completed, date: start.AddDays(i),
                lines: [Line($"Card {i:00}", sol, qty: 1, price: i + 1)]);

        var first = Search(new CustomerPurchaseRequest(PageSize: 10));
        Assert.Equal(10, first.Rows.Count);
        Assert.Equal("Card 24", first.Rows[0].ProductName); // newest first by default
        Assert.Equal(25, first.Summary.Lines);
        Assert.Equal(25, first.Summary.Quantity);
        Assert.Equal(Enumerable.Range(1, 25).Sum(), first.Summary.Total);
        Assert.Equal(2, first.Summary.Customers);

        var last = Search(new CustomerPurchaseRequest(Page: 2, PageSize: 10));
        Assert.Equal(5, last.Rows.Count);
        Assert.Equal("Card 00", last.Rows[^1].ProductName);
        var all = Enumerable.Range(0, 3).SelectMany(p => Search(new CustomerPurchaseRequest(Page: p, PageSize: 10)).Rows).ToList();
        Assert.Equal(25, all.Select(r => r.LineId).Distinct().Count());

        Assert.Equal(25m, Search(new CustomerPurchaseRequest(Sort: "total")).Rows[0].LineTotal);
        Assert.Equal(1m, Search(new CustomerPurchaseRequest(Sort: "price", Dir: "asc")).Rows[0].UnitPrice);
        Assert.Equal("Alice", Search(new CustomerPurchaseRequest(Sort: "customer")).Rows[0].CustomerName);
        Assert.Equal("Bob", Search(new CustomerPurchaseRequest(Sort: "customer", Dir: "desc")).Rows[0].CustomerName);
        Assert.Equal("Card 00", Search(new CustomerPurchaseRequest(Sort: "product")).Rows[0].ProductName);
        Assert.Equal(CustomerPurchaseReportService.MaxPageSize, Search(new CustomerPurchaseRequest(PageSize: 10_000)).PageSize);
        Assert.Equal(CustomerPurchaseReportService.DefaultPageSize, Search(new CustomerPurchaseRequest(PageSize: 0)).PageSize);
    }

    [Fact]
    public void FollowsSitesAndDates_AndRefusesUnknownOptions()
    {
        var alice = SeedCustomer("Alice");
        var sol = SeedProduct("Sol Ring", ProductCategory.Single);
        int shop;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var site = new Site { Name = "Shop" };
            ctx.Sites.Add(site);
            ctx.SaveChanges();
            shop = site.Id;
        }
        SeedOrder(alice, OrderStatus.Completed, lines: [Line("Home sale", sol)]);
        SeedOrder(alice, OrderStatus.Completed, site: shop, lines: [Line("Shop sale", sol)]);
        SeedOrder(alice, OrderStatus.Completed, date: DateTime.UtcNow.AddDays(-40), lines: [Line("Old sale", sol)]);

        var atShop = Assert.Single(Search(new CustomerPurchaseRequest(), [shop]).Rows);
        Assert.Equal("Shop sale", atShop.ProductName);
        Assert.Equal("Shop", atShop.SiteName);
        Assert.Equal(2, Search(new CustomerPurchaseRequest(), [Site.DefaultSiteId]).Summary.Lines);

        var today = DateOnly.FromDateTime(DateTime.Now);
        Assert.Equal(2, Search(new CustomerPurchaseRequest(From: today.AddDays(-7))).Summary.Lines);
        Assert.Equal("Old sale", Assert.Single(Search(new CustomerPurchaseRequest(To: today.AddDays(-30))).Rows).ProductName);

        Assert.Throws<ReportRequestException>(() => Search(new CustomerPurchaseRequest(Status: "bogus")));
        Assert.Throws<ReportRequestException>(() => Search(new CustomerPurchaseRequest(Sort: "bogus")));
        Assert.Throws<ReportRequestException>(() => Search(new CustomerPurchaseRequest(Dir: "sideways")));
        Assert.Throws<ReportRequestException>(() => Search(new CustomerPurchaseRequest(From: today, To: today.AddDays(-1))));
    }

    /// <summary>The production provider: every query the report runs translates to SQL Server (ToQueryString needs no
    /// connection), with the search words as parameters rather than inlined text.</summary>
    [Fact]
    public void SqlServer_TranslatesTheWholeSearch()
    {
        var options = new DbContextOptionsBuilder<OmniCardDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True;").Options;
        using var ctx = new OmniCardDbContext(options);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var query = _report.Filtered(ctx,
            new CustomerPurchaseRequest(Customer: "zzqalice smith", CustomerId: 3, Product: "195166123456", From: today, To: today),
            "sold", [1, 2]);

        foreach (var sort in CustomerPurchaseReportService.Sorts)
            Assert.Contains("OFFSET", CustomerPurchaseReportService.Sorted(query, sort, true).Skip(50).Take(50).ToQueryString());
        var summary = query.GroupBy(_ => 1).Select(g => new { Lines = g.Count(), Quantity = g.Sum(x => x.Quantity), Total = g.Sum(x => x.Total) })
            .ToQueryString();
        Assert.Contains("SUM", summary);
        // ToQueryString declares parameters at the top; the statement itself must not hold the typed words.
        var statement = string.Join('\n', summary.Split('\n').Where(l => !l.StartsWith("DECLARE", StringComparison.Ordinal)));
        Assert.DoesNotContain("zzqalice", statement, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DISTINCT", query.Select(x => x.CustomerId).Distinct().ToQueryString());
        var matched = query.Where(x => x.LineId != null).Select(x => x.LineId!.Value);
        Assert.Contains("SUM", ctx.OrderReturnLines.Where(r => matched.Contains(r.OrderLineId)).GroupBy(_ => 1)
            .Select(g => g.Sum(r => r.Quantity)).ToQueryString());
    }

    // ── Seeding ──────────────────────────────────────────────────────────────────────────────────────────

    private static OrderLine Line(string name, int productId, int qty = 1, decimal price = 1m, decimal discount = 0m, string? set = null) =>
        new() { NameSnapshot = name, ProductId = productId, Quantity = qty, UnitSalePrice = price, DiscountAmount = discount, SetSnapshot = set };

    private int SeedCustomer(string name, string? email = null, string? tcgplayer = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = name, Email = email, TcgPlayerUsername = tcgplayer };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        return customer.Id;
    }

    private int SeedProduct(string name, ProductCategory category, string? upc = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = CardGame.Mtg, Category = category, Name = name, Upc = upc };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int SeedLot(int productId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = 0, Condition = "NM" };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private int SeedGiftCard()
    {
        using var ctx = new OmniCardDbContext(_opts);
        var card = new GiftCard { Code = "GC" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant() };
        ctx.GiftCards.Add(card);
        ctx.SaveChanges();
        return card.Id;
    }

    private int SeedOrder(int customerId, OrderStatus status, List<OrderLine> lines, SalesChannel channel = SalesChannel.Manual,
        bool preOrder = false, bool completed = false, DateTime? date = null, int site = Site.DefaultSiteId,
        int? importedItems = null, decimal? importedValue = null, string? number = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var when = date ?? DateTime.UtcNow;
        var order = new Order
        {
            CustomerId = customerId, Status = status, Channel = channel, IsPreOrder = preOrder, OrderDate = when, SiteId = site,
            CompletedAt = completed ? when : null, ImportedItemCount = importedItems, ImportedProductValue = importedValue,
            OrderNumber = number,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        foreach (var line in lines) line.OrderId = order.Id;
        ctx.OrderLines.AddRange(lines);
        ctx.SaveChanges();
        return order.Id;
    }

    private void SeedReturn(int orderId, string lineName, int quantity, bool isVoid)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var line = ctx.OrderLines.Single(l => l.OrderId == orderId && l.NameSnapshot == lineName);
        ctx.OrderReturns.Add(new OrderReturn
        {
            OrderId = orderId, IsVoid = isVoid, CreatedByName = "manager",
            Lines = [new OrderReturnLine { OrderLineId = line.Id, Quantity = quantity, Restocked = true }],
        });
        ctx.SaveChanges();
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }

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
