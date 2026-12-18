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

/// <summary>Flesh and Blood (TCGCSV category 62): a set takes the prefix its cards print ("HNT" for The Hunted, whose
/// group has no abbreviation) unless its numbers mix prefixes or are too few; the pitch colour is added from the pitch
/// value; rules text loses its HTML; the game search fields and rarity ladder; finish + edition prices; the deck
/// types. Shapes and product ids mirror the real TCGCSV data.</summary>
public class FleshAndBloodServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<FleshAndBloodDbContext> _factory;
    private readonly string _dataDir;

    public FleshAndBloodServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<FleshAndBloodDbContext>().UseSqlite(_connection).Options;
        _factory = new FabFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "fab-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private const string GroupsJson = """
    {"results":[
      {"groupId":2726,"name":"Welcome to Rathe","abbreviation":"WTR"},
      {"groupId":23815,"name":"The Hunted","abbreviation":""},
      {"groupId":24524,"name":"Silver Age Chapter 1","abbreviation":""},
      {"groupId":24266,"name":"High Seas","abbreviation":""}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number, string rarity, params string[] more) =>
        Product(id, groupId, name, [Ext("Number", number), Ext("Rarity", rarity), .. more]);

    private static string ProductsFor(string uri)
    {
        string[] products =
            uri.Contains("/2726/") ?
            [
                Card(225245, 2726, "Snatch (Red)", "WTR167", "Rare", Ext("CardType", "Action"), Ext("CardSubType", "Attack"),
                    Ext("Class", "Generic"), Ext("Cost", "0"), Ext("Pitch Value", "1"), Ext("Power", "4"),
                    Ext("Defense Value", "2"), Ext("Description", "If Snatch hits, draw a card.")),
                Card(225247, 2726, "Snatch (Yellow)", "WTR168", "Rare", Ext("CardType", "Action"), Ext("CardSubType", "Attack"),
                    Ext("Class", "Generic"), Ext("Cost", "0"), Ext("Pitch Value", "2"), Ext("Power", "3"),
                    Ext("Defense Value", "2"), Ext("Description", "If Snatch hits, draw a card.")),
                Card(225248, 2726, "Snatch (Blue)", "WTR169", "Rare", Ext("CardType", "Action"), Ext("CardSubType", "Attack"),
                    Ext("Class", "Generic"), Ext("Cost", "0"), Ext("Pitch Value", "3"), Ext("Power", "2"),
                    Ext("Defense Value", "2"), Ext("Description", "If Snatch hits, draw a card.")),
                Card(225014, 2726, "Scabskin Leathers", "WTR004", "Legendary", Ext("CardType", "Equipment"),
                    Ext("CardSubType", "Legs"), Ext("Class", "Brute"), Ext("Defense Value", "2"),
                    Ext("Description", "<strong>Once per Turn Action - 0</strong>: Roll a 6 sided die.")),
                Card(225054, 2726, "Bravo // Bravo, Showstopper", "WTR039 // WTR038", "Token", Ext("CardType", "Hero"),
                    Ext("CardSubType", "Young"), Ext("Class", "Guardian"), Ext("Intellect", "4"), Ext("Life", "20 // 40")),
                // Sealed product: a description only.
                Product(224713, 2726, "Welcome to Rathe Booster Pack [1st Edition]", Ext("Description", "After centuries of uneasy peace")),
            ]
            : uri.Contains("/23815/") ?
            [
                Card(606622, 23815, "Arakni, Marionette", "HNT001", "Majestic", Ext("CardType", "Hero"), Ext("Class", "Assassin"),
                    Ext("Intellect", "4"), Ext("Life", "40")),
                Card(606624, 23815, "Arakni, Marionette (Marvel)", "HNT001", "Marvel", Ext("Intellect", "4"), Ext("Life", "40")),
                Card(606722, 23815, "Tarantula Toxin", "HNT015", "Majestic", Ext("CardType", "Attack Reaction"),
                    Ext("Class", "Assassin"), Ext("Cost", "0"), Ext("Pitch Value", "1"), Ext("Defense Value", "3")),
                Card(609581, 23815, "Retrace the Past", "HNT249", "Majestic", Ext("CardType", "Action"), Ext("CardSubType", "Attack"),
                    Ext("Class", "Ninja"), Ext("Cost", "0"), Ext("Pitch Value", "3"), Ext("Power", "2"), Ext("Defense Value", "3")),
                Card(611166, 23815, "Dragon Power (Yellow)", "HNT078", "Rare", Ext("CardType", "Action"), Ext("CardSubType", "Attack"),
                    Ext("Class", "Ninja"), Ext("Cost", "1"), Ext("Pitch Value", "2"), Ext("Power", "3"), Ext("Defense Value", "3")),
            ]
            : uri.Contains("/24524/") ?
            [
                Card(664850, 24524, "Bravo, Flattering Showman", "SBR001", "Rare", Ext("CardType", "Hero"), Ext("CardSubType", "Young"),
                    Ext("Class", "Guardian"), Ext("Intellect", "4"), Ext("Life", "20")),
                Card(664852, 24524, "Dorinthea", "SDO001", "Rare", Ext("CardType", "Hero"), Ext("CardSubType", "Young"),
                    Ext("Class", "Warrior"), Ext("Intellect", "4"), Ext("Life", "20")),
                Card(676681, 24524, "Aether Hail", "SIY020", "Common", Ext("CardType", "Action"), Ext("Class", "Wizard"),
                    Ext("Talent", "Ice"), Ext("Cost", "1"), Ext("Pitch Value", "3"), Ext("Defense Value", "3")),
            ]
            : uri.Contains("/24266/") ?
            [
                Card(633376, 24266, "Claw of Vynserakai", "SEA257", "Majestic", Ext("CardType", "Weapon"),
                    Ext("CardSubType", "Dagger (1H)"), Ext("Talent", "Draconic"), Ext("Power", "1")),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private FleshAndBloodService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new FleshAndBloodService(
            new FabHttpClientFactory(new FabRoutingHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<FleshAndBloodService>.Instance);
    }

    private async Task<FleshAndBloodService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    [Fact]
    public async Task Download_SetCodesFollowThePrintedPrefix_PitchColourAdded_TextLosesHtml()
    {
        await DownloadedService();

        using var ctx = _factory.CreateDbContext();
        var snatch = ctx.Cards.Single(c => c.ProductId == 225245);
        Assert.Equal(CardGame.FleshAndBlood, snatch.Game);
        Assert.Equal("WTR", snatch.SetCode);
        Assert.Equal("WTR167", snatch.CollectorNumber);
        Assert.Equal("Rare", snatch.Rarity);
        Assert.Equal("Action", snatch.CardType);
        Assert.Equal("Red", ExtendedDataParser.ParseToLookup(snatch.ExtendedDataJson)[FleshAndBloodService.PitchColorKey]);

        // The Hunted has no abbreviation upstream: its cards print "HNT…".
        var arakni = ctx.Cards.Single(c => c.ProductId == 606622);
        Assert.Equal("HNT", arakni.SetCode);
        Assert.Equal("23815", arakni.UpstreamSetCode);
        Assert.Equal("The Hunted", arakni.SetName);
        Assert.DoesNotContain(FleshAndBloodService.PitchColorKey, ExtendedDataParser.ParseToLookup(arakni.ExtendedDataJson).Keys);

        // Too few numbered cards to decide (or a mix of prefixes): the group id stays.
        Assert.Equal("24524", ctx.Cards.Single(c => c.ProductId == 664850).SetCode);
        Assert.Equal("24266", ctx.Cards.Single(c => c.ProductId == 633376).SetCode);

        var scabskin = ExtendedDataParser.ParseToLookup(ctx.Cards.Single(c => c.ProductId == 225014).ExtendedDataJson);
        Assert.Equal("Once per Turn Action - 0: Roll a 6 sided die.", scabskin["Description"]);

        Assert.Equal("WTR039 // WTR038", ctx.Cards.Single(c => c.ProductId == 225054).CollectorNumber);
        Assert.Equal("", ctx.Cards.Single(c => c.ProductId == 224713).CollectorNumber);
    }

    [Theory]
    [InlineData("23815", new[] { "HNT001", "HNT001", "HNT015", "HNT249", "HNT078" }, "HNT")]
    [InlineData("WTR", new[] { "WTR001", "WTR002", "WTR003", "WTR004", "WTR005" }, null)]
    [InlineData("ADA", new[] { "AAZ001", "AAZ002", "AAZ003", "AAZ004", "AAZ005" }, "AAZ")]
    [InlineData("DYN", new[] { "DYN001", "DYN002", "DYN003", "DYN004", "ARK001" }, null)]
    [InlineData("23760", new[] { "1HB001", "1HB002", "1HB003", "1HB004", "1hb013" }, "1HB")]
    [InlineData("1", new[] { "WTR040 // WTR039", "WTR040 // WTR038", "WTR001", "WTR002", "WTR003" }, "WTR")]
    [InlineData("24524", new[] { "SBR001", "SDA001", "SIY001", "SDO001", "SBR002", "SDA002" }, null)]
    [InlineData("24266", new[] { "SEA001", "SEA002", "SEA003", "SEA004" }, null)]
    [InlineData("24176", new[] { "", "", "GEM002", "GEM003", "GEM004", "GEM005", "GEM006" }, "GEM")]
    public void SetCodeFromNumbers_TheDominantPrintedPrefix(string upstream, string[] numbers, string? expected) =>
        Assert.Equal(expected, FleshAndBloodService.SetCodeFromNumbers(upstream, numbers));

    [Theory]
    [InlineData("1", "Red")]
    [InlineData("2", "Yellow")]
    [InlineData("3", "Blue")]
    [InlineData("2 //", "Yellow")]
    [InlineData("0", null)]
    [InlineData("4", null)]
    [InlineData("-", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void PitchColor_OfThePitchValue(string? pitch, string? expected) =>
        Assert.Equal(expected, FleshAndBloodService.PitchColor(pitch));

    [Theory]
    [InlineData("c:red", new[] { 225245, 606722 })]
    [InlineData("c:b", new[] { 225248, 609581, 676681 })]
    [InlineData("pitch>=2 class:ninja", new[] { 609581, 611166 })]
    [InlineData("class:guardian", new[] { 225054, 664850 })]
    [InlineData("class:generic t:action", new[] { 225245, 225247, 225248 })]
    [InlineData("talent:draconic", new[] { 633376 })]
    [InlineData("sub:young", new[] { 225054, 664850, 664852 })]
    [InlineData("sub:legs", new[] { 225014 })]
    [InlineData("cost=1", new[] { 611166, 676681 })]
    [InlineData("pow>=4", new[] { 225245 })]
    [InlineData("def=2 t:equipment", new[] { 225014 })]
    [InlineData("life>=40", new[] { 606622, 606624 })]
    [InlineData("int=4 set:hnt", new[] { 606622, 606624 })]
    [InlineData("o:\"draw a card\"", new[] { 225245, 225247, 225248 })]
    [InlineData("r>=majestic", new[] { 225014, 606622, 606722, 609581, 633376 })]
    [InlineData("r:v", new[] { 606624 })]
    [InlineData("r=t", new[] { 225054 })]
    [InlineData("r<rare", new[] { 225054, 676681 })]
    [InlineData("cn:HNT001", new[] { 606622, 606624 })]
    [InlineData("set=24524", new[] { 664850, 664852, 676681 })]
    [InlineData("set:wtr t:hero", new[] { 225054 })]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        var ids = svc.SearchCards(query).Select(m => int.Parse(m.GameSpecificId)).OrderBy(i => i);
        Assert.Equal(expected.OrderBy(i => i), ids);
    }

    [Fact]
    public void RarityLadder()
    {
        Assert.True(RarityScale.Rank(CardGame.FleshAndBlood, "Majestic") > RarityScale.Rank(CardGame.FleshAndBlood, "Super Rare"));
        Assert.True(RarityScale.Rank(CardGame.FleshAndBlood, "Fabled") > RarityScale.Rank(CardGame.FleshAndBlood, "Legendary"));
        Assert.True(RarityScale.Rank(CardGame.FleshAndBlood, "Common") > RarityScale.Rank(CardGame.FleshAndBlood, "Token"));
        Assert.Equal(-1, RarityScale.Rank(CardGame.FleshAndBlood, "Marvel"));
        Assert.Equal("Majestic", RarityScale.Normalize(CardGame.FleshAndBlood, "m"));
    }

    [Fact]
    public async Task ExtractColor_IsThePitchColour()
    {
        var svc = await DownloadedService();
        var snatch = new CardMatch { Source = svc.FindCardById("225248") };
        Assert.Equal("Blue", CardAttributeExtractor.ExtractColor(snatch, CardGame.FleshAndBlood));
        Assert.Equal("Action", CardAttributeExtractor.ExtractCardType(snatch, CardGame.FleshAndBlood));
        Assert.Null(CardAttributeExtractor.ExtractColor(new CardMatch { Source = svc.FindCardById("606622") }, CardGame.FleshAndBlood));
    }

    [Fact]
    public async Task FindClosestMatch_ImageOnly_PicksTheMarvel()
    {
        await DownloadedService();
        const ulong marvel = 0x00FF00FF00FF00FFUL;
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, ~marvel));
            ctx.Cards.Where(c => c.ProductId == 606624).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, marvel));
        }
        var svc = CreateService();

        Assert.Equal("606624", svc.FindClosestMatch(marvel ^ 0x7UL)?.GameSpecificId);
    }

    [Fact]
    public void SubtypePrices_NormalAndRainbowFoil()
    {
        var (normal, foil) = FleshAndBloodService.MapSubtypePricesForTest(
        [
            new() { ProductId = 606722, SubTypeName = "Rainbow Foil", MarketPrice = 8.69m },
            new() { ProductId = 606722, SubTypeName = "Normal", MarketPrice = 8.78m },
            new() { ProductId = 606722, SubTypeName = "Cold Foil", MarketPrice = 95.00m },
        ]);
        Assert.Equal(8.78m, normal);
        Assert.Equal(8.69m, foil);
    }

    [Fact]
    public void SubtypePrices_ColdFoilOnly_IsTheFoilPrice()
    {
        var (normal, foil) = FleshAndBloodService.MapSubtypePricesForTest(
            [new() { ProductId = 606624, SubTypeName = "Cold Foil", MarketPrice = 133.25m }]);
        Assert.Null(normal);
        Assert.Equal(133.25m, foil);
    }

    [Fact]
    public void SubtypePrices_Editions_UnlimitedFirst_UnpricedRowsSkipped()
    {
        var (normal, foil) = FleshAndBloodService.MapSubtypePricesForTest(
        [
            new() { ProductId = 225245, SubTypeName = "Unlimited Edition Normal", MarketPrice = 0.98m },
            new() { ProductId = 225245, SubTypeName = "1st Edition Rainbow Foil", MarketPrice = null },
            new() { ProductId = 225245, SubTypeName = "1st Edition Normal", MarketPrice = 4.55m },
            new() { ProductId = 225245, SubTypeName = "Unlimited Edition Rainbow Foil", MarketPrice = 1.33m },
        ]);
        Assert.Equal(0.98m, normal);
        Assert.Equal(1.33m, foil);

        (normal, foil) = FleshAndBloodService.MapSubtypePricesForTest(
        [
            new() { ProductId = 225014, SubTypeName = "1st Edition Cold Foil", MarketPrice = 610.00m },
            new() { ProductId = 225014, SubTypeName = "1st Edition Normal", MarketPrice = 52.00m },
        ]);
        Assert.Equal(52.00m, normal);
        Assert.Equal(610.00m, foil);
    }

    [Fact]
    public void BuiltInDeckTypes_HeroPlusCardPool()
    {
        OmniCard.Shared.Storage.DeckType Type(string key) => DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == key);

        var classic = Type("fab.classic");
        Assert.Equal(CardGame.FleshAndBlood, classic.Game);
        Assert.Equal((61, 81, 3, 1), (classic.DeckSizeMin, classic.DeckSizeMax, classic.MaxCopiesPerCard, classic.CommanderSlots));
        Assert.False(classic.CopiesCountByCollectorNumber);

        var blitz = Type("fab.blitz");
        Assert.Equal((41, 53, 1), (blitz.DeckSizeMin, blitz.DeckSizeMax, blitz.MaxCopiesPerCard));
        Assert.True(blitz.Singleton);

        var silverAge = Type("fab.silverage");
        Assert.Equal((41, 56, 2), (silverAge.DeckSizeMin, silverAge.DeckSizeMax, silverAge.MaxCopiesPerCard));

        Assert.Equal(classic.DeckSizeMin, Type("fab.livinglegend").DeckSizeMin);
    }

    [Fact]
    public void Names_Finishes_AndLanguages()
    {
        Assert.Equal("Flesh and Blood", CardGame.FleshAndBlood.DisplayName());
        Assert.Equal("Rainbow Foil", FoilTypes.BasicFoilType(CardGame.FleshAndBlood));
        Assert.Equal("Rainbow Foil", FoilTypes.ForGame(CardGame.FleshAndBlood)[0]);
        Assert.Contains("Cold Foil", FoilTypes.ForGame(CardGame.FleshAndBlood));
        Assert.Contains("de", CardLanguages.ForGame(CardGame.FleshAndBlood));
        Assert.Equal("fab", CardBackAssets.Slug(CardGame.FleshAndBlood));
    }

    // Card art hashes for the code-line tests: SnatchArt is shared by the three Snatch pitches, every other card has
    // its own (its product id scrambled, ~32 bits from any other); Far is 32 bits from SnatchArt.
    private const ulong SnatchArt = 0;
    private const ulong Far = 0xFFFF_FFFF;

    /// <summary>The downloaded fixture catalog with art hashes set: every Snatch (red, yellow, blue) shares one art,
    /// the rest are unlike it. <paramref name="change"/> adjusts rows before the service first reads them.</summary>
    private async Task<FleshAndBloodService> HashedService(Action<FleshAndBloodDbContext>? change = null)
    {
        await DownloadedService();
        using (var ctx = _factory.CreateDbContext())
        {
            foreach (var c in ctx.Cards)
                c.ImageHash = c.Name.StartsWith("Snatch") ? SnatchArt : (ulong)c.ProductId * 0x9E3779B97F4A7C15UL;
            change?.Invoke(ctx);
            ctx.SaveChanges();
        }
        return CreateService();
    }

    private static OcrMatchResult Read(params string[] numbers) =>
        new() { CollectorNumber = numbers[0], CollectorNumberConfidence = 0.9, CollectorTexts = numbers };

    [Theory]
    [InlineData("WTR168", 225247)]                    // the number names the pitch, whatever the art says
    [InlineData("WTR169", 225248)]
    [InlineData("WIR167", 225245)]                    // a prefix letter read as its look-alike
    [InlineData("WTR038", 225054)]                    // the back face of a double-faced card
    [InlineData("XXX999,WTR167", 225245)]             // a later read that names a row
    public async Task CodeLineRead_NamesThePrinting(string reads, int productId)
    {
        var svc = await HashedService();

        var match = svc.FindClosestMatch(SnatchArt, ocrResult: Read(reads.Split(',')));

        Assert.Equal(productId.ToString(), match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task CodeLineRead_ArtVariantsOfTheNumber_TheImagePicks()
    {
        ulong marvelArt = 0;
        var svc = await HashedService(ctx => marvelArt = ctx.Cards.Single(c => c.ProductId == 606624).ImageHash!.Value);

        Assert.Equal("606624", svc.FindClosestMatch(marvelArt, ocrResult: Read("HNT001"))?.GameSpecificId);
    }

    [Fact]
    public async Task CodeLineRead_ADigitMisreadNamingCardsUnlikeTheScan_GivesWayToALookAlikeWithItsArt()
    {
        // The scan is Retrace the Past, printed "HNT018" here; the read "HNT015" names Tarantula Toxin.
        ulong retraceArt = 0;
        var svc = await HashedService(ctx =>
        {
            var retrace = ctx.Cards.Single(c => c.ProductId == 609581);
            retrace.CollectorNumber = "HNT018";
            retraceArt = retrace.ImageHash!.Value;
        });

        Assert.Equal("609581", svc.FindClosestMatch(retraceArt, ocrResult: Read("HNT015"))?.GameSpecificId);
    }

    [Fact]
    public async Task CodeLineRead_WhoseArtAgrees_IsNeverOverruled()
    {
        // As above, but the scan looks like Tarantula Toxin: the read stands.
        ulong toxinArt = 0;
        var svc = await HashedService(ctx =>
        {
            ctx.Cards.Single(c => c.ProductId == 609581).CollectorNumber = "HNT018";
            toxinArt = ctx.Cards.Single(c => c.ProductId == 606722).ImageHash!.Value;
        });

        Assert.Equal("606722", svc.FindClosestMatch(toxinArt, ocrResult: Read("HNT015"))?.GameSpecificId);
    }

    [Fact]
    public async Task CodeLineRead_NamingNothing_FallsThroughToTheImage()
    {
        var svc = await HashedService();

        svc.FindClosestMatch(SnatchArt, ocrResult: Read("ZZZ123"));

        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Theory]
    [InlineData(225245, "Yellow", 225247)]
    [InlineData(225247, "Blue", 225248)]
    [InlineData(225245, "Red", null)]                 // already that pitch
    [InlineData(225014, "Red", null)]                 // no pitch (equipment)
    public async Task WithPitch_MovesAnImageMatchToTheSiblingOfTheScansPitch(int matched, string pitch, int? expected)
    {
        var svc = await HashedService();
        using var ctx = _factory.CreateDbContext();
        var match = svc.ToMatch(ctx.Cards.Single(c => c.ProductId == matched), 80);

        Assert.Equal(expected?.ToString(), svc.WithPitch(match, pitch, SnatchArt)?.GameSpecificId);
    }

    [Fact]
    public async Task WithPitch_KeepsTheMatch_WhenTheSiblingsArtIsUnlikeTheScan()
    {
        var svc = await HashedService(ctx => ctx.Cards.Single(c => c.ProductId == 225247).ImageHash = Far);
        using var ctx = _factory.CreateDbContext();

        Assert.Null(svc.WithPitch(svc.ToMatch(ctx.Cards.Single(c => c.ProductId == 225245), 80), "Yellow", SnatchArt));
    }

    [Theory]
    [InlineData("Snatch (Red)", "2", "Red", "Snatch")]          // the name wins over a wrong Pitch Value
    [InlineData("Snatch (yellow)", null, "Yellow", "Snatch")]
    [InlineData("Tarantula Toxin", "1", "Red", "Tarantula Toxin")]
    [InlineData("Scabskin Leathers", null, null, "Scabskin Leathers")]
    public void PitchOf_AndNameWithoutIt(string name, string? pitchValue, string? pitch, string bare)
    {
        var card = new TcgCsvCard
        {
            Name = name,
            ExtendedDataJson = pitchValue is null ? "[]" : $"[{Ext("Pitch Value", pitchValue)}]",
        };

        Assert.Equal(pitch, FleshAndBloodService.PitchOf(card));
        Assert.Equal(bare, FleshAndBloodService.WithoutPitch(name));
    }

    [Theory]
    [InlineData("CRU038", new[] { "CRU038" })]
    [InlineData("WTR040 // WTR039", new[] { "WTR040", "WTR039" })]
    [InlineData("1HP123", new[] { "1HP123" })]
    [InlineData("", new string[0])]
    public void PrintedNumbers_OfACatalogNumber(string catalog, string[] expected) =>
        Assert.Equal(expected, FleshAndBloodService.PrintedNumbers(catalog));
}

file class FabRoutingHandler(Func<string, string?> route) : HttpMessageHandler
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

file class FabHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class FabFactory(DbContextOptions<FleshAndBloodDbContext> options) : IDbContextFactory<FleshAndBloodDbContext>
{
    public FleshAndBloodDbContext CreateDbContext() => new(options);
}
