using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Sites;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Inventory beyond TCG sealed product (issue #314): products of no game in a retail category, with other
/// barcodes, a SKU and a taxable flag; one barcode or SKU per product; the Products filters; the Receive lookup
/// (known code → that product, unknown → none) and lots with a received date, a note and a cost of 0.</summary>
public class InventoryRetailProductsTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly InventoryController _controller;

    public InventoryRetailProductsTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        var catalog = new FakeSealedCatalog();
        var access = new RequestSiteAccess(new HttpContextAccessor(), new SiteAccessService(_factory), _factory);
        _controller = new InventoryController(new InventoryService(_factory), _factory, access, catalog,
            new SealedCatalogLinkService(_factory, catalog), new FakeUpcLookup());
    }

    public void Dispose() => _conn.Dispose();

    private static T Value<T>(ActionResult<T> r) => r.Result is ObjectResult o ? (T)o.Value! : r.Value!;

    private ProductDto Create(ProductUpsertRequest request) => Value(_controller.CreateProduct(request));

    private ProductDto Sleeves(string upc = "012345678905") => Create(new ProductUpsertRequest
    {
        Game = null, RetailCategory = "Supplies", Name = "Matte sleeves (100)", Brand = "Dragon Shield",
        Upc = upc, Sku = "DS-MATTE-BLK", AlternateBarcodes = ["0 96385074", "96385074"], IsTaxable = false,
    });

    [Fact]
    public void Create_ProductOfNoGame_InARetailCategory()
    {
        var created = Sleeves(" 0123-4567-8905 ");

        Assert.Null(created.Game);
        Assert.Equal("Supplies", created.RetailCategory);
        Assert.Equal("Other", created.Category);
        Assert.Equal("012345678905", created.Upc);
        Assert.Equal(["096385074"], created.AlternateBarcodes); // the first form typed, once
        Assert.Equal("DS-MATTE-BLK", created.Sku);
        Assert.Equal("Dragon Shield", created.Brand);
        Assert.False(created.IsTaxable);

        using var ctx = new OmniCardDbContext(_opts);
        var stored = ctx.Products.AsNoTracking().Single(p => p.Id == created.Id);
        Assert.Null(stored.Game);
        Assert.Equal(RetailCategory.Supplies, stored.RetailCategory);
    }

    [Fact]
    public void Create_TcgSealed_NeedsAGame_AndIsTaxableByDefault()
    {
        Assert.IsType<BadRequestObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = null, RetailCategory = "SealedTcg", Name = "Booster box",
        }).Result);
        Assert.IsType<BadRequestObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            Game = "NotAGame", RetailCategory = "Supplies", Name = "Sleeves",
        }).Result);
        Assert.IsType<BadRequestObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            RetailCategory = "Groceries", Name = "Sleeves",
        }).Result);

        // Existing clients (no retail category) still make TCG sealed product.
        var box = Create(new ProductUpsertRequest { Game = "Mtg", Name = "Booster box" });
        Assert.Equal("SealedTcg", box.RetailCategory);
        Assert.Equal("Box", box.Category);
        Assert.True(box.IsTaxable);
    }

    [Fact]
    public void Create_ABarcodeOrSkuAnotherProductHas_IsRefused_InAnyForm()
    {
        var sleeves = Sleeves();

        var sameUpc = Assert.IsType<ConflictObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            RetailCategory = "Supplies", Name = "Other sleeves", Upc = "0012345678905",
        }).Result);
        Assert.Contains($"duplicateProductId = {sleeves.Id}", sameUpc.Value!.ToString());
        Assert.Contains("duplicateField = barcode", sameUpc.Value!.ToString());

        // Their main barcode as my other barcode, and my main barcode as their other one.
        Assert.IsType<ConflictObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            RetailCategory = "Supplies", Name = "B", AlternateBarcodes = ["12345678905"],
        }).Result);
        Assert.IsType<ConflictObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            RetailCategory = "Supplies", Name = "C", Upc = "96385074",
        }).Result);

        var sameSku = Assert.IsType<ConflictObjectResult>(_controller.CreateProduct(new ProductUpsertRequest
        {
            RetailCategory = "Supplies", Name = "D", Sku = "ds-matte-blk",
        }).Result);
        Assert.Contains("duplicateField = sku", sameSku.Value!.ToString());
    }

    [Fact]
    public void Update_KeepsOrReplacesOtherBarcodes_AndNeverClashesWithItself()
    {
        var sleeves = Sleeves();

        // Other barcodes left out (null) = unchanged.
        Assert.IsType<NoContentResult>(_controller.UpdateProduct(sleeves.Id, new ProductUpsertRequest
        {
            RetailCategory = "Supplies", Category = "Other", Name = "Matte sleeves", Upc = "012345678905", Sku = "DS-MATTE-BLK",
        }));
        Assert.Equal(["096385074"], Lookup("96385074").Product!.AlternateBarcodes);

        Assert.IsType<NoContentResult>(_controller.UpdateProduct(sleeves.Id, new ProductUpsertRequest
        {
            RetailCategory = "Supplies", Category = "Other", Name = "Matte sleeves", Upc = "012345678905",
            Sku = "DS-MATTE-BLK", AlternateBarcodes = ["4006381333931"], IsTaxable = true,
        }));
        Assert.Null(Lookup("96385074").Product);
        var found = Lookup("4006381333931").Product!;
        Assert.Equal(sleeves.Id, found.Id);
        Assert.True(found.IsTaxable);

        // Another product can't take its barcode.
        var other = Create(new ProductUpsertRequest { RetailCategory = "Supplies", Name = "Deck box" });
        Assert.IsType<ConflictObjectResult>(_controller.UpdateProduct(other.Id, new ProductUpsertRequest
        {
            RetailCategory = "Supplies", Category = "Other", Name = "Deck box", Upc = "4006381333931",
        }));
    }

    [Fact]
    public void Lookup_KnownBarcodeOrSku_IsTheProduct_UnknownIsNone()
    {
        var sleeves = Sleeves();
        _controller.AddLot(sleeves.Id, new LotUpsertRequest { Quantity = 3, UnitCost = 4m });

        var byUpc = Lookup("0012345678905");
        Assert.True(byUpc.IsBarcode);
        Assert.Equal(sleeves.Id, byUpc.Product!.Id);
        Assert.Equal(3, byUpc.Product.TotalQuantity);
        Assert.Equal("Barcode", byUpc.MatchedBy);
        Assert.Equal("AlternateBarcode", Lookup("96385074").MatchedBy);
        var bySku = Lookup(" ds-matte-blk ");
        Assert.False(bySku.IsBarcode);
        Assert.Equal("Sku", bySku.MatchedBy);

        var unknown = Lookup("0 7777 7777 777");
        Assert.Null(unknown.Product);
        Assert.Equal("077777777777", unknown.Code);
        Assert.Empty(unknown.Others);

        Assert.IsType<BadRequestObjectResult>(_controller.LookupCode("  ").Result);
    }

    [Fact]
    public void AddLot_TakesTheReceivedDateNoteAndAFreeCost_ButNotAFutureDateOrNegativeCost()
    {
        var sleeves = Sleeves();

        var lot = Value(_controller.AddLot(sleeves.Id, new LotUpsertRequest
        {
            Quantity = 12, UnitCost = 0m, Source = " Distributor ", AcquisitionDate = "2026-12-01", Note = "Promo case",
        }));
        Assert.Equal(12, lot.Quantity);
        Assert.Equal(0m, lot.UnitCost);
        Assert.Equal("Distributor", lot.Source);
        Assert.Equal("Promo case", lot.Note);
        Assert.Empty(lot.PreOrders ?? []);
        using (var ctx = new OmniCardDbContext(_opts))
            Assert.Equal(new DateTime(2026, 12, 1, 12, 0, 0), ctx.Lots.AsNoTracking().Single(l => l.Id == lot.Id).AcquisitionDate);

        Assert.IsType<BadRequestObjectResult>(_controller.AddLot(sleeves.Id, new LotUpsertRequest
        {
            Quantity = 1, AcquisitionDate = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-dd"),
        }).Result);
        Assert.IsType<BadRequestObjectResult>(_controller.AddLot(sleeves.Id, new LotUpsertRequest
        {
            Quantity = 1, AcquisitionDate = "yesterday",
        }).Result);
        Assert.IsType<BadRequestObjectResult>(_controller.AddLot(sleeves.Id, new LotUpsertRequest { Quantity = 1, UnitCost = -1m }).Result);
        Assert.IsType<BadRequestObjectResult>(_controller.AddLot(sleeves.Id, new LotUpsertRequest { Quantity = 0 }).Result);
        Assert.IsType<NotFoundResult>(_controller.AddLot(4242, new LotUpsertRequest { Quantity = 1 }).Result);
    }

    [Fact]
    public void Products_FilterByNoGame_RetailCategory_Text_AndLowStock()
    {
        var sleeves = Sleeves();
        var game = Create(new ProductUpsertRequest { RetailCategory = "BoardGames", Name = "Catan-like board game", Sku = "BG-1" });
        var box = Create(new ProductUpsertRequest { Game = "Mtg", Name = "Bloomburrow booster box", SetCode = "blb" });
        _controller.AddLot(sleeves.Id, new LotUpsertRequest { Quantity = 2 });
        _controller.AddLot(game.Id, new LotUpsertRequest { Quantity = 9 });
        _controller.AddLot(box.Id, new LotUpsertRequest { Quantity = 1 });

        Ids([sleeves.Id, game.Id], Products(game: "none"));
        Ids([box.Id], Products(game: "Mtg"));
        Ids([game.Id], Products(retailCategory: "BoardGames"));
        Ids([box.Id], Products(retailCategory: "SealedTcg"));
        Ids([sleeves.Id], Products(q: "dragon"));          // brand
        Ids([sleeves.Id], Products(q: "0012345678905"));   // barcode, either form
        Ids([sleeves.Id], Products(q: "096385074"));       // other barcode
        Ids([game.Id], Products(q: "bg-1"));               // SKU
        Ids([box.Id], Products(q: "booster blb"));         // every word
        Assert.IsType<BadRequestObjectResult>(_controller.Products(null, null, retailCategory: "Nope").Result);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.ReorderPoints.Add(new ReorderPoint { ProductId = sleeves.Id, SiteId = Site.DefaultSiteId, ReorderAt = 3, OrderUpTo = 10 });
            ctx.ReorderPoints.Add(new ReorderPoint { ProductId = game.Id, SiteId = Site.DefaultSiteId, ReorderAt = 3, OrderUpTo = 10 });
            ctx.SaveChanges();
        }
        Ids([sleeves.Id], Products(lowStock: true));
    }

    [Fact]
    public void Counter_FindsAGeneralProductByBarcodeOrSku_AndSellsItUntaxed()
    {
        var sleeves = Sleeves();
        var lot = Value(_controller.AddLot(sleeves.Id, new LotUpsertRequest { Quantity = 5, UnitCost = 3m }));
        var stock = new SellableStockService(_factory);

        Assert.Equal(lot.Id, Assert.Single(stock.ByCode("0012345678905", Site.DefaultSiteId)).LotId);
        Assert.Equal(lot.Id, Assert.Single(stock.ByCode("096385074", Site.DefaultSiteId)).LotId);
        Assert.Equal(lot.Id, Assert.Single(stock.ByCode("ds-matte-blk", Site.DefaultSiteId)).LotId);
        Assert.Empty(stock.ByCode("077777777777", Site.DefaultSiteId));

        // A product of no game is offered whatever game the search is narrowed to.
        var found = stock.Search(new SellableStockQuery("matte", OmniCard.Shared.Cards.CardGame.Pokemon, null, ListedOnly: false));
        Assert.Equal(lot.Id, Assert.Single(found).LotId);

        using var ctx = new OmniCardDbContext(_opts);
        var product = ctx.Products.AsNoTracking().Single(p => p.Id == sleeves.Id);
        var taxEverything = new OmniCard.Shared.Sales.SiteTaxSettings { TaxSealed = true, TaxSingles = true };
        Assert.False(CheckoutService.TaxableByDefault(taxEverything, product));
        product.IsTaxable = true;
        Assert.True(CheckoutService.TaxableByDefault(taxEverything, product));
    }

    private InventoryCodeLookupDto Lookup(string code) => Value(_controller.LookupCode(code));

    private IReadOnlyList<ProductDto> Products(string? game = null, string? retailCategory = null, string? q = null,
        bool lowStock = false) =>
        Value(_controller.Products(game, null, retailCategory: retailCategory, q: q, lowStock: lowStock));

    private static void Ids(int[] expected, IReadOnlyList<ProductDto> products) =>
        Assert.Equal(expected.OrderBy(i => i), products.Select(p => p.Id).OrderBy(i => i));

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }
}
