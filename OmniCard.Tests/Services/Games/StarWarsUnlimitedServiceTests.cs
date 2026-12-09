using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching;
using OmniCard.CardMatching.Games;
using OmniCard.Collection.Inventory;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;

namespace OmniCard.Tests.Services.Games;

/// <summary>Star Wars: Unlimited (TCGCSV category 79): set codes are TCGplayer's abbreviations (the printed
/// codes, SOR/SHD/…), the two "P26" promo groups stay apart, a group with no abbreviation gets its group id;
/// rules text loses its HTML; the game search fields and rarity ladder; Normal / Foil prices; deck types and
/// finishes. Shapes and product ids mirror the real TCGCSV data.</summary>
public class StarWarsUnlimitedServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<StarWarsUnlimitedDbContext> _factory;
    private readonly string _dataDir;

    public StarWarsUnlimitedServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<StarWarsUnlimitedDbContext>().UseSqlite(_connection).Options;
        _factory = new SwuFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "swu-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private const string GroupsJson = """
    {"results":[
      {"groupId":23405,"name":"Spark of Rebellion","abbreviation":"SOR"},
      {"groupId":23451,"name":"Spark of Rebellion: Weekly Play Promos","abbreviation":"SOR-WPP"},
      {"groupId":24854,"name":"Sector and Regional Promos: Season 2","abbreviation":"P26"},
      {"groupId":24784,"name":"Galactic Championship 2026","abbreviation":"P26"},
      {"groupId":24272,"name":"Gamegenic Promos","abbreviation":""}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number, string rarity, string type, string aspect,
        params string[] more) =>
        Product(id, groupId, name, [Ext("Number", number), Ext("Rarity", rarity), Ext("CardType", type),
            Ext("Aspect", aspect), .. more]);

    private static string ProductsFor(string uri)
    {
        string[] products =
            uri.Contains("/23405/") ?
            [
                Card(540672, 23405, "Director Krennic - Aspiring to Authority", "001", "Common", "Leader", "Vigilance;Villainy",
                    Ext("Traits", "Imperial;Official"), Ext("Cost", "5"), Ext("Power", "2"), Ext("HP", "7"),
                    Ext("Description", "Each friendly damaged unit gets +1/+0.<br>\\n\\n[Deployed Leader]")),
                Card(540407, 23405, "Security Complex (Hyperspace)", "285", "Rare", "Base", "Vigilance",
                    Ext("Traits", "Scarif"), Ext("HP", "25"),
                    Ext("Description", "<strong>Epic Action:</strong> Give a Shield token to a non-leader unit.")),
                Card(540500, 23405, "Luke Skywalker - Jedi Knight", "051", "Legendary", "Unit", "Vigilance;Heroism",
                    Ext("Traits", "Force;Jedi;Rebel"), Ext("Cost", "6"), Ext("Power", "6"), Ext("HP", "7"),
                    Ext("Arena Type", "Ground"), Ext("Description", "<strong>When Played:</strong> Give an enemy unit -3/-3 for this phase.")),
                Card(540501, 23405, "TIE Advanced", "128", "Uncommon", "Unit", "Aggression;Villainy",
                    Ext("Traits", "Imperial;Vehicle;Fighter"), Ext("Cost", "4"), Ext("Power", "3"), Ext("HP", "2"),
                    Ext("Arena Type", "Space"), Ext("Description", "<strong>Ambush</strong>")),
                Card(540502, 23405, "Rebel Assault", "222", "Common", "Event", "Aggression;Heroism", Ext("Cost", "1")),
                // Sealed product: no number.
                Product(533898, 23405, "Spark of Rebellion - Booster Pack"),
            ]
            : uri.Contains("/23451/") ?
            [
                Card(542143, 23451, "R2-D2 - Ignoring Protocol (Hyperspace)", "10/20", "Common", "Unit", "Heroism",
                    Ext("Cost", "1"), Ext("Power", "1"), Ext("HP", "4"), Ext("Arena Type", "Ground")),
            ]
            : uri.Contains("/24854/") ?
            [
                Card(700001, 24854, "Han Solo - Worth the Risk", "001", "Special", "Unit", "Cunning;Heroism", Ext("Cost", "5")),
            ]
            : uri.Contains("/24784/") ?
            [
                Card(700002, 24784, "Boba Fett - Collecting the Bounty", "001", "Special", "Leader", "Cunning;Villainy", Ext("Cost", "5")),
            ]
            : uri.Contains("/24272/") ?
            [
                Card(700003, 24272, "Grogu - Irresistible", "1", "Special", "Unit", "Command", Ext("Cost", "2")),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private StarWarsUnlimitedService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new StarWarsUnlimitedService(
            new SwuHttpClientFactory(new SwuRoutingHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<StarWarsUnlimitedService>.Instance);
    }

    private async Task<StarWarsUnlimitedService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    [Fact]
    public async Task Download_SetCodesAreThePrintedCodes_SharedPromoCodesStayApart_TextLosesHtml()
    {
        await DownloadedService();

        using var ctx = _factory.CreateDbContext();
        var luke = ctx.Cards.Single(c => c.ProductId == 540500);
        Assert.Equal("SOR", luke.SetCode);
        Assert.Equal("Spark of Rebellion", luke.SetName);
        Assert.Equal("051", luke.CollectorNumber);
        Assert.Equal("Unit", luke.CardType);
        Assert.Equal("Legendary", luke.Rarity);
        Assert.Equal(CardGame.StarWarsUnlimited, luke.Game);
        Assert.Equal("When Played: Give an enemy unit -3/-3 for this phase.",
            ExtendedDataParser.ParseToLookup(luke.ExtendedDataJson)["Description"]);

        Assert.Equal("SOR-WPP", ctx.Cards.Single(c => c.ProductId == 542143).SetCode);
        Assert.Equal("P26-24854", ctx.Cards.Single(c => c.ProductId == 700001).SetCode);
        Assert.Equal("P26-24784", ctx.Cards.Single(c => c.ProductId == 700002).SetCode);
        Assert.Equal("24272", ctx.Cards.Single(c => c.ProductId == 700003).SetCode);
    }

    [Theory]
    [InlineData("aspect:villainy t:leader", new[] { 540672, 700002 })]
    [InlineData("c:blue t:unit", new[] { 540500 })]
    [InlineData("aspect=vigilance", new[] { 540407 })]
    [InlineData("cost<=1", new[] { 540502, 542143 })]
    [InlineData("power>=6", new[] { 540500 })]
    [InlineData("hp>=25", new[] { 540407 })]
    [InlineData("arena:space", new[] { 540501 })]
    [InlineData("trait:jedi", new[] { 540500 })]
    [InlineData("trait:official", new[] { 540672 })]
    [InlineData("o:ambush", new[] { 540501 })]
    [InlineData("r>=rare", new[] { 540407, 540500 })]
    [InlineData("r:l", new[] { 540500 })]
    [InlineData("set:SOR-WPP", new[] { 542143 })]
    [InlineData("cn:285", new[] { 540407 })]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        var ids = svc.SearchCards(query).Select(m => int.Parse(m.GameSpecificId)).OrderBy(i => i);
        Assert.Equal(expected.OrderBy(i => i), ids);
    }

    [Fact]
    public async Task ExtractColor_ReadsTheAspects()
    {
        var svc = await DownloadedService();
        var match = new CardMatch { Source = svc.FindCardById("540500") };
        Assert.Equal("Vigilance;Heroism", CardAttributeExtractor.ExtractColor(match, CardGame.StarWarsUnlimited));
        Assert.Equal("Unit", CardAttributeExtractor.ExtractCardType(match, CardGame.StarWarsUnlimited));
    }

    [Fact]
    public async Task FindClosestMatch_ReadsTheNumberWithinTheSet()
    {
        var svc = await DownloadedService();

        var match = svc.FindClosestMatch(0UL, ocrResult: new OcrMatchResult
        {
            CollectorNumber = "285", CollectorNumberConfidence = 0.9, SetCode = "SOR",
        });

        Assert.Equal("540407", match?.GameSpecificId);
    }

    [Fact]
    public void SubtypePrices_NormalAndFoil()
    {
        var (normal, foil) = StarWarsUnlimitedService.MapSubtypePricesForTest(
        [
            new() { ProductId = 1, SubTypeName = "Normal", MarketPrice = 0.10m },
            new() { ProductId = 1, SubTypeName = "Foil", MarketPrice = 0.45m },
        ]);
        Assert.Equal(0.10m, normal);
        Assert.Equal(0.45m, foil);
    }

    [Fact]
    public void SubtypePrices_FoilOnly()
    {
        var (normal, foil) = StarWarsUnlimitedService.MapSubtypePricesForTest(
            [new() { ProductId = 1, SubTypeName = "Foil", MarketPrice = 12.50m }]);
        Assert.Null(normal);
        Assert.Equal(12.50m, foil);
    }

    [Fact]
    public void BuiltInDeckTypes_PremierTwinSunsLimited()
    {
        var premier = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "swu.premier");
        Assert.Equal(CardGame.StarWarsUnlimited, premier.Game);
        Assert.Equal(52, premier.DeckSizeMin);
        Assert.Equal(3, premier.MaxCopiesPerCard);
        Assert.Equal(1, premier.CommanderSlots);

        var twinSuns = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "swu.twinsuns");
        Assert.True(twinSuns.Singleton);
        Assert.Equal(83, twinSuns.DeckSizeMin);
        Assert.Equal(2, twinSuns.CommanderSlots);

        Assert.Equal(32, DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "swu.limited").DeckSizeMin);
    }

    [Fact]
    public void Finishes_FoilIsTheBasicFoil()
    {
        Assert.Equal("Foil", FoilTypes.BasicFoilType(CardGame.StarWarsUnlimited));
        Assert.Contains("Hyperspace Foil", FoilTypes.ForGame(CardGame.StarWarsUnlimited));
    }

    [Fact]
    public void Names_AndLanguages()
    {
        Assert.Equal("Star Wars: Unlimited", CardGame.StarWarsUnlimited.DisplayName());
        Assert.Contains("es", CardLanguages.ForGame(CardGame.StarWarsUnlimited));
    }
}

file class SwuRoutingHandler(Func<string, string?> route) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = route(request.RequestUri!.ToString());
        return Task.FromResult(body is null
            ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
    }
}

file class SwuHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class SwuFactory(DbContextOptions<StarWarsUnlimitedDbContext> options) : IDbContextFactory<StarWarsUnlimitedDbContext>
{
    public StarWarsUnlimitedDbContext CreateDbContext() => new(options);
}
