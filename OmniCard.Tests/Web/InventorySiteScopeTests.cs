using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>
/// Sealed inventory follows site grants and the site picker: quantities, lots and valuation count only
/// readable (or the picked) sites, a product held only in hidden sites disappears, and deleting a product
/// needs write access to every site holding it.
/// </summary>
public class InventorySiteScopeTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly SiteAccessService _access;
    private readonly SiteService _sites;
    private readonly int _shop, _shed, _shopBox, _shedBox, _user;

    public InventorySiteScopeTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        _access = new SiteAccessService(_factory);
        _sites = new SiteService(_factory, _access);

        _shop = _sites.Create("Shop", null).Id;
        _shed = _sites.Create("Shed", null).Id;
        _shopBox = AddLocation("Shop shelf", _shop);
        _shedBox = AddLocation("Shed shelf", _shed);
        _user = AddUser("clerk");
        _sites.SetGrants(_shop, [(SitePrincipalType.User, _user, SiteAccessLevel.Read)]);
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

    private int AddProduct(string name)
    {
        using var db = Db();
        var p = new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = name, LastMarketPrice = 100m };
        db.Products.Add(p);
        db.SaveChanges();
        return p.Id;
    }

    private void AddLot(int productId, int qty, int? locationId)
    {
        using var db = Db();
        db.Lots.Add(new InventoryLot { ProductId = productId, Quantity = qty, UnitCost = 10m, LocationId = locationId });
        db.SaveChanges();
    }

    private InventoryController ControllerFor(int? userId)
    {
        var http = new DefaultHttpContext();
        if (userId is int id)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "test"));
        var request = new RequestSiteAccess(new HttpContextAccessor { HttpContext = http }, _access, _factory);
        var catalog = new OmniCard.Tests.Fakes.FakeSealedCatalog();
        return new InventoryController(new InventoryService(_factory), _factory, request, catalog,
            new OmniCard.Collection.Inventory.SealedCatalogLinkService(_factory, catalog),
            new OmniCard.Tests.Fakes.FakeUpcLookup());
    }

    private static T Value<T>(ActionResult<T> r) => r.Result is ObjectResult o ? (T)o.Value! : r.Value!;

    /// <summary>Box A: 2 at home (no location), 3 at the shop, 4 in the shed. Box B: only in the shed.
    /// Box C: no lots at all.</summary>
    private (int A, int B, int C) Seed()
    {
        var a = AddProduct("Box A");
        AddLot(a, 2, null);
        AddLot(a, 3, _shopBox);
        AddLot(a, 4, _shedBox);
        var b = AddProduct("Box B");
        AddLot(b, 5, _shedBox);
        var c = AddProduct("Box C");
        return (a, b, c);
    }

    [Fact]
    public void Products_Count_Only_Readable_Sites_And_Hide_Products_Held_Elsewhere()
    {
        var (a, b, c) = Seed();
        var products = Value(ControllerFor(_user).Products(null, null)).ToDictionary(p => p.Id);

        Assert.Equal(5, products[a].TotalQuantity); // home 2 + shop 3; the shed is hidden
        Assert.False(products.ContainsKey(b));
        Assert.Equal(0, products[c].TotalQuantity);
    }

    [Fact]
    public void Products_With_A_Site_Count_Only_That_Site()
    {
        var (a, b, c) = Seed();
        var products = Value(ControllerFor(_user).Products(null, null, _shop)).ToDictionary(p => p.Id);

        Assert.Equal(3, products[a].TotalQuantity);
        Assert.False(products.ContainsKey(b));
        Assert.True(products.ContainsKey(c));
    }

    [Fact]
    public void Lots_And_Valuation_Follow_The_Scope()
    {
        var (a, _, _) = Seed();
        var clerk = ControllerFor(_user);

        var lots = Value(clerk.Lots(a));
        Assert.Equal([2, 3], lots.Select(l => l.Quantity).Order().ToArray());
        Assert.Equal("Shop shelf", lots.Single(l => l.Quantity == 3).LocationName);
        Assert.Equal("Shop", lots.Single(l => l.Quantity == 3).SiteName);
        Assert.Equal(Site.DefaultSiteName, lots.Single(l => l.Quantity == 2).SiteName);

        var shopOnly = Value(clerk.Valuation(null, null, _shop));
        Assert.Equal(3, shopOnly.TotalUnits);
        Assert.Equal(30m, shopOnly.TotalCost);
        Assert.Equal(300m, shopOnly.TotalMarket);
        Assert.Equal(5, Value(clerk.Valuation(null, null)).TotalUnits);
    }

    [Fact]
    public void A_Site_The_User_Cannot_Read_Narrows_To_Nothing()
    {
        var (a, _, _) = Seed();
        // ScopeTo an unreadable site gives an empty scope rather than widening it.
        Assert.Empty(Value(ControllerFor(_user).Lots(a, _shed)));
    }

    [Fact]
    public void Delete_Product_Needs_Write_To_Every_Site_Holding_It()
    {
        var (a, b, c) = Seed();
        var clerk = ControllerFor(_user);

        Assert.IsType<NotFoundResult>(clerk.DeleteProduct(b)); // only in the hidden shed
        Assert.IsType<NotFoundResult>(clerk.UpdateProduct(b, new ProductUpsertRequest { Name = "x", Game = "mtg" }));
        Assert.IsType<ObjectResult>(clerk.DeleteProduct(a));          // readable shop, but read-only → 403
        Assert.IsType<NoContentResult>(clerk.DeleteProduct(c));       // no lots: nothing to guard

        using var db = Db();
        Assert.True(db.Products.Any(p => p.Id == a));
        Assert.False(db.Products.Any(p => p.Id == c));
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }
}
