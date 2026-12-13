using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching;
using OmniCard.CardMatching.Games;
using OmniCard.CardMatching.Search;
using OmniCard.Collection.Inventory;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;

namespace OmniCard.Tests.Services.Games;

/// <summary>Union Arena (TCGCSV category 81): set codes are TCGplayer's abbreviations (UE01BT, UE01BT_RE, UEPR);
/// the collector number is the card number without its product prefix ("UE01BT/BLC-1-001" → "BLC-1-001"), so a
/// star parallel and a release-event reprint share it; rules text loses its HTML; the game search fields and the
/// star-aware rarity ladder; Normal / Foil prices; the deck type. Shapes and product ids mirror the real TCGCSV data.</summary>
public class UnionArenaServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<UnionArenaDbContext> _factory;
    private readonly string _dataDir;

    public UnionArenaServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<UnionArenaDbContext>().UseSqlite(_connection).Options;
        _factory = new UaFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "ua-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private const string GroupsJson = """
    {"results":[
      {"groupId":23522,"name":"UE01BT: BLEACH: Thousand-Year Blood War","abbreviation":"UE01BT"},
      {"groupId":23753,"name":"UE01BT: BLEACH: Thousand-Year Blood War Release Event Cards","abbreviation":"UE01BT_RE"},
      {"groupId":23521,"name":"UE02BT: HUNTER X HUNTER","abbreviation":"UE02BT"},
      {"groupId":23739,"name":"Union Arena Promotion Cards","abbreviation":"UEPR"}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number, string rarity, string type, string color,
        params string[] more) =>
        Product(id, groupId, name, [Ext("Number", number), Ext("Rarity", rarity), Ext("CardType", type),
            Ext("ActivationEnergy", color), .. more]);

    private static string ProductsFor(string uri)
    {
        string[] products =
            uri.Contains("/23522/") ?
            [
                Card(580847, 23522, "Asguiaro Ebern", "UE01BT/BLC-1-001", "C", "Character", "Yellow",
                    Ext("SeriesName", "BLEACH"), Ext("RequiredEnergy", "0"), Ext("ActionPointCost", "1"),
                    Ext("BattlePointBP", "2000"), Ext("GeneratedEnergy", "Y"),
                    Ext("Description", "[Step] <em>(During your movement phase, you may move this card.)</em>")),
                Card(580849, 23522, "As Nodt (003)", "UE01BT/BLC-1-003", "U", "Character", "Yellow",
                    Ext("SeriesName", "BLEACH"), Ext("Affinities", "Stern Ritters"), Ext("RequiredEnergy", "3"),
                    Ext("ActionPointCost", "1"), Ext("BattlePointBP", "2000+"), Ext("GeneratedEnergy", "Y"),
                    Ext("Trigger", "[Color] Choose one character on your opponent's front line.")),
                Card(580900, 23522, "Ichigo Kurosaki (103)", "UE01BT/BLC-1-103", "SR", "Character", "Purple",
                    Ext("SeriesName", "BLEACH"), Ext("RequiredEnergy", "3"), Ext("ActionPointCost", "1"),
                    Ext("BattlePointBP", "3000+"), Ext("GeneratedEnergy", "PP"), Ext("Trigger", "[Raid] Add this card to your hand.")),
                Card(580901, 23522, "Ichigo Kurosaki (103) (SR**)", "UE01BT/BLC-1-103", "SR**", "Character", "Purple",
                    Ext("SeriesName", "BLEACH"), Ext("RequiredEnergy", "3"), Ext("ActionPointCost", "1"),
                    Ext("BattlePointBP", "3000+"), Ext("GeneratedEnergy", "PP")),
                Card(580902, 23522, "Getsuga Tensho", "UE01BT/BLC-1-110", "R", "Event", "Purple",
                    Ext("SeriesName", "BLEACH"), Ext("RequiredEnergy", "4"), Ext("ActionPointCost", "2"),
                    Ext("Trigger", "[Special] Retire one character on your opponent's front line.")),
                // Sealed product: no attributes.
                Product(552230, 23522, "BLEACH: Thousand-Year Blood War - Booster Box"),
            ]
            : uri.Contains("/23753/") ?
            [
                Card(584235, 23753, "Ichigo Kurosaki (Release Event Participation)", "UEPR/BLC-1-103", "U", "Character", "Purple",
                    Ext("SeriesName", "BLEACH"), Ext("RequiredEnergy", "3"), Ext("ActionPointCost", "1"), Ext("BattlePointBP", "3000+")),
            ]
            : uri.Contains("/23521/") ?
            [
                Card(580700, 23521, "Feitan", "UE02BT/HTR-1-020", "R", "Character", "Red;Purple",
                    Ext("SeriesName", "HUNTER X HUNTER"), Ext("Affinities", "Phantom Troupe / Spider"),
                    Ext("RequiredEnergy", "2"), Ext("ActionPointCost", "1"), Ext("BattlePointBP", "3500"), Ext("GeneratedEnergy", "R")),
            ]
            : uri.Contains("/23739/") ?
            [
                Card(576966, 23739, "Action Point Card (One Punch Man)", "UEPR/OPM-AP01", "AP", "Action Point", "",
                    Ext("SeriesName", "One Punch Man")),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private UnionArenaService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new UnionArenaService(
            new UaHttpClientFactory(new UaRoutingHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<UnionArenaService>.Instance);
    }

    private async Task<UnionArenaService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    [Fact]
    public async Task Download_SetCodesAreTheAbbreviations_NumbersLoseTheProductPrefix_TextLosesHtml()
    {
        await DownloadedService();

        using var ctx = _factory.CreateDbContext();
        var ebern = ctx.Cards.Single(c => c.ProductId == 580847);
        Assert.Equal(CardGame.UnionArena, ebern.Game);
        Assert.Equal("UE01BT", ebern.SetCode);
        Assert.Equal("UE01BT: BLEACH: Thousand-Year Blood War", ebern.SetName);
        Assert.Equal("BLC-1-001", ebern.CollectorNumber);
        Assert.Equal("C", ebern.Rarity);
        Assert.Equal("Character", ebern.CardType);
        var attributes = ExtendedDataParser.ParseToLookup(ebern.ExtendedDataJson);
        Assert.Equal("[Step] (During your movement phase, you may move this card.)", attributes["Description"]);
        Assert.Equal("UE01BT/BLC-1-001", attributes["Number"]); // the printed code is kept

        // The parallel and the release-event reprint (printed "UEPR/…") share the card number.
        Assert.Equal("BLC-1-103", ctx.Cards.Single(c => c.ProductId == 580901).CollectorNumber);
        var reprint = ctx.Cards.Single(c => c.ProductId == 584235);
        Assert.Equal("UE01BT_RE", reprint.SetCode);
        Assert.Equal("BLC-1-103", reprint.CollectorNumber);

        Assert.Equal("OPM-AP01", ctx.Cards.Single(c => c.ProductId == 576966).CollectorNumber);
        Assert.Equal("", ctx.Cards.Single(c => c.ProductId == 552230).CollectorNumber);
    }

    [Theory]
    [InlineData("UE01BT/BLC-1-001", "BLC-1-001")]
    [InlineData("UEPR/OPM-AP01", "OPM-AP01")]
    [InlineData(" UE25BT/MHA-1-AP01* ", "MHA-1-AP01*")]
    [InlineData("BLC-1-001", "BLC-1-001")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void CardNumber_DropsTheProductPrefix(string? printed, string expected) =>
        Assert.Equal(expected, UnionArenaService.CardNumber(printed));

    [Theory]
    [InlineData("c:purple t:character", new[] { 580700, 580900, 580901, 584235 })]
    [InlineData("c:y", new[] { 580847, 580849 })]
    [InlineData("c=red,purple", new[] { 580700 })]
    [InlineData("series:\"hunter x hunter\"", new[] { 580700 })]
    [InlineData("energy>=4", new[] { 580902 })]
    [InlineData("ap=2", new[] { 580902 })]
    [InlineData("bp>=3500", new[] { 580700 })]
    [InlineData("bp>=3000 set=UE01BT", new[] { 580900, 580901 })]
    [InlineData("set:UE01BT t:event", new[] { 580902 })]
    [InlineData("gen:pp", new[] { 580900, 580901 })]
    [InlineData("affinity:\"phantom troupe\"", new[] { 580700 })]
    [InlineData("trait:\"stern ritters\"", new[] { 580849 })]
    [InlineData("trigger:raid", new[] { 580900 })]
    [InlineData("trigger:special", new[] { 580902 })]
    [InlineData("o:movement", new[] { 580847 })]
    [InlineData("r>=sr", new[] { 580900, 580901 })]
    [InlineData("r>r t:character", new[] { 580900, 580901 })]
    [InlineData("r=sr", new[] { 580900 })]
    [InlineData("r=sr**", new[] { 580901 })]
    [InlineData("r:ap", new[] { 576966 })]
    [InlineData("cn:BLC-1-103", new[] { 580900, 580901, 584235 })]
    [InlineData("set:UE01BT_RE", new[] { 584235 })]
    [InlineData("set=ue01bt_re", new[] { 584235 })]
    [InlineData("cn:blc-1-103 r>=sr", new[] { 580900, 580901 })]
    [InlineData("t:site", new int[0])]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        var ids = svc.SearchCards(query).Select(m => int.Parse(m.GameSpecificId)).OrderBy(i => i);
        Assert.Equal(expected.OrderBy(i => i), ids);
    }

    [Fact]
    public void RarityLadder_ParallelsRankAboveTheirBase()
    {
        Assert.True(RarityScale.Rank(CardGame.UnionArena, "R*") > RarityScale.Rank(CardGame.UnionArena, "R"));
        Assert.True(RarityScale.Rank(CardGame.UnionArena, "SR") > RarityScale.Rank(CardGame.UnionArena, "R**"));
        Assert.True(RarityScale.Rank(CardGame.UnionArena, "UR") > RarityScale.Rank(CardGame.UnionArena, "SR***"));
        Assert.Equal(-1, RarityScale.Rank(CardGame.UnionArena, "AP"));
        Assert.Equal("SR", RarityScale.Normalize(CardGame.UnionArena, "super rare"));
    }

    [Fact]
    public async Task ExtractColor_ReadsTheActivationEnergy()
    {
        var svc = await DownloadedService();
        var match = new CardMatch { Source = svc.FindCardById("580700") };
        Assert.Equal("Red;Purple", CardAttributeExtractor.ExtractColor(match, CardGame.UnionArena));
        Assert.Equal("Character", CardAttributeExtractor.ExtractCardType(match, CardGame.UnionArena));
    }

    [Fact]
    public async Task FindClosestMatch_ByCardNumber_TheImagePicksTheParallel()
    {
        await DownloadedService();
        const ulong parallel = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~parallel));
            ctx.Cards.Where(c => c.ProductId == 580901).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, parallel));
        }
        var svc = CreateService();

        var match = svc.FindClosestMatch(parallel ^ 0xFUL, ocrResult: new OcrMatchResult
        {
            CollectorNumber = "BLC-1-103", CollectorNumberConfidence = 0.9,
        });

        Assert.Equal("580901", match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_ImageOnly()
    {
        await DownloadedService();
        const ulong feitan = 0x00FF00FF00FF00FFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~feitan));
            ctx.Cards.Where(c => c.ProductId == 580700).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, feitan));
        }
        var svc = CreateService();

        Assert.Equal("580700", svc.FindClosestMatch(feitan ^ 0x7UL)?.GameSpecificId);
    }

    [Fact]
    public void SubtypePrices_NormalAndFoil()
    {
        var (normal, foil) = UnionArenaService.MapSubtypePricesForTest(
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
        var (normal, foil) = UnionArenaService.MapSubtypePricesForTest(
            [new() { ProductId = 1, SubTypeName = "Foil", MarketPrice = 42.00m }]);
        Assert.Null(normal);
        Assert.Equal(42.00m, foil);
    }

    [Fact]
    public void BuiltInDeckType_Standard_FiftyCards_FourPerCardNumber()
    {
        var standard = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "unionarena.standard");
        Assert.Equal(CardGame.UnionArena, standard.Game);
        Assert.Equal(50, standard.DeckSizeMin);
        Assert.Equal(50, standard.DeckSizeMax);
        Assert.Equal(4, standard.MaxCopiesPerCard);
        Assert.True(standard.CopiesCountByCollectorNumber);
        Assert.Equal(0, standard.CommanderSlots);
    }

    [Fact]
    public void Names_Finishes_AndLanguages()
    {
        Assert.Equal("Union Arena", CardGame.UnionArena.DisplayName());
        Assert.Equal("Foil", FoilTypes.BasicFoilType(CardGame.UnionArena));
        Assert.Contains("Gold Foil", FoilTypes.ForGame(CardGame.UnionArena));
        Assert.Contains("ja", CardLanguages.ForGame(CardGame.UnionArena));
        Assert.Equal("unionarena", CardBackAssets.Slug(CardGame.UnionArena));
    }
}

file class UaRoutingHandler(Func<string, string?> route) : HttpMessageHandler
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

file class UaHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class UaFactory(DbContextOptions<UnionArenaDbContext> options) : IDbContextFactory<UnionArenaDbContext>
{
    public UnionArenaDbContext CreateDbContext() => new(options);
}
