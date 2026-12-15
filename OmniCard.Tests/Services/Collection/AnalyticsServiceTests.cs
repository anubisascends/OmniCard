using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Collection;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Pricing;
using OmniCard.Tests.Fakes;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Storage;
using OmniCard.Collection.Sales;
using OmniCard.Tests.Services.Ebay;

namespace OmniCard.Tests.Services.Collection;

public class AnalyticsServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<OmniCardDbContext> _options;

    public AnalyticsServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<OmniCardDbContext>()
            .UseSqlite(_connection)
            .Options;
        using var ctx = new OmniCardDbContext(_options);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private IAnalyticsService CreateService(params ICardGameService[] gameServices) =>
        new AnalyticsService(new MockFactory(_options), gameServices);

    private IAnalyticsService CreateService(IBulkPricingSettingsService bulk, params ICardGameService[] gameServices) =>
        new AnalyticsService(new MockFactory(_options), gameServices, bulk);

    private static Product SeedProduct(OmniCardDbContext ctx, CardGame game, ProductCategory category,
        string name, string? gameCardId = null, bool foil = false, decimal marketPrice = 0m, decimal? lastMarketPrice = null)
    {
        var product = new Product
        {
            Game = game,
            Category = category,
            Name = name,
            GameCardId = gameCardId,
            Foil = foil,
            MarketPrice = marketPrice,
            LastMarketPrice = lastMarketPrice,
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product;
    }

    private static InventoryLot SeedLot(OmniCardDbContext ctx, int productId, int quantity, decimal? unitCost, int? locationId)
    {
        var lot = new InventoryLot
        {
            ProductId = productId,
            Quantity = quantity,
            UnitCost = unitCost,
            LocationId = locationId,
        };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot;
    }

    private static void SeedMovement(OmniCardDbContext ctx, int productId, int? lotId, MovementType type, int quantity, decimal? unitValue, DateTime? timestamp = null)
    {
        var movement = new InventoryMovement
        {
            ProductId = productId,
            LotId = lotId,
            Type = type,
            Quantity = quantity,
            UnitValue = unitValue,
        };
        if (timestamp.HasValue) movement.Timestamp = timestamp.Value;
        ctx.Movements.Add(movement);
        ctx.SaveChanges();
    }

    private static Order SeedOrder(OmniCardDbContext ctx, int customerId, OrderStatus status, DateTime? shippedAt,
        decimal marketplaceFees, decimal shippingCost, decimal shippingChargedToBuyer)
    {
        var order = new Order
        {
            CustomerId = customerId,
            Status = status,
            ShippedAt = shippedAt,
            MarketplaceFees = marketplaceFees,
            ShippingCost = shippingCost,
            ShippingChargedToBuyer = shippingChargedToBuyer,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        return order;
    }

    // --- Holdings ---

    [Fact]
    public void GetHoldings_ComputesTotals_AndBreakdowns_ForSinglesAndSealed()
    {
        using var ctx = new OmniCardDbContext(_options);
        var container = new StorageContainer { Name = "Binder A", ContainerType = ContainerType.Binder };
        ctx.StorageContainers.Add(container);
        ctx.SaveChanges();

        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1", foil: false);
        SeedLot(ctx, bolt.Id, 2, 1.50m, container.Id);

        var shock = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Shock", "shock-1", foil: true);
        SeedLot(ctx, shock.Id, 1, 3.00m, null); // Unassigned location

        var opCard = SeedProduct(ctx, CardGame.OnePiece, ProductCategory.Single, "Zoro", "op-1", foil: false);
        SeedLot(ctx, opCard.Id, 3, 2.00m, container.Id);

        // Sealed product: market comes from the persisted Product.LastMarketPrice (Task 1,
        // Phase 3 — eBay-derived). Product.MarketPrice ([NotMapped]) is irrelevant for sealed.
        var box = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Box, "Bloomburrow Booster Box",
            marketPrice: 999m, lastMarketPrice: 30.00m);
        SeedLot(ctx, box.Id, 2, 20.00m, container.Id);

        var mtgService = new FakeCardGameService(CardGame.Mtg, new Dictionary<(string, bool), decimal>
        {
            [("bolt-1", false)] = 5.00m,
            [("shock-1", true)] = 8.00m,
        });
        var opService = new FakeCardGameService(CardGame.OnePiece, new Dictionary<(string, bool), decimal>
        {
            [("op-1", false)] = 1.00m,
        });

        var service = CreateService(mtgService, opService);
        var holdings = service.GetHoldings();

        Assert.Equal(8, holdings.TotalUnits);
        Assert.Equal(52.00m, holdings.TotalCost);
        // 2*5 + 1*8 + 3*1 (singles, live) + 2*30 (sealed box, LastMarketPrice) = 81
        Assert.Equal(81.00m, holdings.TotalMarket);

        var byGame = holdings.ByGame.ToDictionary(l => l.Key);
        Assert.Equal(5, byGame["Mtg"].Units);
        Assert.Equal(46.00m, byGame["Mtg"].Cost);
        Assert.Equal(78.00m, byGame["Mtg"].Market); // 10 (bolt) + 8 (shock) + 60 (box, 2*30)
        Assert.Equal(3, byGame["OnePiece"].Units);
        Assert.Equal(6.00m, byGame["OnePiece"].Cost);
        Assert.Equal(3.00m, byGame["OnePiece"].Market);

        var byCategory = holdings.ByCategory.ToDictionary(l => l.Key);
        Assert.Equal(6, byCategory["Single"].Units);
        Assert.Equal(12.00m, byCategory["Single"].Cost);
        Assert.Equal(21.00m, byCategory["Single"].Market);
        Assert.Equal(2, byCategory["Box"].Units);
        Assert.Equal(40.00m, byCategory["Box"].Cost);
        Assert.Equal(60.00m, byCategory["Box"].Market); // LastMarketPrice-derived, not 0

        var byLocation = holdings.ByLocation.ToDictionary(l => l.Key);
        Assert.Equal(7, byLocation["Binder A"].Units);
        Assert.Equal(49.00m, byLocation["Binder A"].Cost);
        Assert.Equal(73.00m, byLocation["Binder A"].Market); // 10 (bolt) + 3 (op) + 60 (box)
        Assert.Equal(1, byLocation["Unassigned"].Units);
        Assert.Equal(3.00m, byLocation["Unassigned"].Cost);
        Assert.Equal(8.00m, byLocation["Unassigned"].Market);

        // Breakdowns reconcile to totals.
        Assert.Equal(holdings.TotalUnits, holdings.ByGame.Sum(l => l.Units));
        Assert.Equal(holdings.TotalCost, holdings.ByGame.Sum(l => l.Cost));
        Assert.Equal(holdings.TotalMarket, holdings.ByGame.Sum(l => l.Market));
        Assert.Equal(holdings.TotalUnits, holdings.ByCategory.Sum(l => l.Units));
        Assert.Equal(holdings.TotalUnits, holdings.ByLocation.Sum(l => l.Units));
    }

    [Fact]
    public void GetHoldings_NoLots_ReturnsZeroedTotals()
    {
        var service = CreateService();
        var holdings = service.GetHoldings();

        Assert.Equal(0, holdings.TotalUnits);
        Assert.Equal(0m, holdings.TotalCost);
        Assert.Equal(0m, holdings.TotalMarket);
        Assert.Empty(holdings.ByGame);
        Assert.Empty(holdings.ByCategory);
        Assert.Empty(holdings.ByLocation);
    }

    // --- Realized ---

    [Fact]
    public void GetRealized_PairsSellWithAcquire_ByLot_IncludingLotsSinceDeleted()
    {
        using var ctx = new OmniCardDbContext(_options);

        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        var boltLot = SeedLot(ctx, bolt.Id, 2, 1.50m, null);
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Acquire, 2, 1.50m); // cost 3
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Sell, 2, 5.00m);   // proceeds 10
        // Simulate the lot having since been deleted; its movement history persists.
        ctx.Lots.Remove(ctx.Lots.Single(l => l.Id == boltLot.Id));
        ctx.SaveChanges();

        var op = SeedProduct(ctx, CardGame.OnePiece, ProductCategory.Single, "Zoro", "op-1");
        var opLot = SeedLot(ctx, op.Id, 1, 2.00m, null);
        SeedMovement(ctx, op.Id, opLot.Id, MovementType.Acquire, 1, 2.00m); // cost 2
        SeedMovement(ctx, op.Id, opLot.Id, MovementType.Sell, 1, 1.00m);    // proceeds 1 (loss)

        // Unsold lot: only an Acquire movement, no Sell -> excluded entirely.
        var unsold = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Counterspell", "cs-1");
        var unsoldLot = SeedLot(ctx, unsold.Id, 5, 1.00m, null);
        SeedMovement(ctx, unsold.Id, unsoldLot.Id, MovementType.Acquire, 5, 1.00m);

        var service = CreateService();
        var realized = service.GetRealized();

        Assert.Equal(3, realized.TotalSold); // 2 (bolt) + 1 (op)
        Assert.Equal(11.00m, realized.TotalProceeds); // 10 + 1
        Assert.Equal(5.00m, realized.TotalCost); // 3 + 2
        Assert.Equal(6.00m, realized.TotalProceeds - realized.TotalCost); // profit

        var byGame = realized.ByGame.ToDictionary(l => l.Key);
        Assert.Equal(2, byGame["Mtg"].Count);
        Assert.Equal(10.00m, byGame["Mtg"].Proceeds);
        Assert.Equal(3.00m, byGame["Mtg"].Cost);
        Assert.Equal(1, byGame["OnePiece"].Count);
        Assert.Equal(1.00m, byGame["OnePiece"].Proceeds);
        Assert.Equal(2.00m, byGame["OnePiece"].Cost);

        // Unsold lot contributes nothing to totals or breakdowns.
        Assert.Equal(3, byGame.Values.Sum(l => l.Count));
    }

    [Fact]
    public void GetRealized_PartialSale_ProratesCostToSoldQuantity_NotWholeLot()
    {
        using var ctx = new OmniCardDbContext(_options);

        // Qty-2 lot acquired @ $4/unit ($8 total); only 1 unit sold @ $10. The eBay
        // decrement-on-sale flow leaves the lot at qty 1 (still held), so realized cost must be
        // prorated to the 1 sold unit ($4), not the whole lot's $8 acquire cost.
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        var boltLot = SeedLot(ctx, bolt.Id, 1, 4.00m, null); // lot now holds the 1 remaining unit
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Acquire, 2, 4.00m); // original lot: 2 @ $4
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Sell, 1, 10.00m);   // sold 1 @ $10

        var service = CreateService();
        var realized = service.GetRealized();

        Assert.Equal(1, realized.TotalSold);
        Assert.Equal(10.00m, realized.TotalProceeds);
        Assert.Equal(4.00m, realized.TotalCost); // prorated: 1 * ($8 / 2), not the full $8
        Assert.Equal(6.00m, realized.TotalProceeds - realized.TotalCost);

        var byGame = realized.ByGame.ToDictionary(l => l.Key);
        Assert.Equal(1, byGame["Mtg"].Count);
        Assert.Equal(10.00m, byGame["Mtg"].Proceeds);
        Assert.Equal(4.00m, byGame["Mtg"].Cost);
    }

    [Fact]
    public void HoldingsAndSales_CanBeLimitedToSites_AndBrokenDownBySite()
    {
        using var ctx = new OmniCardDbContext(_options);
        var shop = new OmniCard.Shared.Sites.Site { Name = "Shop" };
        ctx.Sites.Add(shop);
        ctx.SaveChanges();
        var shopBox = new StorageContainer { Name = "Shop box", ContainerType = ContainerType.Box, SiteId = shop.Id };
        ctx.StorageContainers.Add(shopBox);
        ctx.SaveChanges();

        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        SeedLot(ctx, bolt.Id, 2, 1m, null);                       // unlocated = the default site
        var shopLot = SeedLot(ctx, bolt.Id, 3, 1m, shopBox.Id);
        SeedMovement(ctx, bolt.Id, shopLot.Id, MovementType.Acquire, 4, 1m);
        SeedMovement(ctx, bolt.Id, shopLot.Id, MovementType.Sell, 1, 5m);
        var customer = new Customer { Name = "Ada" };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        var homeOrder = SeedOrder(ctx, customer.Id, OrderStatus.Shipped, DateTime.UtcNow, 1m, 0m, 0m);
        var shopOrder = SeedOrder(ctx, customer.Id, OrderStatus.Shipped, DateTime.UtcNow, 2m, 0m, 0m);
        shopOrder.SiteId = shop.Id;
        ctx.SaveChanges();

        var service = CreateService(new FakeCardGameService(CardGame.Mtg, new Dictionary<(string, bool), decimal>
        {
            [("bolt-1", false)] = 2m,
        }));

        var all = service.GetHoldings();
        Assert.Equal(5, all.TotalUnits);
        Assert.Equal(
            [(OmniCard.Shared.Sites.Site.DefaultSiteName, 2), ("Shop", 3)],
            all.BySite!.OrderBy(l => l.Key).Select(l => (l.Key, l.Units)));
        Assert.Equal(3, service.GetHoldings([shop.Id]).TotalUnits);

        var shopSales = service.GetRealized(siteIds: [shop.Id]);
        Assert.Equal((1, 5m, 2m), (shopSales.TotalSold, shopSales.TotalProceeds, shopSales.TotalFees));
        Assert.Equal("Shop", Assert.Single(shopSales.BySite!).Key);
        var homeSales = service.GetRealized(siteIds: [OmniCard.Shared.Sites.Site.DefaultSiteId]);
        Assert.Equal((0, 1m), (homeSales.TotalSold, homeSales.TotalFees));
        Assert.Equal(3m, service.GetRealized().TotalFees);
    }

    [Fact]
    public void GetRealized_NoSales_ReturnsEmptySummary()
    {
        using var ctx = new OmniCardDbContext(_options);
        var product = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        var lot = SeedLot(ctx, product.Id, 3, 1.00m, null);
        SeedMovement(ctx, product.Id, lot.Id, MovementType.Acquire, 3, 1.00m);

        var service = CreateService();
        var realized = service.GetRealized();

        Assert.Equal(0, realized.TotalSold);
        Assert.Equal(0m, realized.TotalProceeds);
        Assert.Equal(0m, realized.TotalCost);
        Assert.Empty(realized.ByGame);
    }

    [Fact]
    public void GetRealized_Since_FiltersSellsByTimestamp_ButKeepsPairedAcquireCostRegardlessOfItsOwnDate()
    {
        using var ctx = new OmniCardDbContext(_options);

        // Old sale (2023) — cost (Acquire) happened even earlier, in 2022.
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        var boltLot = SeedLot(ctx, bolt.Id, 2, 1.50m, null);
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Acquire, 2, 1.50m, new DateTime(2022, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Sell, 2, 5.00m, new DateTime(2023, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        // Recent sale (2025) on a lot whose Acquire cost is from 2024 — should always be included
        // regardless of the Acquire's own date, since only the Sell's Timestamp is filtered.
        var op = SeedProduct(ctx, CardGame.OnePiece, ProductCategory.Single, "Zoro", "op-1");
        var opLot = SeedLot(ctx, op.Id, 1, 2.00m, null);
        SeedMovement(ctx, op.Id, opLot.Id, MovementType.Acquire, 1, 2.00m, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        SeedMovement(ctx, op.Id, opLot.Id, MovementType.Sell, 1, 1.00m, new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc));

        var service = CreateService();

        // since = start of 2025 -> only the OnePiece sale qualifies; its Acquire cost (2024) is
        // still included in full even though it predates the cutoff.
        var since2025 = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var realizedSince2025 = service.GetRealized(since2025);

        Assert.Equal(1, realizedSince2025.TotalSold);
        Assert.Equal(1.00m, realizedSince2025.TotalProceeds);
        Assert.Equal(2.00m, realizedSince2025.TotalCost); // paired Acquire cost included despite 2024 date
        var byGame = realizedSince2025.ByGame.ToDictionary(l => l.Key);
        Assert.True(byGame.ContainsKey("OnePiece"));
        Assert.False(byGame.ContainsKey("Mtg")); // excluded: its Sell predates the cutoff

        // since = null (default, all-time) -> unchanged from the no-arg overload's prior behavior.
        var realizedAllTime = service.GetRealized();
        var realizedAllTimeExplicitNull = service.GetRealized(null);
        Assert.Equal(3, realizedAllTime.TotalSold); // 2 (bolt) + 1 (op)
        Assert.Equal(11.00m, realizedAllTime.TotalProceeds);
        Assert.Equal(5.00m, realizedAllTime.TotalCost);
        Assert.Equal(realizedAllTime.TotalSold, realizedAllTimeExplicitNull.TotalSold);
        Assert.Equal(realizedAllTime.TotalProceeds, realizedAllTimeExplicitNull.TotalProceeds);
        Assert.Equal(realizedAllTime.TotalCost, realizedAllTimeExplicitNull.TotalCost);
    }

    [Fact]
    public void GetRealized_IncludesOrderFeesAndShipping_FromShippedAndCompletedOrders()
    {
        using var ctx = new OmniCardDbContext(_options);

        // One sold lot via a Sell movement (proceeds 10, cost 4) — proceeds/cost are unaffected
        // by order data; they still come from movements alone.
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        var boltLot = SeedLot(ctx, bolt.Id, 1, 4.00m, null);
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Acquire, 1, 4.00m);
        SeedMovement(ctx, bolt.Id, boltLot.Id, MovementType.Sell, 1, 10.00m);

        var customer = new Customer { Name = "A" };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();

        // Counted: Shipped and Completed orders with a ShippedAt date.
        SeedOrder(ctx, customer.Id, OrderStatus.Shipped, DateTime.UtcNow, marketplaceFees: 1.5m, shippingCost: 0.8m, shippingChargedToBuyer: 1.0m);
        SeedOrder(ctx, customer.Id, OrderStatus.Completed, DateTime.UtcNow, marketplaceFees: 2.0m, shippingCost: 1.2m, shippingChargedToBuyer: 1.5m);
        // Excluded: not shipped/completed, or missing a ShippedAt.
        SeedOrder(ctx, customer.Id, OrderStatus.Created, null, marketplaceFees: 99m, shippingCost: 99m, shippingChargedToBuyer: 99m);
        SeedOrder(ctx, customer.Id, OrderStatus.Shipped, null, marketplaceFees: 99m, shippingCost: 99m, shippingChargedToBuyer: 99m);

        var service = CreateService();
        var realized = service.GetRealized();

        Assert.Equal(10m, realized.TotalProceeds);
        Assert.Equal(4m, realized.TotalCost);
        Assert.Equal(3.5m, realized.TotalFees); // 1.5 + 2.0
        Assert.Equal(2.0m, realized.TotalShippingCost); // 0.8 + 1.2
        Assert.Equal(2.5m, realized.TotalShippingCharged); // 1.0 + 1.5
    }

    [Fact]
    public void GetRealized_Since_FiltersOrderFeesAndShipping_ByShippedAt()
    {
        using var ctx = new OmniCardDbContext(_options);
        var customer = new Customer { Name = "A" };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();

        SeedOrder(ctx, customer.Id, OrderStatus.Shipped, new DateTime(2023, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            marketplaceFees: 1.5m, shippingCost: 0.8m, shippingChargedToBuyer: 1.0m); // too old, excluded
        SeedOrder(ctx, customer.Id, OrderStatus.Completed, new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            marketplaceFees: 2.0m, shippingCost: 1.2m, shippingChargedToBuyer: 1.5m); // within period

        var service = CreateService();
        var since2025 = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var realized = service.GetRealized(since2025);

        Assert.Equal(2.0m, realized.TotalFees);
        Assert.Equal(1.2m, realized.TotalShippingCost);
        Assert.Equal(1.5m, realized.TotalShippingCharged);
    }

    // --- Movements ---

    [Fact]
    public void GetMovements_NoFilter_OrdersNewestFirst_AndProjectsProductNameAndGame()
    {
        using var ctx = new OmniCardDbContext(_options);

        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        var op = SeedProduct(ctx, CardGame.OnePiece, ProductCategory.Single, "Zoro", "op-1");

        SeedMovement(ctx, bolt.Id, null, MovementType.Acquire, 4, 1.50m, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        SeedMovement(ctx, op.Id, null, MovementType.Sell, 1, 3.00m, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        SeedMovement(ctx, bolt.Id, null, MovementType.Adjust, -1, null, new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc));

        var service = CreateService();
        var results = service.GetMovements(new MovementFilter());

        Assert.Equal(3, results.Count);
        // Newest first: Sell (Jun) -> Adjust (Mar) -> Acquire (Jan)
        Assert.Equal(MovementType.Sell, results[0].Type);
        Assert.Equal("Zoro", results[0].ProductName);
        Assert.Equal(CardGame.OnePiece, results[0].Game);
        Assert.Equal(1, results[0].Quantity);
        Assert.Equal(3.00m, results[0].UnitValue);

        Assert.Equal(MovementType.Adjust, results[1].Type);
        Assert.Equal("Lightning Bolt", results[1].ProductName);
        Assert.Equal(CardGame.Mtg, results[1].Game);
        Assert.Null(results[1].UnitValue);

        Assert.Equal(MovementType.Acquire, results[2].Type);
    }

    [Fact]
    public void GetMovements_FiltersByType()
    {
        using var ctx = new OmniCardDbContext(_options);
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");

        SeedMovement(ctx, bolt.Id, null, MovementType.Acquire, 4, 1.50m);
        SeedMovement(ctx, bolt.Id, null, MovementType.Sell, 1, 3.00m);
        SeedMovement(ctx, bolt.Id, null, MovementType.Sell, 1, 4.00m);

        var service = CreateService();
        var results = service.GetMovements(new MovementFilter(Type: MovementType.Sell));

        Assert.Equal(2, results.Count);
        Assert.All(results, m => Assert.Equal(MovementType.Sell, m.Type));
    }

    [Fact]
    public void GetMovements_FiltersBySince()
    {
        using var ctx = new OmniCardDbContext(_options);
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");

        SeedMovement(ctx, bolt.Id, null, MovementType.Acquire, 1, 1.00m, new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        SeedMovement(ctx, bolt.Id, null, MovementType.Acquire, 1, 1.00m, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        var service = CreateService();
        var since = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var results = service.GetMovements(new MovementFilter(Since: since));

        Assert.Single(results);
        Assert.Equal(new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc), results[0].Timestamp);
    }

    [Fact]
    public void GetMovements_FiltersByProductQuery_CaseInsensitiveContains()
    {
        using var ctx = new OmniCardDbContext(_options);
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        var shock = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Shock", "shock-1");

        SeedMovement(ctx, bolt.Id, null, MovementType.Acquire, 1, 1.00m);
        SeedMovement(ctx, shock.Id, null, MovementType.Acquire, 1, 0.50m);

        var service = CreateService();
        var results = service.GetMovements(new MovementFilter(ProductQuery: "light"));

        Assert.Single(results);
        Assert.Equal("Lightning Bolt", results[0].ProductName);
    }

    [Fact]
    public void GetMovements_RespectsTake()
    {
        using var ctx = new OmniCardDbContext(_options);
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");

        for (var i = 0; i < 5; i++)
            SeedMovement(ctx, bolt.Id, null, MovementType.Acquire, 1, 1.00m, new DateTime(2025, 1, i + 1, 0, 0, 0, DateTimeKind.Utc));

        var service = CreateService();
        var results = service.GetMovements(new MovementFilter(Take: 2));

        Assert.Equal(2, results.Count);
        // Newest-first, so the two latest days (Jan 5, Jan 4) should be returned.
        Assert.Equal(new DateTime(2025, 1, 5, 0, 0, 0, DateTimeKind.Utc), results[0].Timestamp);
        Assert.Equal(new DateTime(2025, 1, 4, 0, 0, 0, DateTimeKind.Utc), results[1].Timestamp);
    }

    [Fact]
    public void GetMovements_NoMovements_ReturnsEmpty()
    {
        var service = CreateService();
        var results = service.GetMovements(new MovementFilter());
        Assert.Empty(results);
    }

    [Fact]
    public void GetMovements_IncludesRowsForDeletedProducts_WithPlaceholderNameAndNullGame()
    {
        using var ctx = new OmniCardDbContext(_options);
        var bolt = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Lightning Bolt", "bolt-1");
        SeedMovement(ctx, bolt.Id, null, MovementType.Acquire, 4, 1.50m, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var deleted = SeedProduct(ctx, CardGame.OnePiece, ProductCategory.Single, "Zoro", "op-1");
        SeedMovement(ctx, deleted.Id, null, MovementType.Sell, 1, 3.00m, new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        ctx.Products.Remove(ctx.Products.Single(p => p.Id == deleted.Id));
        ctx.SaveChanges();

        var service = CreateService();

        // Unfiltered: the deleted-product row is included, not silently dropped (audit ledger).
        var all = service.GetMovements(new MovementFilter());
        Assert.Equal(2, all.Count);
        Assert.Equal("(deleted product)", all[0].ProductName); // newest first: the Sell (Jun)
        Assert.Null(all[0].Game);
        Assert.Equal(MovementType.Sell, all[0].Type);
        Assert.Equal("Lightning Bolt", all[1].ProductName);
        Assert.Equal(CardGame.Mtg, all[1].Game);

        // A product-name query naturally excludes the nameless deleted-product row.
        var filtered = service.GetMovements(new MovementFilter(ProductQuery: "light"));
        Assert.Single(filtered);
        Assert.Equal("Lightning Bolt", filtered[0].ProductName);
    }

    [Fact]
    public void GetHoldings_ValuesBulkSinglesAtTheBulkRate_AndBreakdownsStillAddUp()
    {
        using var ctx = new OmniCardDbContext(_options);
        var binder = new StorageContainer { Name = "Binder A", ContainerType = ContainerType.Binder };
        var box = new StorageContainer { Name = "Bulk box", ContainerType = ContainerType.Box };
        ctx.StorageContainers.AddRange(binder, box);
        ctx.SaveChanges();

        var common = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Common", "c-1");      // $0.10 → bulk
        SeedLot(ctx, common.Id, 600, 0.05m, box.Id);
        SeedLot(ctx, common.Id, 400, 0.05m, binder.Id);
        var rare = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Rare", "r-1");          // $3 → not bulk
        SeedLot(ctx, rare.Id, 1, 1m, binder.Id);
        var foil = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Foil", "f-1", foil: true); // $0.80, any-foil threshold $0.50 → not bulk
        SeedLot(ctx, foil.Id, 1, 0m, binder.Id);
        var etched = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Etched", "e-1", foil: true); // $0.80, Etched threshold $1 → bulk
        ctx.Products.Find(etched.Id)!.FoilType = "Etched";
        ctx.SaveChanges();
        SeedLot(ctx, etched.Id, 10, 0m, box.Id);
        var unpriced = SeedProduct(ctx, CardGame.OnePiece, ProductCategory.Single, "Unpriced", "op-x"); // no price → all-games rule
        SeedLot(ctx, unpriced.Id, 100, 0m, box.Id);
        var sealedBox = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Box, "Box", lastMarketPrice: 0.10m); // sealed: never bulk
        SeedLot(ctx, sealedBox.Id, 1, 0m, box.Id);

        var mtg = new FakeCardGameService(CardGame.Mtg, new Dictionary<(string, bool), decimal>
        {
            [("c-1", false)] = 0.10m,
            [("r-1", false)] = 3.00m,
            [("f-1", true)] = 0.80m,
            [("e-1", true)] = 0.80m,
        });
        var op = new FakeCardGameService(CardGame.OnePiece, []);
        var bulk = new FakeBulkPricing(
            new BulkPricingRule { Game = CardGame.Mtg, Finish = BulkFinish.NonFoil, Threshold = 0.25m, Price = 5m, PerCards = 1000 },
            new BulkPricingRule { Game = CardGame.Mtg, Finish = BulkFinish.Foil, Threshold = 0.50m, Price = 20m, PerCards = 1000 },
            new BulkPricingRule { Game = CardGame.Mtg, Finish = BulkFinish.FoilType, FoilType = "etched", Threshold = 1m, Price = 10m, PerCards = 100 },
            new BulkPricingRule { Game = null, Finish = BulkFinish.NonFoil, Threshold = 0.10m, Price = 2m, PerCards = 1000 });

        var holdings = CreateService(bulk, mtg, op).GetHoldings();

        // 1000 commons at $0.005 = $5; rare $3; foil $0.80; 10 etched at $0.10 = $1; 100 unpriced at $0.002 = $0.20; box $0.10
        Assert.Equal(10.10m, holdings.TotalMarket);
        Assert.Equal(1110, holdings.BulkUnits);
        Assert.Equal(6.20m, holdings.BulkValue);
        Assert.Equal(100, holdings.UnpricedBulkUnits);

        // Pro-rated, so the split across locations still adds up to the total.
        var byLocation = holdings.ByLocation.ToDictionary(l => l.Key);
        Assert.Equal(3.00m + 2.00m + 0.80m, byLocation["Binder A"].Market);           // 400 commons + rare + foil
        Assert.Equal(3.00m + 1.00m + 0.20m + 0.10m, byLocation["Bulk box"].Market);    // 600 commons + etched + unpriced + box
        Assert.Equal(holdings.TotalMarket, holdings.ByLocation.Sum(l => l.Market));
        Assert.Equal(holdings.TotalMarket, holdings.ByGame.Sum(l => l.Market));
    }

    [Fact]
    public void GetHoldings_WithoutBulkRules_KeepsEveryCardAtItsOwnPrice()
    {
        using var ctx = new OmniCardDbContext(_options);
        var common = SeedProduct(ctx, CardGame.Mtg, ProductCategory.Single, "Common", "c-1");
        SeedLot(ctx, common.Id, 1000, 0.05m, null);
        var mtg = new FakeCardGameService(CardGame.Mtg, new Dictionary<(string, bool), decimal> { [("c-1", false)] = 0.10m });

        var holdings = CreateService(new FakeBulkPricing(), mtg).GetHoldings();

        Assert.Equal(100m, holdings.TotalMarket);
        Assert.Equal(0, holdings.BulkUnits);
    }

    // --- Test doubles ---

    private class FakeCardGameService(CardGame game, Dictionary<(string GameCardId, bool IsFoil), decimal> prices) : ICardGameService
    {
        public CardGame Game => game;
        public MatchDiagnostics? LastMatchDiagnostics => null;
        public Task DownloadBulkDataAsync(IProgress<string>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdatePricesAsync(IProgress<PriceUpdateProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public Task ComputeImageHashesAsync(bool forceAll = false, IProgress<string>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null, IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null) => null;
        public List<CardMatch> SearchCards(string query, int maxResults = 20) => [];
        public List<CardMatch> GetPrintings(string cardName) => [];
        public decimal? GetCurrentPrice(string gameCardId, bool isFoil) => prices.GetValueOrDefault((gameCardId, isFoil));
        public Dictionary<string, decimal> GetCurrentPrices(IEnumerable<string> gameCardIds, bool isFoil)
        {
            var result = new Dictionary<string, decimal>();
            foreach (var id in gameCardIds)
                if (prices.TryGetValue((id, isFoil), out var p))
                    result[id] = p;
            return result;
        }
        public void RecordCorrection(ulong scanHash, string correctCardId, ulong? artScanHash = null) { }
        public IReadOnlyList<SetInfo> GetAvailableSets() => [];
        public Task<List<SetCompletionSummary>> GetSetCompletionAsync(IEnumerable<CollectionCard> ownedCards, IProgress<string>? progress = null) => Task.FromResult(new List<SetCompletionSummary>());
        public List<MissingCard> GetMissingCards(string setCode, IEnumerable<string> ownedCollectorNumbers) => [];
        public List<SetCatalogCard> GetSetCards(string setCode) => [];
        public object? FindCardById(string gameCardId) => null;
    }

    [Fact]
    public async Task GetRealized_ReflectsCorrectedNumbers_AfterCompletedOrderEdit()
    {
        using (var seedCtx = new OmniCardDbContext(_options))
        {
            var product = SeedProduct(seedCtx, CardGame.Mtg, ProductCategory.Single, "Sol Ring", "sol-1");
            var lot = SeedLot(seedCtx, product.Id, 2, null, null);
            SeedMovement(seedCtx, product.Id, lot.Id, MovementType.Acquire, 2, 4.00m); // cost $4/unit

            var customer = new Customer { Name = "Ada" };
            seedCtx.Customers.Add(customer);
            seedCtx.SaveChanges();

            var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Manual, Status = OrderStatus.Created };
            seedCtx.Orders.Add(order);
            seedCtx.SaveChanges();

            var line = new OrderLine { OrderId = order.Id, LotId = lot.Id, ProductId = product.Id, Quantity = 2, UnitSalePrice = 10.00m, NameSnapshot = "Sol Ring" };
            seedCtx.OrderLines.Add(line);
            seedCtx.SaveChanges();

            var orderSvc = new OrderService(new MockFactory(_options),
                new ListingService(new MockFactory(_options), new StubSalesSettings()),
                new FakeEbayListingService(), Microsoft.Extensions.Logging.Abstractions.NullLogger<OrderService>.Instance);
            await orderSvc.SetStatusAsync(order.Id, OrderStatus.Shipped);
            await orderSvc.SetStatusAsync(order.Id, OrderStatus.Completed);

            var analytics = CreateService();
            var before = analytics.GetRealized();
            Assert.Equal(2, before.TotalSold);
            Assert.Equal(20.00m, before.TotalProceeds); // 2 * 10
            Assert.Equal(8.00m, before.TotalCost);      // 2 * 4

            // Correction: buyer only actually got 1 unit (the other was damaged) at a renegotiated
            // price of $8 for the unit that did ship.
            var shippedLine = orderSvc.GetLines(order.Id).Single();
            var updatedLine = new OrderLine { Id = shippedLine.Id, OrderId = order.Id, Quantity = 1, UnitSalePrice = 8.00m };
            var reloadedOrder = orderSvc.GetOrder(order.Id)!;
            await orderSvc.EditCompletedOrder(order.Id, reloadedOrder, [updatedLine], "One unit arrived damaged, refunded and adjusted price on the remaining unit");

            var after = analytics.GetRealized();
            Assert.Equal(1, after.TotalSold);
            Assert.Equal(8.00m, after.TotalProceeds); // 1 * 8
            Assert.Equal(4.00m, after.TotalCost);     // 1 * 4
        }
    }

    private sealed class StubSalesSettings : ISalesSettingsService
    {
        public int? ForSaleLocationId => 99;
        public void SetForSaleLocationId(int? id) { }
        public IReadOnlyDictionary<int, int> SiteForSaleLocationIds { get; } = new Dictionary<int, int>();
        public void SetSiteForSaleLocation(int siteId, int? locationId) { }
        public bool RepointForSaleLocation(int fromId, int toId) => false;
        public void MoveSiteForSaleLocation(int fromSiteId, int toSiteId) { }
        public bool MovePickedToForSaleLocation => true;
        public void SetMovePickedToForSaleLocation(bool move) { }
        public bool OrderSearchAllGames => false;
        public void SetOrderSearchAllGames(bool allGames) { }
        public CompanyProfile GetCompany() => new();
        public void SaveCompany(CompanyProfile company) { }
        public ReceiptSettings GetReceipt() => new();
        public void SaveReceipt(ReceiptSettings receipt) { }
        public string SetLogo(string sourcePath) => "company-logo.png";
        public double? OrdersEditorWidth => null;
        public void SetOrdersEditorWidth(double width) { }
        public bool OrdersEditorCollapsed => false;
        public void SetOrdersEditorCollapsed(bool collapsed) { }
        public IReadOnlyList<WorkflowLane> GetWorkflowLanes() => WorkflowLane.Defaults();
        public void SaveWorkflowLanes(IEnumerable<WorkflowLane> lanes) { }
    }

    private class MockFactory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }
}
