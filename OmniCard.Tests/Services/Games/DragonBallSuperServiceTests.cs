using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching;
using OmniCard.CardMatching.Games;
using OmniCard.CardMatching.Search;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Slabs;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Slabs;

namespace OmniCard.Tests.Services.Games;

/// <summary>Dragon Ball Super CCG (TCGCSV category 27): numbers lose TCGplayer's printing tag; set codes become the
/// printed ones with "_PR"/"_RE" for pre-release and second-edition sets; sealed product stays out of the card catalog;
/// the search fields; both faces of a Leader are hashed; an OCR'd number names the card, the image picks its printing and
/// the regular one wins among printings of the same art. Shapes and ids mirror the real TCGCSV data.</summary>
public class DragonBallSuperServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<DragonBallSuperDbContext> _factory;
    private readonly string _dataDir;

    public DragonBallSuperServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _factory = new DbsFactory(new DbContextOptionsBuilder<DragonBallSuperDbContext>().UseSqlite(_connection).Options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "dbs-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private const string GroupsJson = """
    {"results":[
      {"groupId":2858,"name":"Cross Spirits","abbreviation":"DBS-B14"},
      {"groupId":2949,"name":"Cross Spirits Pre-Release Cards","abbreviation":"DBS-B14PRE"},
      {"groupId":23646,"name":"Ultimate Advent","abbreviation":"BT26"},
      {"groupId":23647,"name":"Ultimate Advent Pre-Release Cards","abbreviation":"BT26"},
      {"groupId":2219,"name":"Expansion Deck Box Set 03: Ultimate Box","abbreviation":"DBS-BE03"},
      {"groupId":1963,"name":"Promotion Cards","abbreviation":"PR"}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number, string rarity, string type, string color,
        params string[] more) =>
        Product(id, groupId, name, [Ext("Number", number), Ext("Rarity", rarity), Ext("CardType", type), Ext("Color", color), .. more]);

    private static string ProductsFor(string uri)
    {
        string[] SonGoten(int id, int group) =>
        [
            Card(id, group, "SS Son Goten, Fully-Powered Fusion", "BT14-041", "Common", "Battle", "Blue",
                Ext("EnergyColor Cost", "2(UU)"), Ext("Power", "15000"), Ext("Combo Power", "5000"), Ext("Combo Energy", "0"),
                Ext("SpecialTrait", "Saiyan/Earthling"), Ext("Character", "Son Goten"), Ext("Era", "Hirudegarn Saga")),
        ];
        string[] products =
            uri.Contains("/2858/") ?
            [
                .. SonGoten(243132, 2858),
                Card(243200, 2858, "Vegeta // SSB Vegeta, Spirit Boost Elite", "SD15-01", "Starter Rare", "Leader", "Blue;Yellow",
                    Ext("Power", "10000/15000"), Ext("SpecialTrait", "Saiyan"), Ext("Character", "Vegeta"),
                    Ext("Era", "Universe Survival Saga"),
                    Ext("Description", "[Awaken] Draw 1 card.<br>//<br><strong>SSB Vegeta</strong><br>[Double Strike]")),
                Card(243300, 2858, "Ultimate Force SS4 Gogeta", "BT14-150", "Secret Rare", "Unison", "White",
                    Ext("EnergyColor Cost", "X(RRR)"), Ext("Power", "25000"), Ext("Character", "Son Goku : GT/Vegeta : GT"),
                    Ext("Description", "[Barrier]")),
                Product(243999, 2858, "Cross Spirits Booster Box", Ext("Rarity", "None"), Ext("GTIN", "811039035426")),
            ]
            : uri.Contains("/2949/") ? SonGoten(251000, 2949)
            : uri.Contains("/23646/") ?
                [Card(565857, 23646, "Son Goku, Potara Premonition", "BT26-070", "Common", "Battle", "Green",
                    Ext("EnergyColor Cost", "1(G)"), Ext("Power", "4000"), Ext("SpecialTrait", "Saiyan"), Ext("Character", "Son Goku"))]
            : uri.Contains("/23647/") ?
                [Card(580001, 23647, "Son Goku, Potara Premonition", "BT26-070", "Common", "Battle", "Green",
                    Ext("EnergyColor Cost", "1(G)"), Ext("Power", "4000"), Ext("SpecialTrait", "Saiyan"), Ext("Character", "Son Goku"))]
            : uri.Contains("/2219/") ?
            [
                Card(170534, 2219, "Space Pirate Chilled", "EX03-21", "Expansion Rare", "Battle", "Yellow",
                    Ext("EnergyColor Cost", "3(Y)"), Ext("Power", "15000"), Ext("SpecialTrait", "Frieza Clan"), Ext("Character", "Chilled")),
                Product(170600, 2219, "Ghost Token", Ext("Rarity", "Token"), Ext("CardType", "Token")),
            ]
            :
            [
                Card(185001, 1963, "Preemptive Strike SSG Son Goku", "BT6-004_PR", "Promo", "Battle", "Red",
                    Ext("EnergyColor Cost", "4(RR)"), Ext("Z Energy Cost", "2"), Ext("Power", "20000"), Ext("Character", "Son Goku")),
                Card(145665, 1963, "Vegeta, Prideful Warrior", "P-007 PR", "Promo", "Battle", "Red", Ext("Power", "10000")),
            ];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private DragonBallSuperService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new DragonBallSuperService(
            new DbsHttp(new DbsRoutes(uri =>
            {
                Assert.Contains("/tcgplayer/27/", uri);   // not Fusion World's category 80
                return uri.EndsWith("/groups") ? GroupsJson : uri.EndsWith("/products") ? ProductsFor(uri) : null;
            })),
            _factory, new PerceptualHashService(NullLogger<PerceptualHashService>.Instance), dataPath.Object,
            NullLogger<DragonBallSuperService>.Instance);
    }

    private async Task<DragonBallSuperService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    [Fact]
    public async Task Download_PrintedNumbersAndSetCodes_ListsSplit_SealedLeftOut()
    {
        await DownloadedService();
        using var ctx = _factory.CreateDbContext();
        TcgCsvCard Row(int id) => ctx.Cards.Single(c => c.ProductId == id);

        Assert.Equal(("BT14", "DBS-B14", "BT14-041"), (Row(243132).SetCode, Row(243132).UpstreamSetCode, Row(243132).CollectorNumber));
        Assert.Equal("BT14_PR", Row(251000).SetCode);
        Assert.Equal("BT26", Row(565857).SetCode);
        Assert.Equal("BT26_PR", Row(580001).SetCode);   // TCGplayer files both sets under BT26
        Assert.Equal("EX03", Row(170534).SetCode);
        Assert.Equal(("PR", "BT6-004"), (Row(185001).SetCode, Row(185001).CollectorNumber));
        Assert.Equal("P-007", Row(145665).CollectorNumber);

        Assert.False(ctx.Cards.Any(c => c.ProductId == 243999));   // a booster box
        Assert.True(ctx.Cards.Any(c => c.ProductId == 170600));    // a token has no number but is a card

        var leader = ExtendedDataParser.ParseToLookup(Row(243200).ExtendedDataJson);
        Assert.Equal("10000;15000", leader["Power"]);
        Assert.DoesNotContain("<", leader["Description"]);
        var goten = ExtendedDataParser.ParseToLookup(Row(243132).ExtendedDataJson);
        Assert.Equal("2", goten[DragonBallSuperService.EnergyCostKey]);
        Assert.Equal("Saiyan;Earthling", goten[DragonBallSuperService.TraitKey]);
        Assert.Equal("Son Goku: GT;Vegeta: GT", ExtendedDataParser.ParseToLookup(Row(243300).ExtendedDataJson)["Character"]);
    }

    [Theory]
    [InlineData("BT14-041", "BT14-041")]
    [InlineData("BT6-004_PR", "BT6-004")]
    [InlineData("BT6-017_SPR", "BT6-017")]
    [InlineData("P-001 PR", "P-001")]
    [InlineData("Bt26-016", "BT26-016")]
    [InlineData("BT31-EM03", "BT31-EM03")]
    [InlineData("12", "12")]   // a merit card
    [InlineData(null, "")]
    public void PrintedNumber_DropsThePrintingTag(string? value, string expected) =>
        Assert.Equal(expected, DragonBallSuperService.PrintedNumber(value));

    [Theory]
    [InlineData("DBS-B01", "Galactic Battle", new[] { "BT1-001", "BT1-002", "SD1-01" }, "BT1")]
    [InlineData("DBS-TB01", "Tournament of Power", new[] { "TB1-001" }, "TB1")]
    [InlineData("DBS-BE01", "Mighty Heroes", new[] { "EX01-01" }, "EX01")]
    [InlineData("DBS-EB06", "Special Anniversary Set", new[] { "EX06-01", "EX06-02", "P-001" }, "EX06")]
    [InlineData("BE25", "Premium Anniversary Box 2025", new[] { "EX25-01" }, "EX25")]
    [InlineData("EB-01", "Battle Evolution Booster", new[] { "EB1-01", "EB1-02", "BT1-053" }, "EB1")]
    [InlineData("DBS-B10PRE", "Pre-Release Cards", new[] { "BT10-001" }, "BT10_PR")]
    [InlineData("DBS-B10-RE", "Rise of the Unison Warrior (2nd Edition)", new[] { "BT10-001" }, "BT10_RE")]
    [InlineData("BT28_PR", "Prismatic Clash Release Event", new[] { "BT28-001" }, null)]
    [InlineData("BT26", "Ultimate Advent Pre-Release Cards", new[] { "BT26-060" }, "BT26_PR")]
    [InlineData("BT21", "Wild Resurgence", new[] { "BT21-001" }, null)]
    [InlineData("DB1", "Draft Box 04", new[] { "DB1-001" }, null)]
    [InlineData("MB-01", "Mythic Booster", new[] { "P-001" }, null)]
    [InlineData("DBS-BE07", "Magnificent Collection", new[] { "BT6-001", "BT6-002", "EX07-01" }, null)]
    [InlineData("BT33", "Ultimate Saiyan Power", new string[0], null)] // no cards yet
    public void SetCodeFromNumbers(string upstream, string name, string[] numbers, string? expected) =>
        Assert.Equal(expected, DragonBallSuperService.SetCodeFromNumbers(upstream, name, numbers));

    [Theory]
    [InlineData("c:blue", new[] { 243132, 243200, 251000 })]
    [InlineData("c=blue", new[] { 243132, 251000 })]
    [InlineData("cost<=2", new[] { 243132, 251000, 565857, 580001 })]
    [InlineData("cost=4", new[] { 185001 })]
    [InlineData("power>=20000", new[] { 185001, 243300 })]
    [InlineData("power>=15000 t:leader", new[] { 243200 })]
    [InlineData("zcost=2", new[] { 185001 })]
    [InlineData("combo=5000", new[] { 243132, 251000 })]
    [InlineData("trait:saiyan", new[] { 243132, 243200, 251000, 565857, 580001 })]
    [InlineData("char:\"son goku\"", new[] { 185001, 565857, 580001 })]
    [InlineData("char:gt", new[] { 243300 })]
    [InlineData("era:survival", new[] { 243200 })]
    [InlineData("o:\"double strike\"", new[] { 243200 })]
    [InlineData("r>=sr", new[] { 243300 })]
    [InlineData("r:p", new[] { 145665, 185001 })]
    [InlineData("set=bt14", new[] { 243132, 243200, 243300 })]
    [InlineData("cn:BT26-070", new[] { 565857, 580001 })]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        Assert.Equal(expected.Order(), svc.SearchCards(query).Select(m => int.Parse(m.GameSpecificId)).Order());
    }

    [Fact]
    public async Task SetCompletion_EachSetItsOwn()
    {
        var svc = await DownloadedService();
        var sets = await svc.GetSetCompletionAsync([]);
        Assert.Equal(6, sets.Count);   // a shared code would throw or merge
    }

    // --- Matching ---

    private const ulong Goten = 0x00FF00FF00FF00FFUL, Awakened = 0x0F0F0F0F0F0F0F0FUL, Front = 0x3333333333333333UL,
        Other = 0x5555555555555555UL;

    private async Task<DragonBallSuperService> ServiceWithArt()
    {
        await DownloadedService();
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, Other));
            ctx.Cards.Where(c => c.ProductId == 243132).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, Goten));
            // The pre-release copy: the same art with a stamp on it.
            ctx.Cards.Where(c => c.ProductId == 251000).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, Goten ^ 0x3UL));
            ctx.Cards.Where(c => c.ProductId == 243200).ExecuteUpdate(s => s
                .SetProperty(c => c.ImageHash, Awakened).SetProperty(c => c.BackImageHash, Front));
        }
        return CreateService();
    }

    private static OcrMatchResult Reads(params string[] numbers) => new()
    {
        CollectorNumber = numbers[0], CollectorNumberConfidence = 0.9, CollectorTexts = numbers,
    };

    [Fact]
    public async Task Number_SameArt_TheRegularPrintingWins_UnlessTheSetIsChosen()
    {
        var svc = await ServiceWithArt();
        // The scan is a bit nearer the pre-release image; two bits can't tell a stamp.
        var scan = Goten ^ 0x3UL;
        Assert.Equal("243132", svc.FindClosestMatch(scan, ocrResult: Reads("BT14-041"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
        Assert.Equal("251000", svc.FindClosestMatch(scan, ocrResult: Reads("BT14-041"),
            setFilter: new HashSet<string> { "BT14_PR" })?.GameSpecificId);
    }

    [Theory]
    [InlineData(Awakened)]
    [InlineData(Front)]
    public async Task Leader_MatchesOnEitherFace(ulong face)
    {
        var svc = await ServiceWithArt();
        Assert.Equal("243200", svc.FindClosestMatch(face ^ 0x5UL, ocrResult: Reads("SD15-01"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
        Assert.Equal("243200", svc.FindClosestMatch(face)?.GameSpecificId);   // the image alone
    }

    [Fact]
    public async Task Misread_IsDropped_AndTheNextReadTried()
    {
        var svc = await ServiceWithArt();
        // EX03-21 exists but looks nothing like the scan.
        Assert.Equal("243132", svc.FindClosestMatch(Goten, ocrResult: Reads("EX03-21", "BT14-041"))?.GameSpecificId);
        Assert.Equal("243132", svc.FindClosestMatch(Goten, ocrResult: Reads("EX03-21"))?.GameSpecificId);
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task SureRead_HoldsAgainstTheArt_AndOnlyReadsTheCatalogHoldsCount()
    {
        var svc = await ServiceWithArt();
        var sure = Reads("EX03-21");
        sure = new OcrMatchResult
        {
            CollectorNumber = sure.CollectorNumber, CollectorTexts = sure.CollectorTexts,
            CollectorNumberConfidence = DragonBallSuperService.SureReadConfidence,
        };
        Assert.Equal("170534", svc.FindClosestMatch(Goten, ocrResult: sure)?.GameSpecificId);
        // A number a digit off the catalog's names no other card: the image decides.
        Assert.Equal("243132", svc.FindClosestMatch(Goten, ocrResult: Reads("EX08-21"))?.GameSpecificId);
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public void PickPrinting_AClearlyNearerArt_BeatsAnEarlierRead()
    {
        TcgCsvCard Row(int id, string number, ulong? art) =>
            new() { ProductId = id, Name = "Card", SetCode = "BT24", CollectorNumber = number, ImageHash = art };
        ulong Off(int bits) => (1UL << bits) - 1;
        const ulong scan = 0xF000000000000000UL;

        // BT24-085 is read first and its frame is alike (18 bits), but BT24-055's art is the scan's.
        TcgCsvCard misread = Row(1, "BT24-085", scan ^ Off(18)), right = Row(2, "BT24-055", scan ^ Off(2));
        Assert.Equal(2, DragonBallSuperService.PickPrinting([misread, right], scan)?.ProductId);
        // Not clearly nearer: the read order stands.
        Assert.Equal(1, DragonBallSuperService.PickPrinting([Row(1, "BT24-085", scan ^ Off(6)), right], scan)?.ProductId);
        // A row without art keeps its read only while no other read has near art.
        Assert.Equal(3, DragonBallSuperService.PickPrinting([Row(3, "BT24-001", null)], scan)?.ProductId);
        Assert.Equal(2, DragonBallSuperService.PickPrinting([Row(3, "BT24-001", null), right], scan)?.ProductId);
        Assert.Null(DragonBallSuperService.PickPrinting([Row(4, "BT24-002", ~scan)], scan));
    }

    // --- The rest of the game's wiring ---

    [Fact]
    public void Prices_DeckType_Rarity_AndNames()
    {
        Assert.Equal((0.10m, 0.55m), DragonBallSuperService.MapSubtypePricesForTest(
            [new() { SubTypeName = "Normal", MarketPrice = 0.10m }, new() { SubTypeName = "Foil", MarketPrice = 0.55m }]));

        var standard = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "dbs.standard");
        Assert.Equal((51, 61, 4, 1), (standard.DeckSizeMin, standard.DeckSizeMax, standard.MaxCopiesPerCard, standard.CommanderSlots));
        Assert.True(standard.CopiesCountByCollectorNumber);

        int Rank(string r) => RarityScale.Rank(CardGame.DragonBallSuper, r);
        Assert.True(Rank("Special Rare") > Rank("Super Rare") && Rank("Secret Rare") > Rank("Special Rare"));
        Assert.Equal(-1, Rank("Promo"));

        Assert.Equal("Dragon Ball Super CCG", CardGame.DragonBallSuper.DisplayName());
        Assert.Equal("dbs", CardBackAssets.Slug(CardGame.DragonBallSuper));
        Assert.Contains("fr", CardLanguages.ForGame(CardGame.DragonBallSuper));
        Assert.Equal("DragonBallSuper", CatalogDatabases.All.Single(d => d.Game == CardGame.DragonBallSuper).Suffix);
        Assert.Equal(27, OmniCard.CardMatching.Sealed.SealedCatalogService.Categories[CardGame.DragonBallSuper]);
    }

    [Theory]
    [InlineData("DRAGON BALL SUPER CROSS SPIRITS", CardGame.DragonBallSuper)]
    [InlineData("DRAGON BALL SUPER CARD GAME FUSION WORLD AWAKENED PULSE", null)]
    [InlineData("DRAGON BALL Z PANINI", null)]
    public void SlabLabel_NamesTheGame(string setName, CardGame? expected) =>
        Assert.Equal(expected, SlabCatalogMatcher.GuessGame(new SlabVerificationResult { SetName = setName }));
}

file class DbsRoutes(Func<string, string?> route) : HttpMessageHandler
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

file class DbsHttp(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

file class DbsFactory(DbContextOptions<DragonBallSuperDbContext> options) : IDbContextFactory<DragonBallSuperDbContext>
{
    public DragonBallSuperDbContext CreateDbContext() => new(options);
}
