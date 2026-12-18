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

/// <summary>Digimon Card Game (TCGCSV category 63): numbers lose TCGplayer's rarity suffix ("BT26-052 C" → BT26-052);
/// set codes become the printed ones when the cards agree ("BT-04" → BT4) and a release-event set TCGplayer files under
/// its main set's code gets "_PR"; traits are stored one per entry; rules text loses its HTML; the game search fields
/// and rarity ladder; Normal + Foil prices; the deck type counts copies by card number; an OCR'd number names the card
/// and the image picks its printing. Shapes and product ids mirror the real TCGCSV data.</summary>
public class DigimonServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<DigimonDbContext> _factory;
    private readonly string _dataDir;

    public DigimonServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<DigimonDbContext>().UseSqlite(_connection).Options;
        _factory = new DigimonFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "digimon-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private const string GroupsJson = """
    {"results":[
      {"groupId":24623,"name":"Timeless Bonds","abbreviation":"BT-26"},
      {"groupId":24824,"name":"Timeless Bonds Release Event Cards","abbreviation":"BT-26"},
      {"groupId":2763,"name":"Great Legend","abbreviation":"BT-04"},
      {"groupId":2734,"name":"Starter Deck 01: Gaia Red","abbreviation":"ST-1"},
      {"groupId":2737,"name":"Digimon Promotion Cards","abbreviation":"D-PR"},
      {"groupId":2733,"name":"Release Special Booster 1.0","abbreviation":"BT01-03A"}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number, string rarity, params string[] more) =>
        Product(id, groupId, name, [Ext("Number", number), Ext("Rarity", rarity), .. more]);

    private static string[] Digimon(string color, string level, string cost, string dp, string form, string attribute,
        string type, string evoCost) =>
    [
        Ext("CardType", "Digimon"), Ext("Color", color), Ext("LevelLv", level), Ext("PlayCost", cost),
        Ext("DigimonPowerDP", dp), Ext("DigimonForm", form), Ext("DigimonAttribute", attribute), Ext("DigimonType", type),
        Ext("Digivolve1Cost", evoCost),
    ];

    private static string ProductsFor(string uri)
    {
        string[] products =
            uri.Contains("/24623/") ?
            [
                Card(702298, 24623, "Pristimon", "BT26-052 C", "Common",
                    Digimon("Green", "3", "4", "4000", "Rookie", "Data", "Plant/DATA SQUAD", "2")),
                Card(702303, 24623, "Rosemon: Burst Mode // Aguichant Levres", "BT26-050 UR", "Ultimate Rare",
                    [Ext("CardType", "Digimon/Option"), Ext("Color", "Red;Green"), Ext("LevelLv", "7"), Ext("PlayCost", "14"),
                     Ext("DigimonPowerDP", "15000"), Ext("DigimonForm", "Mega"), Ext("DigimonAttribute", "Data"),
                     Ext("DigimonType", "Fairy/DATA SQUAD"), Ext("Digivolve1Cost", "5"),
                     Ext("Description", "<em>[[Digivolve] Lv.6 W/ [DATA SQUAD] trait: Cost 5]</em><br>[On Play] Delete 1 of your opponent's Digimon.")]),
                Card(711431, 24623, "DemiDevimon (Alternate Art)", "BT26-064 U", "Uncommon",
                    [.. Digimon("Purple", "3", "3", "3000", "Rookie", "Virus", "Evil", "0"),
                     Ext("Inherited Effect", "[When Attacking] Draw 1.")]),
                Card(711540, 24623, "Kanan Yuki", "BT26-090 R", "Rare",
                    Ext("CardType", "Tamer"), Ext("Color", "Purple"), Ext("PlayCost", "3"),
                    Ext("Security Effect", "[Security] Play this card without paying the cost.")),
                // Sealed product: no number.
                Product(679250, 24623, "Timeless Bonds Booster Box", Ext("Description", "24 packs.")),
            ]
            : uri.Contains("/24824/") ?
            [
                Card(711537, 24824, "DemiDevimon", "BT26-064 U", "Uncommon",
                    Digimon("Purple", "3", "3", "3000", "Rookie", "Virus", "Evil", "0")),
                Card(711581, 24824, "Giant Slayer", "BT26-085 R", "Rare", Ext("CardType", "Option"), Ext("Color", "Black")),
                Card(714475, 24824, "Rosemon (Timeless Bonds Release Event Participant)", "ST24-11 SR", "Super Rare",
                    Digimon("Green", "6", "12", "12000", "Mega", "Data", "Fairy/DATA SQUAD", "3")),
            ]
            : uri.Contains("/2763/") ?
            [
                Card(234101, 2763, "Gaomon", "BT4-021C", "Common",
                    Digimon("Blue", "3", "3", "3000", "Rookie", "Data", "Beast/Ten Warriors", "0")),
                Card(234102, 2763, "MirageGaogamon", "BT4-030 SR", "Super Rare",
                    Digimon("Blue", "6", "12", "12000", "Mega", "Data", "Beast Man", "3")),
            ]
            : uri.Contains("/2734/") ?
            [
                Card(229754, 2734, "Agumon", "ST1-04 C", "Common",
                    Digimon("Red", "3", "3", "2000", "Rookie", "Vaccine", "Reptile", "0")),
                Card(263686, 2734, "Omnimon", "ST1-11 SR", "Super Rare",
                    Digimon("White", "7", "15", "16000", "Mega", "Vaccine", "Holy Warrior/Royal Knight", "4")),
            ]
            : uri.Contains("/2737/") ?
            [
                Card(229832, 2737, "Agumon - P-001", "P-001 P", "Promo",
                    Digimon("Red", "3", "3", "2000", "Rookie", "Vaccine", "Reptile", "0")),
                Card(669212, 2737, "Betamon (X Antibody)", "P - 214 P", "Promo",
                    Digimon("Green", "3", "3", "4000", "Rookie", "Virus", "Amphibian/X Antibody", "1")),
            ]
            : uri.Contains("/2733/") ?
            [
                Card(229810, 2733, "Yokomon", "BT1-001 R", "Rare", Ext("CardType", "Digi-Egg"), Ext("Color", "Red"), Ext("LevelLv", "2")),
                Card(229813, 2733, "Upamon - BT1-003", "BT1-003 R", "Rare", Ext("CardType", "Digi-Egg"), Ext("Color", "Blue"), Ext("LevelLv", "2")),
                Card(276890, 2733, "Gabumon", "BT3-054 C", "Common",
                    Digimon("Blue", "3", "3", "3000", "Rookie", "Data", "Reptile", "0")),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private DigimonService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new DigimonService(
            new DigimonHttpClientFactory(new DigimonRoutingHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<DigimonService>.Instance);
    }

    private async Task<DigimonService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    [Fact]
    public async Task Download_PrintedNumbersAndSetCodes_TraitsOnePerEntry_TextLosesHtml()
    {
        await DownloadedService();

        using var ctx = _factory.CreateDbContext();
        var rosemon = ctx.Cards.Single(c => c.ProductId == 702303);
        Assert.Equal(CardGame.Digimon, rosemon.Game);
        Assert.Equal("BT26", rosemon.SetCode);
        Assert.Equal("BT-26", rosemon.UpstreamSetCode);
        Assert.Equal("Timeless Bonds", rosemon.SetName);
        Assert.Equal("BT26-050", rosemon.CollectorNumber);
        Assert.Equal("Ultimate Rare", rosemon.Rarity);
        Assert.Equal("Digimon/Option", rosemon.CardType);
        var attrs = ExtendedDataParser.ParseToLookup(rosemon.ExtendedDataJson);
        Assert.Equal("Fairy;DATA SQUAD", attrs[DigimonService.TraitKey]);
        Assert.DoesNotContain("<br>", attrs["Description"]);
        Assert.DoesNotContain("<em>", attrs["Description"]);

        // TCGplayer files the release-event cards under the main set's "BT-26": they get a code of their own.
        Assert.Equal("BT26_PR", ctx.Cards.Single(c => c.ProductId == 711537).SetCode);
        Assert.Equal("BT4", ctx.Cards.Single(c => c.ProductId == 234101).SetCode);
        Assert.Equal("BT4-021", ctx.Cards.Single(c => c.ProductId == 234101).CollectorNumber);
        Assert.Equal("ST1", ctx.Cards.Single(c => c.ProductId == 229754).SetCode);
        Assert.Equal("ST1-04", ctx.Cards.Single(c => c.ProductId == 229754).CollectorNumber);
        // Mixed sets keep TCGplayer's code.
        Assert.Equal("D-PR", ctx.Cards.Single(c => c.ProductId == 229832).SetCode);
        Assert.Equal("P-214", ctx.Cards.Single(c => c.ProductId == 669212).CollectorNumber);
        Assert.Equal("BT01-03A", ctx.Cards.Single(c => c.ProductId == 229810).SetCode);
        Assert.Equal("", ctx.Cards.Single(c => c.ProductId == 679250).CollectorNumber);
    }

    [Theory]
    [InlineData("BT26-052 C", "BT26-052")]
    [InlineData("BT4-021C", "BT4-021")]
    [InlineData("BT23-047SR", "BT23-047")]
    [InlineData("P - 214 P", "P-214")]
    [InlineData("P - 196", "P-196")]
    [InlineData("Ex6-053 U", "EX6-053")]
    [InlineData("ST1-04 C", "ST1-04")]
    [InlineData("LM-021 P", "LM-021")]
    [InlineData("BT26-052", "BT26-052")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void PrintedNumber_DropsTheRarity(string? value, string expected) =>
        Assert.Equal(expected, DigimonService.PrintedNumber(value));

    [Theory]
    [InlineData("BT-04", "Great Legend", new[] { "BT4-001", "BT4-021" }, "BT4")]
    [InlineData("BT28", "Abyss of X", new[] { "BT28-001", "BT28-002" }, null)] // already the printed code
    [InlineData("EX-01", "Classic Collection", new[] { "EX1-001" }, "EX1")]
    [InlineData("ST-9", "Starter Deck 09", new[] { "ST9-01", "ST9-02", "BT1-001" }, "ST9")]
    [InlineData("BT-25_PR", "Dual Revolution Release Event Cards", new[] { "BT25-001", "ST24-11" }, "BT25_PR")]
    [InlineData("BT27_RE", "Ignition of X Release Event Cards", new[] { "BT27-001" }, null)]
    [InlineData("BT-26", "Timeless Bonds Release Event Cards", new[] { "BT26-064", "BT26-064", "ST24-11" }, "BT26_PR")]
    [InlineData("BT-14", "Blast Ace Pre-Release Cards", new[] { "BT14-001" }, "BT14_PR")]
    [InlineData("BT-26", "Timeless Bonds", new[] { "BT26-001" }, "BT26")]
    [InlineData("LM-09", "Limited Card Pack -Distancia Cero-", new[] { "P-201", "P-202", "LM-030" }, null)]
    [InlineData("BD01", "Starter Deck 25: Rubeusdramon", new[] { "ST25-01", "ST25-02", "BD01-001" }, null)]
    [InlineData("BT01-03A", "Release Special Booster 1.0", new[] { "BT1-001" }, null)]
    [InlineData("D-PR", "Digimon Promotion Cards", new[] { "P-001" }, null)]
    [InlineData("ST-27", "Starter Deck 27", new string[0], null)] // no cards yet: nothing to go by
    public void SetCodeFromNumbers_ThePrintedCodeWhenTheCardsAgree(string upstream, string name, string[] numbers, string? expected) =>
        Assert.Equal(expected, DigimonService.SetCodeFromNumbers(upstream, name, numbers));

    [Theory]
    [InlineData("Holy Warrior/Royal Knight", "Holy Warrior;Royal Knight")]
    [InlineData("Fairy/DATA SQUAD", "Fairy;DATA SQUAD")]
    [InlineData("Reptile", "Reptile")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeTraits_OnePerEntry(string? value, string expected) =>
        Assert.Equal(expected, DigimonService.NormalizeTraits(value));

    [Theory]
    [InlineData("c:red", new[] { 229754, 229810, 229832, 702303 })]
    [InlineData("c:g t:digimon", new[] { 669212, 702298, 702303, 714475 })]
    [InlineData("c:w", new[] { 263686 })]
    [InlineData("trait:\"royal knight\"", new[] { 263686 })]
    [InlineData("trait:\"data squad\"", new[] { 702298, 702303, 714475 })]
    [InlineData("trait:beast", new[] { 234101 })]
    [InlineData("lv=7", new[] { 263686, 702303 })]
    [InlineData("dp>=15000", new[] { 263686, 702303 })]
    [InlineData("cost>=14", new[] { 263686, 702303 })]
    [InlineData("evo>=4", new[] { 263686, 702303 })]
    [InlineData("form:mega", new[] { 234102, 263686, 702303, 714475 })]
    [InlineData("attr:virus", new[] { 669212, 711431, 711537 })]
    [InlineData("t:tamer", new[] { 711540 })]
    [InlineData("t:digi-egg", new[] { 229810, 229813 })]
    [InlineData("o:delete", new[] { 702303 })]
    [InlineData("inherited:draw", new[] { 711431 })]
    [InlineData("security:\"without paying\"", new[] { 711540 })]
    [InlineData("r>=sr", new[] { 234102, 263686, 702303, 714475 })]
    [InlineData("r=ur", new[] { 702303 })]
    [InlineData("cn:BT26-064", new[] { 711431, 711537 })]
    [InlineData("set:bt4", new[] { 234101, 234102 })]
    [InlineData("set=bt26_pr", new[] { 711537, 711581, 714475 })]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        var ids = svc.SearchCards(query).Select(m => int.Parse(m.GameSpecificId)).OrderBy(i => i);
        Assert.Equal(expected.OrderBy(i => i), ids);
    }

    [Fact]
    public void RarityLadder()
    {
        int Rank(string r) => RarityScale.Rank(CardGame.Digimon, r);
        Assert.True(Rank("Uncommon") > Rank("Common"));
        Assert.True(Rank("Super Rare") > Rank("Rare"));
        Assert.True(Rank("Secret Rare") > Rank("Super Rare"));
        Assert.True(Rank("Ultimate Rare") > Rank("Special Rare"));
        Assert.Equal(-1, Rank("Promo"));
        Assert.Equal("Secret Rare", RarityScale.Normalize(CardGame.Digimon, "sec"));
        Assert.Equal("Special Rare", RarityScale.Normalize(CardGame.Digimon, "sp"));
    }

    [Fact]
    public async Task ExtractColor_AndType()
    {
        var svc = await DownloadedService();
        var rosemon = new CardMatch { Source = svc.FindCardById("702303") };
        Assert.Equal("Red;Green", CardAttributeExtractor.ExtractColor(rosemon, CardGame.Digimon));
        Assert.Equal("Digimon/Option", CardAttributeExtractor.ExtractCardType(rosemon, CardGame.Digimon));
    }

    // --- OCR ---

    private const ulong AltArt = 0x00FF00FF00FF00FFUL;
    private const ulong EventArt = 0x0F0F0F0F0F0F0F0FUL;

    /// <summary>The two DemiDevimon printings (BT26-064) have their own art; every other row has art unlike both.</summary>
    private async Task<DigimonService> ServiceWithArt()
    {
        await DownloadedService();
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, 0x5555555555555555UL));
            ctx.Cards.Where(c => c.ProductId == 711431).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, AltArt));
            ctx.Cards.Where(c => c.ProductId == 711537).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, EventArt));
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

        var alt = svc.FindClosestMatch(AltArt ^ 0x3UL, ocrResult: Reads("BT26-064"));
        Assert.Equal("711431", alt?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);

        Assert.Equal("711537", svc.FindClosestMatch(EventArt ^ 0x3UL, ocrResult: Reads("BT26-064"))?.GameSpecificId);
    }

    [Fact]
    public async Task OcrNumber_FirstReadTheCatalogHolds_ThenOneLetterOff()
    {
        var svc = await ServiceWithArt();

        // Vote order: the top read doesn't exist, the next does.
        Assert.Equal("711431", svc.FindClosestMatch(AltArt, ocrResult: Reads("BT26-640", "BT26-064"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
        // "BT" read as "BI".
        Assert.Equal("711431", svc.FindClosestMatch(AltArt, ocrResult: Reads("BI26-064"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task OcrNumber_WhoseArtIsUnlike_TheScan_IsDropped()
    {
        var svc = await ServiceWithArt();

        // ST1-04's art is nowhere near this scan: the read named another card, so the image decides.
        var match = svc.FindClosestMatch(AltArt, ocrResult: Reads("ST1-04"));
        Assert.Equal("711431", match?.GameSpecificId);
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Theory]
    [InlineData(new[] { "BT26-064" }, new[] { 1, 2 })]
    [InlineData(new[] { "BT26-999", "BT26-064" }, new[] { 1, 2 })]
    [InlineData(new[] { "BI26-064" }, new[] { 1, 2 })]
    [InlineData(new[] { "ST1-040", "ST1-04" }, new[] { 3 })]
    [InlineData(new[] { "P-001" }, new[] { 4 })]
    [InlineData(new[] { "Q-001" }, new int[0])] // one letter is too little to snap from
    [InlineData(new[] { "XX9-999" }, new int[0])]
    public void ResolveReads(string[] reads, int[] expected)
    {
        var index = new Dictionary<string, List<int>>
        {
            ["BT26-064"] = [1, 2], ["ST1-04"] = [3], ["P-001"] = [4], ["BD26-001"] = [5],
        };
        var prefixes = new HashSet<string> { "BT", "ST", "P", "BD" };
        Assert.Equal(expected, DigimonService.ResolveReads(reads, index, prefixes));
    }

    // --- The rest of the game's wiring ---

    [Fact]
    public void SubtypePrices_NormalAndFoil()
    {
        var (normal, foil) = DigimonService.MapSubtypePricesForTest(
        [
            new() { ProductId = 702298, SubTypeName = "Normal", MarketPrice = 0.10m },
            new() { ProductId = 702298, SubTypeName = "Foil", MarketPrice = 0.55m },
        ]);
        Assert.Equal(0.10m, normal);
        Assert.Equal(0.55m, foil);

        (normal, foil) = DigimonService.MapSubtypePricesForTest(
            [new() { ProductId = 702303, SubTypeName = "Foil", MarketPrice = 48.20m }]);
        Assert.Null(normal);
        Assert.Equal(48.20m, foil);
    }

    [Fact]
    public void BuiltInDeckType_FiftyPlusEggs_FourPerCardNumber()
    {
        var standard = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "digimon.standard");
        Assert.Equal(CardGame.Digimon, standard.Game);
        Assert.Equal((50, 55, 4, 0), (standard.DeckSizeMin, standard.DeckSizeMax, standard.MaxCopiesPerCard, standard.CommanderSlots));
        Assert.True(standard.CopiesCountByCollectorNumber);
    }

    [Fact]
    public void Names_Finishes_Languages_AndCatalog()
    {
        Assert.Equal("Digimon Card Game", CardGame.Digimon.DisplayName());
        Assert.Equal("Foil", FoilTypes.BasicFoilType(CardGame.Digimon));
        Assert.Equal("Foil", FoilTypes.ForGame(CardGame.Digimon)[0]);
        Assert.Contains("ja", CardLanguages.ForGame(CardGame.Digimon));
        Assert.Equal("digimon", CardBackAssets.Slug(CardGame.Digimon));
        Assert.Equal("Digimon", CatalogDatabases.All.Single(d => d.Game == CardGame.Digimon).Suffix);
        Assert.Equal(63, OmniCard.CardMatching.Sealed.SealedCatalogService.Categories[CardGame.Digimon]);
    }
}

file class DigimonRoutingHandler(Func<string, string?> route) : HttpMessageHandler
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

file class DigimonHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class DigimonFactory(DbContextOptions<DigimonDbContext> options) : IDbContextFactory<DigimonDbContext>
{
    public DigimonDbContext CreateDbContext() => new(options);
}
