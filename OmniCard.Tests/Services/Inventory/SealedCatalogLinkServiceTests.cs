using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Tests.Fakes;

namespace OmniCard.Tests.Services.Inventory;

/// <summary>Linking store products to the sealed catalog: what a link copies, catalog prices replacing the
/// linked products' market prices after a refresh, and the suggestions for unlinked products.</summary>
public class SealedCatalogLinkServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<OmniCardDbContext> _options;
    private readonly FakeSealedCatalog _catalog = new();

    public SealedCatalogLinkServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_connection).Options;
        using var ctx = new OmniCardDbContext(_options);
        ctx.Database.EnsureCreated();

        _catalog
            .Add(100, CardGame.Lorcana, "Disney Lorcana: Wilds Unknown Booster Box", "12", 222.27m, upc: "4050368983701")
            .Add(101, CardGame.Lorcana, "Disney Lorcana: Wilds Unknown Booster Pack", "12", 9.31m)
            .Add(102, CardGame.Lorcana, "Disney Lorcana: Wilds Unknown Booster Box Case", "12", 908.84m)
            .Add(200, CardGame.Mtg, "Bloomburrow - Play Booster Display", "blb", 129.99m)
            .Add(201, CardGame.Mtg, "Bloomburrow - Collector Booster Display", "blb", 299.99m);
    }

    public void Dispose() => _connection.Dispose();

    private SealedCatalogLinkService Service() => new(new Factory(_options), _catalog);

    private int Seed(string name, CardGame game = CardGame.Lorcana, string? setCode = null, string? upc = null,
        decimal? market = null, int? linkedTo = null, ProductCategory category = ProductCategory.Box)
    {
        using var ctx = new OmniCardDbContext(_options);
        var p = new Product
        {
            Game = game, Category = category, Name = name, SetCode = setCode, Upc = upc,
            LastMarketPrice = market, TcgplayerProductId = linkedTo,
        };
        ctx.Products.Add(p);
        ctx.SaveChanges();
        return p.Id;
    }

    private Product Load(int id)
    {
        using var ctx = new OmniCardDbContext(_options);
        return ctx.Products.AsNoTracking().Single(p => p.Id == id);
    }

    [Fact]
    public void Link_TakesPriceAndPicture_FillsBlanks_KeepsNameAndCategory()
    {
        var id = Seed("Wilds Unknown box", market: 150m, category: ProductCategory.Other);

        var linked = Service().Link(id, 100);

        Assert.NotNull(linked);
        var p = Load(id);
        Assert.Equal(100, p.TcgplayerProductId);
        Assert.Equal(222.27m, p.LastMarketPrice);
        Assert.NotNull(p.PriceUpdatedAt);
        Assert.Equal("https://img/100.jpg", p.ImageUri);
        Assert.Equal("12", p.SetCode);
        Assert.Equal("12 set", p.SetName);
        Assert.Equal("4050368983701", p.Upc);
        Assert.Equal("Wilds Unknown box", p.Name);
        Assert.Equal(ProductCategory.Other, p.Category);
    }

    [Fact]
    public void Link_DoesNotOverwriteTheUsersSetDetails()
    {
        var id = Seed("Box", setCode: "WU", upc: "123");
        Service().Link(id, 100);
        var p = Load(id);
        Assert.Equal("WU", p.SetCode);
        Assert.Equal("123", p.Upc);
    }

    [Fact]
    public void Link_Null_Unlinks_KeepingTheLastPrice()
    {
        var id = Seed("Box", linkedTo: 100, market: 222.27m);
        Service().Link(id, null);
        var p = Load(id);
        Assert.Null(p.TcgplayerProductId);
        Assert.Equal(222.27m, p.LastMarketPrice);
    }

    [Fact]
    public void Link_UnknownCatalogProduct_Throws() =>
        Assert.Throws<KeyNotFoundException>(() => Service().Link(Seed("Box"), 999));

    [Fact]
    public void Link_Single_IsRefused() =>
        Assert.Null(Service().Link(Seed("Sol Ring", CardGame.Mtg, category: ProductCategory.Single), 200));

    [Fact]
    public void ApplyCatalogPrices_UpdatesLinkedProductsOfTheGame_Only()
    {
        var linked = Seed("Box", linkedTo: 100, market: 1m);
        var unlinked = Seed("Other box", market: 50m);
        var mtg = Seed("Play display", CardGame.Mtg, linkedTo: 200, market: 1m);

        var changed = Service().ApplyCatalogPrices(CardGame.Lorcana);

        Assert.Equal(1, changed);
        Assert.Equal(222.27m, Load(linked).LastMarketPrice);
        Assert.Equal(50m, Load(unlinked).LastMarketPrice);
        Assert.Equal(1m, Load(mtg).LastMarketPrice);

        Assert.Equal(1, Service().ApplyCatalogPrices());
        Assert.Equal(129.99m, Load(mtg).LastMarketPrice);
        Assert.Equal(0, Service().ApplyCatalogPrices());
    }

    [Fact]
    public void ApplyCatalogPrices_KeepsTheLastPrice_WhenTheCatalogHasNone()
    {
        _catalog.Products.Single(p => p.ProductId == 101).MarketPrice = null;
        var id = Seed("Pack", linkedTo: 101, market: 8m);
        Service().ApplyCatalogPrices();
        Assert.Equal(8m, Load(id).LastMarketPrice);
    }

    [Fact]
    public void Suggest_ByUpc_ThenByName_WithSetCodeBonus()
    {
        var byUpc = Seed("Mystery product", upc: "04050368983701");
        var byName = Seed("Wilds Unknown Booster Pack");
        var caseBox = Seed("Wilds Unknown booster box case");
        var mtg = Seed("Bloomburrow collector display", CardGame.Mtg, setCode: "blb");
        Seed("Completely unrelated thing");
        Seed("Already linked", linkedTo: 500);

        var suggestions = Service().Suggest(null).ToDictionary(s => s.ProductId);

        Assert.True(suggestions[byUpc].ByUpc);
        Assert.Equal(100, suggestions[byUpc].Candidate.ProductId);
        Assert.Equal(101, suggestions[byName].Candidate.ProductId);
        Assert.Equal(102, suggestions[caseBox].Candidate.ProductId);
        Assert.Equal(201, suggestions[mtg].Candidate.ProductId);
        Assert.Equal(4, suggestions.Count);
    }

    [Fact]
    public void Suggest_OnlyTheGivenProducts()
    {
        var a = Seed("Wilds Unknown Booster Pack");
        Seed("Wilds Unknown Booster Box");
        Assert.Equal([a], Service().Suggest(CardGame.Lorcana, [a]).Select(s => s.ProductId));
    }

    [Fact]
    public void Words_DropFillerAndGameName()
    {
        Assert.True(SealedCatalogLinkService.Words("Disney Lorcana: Wilds Unknown - Booster Box")
            .SetEquals(["wilds", "unknown", "booster", "box"]));
        Assert.Equal(1.0, SealedCatalogLinkService.Similarity(
            SealedCatalogLinkService.Words("Booster Box"), SealedCatalogLinkService.Words("booster box")));
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }
}
