using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>The Inventory page's sealed catalog endpoints: products created or edited with a catalog link
/// take the catalog's price (and a typed market price only counts while unlinked), barcode lookup (catalog
/// first, then a barcode database's title), link suggestions and the bulk link.</summary>
public class InventoryCatalogLinkTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly FakeSealedCatalog _catalog = new();
    private readonly FakeUpcLookup _upc = new(new() { ["0123456789012"] = "Bloomburrow Collector Booster Display Box" });
    private readonly InventoryController _controller;

    public InventoryCatalogLinkTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        _catalog
            .Add(200, CardGame.Mtg, "Bloomburrow - Play Booster Display", "blb", 129.99m, upc: "195166253534")
            .Add(201, CardGame.Mtg, "Bloomburrow - Collector Booster Display", "blb", 299.99m)
            .Add(300, CardGame.Pokemon, "Delta Reign Elite Trainer Box", "DLR", 54.10m);
        var access = new RequestSiteAccess(new HttpContextAccessor(),
            new SiteAccessService(_factory), _factory);
        _controller = new InventoryController(new InventoryService(_factory), _factory, access, _catalog,
            new SealedCatalogLinkService(_factory, _catalog), _upc);
    }

    public void Dispose() => _conn.Dispose();

    private static T Value<T>(ActionResult<T> r) => r.Result is ObjectResult o ? (T)o.Value! : r.Value!;

    private Product Load(int id)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Products.AsNoTracking().Single(p => p.Id == id);
    }

    [Fact]
    public void Create_Linked_TakesTheCatalogPrice_NotTheTypedOne()
    {
        var created = Value(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Category = "Box", Name = "BLB play display", LastMarketPrice = 10m,
            TcgplayerProductId = 200, SellPrice = 139.99m,
        }));

        Assert.Equal(200, created.TcgplayerProductId);
        Assert.Equal(129.99m, created.LastMarketPrice);
        Assert.Equal(139.99m, created.SellPrice);
        Assert.Equal("blb", created.SetCode);
        Assert.Equal("195166253534", created.Upc);
        Assert.NotNull(created.PriceUpdatedAt);
    }

    [Fact]
    public void Create_SameItemTwice_IsRefused_NamingTheProductThatHasIt()
    {
        var first = Value(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "BLB play display", TcgplayerProductId = 200,
        }));

        // Same catalog product.
        var again = Assert.IsType<ConflictObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "Another BLB display", TcgplayerProductId = 200,
        }).Result);
        Assert.Contains("already linked", again.Value!.ToString());
        Assert.Contains($"duplicateProductId = {first.Id}", again.Value!.ToString());

        // Same barcode (it took the catalog's), typed with a leading zero, unlinked.
        Assert.IsType<ConflictObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "Typed in", Upc = "0195166253534",
        }).Result);

        // A different product is fine.
        Assert.NotNull(Value(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "BLB collector display", TcgplayerProductId = 201,
        })));
    }

    [Fact]
    public void Update_LinkingToAnItemAnotherProductHas_IsRefused_ButUnchangedEditsSave()
    {
        var taken = Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Mtg", Name = "A", TcgplayerProductId = 200 })).Id;
        var other = Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Mtg", Name = "B" })).Id;

        Assert.IsType<ConflictObjectResult>(_controller.UpdateProduct(other, new ProductUpsertRequest
        {
            Game = "Mtg", Category = "Box", Name = "B", TcgplayerProductId = 200,
        }));
        Assert.IsType<ConflictObjectResult>(_controller.Link(other, new LinkProductRequest(200)).Result);

        // Editing the product that has it (link and barcode unchanged) is never a clash with itself.
        Assert.IsType<NoContentResult>(_controller.UpdateProduct(taken, new ProductUpsertRequest
        {
            Game = "Mtg", Category = "Box", Name = "A renamed", Upc = "195166253534", TcgplayerProductId = 200,
        }));
    }

    [Fact]
    public void Suggestions_SkipCatalogProductsAlreadyLinked_AndBulkLinkSkipsClashes()
    {
        Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Mtg", Name = "BLB play display", TcgplayerProductId = 200 }));
        var a = Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Mtg", Name = "Bloomburrow play booster display" })).Id;
        var b = Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Mtg", Name = "Bloomburrow collector booster display" })).Id;

        var suggestions = Value(_controller.LinkSuggestions("Mtg"));
        Assert.DoesNotContain(suggestions, s => s.Candidate.ProductId == 200);

        var result = Value(_controller.LinkBulk(new BulkLinkRequest([new BulkLinkItem(a, 201), new BulkLinkItem(b, 201)])));
        Assert.Equal(1, result.Linked);
    }

    [Fact]
    public void Create_UnknownCatalogProduct_IsRefused() =>
        Assert.IsType<BadRequestObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "Box", TcgplayerProductId = 999,
        }).Result);

    [Fact]
    public void Create_NegativeShelfPrice_IsRefused() =>
        Assert.IsType<BadRequestObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "Box", SellPrice = -1m,
        }).Result);

    [Fact]
    public void Update_StillLinked_IgnoresTypedMarketPrice_Unlinking_UsesIt()
    {
        var id = Value(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "BLB play display", TcgplayerProductId = 200,
        })).Id;

        _controller.UpdateProduct(id, new ProductUpsertRequest
        {
            Game = "Mtg", Category = "Box", Name = "BLB play display", LastMarketPrice = 5m, TcgplayerProductId = 200,
        });
        Assert.Equal(129.99m, Load(id).LastMarketPrice);

        _controller.UpdateProduct(id, new ProductUpsertRequest
        {
            Game = "Mtg", Category = "Box", Name = "BLB play display", LastMarketPrice = 5m, TcgplayerProductId = null,
        });
        Assert.Null(Load(id).TcgplayerProductId);
        Assert.Equal(5m, Load(id).LastMarketPrice);
    }

    [Fact]
    public void Update_Relink_TakesTheNewProductsPrice()
    {
        var id = Value(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "Mtg", Name = "BLB display", TcgplayerProductId = 200,
        })).Id;
        _controller.UpdateProduct(id, new ProductUpsertRequest
        {
            Game = "Mtg", Category = "Box", Name = "BLB display", SetCode = "blb", TcgplayerProductId = 201,
        });
        Assert.Equal(201, Load(id).TcgplayerProductId);
        Assert.Equal(299.99m, Load(id).LastMarketPrice);
    }

    [Fact]
    public async Task LookupUpc_CatalogFirst_ThenBarcodeDatabaseTitle()
    {
        var exact = Value(await _controller.LookupUpc("0195166253534", null, CancellationToken.None));
        Assert.Equal(200, Assert.Single(exact.Exact).ProductId);
        Assert.Empty(_upc.Requested);

        var byTitle = Value(await _controller.LookupUpc("0123456789012", "Mtg", CancellationToken.None));
        Assert.Empty(byTitle.Exact);
        Assert.Equal("Bloomburrow Collector Booster Display Box", byTitle.Title);
        Assert.Equal(201, byTitle.Similar.First().ProductId);

        var unknown = Value(await _controller.LookupUpc("9999999999999", null, CancellationToken.None));
        Assert.Null(unknown.Title);
        Assert.Empty(unknown.Similar);

        Assert.IsType<BadRequestObjectResult>((await _controller.LookupUpc("abc", null, CancellationToken.None)).Result);
    }

    [Fact]
    public void Suggestions_ThenBulkLink()
    {
        var a = Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Mtg", Name = "Bloomburrow play booster display" })).Id;
        var b = Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Pokemon", Name = "Delta Reign ETB elite trainer box" })).Id;

        var suggestions = Value(_controller.LinkSuggestions(null));
        Assert.Equal(200, suggestions.Single(s => s.ProductId == a).Candidate.ProductId);
        Assert.Equal(300, suggestions.Single(s => s.ProductId == b).Candidate.ProductId);

        var result = Value(_controller.LinkBulk(new BulkLinkRequest(
            [new BulkLinkItem(a, 200), new BulkLinkItem(b, 300), new BulkLinkItem(12345, 200), new BulkLinkItem(a, 999)])));
        Assert.Equal(2, result.Linked);
        Assert.Equal(200, Load(a).TcgplayerProductId);
        Assert.Equal(54.10m, Load(b).LastMarketPrice);
        Assert.Empty(Value(_controller.LinkSuggestions(null)));
    }

    [Fact]
    public void Link_Endpoint_LinksAndUnlinks()
    {
        var id = Value(_controller.CreateProduct(new ProductUpsertRequest { Game = "Pokemon", Name = "ETB" })).Id;
        var linked = Value(_controller.Link(id, new LinkProductRequest(300)));
        Assert.Equal(300, linked.TcgplayerProductId);
        Assert.Equal(54.10m, linked.LastMarketPrice);
        Assert.IsType<BadRequestObjectResult>(_controller.Link(id, new LinkProductRequest(999)).Result);
        Assert.Null(Value(_controller.Link(id, new LinkProductRequest(null))).TcgplayerProductId);
        Assert.IsType<NotFoundResult>(_controller.Link(4242, new LinkProductRequest(300)).Result);
    }

    [Fact]
    public void SearchCatalog_FiltersByGame()
    {
        Assert.Equal(2, Value(_controller.SearchCatalog("Mtg", "bloomburrow")).Count);
        Assert.Empty(Value(_controller.SearchCatalog("Pokemon", "bloomburrow")));
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }
}
