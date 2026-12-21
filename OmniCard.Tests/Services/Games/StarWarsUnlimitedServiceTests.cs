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
      {"groupId":24272,"name":"Gamegenic Promos","abbreviation":""},
      {"groupId":24622,"name":"Twin Suns","abbreviation":"TS26"},
      {"groupId":23956,"name":"Jump to Lightspeed","abbreviation":"JTL"},
      {"groupId":23488,"name":"Shadows of the Galaxy","abbreviation":"SHD"}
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
            : uri.Contains("/24622/") ?
            [
                Card(679142, 24622, "Count Dooku - Offering Aid", "1/84", "Common", "Leader", "Cunning"),
                Card(679200, 24622, "Rush Clovis - Banking Clan Scion", "17/84", "Common", "Unit", "Cunning"),
                Card(679203, 24622, "Raxian Assembly", "71/84", "Common", "Unit", "Command"),
                Card(679204, 24622, "Separatist Super Tank", "77/84", "Uncommon", "Unit", "Command"),
            ]
            : uri.Contains("/23956/") ?
            [
                Card(621167, 23956, "Onyx Squadron Brute", "033/262", "Common", "Unit", "Command"),
                Card(621168, 23956, "Hondo Ohnaka - Superfluous Swindler", "071/262", "Uncommon", "Unit", "Cunning"),
                Card(624073, 23956, "Mos Eisley // Shield", "030/262 // T04/T04", "Common", "Base", "Cunning"),
                Card(624074, 23956, "Mos Eisley // Experience", "030/262 // T03/T04", "Common", "Base", "Cunning"),
                // Foils sold as their own products print their own number alone.
                Card(621531, 23956, "Onyx Squadron Brute (Foil)", "531", "Common", "Unit", "Command"),
                Card(621731, 23956, "Sweep the Area (Foil)", "731", "Common", "Event", "Command"),
            ]
            : uri.Contains("/23488/") ?
            [
                Card(620071, 23488, "Pyke Sentinel", "071/262", "Common", "Unit", "Cunning"),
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

    private static OcrMatchResult Read(string number, string? setCode, params string[] alternates) =>
        new() { CollectorNumber = number, CollectorNumberConfidence = 0.9, SetCode = setCode, CollectorTexts = alternates };

    [Theory]
    [InlineData("33/262", "JTL", "621167")]       // printed unpadded, stored "033/262"
    [InlineData("33/262", "JTI", "621167")]       // set code a letter off
    [InlineData("33/282", "JTL", "621167")]       // total a digit off
    [InlineData("17/84", "TS28", "679200")]
    [InlineData("285/252", "SOR", "540407")]      // a variant, stored as a bare "285"
    [InlineData("10/20", "SOR", "542143")]        // a promo printing the set's code: found in SOR-WPP
    [InlineData("1/84", "TS26", "679142")]
    public async Task FindClosestMatch_ResolvesTheCodeLine(string number, string setCode, string expectedId)
    {
        var svc = await DownloadedService();

        var match = svc.FindClosestMatch(0UL, ocrResult: Read(number, setCode));

        Assert.Equal(expectedId, match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_DoubleFacedBase_ReadsItsFront()
    {
        var svc = await DownloadedService();

        var match = svc.FindClosestMatch(0UL, ocrResult: Read("30/262", "JTL"));

        Assert.Contains(match?.GameSpecificId, new[] { "624073", "624074" });
    }

    [Theory]
    [InlineData("1/84", "17/84")]
    [InlineData("17/84", "1/84")]
    public async Task FindClosestMatch_AlternateReads_TheImagePicks(string primary, string alternate)
    {
        var svc = await DownloadedService();
        const ulong clovis = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.Where(c => c.ProductId == 679200).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, clovis));
            ctx.Cards.Where(c => c.ProductId == 679142).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~clovis));
        }
        svc = await RehashedService();

        var match = svc.FindClosestMatch(clovis ^ 0xFUL, ocrResult: Read(primary, "TS26", alternate));

        Assert.Equal("679200", match?.GameSpecificId);
    }

    [Fact]
    public async Task FindClosestMatch_NoSetRead_NumberAndTotalAcrossSets_TheImagePicks()
    {
        await DownloadedService();
        const ulong pyke = 0x00FF00FF00FF00FFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.Where(c => c.ProductId == 620071).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, pyke));
            ctx.Cards.Where(c => c.ProductId == 621168).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~pyke));
        }
        var svc = await RehashedService();

        Assert.Equal("620071", svc.FindClosestMatch(pyke, ocrResult: Read("71/262", null))?.GameSpecificId);
        Assert.Equal("621168", svc.FindClosestMatch(~pyke, ocrResult: Read("71/262", null))?.GameSpecificId);
    }

    [Fact]
    public async Task FindClosestMatch_ReadOfACardWhoseArtIsNothingLikeTheScan_IsIgnored()
    {
        await DownloadedService();
        const ulong art = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, art));
        var svc = await RehashedService();

        svc.FindClosestMatch(art ^ 0xFFFFFFFFUL, ocrResult: Read("33/262", "JTL"));
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);

        var read = svc.FindClosestMatch(art ^ 0xFFUL, ocrResult: Read("33/262", "JTL"));
        Assert.Equal("621167", read?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_BareNumber_NamesTheFoilProduct()
    {
        var svc = await DownloadedService();

        Assert.Equal("621531", svc.FindClosestMatch(0UL, ocrResult: Read("531", "JTL"))?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_BareNumberReadADigitOff_TheArtPicksTheNeighbour()
    {
        await DownloadedService();
        const ulong onyx = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~onyx));
            ctx.Cards.Where(c => c.ProductId == 621531).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, onyx));
        }
        var svc = await RehashedService();

        // "731" (6 → 8 style misread) names Sweep the Area, whose art is nothing like the scan: the row a digit
        // off it whose art is the scan's stands in.
        var match = svc.FindClosestMatch(onyx ^ 0xFUL, ocrResult: Read("731", "JTL"));
        Assert.Equal("621531", match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_BareNumberReadADigitOff_ANearerNeighbourBeatsTheNamedRowsSameFrameArt()
    {
        await DownloadedService();
        const ulong onyx = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            // Sweep the Area: 20 bits off, as another card of the same frame can be; Onyx: the scan's own art.
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~onyx));
            ctx.Cards.Where(c => c.ProductId == 621731).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, onyx ^ 0xFFFFFUL));
            ctx.Cards.Where(c => c.ProductId == 621531).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, onyx));
        }
        var svc = await RehashedService();

        Assert.Equal("621531", svc.FindClosestMatch(onyx ^ 0x3UL, ocrResult: Read("731", "JTL"))?.GameSpecificId);
    }

    [Fact]
    public async Task FindClosestMatch_BareNumberReadADigitOff_ANeighbourOfOtherArtIsNoMatch()
    {
        await DownloadedService();
        const ulong scan = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~scan));
            // Onyx (a digit off "731") is 20 bits off: another card of the same frame, not this one.
            ctx.Cards.Where(c => c.ProductId == 621531).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, scan ^ 0xFFFFFUL));
        }
        var svc = await RehashedService();

        svc.FindClosestMatch(scan, ocrResult: Read("731", "JTL"));
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_BareNumberReadADigitOff_NeverNamesASetsOwnCard()
    {
        await DownloadedService();
        const ulong art = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, art));
        var svc = await RehashedService();

        // "933" is a digit off Onyx Squadron Brute's "033/262", which prints its total: not what the read was.
        svc.FindClosestMatch(art ^ 0xFUL, ocrResult: Read("933", "JTL"));
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_BareNumber_TheRowItNamesBeatsOneADigitOff()
    {
        await DownloadedService();
        const ulong art = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, art));
        var svc = await RehashedService();

        // Both foils' art is as near (a shared frame); the one the read names wins.
        Assert.Equal("621731", svc.FindClosestMatch(art ^ 0xFUL, ocrResult: Read("731", "JTL"))?.GameSpecificId);
        Assert.Equal("621531", svc.FindClosestMatch(art ^ 0xFUL, ocrResult: Read("531", "JTL"))?.GameSpecificId);
    }

    [Theory]
    [InlineData("873", "673", true)]
    [InlineData("6851", "651", true)]
    [InlineData("651", "6851", true)]
    [InlineData("721", "721", false)]
    [InlineData("721", "712", false)]
    [InlineData("721", "7210", true)]
    [InlineData("72", "7210", false)]
    public void DigitOff(string a, string b, bool expected) =>
        Assert.Equal(expected, StarWarsUnlimitedService.DigitOff(a, b));

    [Theory]
    [InlineData("TS28", "TS26")]
    [InlineData("STL", "JTL")]
    [InlineData("SHO", "SHD")]
    [InlineData("TWIO", "TWI")]
    public void CandidateSets_SnapToACodeALetterAway(string read, string expected)
    {
        var known = new HashSet<string>(["TS26", "JTL", "SHD", "TWI", "SOR"], StringComparer.OrdinalIgnoreCase);
        Assert.Equal([expected], StarWarsUnlimitedService.CandidateSets(read, known)!);
    }

    [Fact]
    public async Task ComputeImageHashes_HashesLeaderBacksOnly()
    {
        var requested = new List<string>();
        var png = OmniCard.Tests.Fakes.TestImages.Png(40, 56, SkiaSharp.SKColors.Gray,
            c => c.DrawRect(new SkiaSharp.SKRect(0, 0, 20, 20), OmniCard.Tests.Fakes.TestImages.Fill(SkiaSharp.SKColors.Black)));
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        var svc = new StarWarsUnlimitedService(
            new SwuHttpClientFactory(new SwuBytesHandler(uri =>
            {
                lock (requested) requested.Add(uri);
                return uri.EndsWith("/groups") ? System.Text.Encoding.UTF8.GetBytes(GroupsJson)
                    : uri.EndsWith("/products") ? System.Text.Encoding.UTF8.GetBytes(ProductsFor(uri))
                    : uri.EndsWith(".jpg") ? png
                    : null;
            })),
            _factory, new PerceptualHashService(NullLogger<PerceptualHashService>.Instance), dataPath.Object,
            NullLogger<StarWarsUnlimitedService>.Instance);

        await svc.DownloadBulkDataAsync();
        await svc.ComputeImageHashesAsync(forceAll: true);

        using var ctx = _factory.CreateDbContext();
        var leaders = ctx.Cards.Where(c => c.CardType == "Leader").ToList();
        Assert.NotEmpty(leaders);
        Assert.All(leaders, l => Assert.NotNull(l.BackImageHash));
        Assert.All(ctx.Cards.Where(c => c.CardType != "Leader").ToList(), c => Assert.Null(c.BackImageHash));
        Assert.Contains("https://tcgplayer-cdn.tcgplayer.com/product/679142_1_400w.jpg", requested);
    }

    [Fact]
    public async Task FindClosestMatch_LeaderScannedOnItsUnitSide_MatchesByTheBackImage()
    {
        await DownloadedService();
        const ulong front = 0x0F0F0F0F0F0F0F0FUL, unitSide = 0x3C3C3C3C3C3C3C3CUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~front));
            ctx.Cards.Where(c => c.ProductId == 679142).ExecuteUpdate(s => s
                .SetProperty(c => c.ImageHash, front).SetProperty(c => c.BackImageHash, unitSide));
        }
        var svc = await RehashedService();

        Assert.Equal("679142", svc.FindClosestMatch(unitSide ^ 0x7UL)?.GameSpecificId);
        Assert.Equal("679142", svc.FindClosestMatch(front ^ 0x7UL)?.GameSpecificId);
    }

    // A fresh service over the same catalog (its read context sees hashes set behind its back).
    private Task<StarWarsUnlimitedService> RehashedService() => Task.FromResult(CreateService());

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

file class SwuBytesHandler(Func<string, byte[]?> route) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = route(request.RequestUri!.ToString());
        return Task.FromResult(body is null
            ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
}
