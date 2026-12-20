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

/// <summary>Gundam Card Game (TCGCSV category 86): set codes are TCGplayer's abbreviations; traits are stored
/// one per entry ("Earth Federation;White Base Team") so Zeon and Neo Zeon stay apart; rules text loses its HTML;
/// the game search fields and rarity ladder (each parallel just above its base); Normal + Holofoil prices; the
/// deck type counts copies by card number. Shapes and product ids mirror the real TCGCSV data.</summary>
public class GundamServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<GundamDbContext> _factory;
    private readonly string _dataDir;

    public GundamServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<GundamDbContext>().UseSqlite(_connection).Options;
        _factory = new GundamFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "gundam-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private const string GroupsJson = """
    {"results":[
      {"groupId":24221,"name":"Newtype Rising","abbreviation":"GD01"},
      {"groupId":24223,"name":"Starter Deck 02: Wings of Advance","abbreviation":"ST02"},
      {"groupId":24340,"name":"Gundam Promotional Cards","abbreviation":"GCG-PR"}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number, string rarity, params string[] more) =>
        Product(id, groupId, name, [Ext("Number", number), Ext("Rarity", rarity), .. more]);

    private static string[] Unit(string color, string level, string cost, string trait, string ap, string hp, string zone) =>
    [
        Ext("CardType", "Unit"), Ext("Color", color), Ext("Level", level), Ext("Cost", cost), Ext("Trait", trait),
        Ext("Attack Points", ap), Ext("Hit Points", hp), Ext("Zone", zone),
    ];

    private static string[] Command(string color, string level, string cost) =>
        [Ext("CardType", "Command"), Ext("Color", color), Ext("Level", level), Ext("Cost", cost)];

    private static string ProductsFor(string uri)
    {
        string[] products =
            uri.Contains("/24221/") ?
            [
                Card(643150, 24221, "Gundam (GD01-001)", "GD01-001", "Legend Rare",
                    [.. Unit("Blue", "4", "3", "(Earth Federation) (White Base Team)", "3", "3", "Space;Earth"),
                     Ext("Link Condition", "[Amuro Ray]"),
                     Ext("Description", "All your (White Base Team) Units gain [Repair 1].<br>\\n[When Paired] If you have 2 or more other Units in play, draw 1.")]),
                Card(643219, 24221, "Gundam Aerial", "GD01-070", "Rare",
                    [.. Unit("White", "5", "3", "(Academy)", "3", "3", "Earth"), Ext("Link Condition", "[Suletta Mercury]")]),
                Card(643172, 24221, "Char's Gelgoog", "GD01-023", "Legend Rare",
                    [.. Unit("Green", "4", "4", "(Zeon)", "4", "3", "Earth;Space"), Ext("Link Condition", "[Char Aznable]")]),
                Card(643193, 24221, "Kshatriya (GD01-044)", "GD01-044", "Legend Rare",
                    [.. Unit("Red", "5", "4", "(Neo Zeon)", "5", "4", "Space;Earth"), Ext("Link Condition", "[Marida Cruz]")]),
                Card(643249, 24221, "A Show of Resolve", "GD01-100", "Uncommon", Command("Blue", "4", "3")),
                Card(645342, 24221, "A Show of Resolve (U+)", "GD01-100", "U+", Command("Blue", "4", "3")),
                Card(643236, 24221, "Sayla Mass", "GD01-087", "Rare", Ext("CardType", "Pilot"), Ext("Color", "Blue"),
                    Ext("Level", "3"), Ext("Cost", "1"), Ext("Trait", "(Earth Federation) (White Base Team) (Newtype)"),
                    Ext("Attack Points", "1"), Ext("Hit Points", "1")),
                Card(643291, 24221, "Resource", "R-001", "Common", Ext("CardType", "Resource"),
                    Ext("Description", "(Rest a Resource when paying a cost.)")),
                // Sealed product: no number.
                Product(619067, 24221, "Newtype Rising Booster Pack", Ext("Description", "Each pack contains 12 cards.")),
            ]
            : uri.Contains("/24223/") ?
            [
                Card(641477, 24223, "Heero Yuy", "ST02-010", "Common", Ext("CardType", "Pilot"), Ext("Color", "Green"),
                    Ext("Level", "4"), Ext("Cost", "1"), Ext("Trait", "(Operation Meteor)"),
                    Ext("Attack Points", "+2"), Ext("Hit Points", "+1")),
                Card(641493, 24223, "Heero Yuy (C+)", "ST02-010", "C+", Ext("CardType", "Pilot"), Ext("Color", "Green"),
                    Ext("Level", "4"), Ext("Cost", "1"), Ext("Trait", "(Operation Meteor)"),
                    Ext("Attack Points", "+2"), Ext("Hit Points", "+1")),
            ]
            : uri.Contains("/24340/") ?
            [
                Card(653365, 24340, "A Show of Resolve (U+) (Premium Accessory Set - Mobile Suit Gundam Wing)", "GD01-100", "U+",
                    Command("Blue", "4", "3")),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private GundamService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new GundamService(
            new GundamHttpClientFactory(new GundamRoutingHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<GundamService>.Instance);
    }

    private async Task<GundamService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    [Fact]
    public async Task Download_TcgplayerSetCodes_TraitsOnePerEntry_TextLosesHtml()
    {
        await DownloadedService();

        using var ctx = _factory.CreateDbContext();
        var gundam = ctx.Cards.Single(c => c.ProductId == 643150);
        Assert.Equal(CardGame.Gundam, gundam.Game);
        Assert.Equal("GD01", gundam.SetCode);
        Assert.Equal("Newtype Rising", gundam.SetName);
        Assert.Equal("GD01-001", gundam.CollectorNumber);
        Assert.Equal("Legend Rare", gundam.Rarity);
        Assert.Equal("Unit", gundam.CardType);
        var attrs = ExtendedDataParser.ParseToLookup(gundam.ExtendedDataJson);
        Assert.Equal("Earth Federation;White Base Team", attrs[GundamService.TraitKey]);
        Assert.DoesNotContain("<br>", attrs["Description"]);
        Assert.StartsWith("All your (White Base Team) Units gain [Repair 1].", attrs["Description"]);

        Assert.Equal("ST02", ctx.Cards.Single(c => c.ProductId == 641493).SetCode);
        Assert.Equal("GCG-PR", ctx.Cards.Single(c => c.ProductId == 653365).SetCode);
        Assert.Equal("GD01-100", ctx.Cards.Single(c => c.ProductId == 653365).CollectorNumber);
        Assert.Equal("", ctx.Cards.Single(c => c.ProductId == 619067).CollectorNumber);
    }

    [Theory]
    [InlineData("(Earth Federation) (White Base Team)", "Earth Federation;White Base Team")]
    [InlineData("(Zeon)", "Zeon")]
    [InlineData("(Earth Federation) (White Base Team) (Newtype)", "Earth Federation;White Base Team;Newtype")]
    [InlineData("Zeon", "Zeon")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeTraits_OnePerEntry(string? value, string expected) =>
        Assert.Equal(expected, GundamService.NormalizeTraits(value));

    [Theory]
    [InlineData("c:blue", new[] { 643150, 643236, 643249, 645342, 653365 })]
    [InlineData("c:w", new[] { 643219 })]
    [InlineData("trait:zeon", new[] { 643172 })]
    [InlineData("trait:\"neo zeon\"", new[] { 643193 })]
    [InlineData("trait:newtype", new[] { 643236 })]
    [InlineData("trait=\"earth federation,white base team\"", new[] { 643150 })]
    [InlineData("zone:space", new[] { 643150, 643172, 643193 })]
    [InlineData("link:\"amuro ray\"", new[] { 643150 })]
    [InlineData("lv>=5", new[] { 643193, 643219 })]
    [InlineData("cost=3 t:unit", new[] { 643150, 643219 })]
    [InlineData("ap>=4", new[] { 643172, 643193 })]
    [InlineData("hp>=4", new[] { 643193 })]
    [InlineData("t:pilot", new[] { 641477, 641493, 643236 })]
    [InlineData("o:repair", new[] { 643150 })]
    [InlineData("r>=lr", new[] { 643150, 643172, 643193 })]
    [InlineData("r>=r", new[] { 643150, 643172, 643193, 643219, 643236 })]
    [InlineData("r<u", new[] { 641477, 641493, 643291 })]
    [InlineData("r=c+", new[] { 641493 })]
    [InlineData("cn:GD01-100", new[] { 643249, 645342, 653365 })]
    [InlineData("set:st02", new[] { 641477, 641493 })]
    [InlineData("set=gcg-pr", new[] { 653365 })]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        var ids = svc.SearchCards(query).Select(m => int.Parse(m.GameSpecificId)).OrderBy(i => i);
        Assert.Equal(expected.OrderBy(i => i), ids);
    }

    [Fact]
    public void RarityLadder_ParallelsJustAboveTheirBase()
    {
        int Rank(string r) => RarityScale.Rank(CardGame.Gundam, r);
        Assert.True(Rank("C+") > Rank("Common"));
        Assert.True(Rank("Uncommon") > Rank("C++"));
        Assert.True(Rank("Rare") > Rank("U+"));
        Assert.True(Rank("Legend Rare") > Rank("R+"));
        Assert.True(Rank("LR++") > Rank("LR+"));
        Assert.Equal(-1, Rank("Promo"));
        Assert.Equal("Legend Rare", RarityScale.Normalize(CardGame.Gundam, "lr"));
    }

    [Fact]
    public async Task ExtractColor_AndType()
    {
        var svc = await DownloadedService();
        var gelgoog = new CardMatch { Source = svc.FindCardById("643172") };
        Assert.Equal("Green", CardAttributeExtractor.ExtractColor(gelgoog, CardGame.Gundam));
        Assert.Equal("Unit", CardAttributeExtractor.ExtractCardType(gelgoog, CardGame.Gundam));
        Assert.Null(CardAttributeExtractor.ExtractColor(new CardMatch { Source = svc.FindCardById("643291") }, CardGame.Gundam));
    }

    [Fact]
    public async Task FindClosestMatch_ImageOnly_PicksTheParallel()
    {
        await DownloadedService();
        const ulong parallel = 0x00FF00FF00FF00FFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~parallel));
            ctx.Cards.Where(c => c.ProductId == 641493).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, parallel));
        }
        var svc = CreateService();

        Assert.Equal("641493", svc.FindClosestMatch(parallel ^ 0x7UL)?.GameSpecificId);
    }

    [Fact]
    public void SubtypePrices_NormalAndHolofoil()
    {
        var (normal, foil) = GundamService.MapSubtypePricesForTest(
        [
            new() { ProductId = 643249, SubTypeName = "Normal", MarketPrice = 2.07m },
            new() { ProductId = 643249, SubTypeName = "Holofoil", MarketPrice = 48.08m },
        ]);
        Assert.Equal(2.07m, normal);
        Assert.Equal(48.08m, foil);

        (normal, foil) = GundamService.MapSubtypePricesForTest(
            [new() { ProductId = 645342, SubTypeName = "Holofoil", MarketPrice = 53.87m }]);
        Assert.Null(normal);
        Assert.Equal(53.87m, foil);
    }

    [Fact]
    public void BuiltInDeckType_FiftyCards_FourPerCardNumber()
    {
        var standard = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "gundam.standard");
        Assert.Equal(CardGame.Gundam, standard.Game);
        Assert.Equal((50, 50, 4, 0), (standard.DeckSizeMin, standard.DeckSizeMax, standard.MaxCopiesPerCard, standard.CommanderSlots));
        Assert.True(standard.CopiesCountByCollectorNumber);
    }

    [Fact]
    public void Names_Finishes_AndLanguages()
    {
        Assert.Equal("Gundam Card Game", CardGame.Gundam.DisplayName());
        Assert.Equal("Foil", FoilTypes.BasicFoilType(CardGame.Gundam));
        Assert.Equal("Foil", FoilTypes.ForGame(CardGame.Gundam)[0]);
        Assert.Contains("ja", CardLanguages.ForGame(CardGame.Gundam));
        Assert.Equal("gundam", CardBackAssets.Slug(CardGame.Gundam));
    }

    // --- OCR ---

    private const ulong BaseArt = 0x00FF00FF00FF00FFUL;
    private const ulong ParallelArt = 0x0F0F0F0F0F0F0F0FUL;

    /// <summary>A Show of Resolve (GD01-100) has its own art and its U+ parallel another; every other row (the promo
    /// included) has art unlike both.</summary>
    private async Task<GundamService> ServiceWithArt()
    {
        await DownloadedService();
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, 0x5555555555555555UL));
            ctx.Cards.Where(c => c.ProductId == 643249).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, BaseArt));
            ctx.Cards.Where(c => c.ProductId == 645342).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ParallelArt));
        }
        return CreateService();
    }

    private static OcrMatchResult Reads(params string[] numbers) => new()
    {
        CollectorNumber = numbers[0], CollectorNumberConfidence = 0.9, CollectorTexts = numbers,
    };

    [Fact]
    public async Task OcrNumber_NamesTheCard_ImagePicksThePrinting()
    {
        var svc = await ServiceWithArt();

        Assert.Equal("643249", svc.FindClosestMatch(BaseArt ^ 0x3UL, ocrResult: Reads("GD01-100"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
        Assert.Equal("645342", svc.FindClosestMatch(ParallelArt ^ 0x3UL, ocrResult: Reads("GD01-100"))?.GameSpecificId);
    }

    [Fact]
    public async Task OcrNumber_ReadWhoseArtIsUnlikeTheScan_GivesWayToTheNext()
    {
        var svc = await ServiceWithArt();

        // GD01-087 is held but its art is nothing like the scan (a 9 read as 8, say): the next read names the card.
        Assert.Equal("643249", svc.FindClosestMatch(BaseArt, ocrResult: Reads("GD01-087", "GD01-100"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);

        // No read looks like the scan: the image decides.
        svc.FindClosestMatch(BaseArt, ocrResult: Reads("GD01-087"));
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task OcrNumber_PrefixOneGlyphOff_Snaps()
    {
        var svc = await ServiceWithArt();
        Assert.Equal("643249", svc.FindClosestMatch(BaseArt, ocrResult: Reads("GO01-100"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Theory]
    [InlineData(new[] { "GD03-083" }, new[] { "GD03-083" })]
    [InlineData(new[] { "SD03-083", "GD03-083" }, new[] { "GD03-083" })]          // a look-alike the catalog lacks
    [InlineData(new[] { "ST03-005", "ST09-005" }, new[] { "ST03-005", "ST09-005" })] // both held: the art decides
    [InlineData(new[] { "GO03-083" }, new[] { "GD03-083" })]                       // one glyph off GD03
    [InlineData(new[] { "Q-001" }, new string[0])]                                  // one glyph is too little to snap
    public void ResolveReads(string[] reads, string[] expected)
    {
        var index = new Dictionary<string, List<int>>
        {
            ["GD03-083"] = [1, 2], ["ST03-005"] = [3], ["ST09-005"] = [4], ["R-001"] = [5],
        };
        var prefixes = new HashSet<string> { "GD03", "ST03", "ST09", "R" };
        Assert.Equal(expected, GundamService.ResolveReads(reads, index, prefixes));
    }
}

file class GundamRoutingHandler(Func<string, string?> route) : HttpMessageHandler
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

file class GundamHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class GundamFactory(DbContextOptions<GundamDbContext> options) : IDbContextFactory<GundamDbContext>
{
    public GundamDbContext CreateDbContext() => new(options);
}
