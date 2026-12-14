using OmniCard.Web.Services.Sales;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>
/// Sales follow sites: an order belongs to a site (an empty order takes the site of its first copy),
/// the order list and the listings only show readable sites, per-order endpoints check the order's site,
/// picking moves a copy to its own site's for-sale location, and deleting a site moves its orders.
/// </summary>
public class SalesSiteScopeTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly SiteAccessService _access;
    private readonly SiteService _sites;
    private readonly SalesSettings _salesValues = new();
    private readonly Sales _sales;
    private readonly OrderService _orders;
    private readonly int _shop, _shed, _homeBox, _shopBox, _shedBox, _clerk, _customer;

    public SalesSiteScopeTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        _access = new SiteAccessService(_factory);
        _sales = new Sales(_salesValues);
        _sites = new SiteService(_factory, _access, salesSettings: _sales);
        _orders = new OrderService(_factory, new ListingService(_factory, _sales), new FakeEbayListingService(),
            NullLogger<OrderService>.Instance);

        _shop = _sites.Create("Shop", null).Id;
        _shed = _sites.Create("Shed", null).Id;
        _homeBox = AddLocation("Home box", Site.DefaultSiteId);
        _shopBox = AddLocation("Shop box", _shop);
        _shedBox = AddLocation("Shed box", _shed);
        _clerk = AddUser("clerk");
        // The clerk can read the shop but not change it, and can't see the shed at all.
        _sites.SetGrants(_shop, [(SitePrincipalType.User, _clerk, SiteAccessLevel.Read)]);
        using var db = Db();
        var customer = new Customer { Name = "Ada", CreatedAt = DateTime.UtcNow };
        db.Customers.Add(customer);
        db.SaveChanges();
        _customer = customer.Id;
    }

    public void Dispose() => _conn.Dispose();

    private OmniCardDbContext Db() => new(_opts);

    private int AddUser(string name)
    {
        using var db = Db();
        var u = new User { Username = name, PasswordHash = "x" };
        db.Users.Add(u);
        db.SaveChanges();
        return u.Id;
    }

    private int AddLocation(string name, int siteId)
    {
        using var db = Db();
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box, SiteId = siteId };
        db.StorageContainers.Add(c);
        db.SaveChanges();
        return c.Id;
    }

    private int AddListedCard(string name, int locationId)
    {
        using var db = Db();
        var p = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = name, GameCardId = name.ToLowerInvariant() };
        db.Products.Add(p);
        db.SaveChanges();
        var lot = new InventoryLot { ProductId = p.Id, Quantity = 1, Condition = "NM", LocationId = locationId };
        db.Lots.Add(lot);
        db.SaveChanges();
        db.Listings.Add(new Listing { LotId = lot.Id, Channel = SalesChannel.Manual, Status = ListingStatus.Listed, ListedPrice = 2m, Quantity = 1 });
        db.SaveChanges();
        return lot.Id;
    }

    private int OrderAt(int siteId) => _orders.CreateOrder(_customer, SalesChannel.Manual, null, siteId).Id;

    private RequestSiteAccess RequestFor(int? userId)
    {
        var http = new DefaultHttpContext();
        if (userId is int id)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "test"));
        return new RequestSiteAccess(new HttpContextAccessor { HttpContext = http }, _access, _factory);
    }

    private OrdersController OrdersFor(int userId) =>
        new(_orders, new CustomerService(_factory), _sales, null!, null!, _factory, RequestFor(userId),
            new SellableStockService(_factory));

    /// <summary>Runs a <see cref="RequireSiteAccessAttribute"/> as MVC would, for <paramref name="userId"/>.</summary>
    private IActionResult? Filter(RequireSiteAccessAttribute attribute, int userId, Dictionary<string, object?> args)
    {
        var request = RequestFor(userId);
        var services = new ServiceCollection().AddSingleton(request).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        var context = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()), [], args, controller: null!);
        attribute.OnActionExecuting(context);
        return context.Result;
    }

    [Fact]
    public void OrderList_ShowsOnlyReadableSites_AndFollowsThePicker()
    {
        var home = OrderAt(Site.DefaultSiteId);
        var shop = OrderAt(_shop);
        var shed = OrderAt(_shed);

        var all = OrdersFor(_clerk).Get().Value!;
        Assert.Equal(new[] { home, shop }.Order(), all.Select(o => o.Id).Order());
        Assert.DoesNotContain(all, o => o.Id == shed);
        Assert.Equal("Shop", all.Single(o => o.Id == shop).SiteName);

        Assert.Equal([shop], OrdersFor(_clerk).Get(_shop).Value!.Select(o => o.Id));
        Assert.Empty(OrdersFor(_clerk).Get(_shed).Value!);
    }

    [Fact]
    public void AnEmptyOrder_TakesTheSiteOfItsFirstCopy_ThenKeepsIt()
    {
        var shedCard = AddListedCard("Shed card", _shedBox);
        var shopCard = AddListedCard("Shop card", _shopBox);
        var order = OrderAt(Site.DefaultSiteId);

        _orders.AddLine(order, shedCard, 2m);
        Assert.Equal(_shed, _orders.GetOrder(order)!.SiteId);

        _orders.AddLine(order, shopCard, 2m);
        Assert.Equal(_shed, _orders.GetOrder(order)!.SiteId);
    }

    [Fact]
    public void OrderEndpoints_CheckTheOrdersSite()
    {
        var home = OrderAt(Site.DefaultSiteId);
        var shop = OrderAt(_shop);
        var shed = OrderAt(_shed);
        var read = new RequireSiteAccessAttribute(SiteAccessLevel.Read) { Order = "id" };
        var write = new RequireSiteAccessAttribute(SiteAccessLevel.Write) { Order = "id" };

        Assert.Null(Filter(write, _clerk, new() { ["id"] = home }));
        Assert.Null(Filter(read, _clerk, new() { ["id"] = shop }));
        Assert.Equal(403, Assert.IsType<ObjectResult>(Filter(write, _clerk, new() { ["id"] = shop })).StatusCode);
        Assert.IsType<NotFoundObjectResult>(Filter(read, _clerk, new() { ["id"] = shed }));
    }

    [Fact]
    public void OrderLineAndListingIds_ResolveToTheirSites()
    {
        var shedCard = AddListedCard("Shed card", _shedBox);
        var order = OrderAt(_shed);
        var line = _orders.AddLine(order, shedCard, 2m);
        int listingId;
        using (var db = Db()) listingId = db.Listings.Single(l => l.LotId == shedCard).Id;

        Assert.IsType<NotFoundObjectResult>(Filter(new RequireSiteAccessAttribute(SiteAccessLevel.Write) { OrderLine = "lineId" },
            _clerk, new() { ["lineId"] = line.Id }));
        Assert.IsType<NotFoundObjectResult>(Filter(new RequireSiteAccessAttribute(SiteAccessLevel.Write) { Listing = "listingId" },
            _clerk, new() { ["listingId"] = listingId }));
    }

    [Fact]
    public void CreateOrder_RefusesASiteTheUserCantChange()
    {
        var result = OrdersFor(_clerk).Create(new() { CustomerId = _customer, SiteId = _shop });
        Assert.Equal(403, Assert.IsType<ObjectResult>(result.Result).StatusCode);

        var hidden = OrdersFor(_clerk).Create(new() { CustomerId = _customer, SiteId = _shed });
        Assert.IsType<BadRequestObjectResult>(hidden.Result);
    }

    [Fact]
    public void Sellable_OffersOnlyCopiesInSitesTheUserCanChange()
    {
        AddListedCard("Bolt one", _homeBox);
        AddListedCard("Bolt two", _shopBox);
        AddListedCard("Bolt three", _shedBox);

        var names = OrdersFor(_clerk).Sellable("bolt", "Mtg").Value!.Select(s => s.Name).ToList();

        Assert.Equal(["Bolt one"], names);
    }

    [Fact]
    public void PickList_IsLimitedToTheSites_AndNamesTheSiteWhenSeveral()
    {
        AddListedCard("Home card", _homeBox);
        AddListedCard("Shop card", _shopBox);
        AddListedCard("Shed card", _shedBox);
        var listings = new ListingService(_factory, _sales);

        var shopOnly = listings.GetPickList(siteIds: [_shop]);
        Assert.Equal("Shop box", Assert.Single(shopOnly).LocationName);

        var both = listings.GetPickList(siteIds: [Site.DefaultSiteId, _shop]);
        Assert.Equal(2, both.Count);
        Assert.Contains(both, e => e.LocationName == "Shop ▸ Shop box" && e.SiteName == "Shop");
    }

    [Fact]
    public void Pick_MovesEachCopyToItsOwnSitesForSaleLocation()
    {
        var homeShelf = AddLocation("Home for sale", Site.DefaultSiteId);
        var shopShelf = AddLocation("Shop for sale", _shop);
        _salesValues.ForSaleLocationId = homeShelf;          // set before sites: counts for the default site only
        _salesValues.SiteForSaleLocationIds[_shop] = shopShelf;
        var home = AddListedCard("Home card", _homeBox);
        var shop = AddListedCard("Shop card", _shopBox);

        Assert.Equal(2, new ListingService(_factory, _sales).MarkPicked([home, shop]));

        using var db = Db();
        Assert.Equal(homeShelf, db.Lots.Single(l => l.Id == home).LocationId);
        Assert.Equal(shopShelf, db.Lots.Single(l => l.Id == shop).LocationId);
    }

    [Fact]
    public void Pick_RefusesWhenTheCopysSiteHasNoForSaleLocation()
    {
        _salesValues.ForSaleLocationId = AddLocation("Home for sale", Site.DefaultSiteId);
        var shed = AddListedCard("Shed card", _shedBox);

        var ex = Assert.Throws<InvalidOperationException>(() => new ListingService(_factory, _sales).MarkPicked([shed]));
        Assert.Contains("Shed", ex.Message);
        using var db = Db();
        Assert.Equal(_shedBox, db.Lots.Single(l => l.Id == shed).LocationId);
    }

    [Fact]
    public void DeletingASite_MovesItsOrdersAndForSaleLocation()
    {
        var shed = OrderAt(_shed);
        var shelf = AddLocation("Shed for sale", _shed);
        _salesValues.SiteForSaleLocationIds[_shed] = shelf;

        _sites.Delete(_shed, _shop);

        Assert.Equal(_shop, _orders.GetOrder(shed)!.SiteId);
        Assert.Equal(shelf, _salesValues.SiteForSaleLocationIds[_shop]);
        Assert.False(_salesValues.SiteForSaleLocationIds.ContainsKey(_shed));
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }

    /// <summary>Sales settings kept in memory (the real service's per-site rules over <see cref="SalesSettings"/>).</summary>
    private sealed class Sales(SalesSettings s) : ISalesSettingsService
    {
        public int? ForSaleLocationId => s.ForSaleLocationId;
        public void SetForSaleLocationId(int? id) => s.ForSaleLocationId = id;
        public IReadOnlyDictionary<int, int> SiteForSaleLocationIds => s.SiteForSaleLocationIds;
        public void SetSiteForSaleLocation(int siteId, int? locationId)
        {
            if (locationId is int id) s.SiteForSaleLocationIds[siteId] = id;
            else s.SiteForSaleLocationIds.Remove(siteId);
        }
        public bool RepointForSaleLocation(int fromId, int toId) => false;
        public void MoveSiteForSaleLocation(int fromSiteId, int toSiteId)
        {
            if (s.SiteForSaleLocationIds.Remove(fromSiteId, out var id)) s.SiteForSaleLocationIds.TryAdd(toSiteId, id);
        }
        public bool MovePickedToForSaleLocation => s.MovePickedToForSaleLocation;
        public void SetMovePickedToForSaleLocation(bool move) => s.MovePickedToForSaleLocation = move;
        public bool OrderSearchAllGames => true;
        public void SetOrderSearchAllGames(bool allGames) { }
        public CompanyProfile GetCompany() => new();
        public void SaveCompany(CompanyProfile company) { }
        public ReceiptSettings GetReceipt() => new();
        public void SaveReceipt(ReceiptSettings receipt) { }
        public string SetLogo(string sourcePath) => "";
        public double? OrdersEditorWidth => null;
        public void SetOrdersEditorWidth(double width) { }
        public bool OrdersEditorCollapsed => false;
        public void SetOrdersEditorCollapsed(bool collapsed) { }
        public IReadOnlyList<WorkflowLane> GetWorkflowLanes() => WorkflowLane.Defaults();
        public void SaveWorkflowLanes(IEnumerable<WorkflowLane> lanes) { }
    }
}
