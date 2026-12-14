using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Sealed;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sets;
using OmniCard.Tests.Fakes;

namespace OmniCard.Tests.Services.Inventory;

/// <summary>The sealed catalog download (TCGCSV shapes mirror real Magic data, 2026-12): only products with
/// neither a card number nor a rarity are kept; prices come from the "Normal" row; set codes follow the game
/// catalog (by set name, then by code); a refresh replaces the game's rows; barcode and word search.</summary>
public class SealedCatalogServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<SealedCatalogDbContext> _options;
    private readonly ConfigurableGameService _mtg = new();
    private readonly Dictionary<string, string> _routes = new();
    private readonly List<string> _requested = [];

    public SealedCatalogServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<SealedCatalogDbContext>().UseSqlite(_connection).Options;
        using var ctx = new SealedCatalogDbContext(_options);
        ctx.Database.EnsureCreated();

        _routes["https://tcgcsv.com/tcgplayer/1/groups"] = """
        {"results":[
          {"groupId":24909,"name":"Marvel: Darkhold Destiny","abbreviation":"MDD"},
          {"groupId":24910,"name":"Commander: Marvel: Darkhold Destiny","abbreviation":"MDC"},
          {"groupId":30000,"name":"Promo Pack Cards","abbreviation":"PPC"}
        ],"success":true,"errors":[]}
        """;
        _routes["https://tcgcsv.com/tcgplayer/1/24909/products"] = Products(
            Card(723100, 24909, "Doctor Strange, Sorcerer Supreme", "12"),
            Sealed(723262, 24909, "Marvel: Darkhold Destiny - Booster Pack", Ext("UPC", "195166349176")),
            Sealed(723263, 24909, "Marvel: Darkhold Destiny - Booster Display", Ext("UPC", "195166349183")),
            Sealed(723264, 24909, "Marvel: Darkhold Destiny - Booster Display Case"),
            // A puzzle insert has a rarity: not sealed.
            Product(723290, 24909, "Darkhold Puzzle Insert (Top Left)", Ext("Rarity", "None")));
        _routes["https://tcgcsv.com/tcgplayer/1/24910/products"] = Products(
            Sealed(723300, 24910, "Commander: Marvel: Darkhold Destiny - Commander Deck"));
        _routes["https://tcgcsv.com/tcgplayer/1/30000/products"] = Products(
            Card(800001, 30000, "Some Promo", "P1"));
        _routes["https://tcgcsv.com/tcgplayer/1/24909/prices"] = """
        {"results":[
          {"productId":723262,"marketPrice":5.12,"lowPrice":4.50,"subTypeName":"Normal"},
          {"productId":723263,"marketPrice":149.99,"lowPrice":139.00,"subTypeName":"Normal"},
          {"productId":723100,"marketPrice":1.00,"lowPrice":0.50,"subTypeName":"Normal"}
        ]}
        """;
        _routes["https://tcgcsv.com/tcgplayer/1/24910/prices"] = """
        {"results":[{"productId":723300,"marketPrice":44.10,"lowPrice":40.00,"subTypeName":"Normal"}]}
        """;
    }

    public void Dispose() => _connection.Dispose();

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","imageCount":1,"groupId":{{groupId}},"url":"https://tcg/{{id}}","presaleInfo":{"isPresale":false,"releasedOn":"2026-11-14T00:00:00"},"extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number) =>
        Product(id, groupId, name, Ext("Number", number), Ext("Rarity", "R"));

    private static string Sealed(int id, int groupId, string name, params string[] ext) =>
        Product(id, groupId, name, [Ext("OracleText", "Booster Packs are the ideal way"), .. ext]);

    private static string Products(params string[] products) =>
        $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";

    private SealedCatalogService Service() => new(
        new RoutingClientFactory(_routes, _requested),
        new Factory(_options),
        [_mtg],
        NullLogger<SealedCatalogService>.Instance);

    [Fact]
    public async Task Refresh_KeepsOnlySealedProducts_WithPricesUpcAndCategory()
    {
        var count = await Service().RefreshAsync(CardGame.Mtg);

        Assert.Equal(4, count);
        using var db = new SealedCatalogDbContext(_options);
        var rows = db.Products.OrderBy(p => p.ProductId).ToList();
        Assert.Equal([723262, 723263, 723264, 723300], rows.Select(r => r.ProductId));

        var display = rows.Single(r => r.ProductId == 723263);
        Assert.Equal(CardGame.Mtg, display.Game);
        Assert.Equal(ProductCategory.Box, display.Category);
        Assert.Equal(149.99m, display.MarketPrice);
        Assert.Equal(139.00m, display.LowPrice);
        Assert.NotNull(display.PriceUpdatedAt);
        Assert.Equal("195166349183", display.Upc);
        Assert.Equal("https://cdn/723263_400w.jpg", display.ImageUrl);
        Assert.Equal(new DateTime(2026, 11, 14), display.ReleasedOn);
        Assert.Equal("Marvel: Darkhold Destiny", display.SetName);

        // A product TCGplayer has no price for yet keeps none.
        Assert.Null(rows.Single(r => r.ProductId == 723264).MarketPrice);
        Assert.Equal(ProductCategory.Case, rows.Single(r => r.ProductId == 723264).Category);
        Assert.Equal(ProductCategory.Deck, rows.Single(r => r.ProductId == 723300).Category);
    }

    [Fact]
    public async Task Refresh_FetchesPricesOnlyForSetsWithSealedProducts()
    {
        await Service().RefreshAsync(CardGame.Mtg);
        Assert.DoesNotContain("https://tcgcsv.com/tcgplayer/1/30000/prices", _requested);
        Assert.Contains("https://tcgcsv.com/tcgplayer/1/24909/prices", _requested);
    }

    [Fact]
    public async Task Refresh_SetCodeFollowsTheGameCatalog_ByNameThenCode_ElseTcgplayer()
    {
        // The game calls the set "mdd" (by name); the commander set only matches by code; with no catalog
        // set at all TCGplayer's abbreviation is kept.
        _mtg.Sets = [new SetInfo("mdd", "Marvel: Darkhold Destiny"), new SetInfo("mdc", "Darkhold Destiny Commander")];
        await Service().RefreshAsync(CardGame.Mtg);

        using var db = new SealedCatalogDbContext(_options);
        Assert.Equal("mdd", db.Products.Single(p => p.ProductId == 723262).SetCode);
        Assert.Equal("mdc", db.Products.Single(p => p.ProductId == 723300).SetCode);

        _mtg.Sets = [];
        await Service().RefreshAsync(CardGame.Mtg);
        using var db2 = new SealedCatalogDbContext(_options);
        Assert.Equal("MDD", db2.Products.Single(p => p.ProductId == 723262).SetCode);
    }

    [Fact]
    public async Task Refresh_ReplacesTheGamesRows_AndLeavesOtherGames()
    {
        using (var db = new SealedCatalogDbContext(_options))
        {
            db.Products.Add(new SealedCatalogProduct { ProductId = 1, Game = CardGame.Mtg, Name = "Gone Box" });
            db.Products.Add(new SealedCatalogProduct { ProductId = 2, Game = CardGame.Pokemon, Name = "Pokemon Box" });
            db.SaveChanges();
        }

        await Service().RefreshAsync(CardGame.Mtg);

        using var after = new SealedCatalogDbContext(_options);
        Assert.False(after.Products.Any(p => p.ProductId == 1));
        Assert.True(after.Products.Any(p => p.ProductId == 2));
        Assert.Equal(4, after.Products.Count(p => p.Game == CardGame.Mtg));
    }

    [Fact]
    public async Task FindByUpc_MatchesWithOrWithoutLeadingZero()
    {
        var service = Service();
        await service.RefreshAsync(CardGame.Mtg);

        Assert.Equal(723263, Assert.Single(service.FindByUpc("195166349183")).ProductId);
        Assert.Equal(723263, Assert.Single(service.FindByUpc("0195166349183")).ProductId);
        Assert.Equal(723263, Assert.Single(service.FindByUpc("1 95166 34918 3")).ProductId);
        Assert.Empty(service.FindByUpc("000000000000"));
    }

    [Fact]
    public async Task Search_EveryWordAcrossNameAndSet_AndBarcode()
    {
        var service = Service();
        await service.RefreshAsync(CardGame.Mtg);

        Assert.Equal([723263, 723264], service.Search(CardGame.Mtg, "darkhold display")
            .Select(p => p.ProductId).Order());
        Assert.Equal([723300], service.Search(null, "commander deck").Select(p => p.ProductId));
        Assert.Empty(service.Search(CardGame.Pokemon, "darkhold"));
        Assert.Equal(723262, Assert.Single(service.Search(CardGame.Mtg, "195166349176")).ProductId);
    }

    [Fact]
    public async Task Counts_PerGame()
    {
        var service = Service();
        await service.RefreshAsync(CardGame.Mtg);
        Assert.Equal(4, service.Counts()[CardGame.Mtg]);
    }

    [Fact]
    public void Supports_EveryGame() =>
        Assert.All(Enum.GetValues<CardGame>(), g => Assert.True(Service().Supports(g)));

    [Fact]
    public async Task Refresh_ThrowsWhenTheSetListCantBeRead()
    {
        _routes.Remove("https://tcgcsv.com/tcgplayer/1/groups");
        await Assert.ThrowsAnyAsync<Exception>(() => Service().RefreshAsync(CardGame.Mtg));
    }

    private sealed class Factory(DbContextOptions<SealedCatalogDbContext> options) : IDbContextFactory<SealedCatalogDbContext>
    {
        public SealedCatalogDbContext CreateDbContext() => new(options);
    }

    private sealed class RoutingClientFactory(Dictionary<string, string> routes, List<string> requested) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(routes, requested));
    }

    private sealed class Handler(Dictionary<string, string> routes, List<string> requested) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!.ToString();
            lock (requested) requested.Add(uri);
            return Task.FromResult(routes.TryGetValue(uri, out var body)
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }
}
