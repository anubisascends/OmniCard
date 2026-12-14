using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Api.Controllers;

namespace OmniCard.Tests.Web;

/// <summary>The order editor's add-card search and AddLine guard: only listed-for-sale cards, and only
/// copies not already on an open order.</summary>
public class OrdersSellableTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly OrderService _orders;
    private readonly OrdersController _controller;
    private readonly Mock<ISalesSettingsService> _settings = new();

    public OrdersSellableTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();

        var factory = new Factory(_opts);
        var settings = _settings.Object;
        _orders = new OrderService(factory, new ListingService(factory, settings), new FakeEbayListingService(),
            NullLogger<OrderService>.Instance);
        _controller = new OrdersController(_orders, new CustomerService(factory), settings, null!, null!, factory,
            new RequestSiteAccess(new HttpContextAccessor(), new SiteAccessService(factory), factory),
            new SellableStockService(factory));
    }

    public void Dispose() => _conn.Dispose();

    [Fact]
    public void Sellable_OffersListedCardsOnly()
    {
        var listed = SeedLot("Sol Ring", "C21", listedPrice: 2.5m);
        SeedLot("Sol Ring", "CMR", listedPrice: null); // in the collection, not for sale
        SeedLot("Lightning Bolt", "M10", listedPrice: 1m);

        var result = Sellable("sol ring");

        var card = Assert.Single(result);
        Assert.Equal(listed, card.LotId);
        Assert.Equal(2.5m, card.ListedPrice);
        Assert.Equal(1, card.Available);
    }

    [Fact]
    public void Sellable_MatchesEveryWord_AcrossNameAndSet()
    {
        var c21 = SeedLot("Sol Ring", "C21", listedPrice: 2m);
        SeedLot("Sol Ring", "CMR", listedPrice: 2m);

        Assert.Equal(c21, Assert.Single(Sellable("sol c21")).LotId);
        Assert.Empty(Sellable("50%"));
    }

    [Fact]
    public void Sellable_HidesCopiesAlreadyOnOpenOrders()
    {
        var lot = SeedLot("Sol Ring", "C21", listedPrice: 2m, quantity: 2);
        var order = SeedOrder();

        Assert.IsType<OrderLineDto>(_controller.AddLine(order, new AddOrderLineRequest { LotId = lot, UnitSalePrice = 2m }).Value);
        Assert.Equal(1, Assert.Single(Sellable("sol")).Available);

        Assert.IsType<OrderLineDto>(_controller.AddLine(order, new AddOrderLineRequest { LotId = lot, UnitSalePrice = 2m }).Value);
        Assert.Empty(Sellable("sol"));
    }

    [Fact]
    public void Sellable_FollowsGameSelector_UnlessAllGamesSettingIsOn()
    {
        var mtg = SeedLot("Jace Beleren", "FRA", listedPrice: 60m);
        var onePiece = SeedLot("Jace Pirate", "OP01", listedPrice: 1m, game: CardGame.OnePiece);

        Assert.Equal(mtg, Assert.Single(Sellable("jace")).LotId);

        _settings.SetupGet(s => s.OrderSearchAllGames).Returns(true);
        Assert.Equal(new[] { mtg, onePiece }, Sellable("jace").Select(c => c.LotId).Order());
    }

    [Fact]
    public void AddLine_SellsAnyCopyInStock_ButNeverMoreThanAreFree()
    {
        var unlisted = SeedLot("Sol Ring", "CMR", listedPrice: null, quantity: 3);
        var listed = SeedLot("Sol Ring", "C21", listedPrice: 2m);
        var order = SeedOrder();

        var line = Assert.IsType<OrderLineDto>(
            _controller.AddLine(order, new AddOrderLineRequest { LotId = unlisted, UnitSalePrice = 1m, Quantity = 2 }).Value);
        Assert.Equal(2, line.Quantity);
        Assert.IsType<OrderLineDto>(
            _controller.AddLine(order, new AddOrderLineRequest { LotId = listed, UnitSalePrice = 2m }).Value);

        // One copy of the stack is left; the listed card is gone.
        Assert.IsType<ConflictObjectResult>(
            _controller.AddLine(SeedOrder(), new AddOrderLineRequest { LotId = unlisted, UnitSalePrice = 1m, Quantity = 2 }).Result);
        Assert.IsType<OrderLineDto>(
            _controller.AddLine(SeedOrder(), new AddOrderLineRequest { LotId = unlisted, UnitSalePrice = 1m }).Value);
        Assert.IsType<ConflictObjectResult>(
            _controller.AddLine(SeedOrder(), new AddOrderLineRequest { LotId = listed, UnitSalePrice = 2m }).Result);
        Assert.IsType<BadRequestObjectResult>(
            _controller.AddLine(SeedOrder(), new AddOrderLineRequest { LotId = listed, UnitSalePrice = 2m, Quantity = 0 }).Result);
    }

    [Fact]
    public async Task AddLine_RefusesAShippedOrder()
    {
        var lot = SeedLot("Sol Ring", "CMR", listedPrice: null, quantity: 3);
        var order = SeedOrder();
        _controller.AddLine(order, new AddOrderLineRequest { LotId = lot, UnitSalePrice = 1m });
        await _orders.SetStatusAsync(order, OrderStatus.Shipped);

        Assert.IsType<ConflictObjectResult>(
            _controller.AddLine(order, new AddOrderLineRequest { LotId = lot, UnitSalePrice = 1m }).Result);
    }

    [Fact]
    public void Sellable_InStock_OffersUnlistedCopiesAndSealed_WithSuggestedPrices()
    {
        var unlisted = SeedLot("Sol Ring", "CMR", listedPrice: null, quantity: 3);
        var listed = SeedLot("Sol Ring", "C21", listedPrice: 2.5m);
        int box;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var product = new Product
            {
                Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Sol Ring Collector Box", SetCode = "C21",
                Upc = "0195166349183", LastMarketPrice = 140m, SellPrice = 149.99m,
            };
            ctx.Products.Add(product);
            ctx.SaveChanges();
            var lot = new InventoryLot { ProductId = product.Id, Quantity = 4 };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            box = lot.Id;
        }

        Assert.Equal([listed], Sellable("sol").Select(c => c.LotId));     // listed only by default

        var inStock = Assert.IsAssignableFrom<IReadOnlyList<SellableListingDto>>(
            _controller.Sellable("sol", "Mtg", inStock: true).Value).ToDictionary(c => c.LotId);
        Assert.Equal(new[] { unlisted, listed, box }.Order(), inStock.Keys.Order());
        Assert.False(inStock[unlisted].IsListed);
        Assert.Equal(3, inStock[unlisted].Available);
        Assert.True(inStock[listed].IsListed);
        Assert.Equal(2.5m, inStock[listed].Price);
        Assert.Equal("Box", inStock[box].Category);
        Assert.Equal(149.99m, inStock[box].Price);                       // the shelf price beats market
        Assert.Equal(140m, inStock[box].MarketPrice);
        Assert.Null(inStock[box].Condition);

        // A box barcode (leading zero or not) and a scanned card label find their copy alone.
        Assert.Equal([box], InStock("195166349183"));
        Assert.Equal([unlisted], InStock($"https://shop.example/app/card/{unlisted}"));
    }

    private IEnumerable<int> InStock(string q) =>
        Assert.IsAssignableFrom<IReadOnlyList<SellableListingDto>>(_controller.Sellable(q, "Mtg", inStock: true).Value)
            .Select(c => c.LotId);

    [Fact]
    public void Sellable_PutsTheOrdersSiteFirst_AndNamesOtherSites()
    {
        var shop = SeedSite("Shop");
        var home = SeedLot("Sol Ring", "C21", listedPrice: 2m);                  // unlocated = Default site
        var atShop = SeedLot("Sol Ring", "CMR", listedPrice: 2m, siteId: shop);
        var controller = AsAdmin();

        var forShop = Assert.IsAssignableFrom<IReadOnlyList<SellableListingDto>>(
            controller.Sellable("sol", "Mtg", siteId: shop).Value);
        Assert.Equal([atShop, home], forShop.Select(c => c.LotId));
        Assert.Null(forShop[0].SiteName);                                      // the order's own site
        Assert.Equal(OmniCard.Shared.Sites.Site.DefaultSiteName, forShop[1].SiteName); // another site is named

        var onlyShop = Assert.IsAssignableFrom<IReadOnlyList<SellableListingDto>>(
            controller.Sellable("sol", "Mtg", siteId: shop, onlySite: true).Value);
        Assert.Equal(atShop, Assert.Single(onlyShop).LotId);

        // Without a site nothing is named.
        Assert.All(Assert.IsAssignableFrom<IReadOnlyList<SellableListingDto>>(controller.Sellable("sol", "Mtg").Value),
            c => Assert.Null(c.SiteName));
    }

    /// <summary>The controller as an administrator (every site writable).</summary>
    private OrdersController AsAdmin()
    {
        int admin;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var user = new OmniCard.Shared.Settings.User { Username = "boss", PasswordHash = "x", IsAdmin = true };
            ctx.Users.Add(user);
            ctx.SaveChanges();
            admin = user.Id;
        }
        var http = new DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, admin.ToString())], "test")),
        };
        var factory = new Factory(_opts);
        return new OrdersController(_orders, new CustomerService(factory), _settings.Object, null!, null!, factory,
            new RequestSiteAccess(new HttpContextAccessor { HttpContext = http }, new SiteAccessService(factory), factory),
            new SellableStockService(factory));
    }

    private int SeedSite(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var site = new OmniCard.Shared.Sites.Site { Name = name };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    private IReadOnlyList<SellableListingDto> Sellable(string q) =>
        Assert.IsAssignableFrom<IReadOnlyList<SellableListingDto>>(_controller.Sellable(q, "Mtg").Value);

    private int SeedLot(string name, string setCode, decimal? listedPrice, int quantity = 1, CardGame game = CardGame.Mtg,
        int? siteId = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = game, Category = ProductCategory.Single, Name = name, SetCode = setCode, SetName = setCode };
        ctx.Products.Add(product);
        int? locationId = null;
        if (siteId is int site)
        {
            var box = new OmniCard.Shared.Storage.StorageContainer { Name = $"Box {site}", SiteId = site };
            ctx.StorageContainers.Add(box);
            ctx.SaveChanges();
            locationId = box.Id;
        }
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = product.Id, Quantity = quantity, Condition = "NM", LocationId = locationId };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        if (listedPrice is decimal price)
        {
            ctx.Listings.Add(new Listing { LotId = lot.Id, Status = ListingStatus.Listed, ListedPrice = price, Quantity = quantity });
            ctx.SaveChanges();
        }
        return lot.Id;
    }

    private int SeedOrder()
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = ctx.Customers.FirstOrDefault() ?? ctx.Customers.Add(new Customer { Name = "Ada" }).Entity;
        ctx.SaveChanges();
        var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Manual, Status = OrderStatus.Created, StageKey = "created" };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        return order.Id;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    { public OmniCardDbContext CreateDbContext() => new(o); }
}
