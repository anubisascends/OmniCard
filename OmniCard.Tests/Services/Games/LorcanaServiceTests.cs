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

/// <summary>Disney Lorcana (TCGCSV category 71): set codes are TCGplayer's abbreviations, which are the set
/// numbers printed on the cards ("1"); numbers keep TCGplayer's "54/204"; rules text loses its HTML; the
/// game search fields; the Normal / Cold Foil / Holofoil prices; and the OCR read (number + set) resolving
/// the right row among sets that repeat the number. Shapes and product ids mirror the real TCGCSV data.</summary>
public class LorcanaServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<LorcanaDbContext> _factory;
    private readonly string _dataDir;

    public LorcanaServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<LorcanaDbContext>().UseSqlite(_connection).Options;
        _factory = new LorcanaFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "lorcana-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private const string GroupsJson = """
    {"results":[
      {"groupId":22937,"name":"The First Chapter","abbreviation":"1"},
      {"groupId":23303,"name":"Rise of the Floodborn","abbreviation":"2"},
      {"groupId":23234,"name":"Disney Lorcana Promo Cards","abbreviation":"DLPC"}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string Card(int id, int groupId, string name, string number, string ink, params string[] more) =>
        Product(id, groupId, name, [Ext("Number", number), Ext("Rarity", "Common"), Ext("CardType", "Character"),
            Ext("InkType", ink), .. more]);

    private static string ProductsFor(string uri)
    {
        string[] products =
            uri.Contains("/22937/") ?
            [
                Card(501405, 22937, "Rafiki - Mysterious Sage", "54/204", "Amethyst",
                    Ext("Description", "<strong>Rush</strong> <em>(This character can challenge the turn they&#39;re played.)</em>"),
                    Ext("Cost Ink", "3"), Ext("Strength", "3"), Ext("Willpower", "3"), Ext("Lore Value", "1"),
                    Ext("Classification", "Dreamborn;Sorcerer;Mentor"), Ext("Property", "Lion King"),
                    Ext("Character Version", "Mysterious Sage"), Ext("InkwellIcononCard", "No")),
                Card(485364, 22937, "Hades - King of Olympus", "5/204", "Amber",
                    Ext("Cost Ink", "8"), Ext("Strength", "6"), Ext("Willpower", "7"), Ext("Lore Value", "3"),
                    Ext("Classification", "Floodborn;Villain;Deity;King"), Ext("Property", "Hercules"), Ext("InkwellIcononCard", "No")),
                Card(516775, 22937, "Hades - King of Olympus (Oversized)", "5/204", "Amber"),
                Card(501406, 22937, "Archimedes - Highly Educated Owl", "36/204", "Amethyst", Ext("InkwellIcononCard", "Yes")),
                Card(492369, 22937, "Mickey Mouse - Wayward Sorcerer", "51/204", "Amethyst"),
                Card(497197, 22937, "Timon - Grub Rustler", "24/204", "Amber"),
                Card(506023, 22937, "Triton - The Sea King", "160/204", "Sapphire"),
                Card(508830, 22937, "Fishbone Quill", "168/204", "Sapphire"),
                // Sealed product: no number.
                Product(482406, 22937, "Disney Lorcana: The First Chapter Booster Pack"),
            ]
            : uri.Contains("/23303/") ?
            [
                // Same number as Rafiki, next set.
                Card(522209, 23303, "Merlin - Squirrel", "54/204", "Amethyst", Ext("InkwellIcononCard", "Yes")),
            ]
            : uri.Contains("/23234/") ?
            [
                Card(600008, 23234, "Mickey Mouse - Brave Little Tailor (Promo)", "8", "Steel"),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private LorcanaService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new LorcanaService(
            new LorcanaHttpClientFactory(new LorcanaRoutingHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<LorcanaService>.Instance);
    }

    private async Task<LorcanaService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    [Fact]
    public async Task Download_SetCodeIsThePrintedSetNumber_NumberKeepsTheTotal_TextLosesHtml()
    {
        await DownloadedService();

        using var ctx = _factory.CreateDbContext();
        var rafiki = ctx.Cards.Single(c => c.ProductId == 501405);
        Assert.Equal("1", rafiki.SetCode);
        Assert.Equal("The First Chapter", rafiki.SetName);
        Assert.Equal("54/204", rafiki.CollectorNumber);
        Assert.Equal("Character", rafiki.CardType);
        Assert.Equal(CardGame.Lorcana, rafiki.Game);
        Assert.Equal("Rush (This character can challenge the turn they're played.)",
            ExtendedDataParser.ParseToLookup(rafiki.ExtendedDataJson)["Description"]);
        Assert.Equal("2", ctx.Cards.Single(c => c.ProductId == 522209).SetCode);
        Assert.Equal("DLPC", ctx.Cards.Single(c => c.ProductId == 600008).SetCode);
    }

    [Theory]
    [InlineData("ink:amethyst t:character name:rafiki", new[] { 501405 })]
    [InlineData("c:steel", new[] { 600008 })]
    [InlineData("cost<=3", new[] { 501405 })]
    [InlineData("str>=6", new[] { 485364 })]
    [InlineData("will=3", new[] { 501405 })]
    [InlineData("lore>=3", new[] { 485364 })]
    [InlineData("class:sorcerer", new[] { 501405 })]
    [InlineData("franchise:\"lion king\"", new[] { 501405 })]
    [InlineData("version:\"mysterious sage\"", new[] { 501405 })]
    [InlineData("inkable:true", new[] { 501406, 522209 })]
    [InlineData("inkable:no", new[] { 485364, 501405 })]
    [InlineData("inkable:yes", new[] { 501406, 522209 })]
    [InlineData("cn:54/204", new[] { 501405, 522209 })]
    [InlineData("o:rush", new[] { 501405 })]
    [InlineData("set:2", new[] { 522209 })]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        var ids = svc.SearchCards(query).Select(m => int.Parse(m.GameSpecificId)).OrderBy(i => i);
        Assert.Equal(expected.OrderBy(i => i), ids);
    }

    [Fact]
    public async Task ExtractColor_ReadsTheInk()
    {
        var svc = await DownloadedService();
        var match = new CardMatch { Source = svc.FindCardById("501405") };
        Assert.Equal("Amethyst", CardAttributeExtractor.ExtractColor(match, CardGame.Lorcana));
        Assert.Equal("Character", CardAttributeExtractor.ExtractCardType(match, CardGame.Lorcana));
    }

    [Fact]
    public void SubtypePrices_ColdFoilIsTheFoil()
    {
        var (normal, foil) = LorcanaService.MapSubtypePricesForTest(
        [
            new() { ProductId = 1, SubTypeName = "Normal", MarketPrice = 0.08m },
            new() { ProductId = 1, SubTypeName = "Cold Foil", MarketPrice = 0.37m },
        ]);
        Assert.Equal(0.08m, normal);
        Assert.Equal(0.37m, foil);
    }

    [Fact]
    public void SubtypePrices_HolofoilOnly_IsTheFoil()
    {
        var (normal, foil) = LorcanaService.MapSubtypePricesForTest(
            [new() { ProductId = 1, SubTypeName = "Holofoil", MarketPrice = 199.68m }]);
        Assert.Null(normal);
        Assert.Equal(199.68m, foil);
    }

    [Theory]
    [InlineData("<strong>Rush</strong> <em>(…)</em>", "Rush (…)")]
    [InlineData("Line one<br>Line two", "Line one\nLine two")]
    [InlineData("Plain &amp; simple", "Plain & simple")]
    [InlineData("No markup", "No markup")]
    public void PlainText_StripsHtml(string value, string expected) =>
        Assert.Equal(expected, LorcanaService.PlainText(value));

    private static OcrMatchResult Read(string number, string? setCode) =>
        new() { CollectorNumber = number, CollectorNumberConfidence = 0.9, SetCode = setCode };

    [Theory]
    [InlineData("54/204", "1", "501405")]    // The First Chapter
    [InlineData("54/204", "2", "522209")]    // same number, Rise of the Floodborn
    [InlineData("5/204", "1", "485364")]     // the regular Hades, not the Oversized box-topper
    [InlineData("8", "DLPC", "600008")]      // a promo's bare number
    public async Task FindClosestMatch_UsesNumberAndSet(string number, string setCode, string expectedId)
    {
        var svc = await DownloadedService();

        var match = svc.FindClosestMatch(0UL, ocrResult: Read(number, setCode));

        Assert.Equal(expectedId, match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_ReadOfACardWhoseArtIsNothingLikeTheScan_IsIgnored()
    {
        var svc = await DownloadedService();
        const ulong art = 0x0123456789ABCDEFUL;
        using (var ctx = _factory.CreateDbContext())
            ctx.Cards.ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, art));

        // A misread digit ("34" for "54") names a real card, but nothing it names looks like the scan.
        var misread = svc.FindClosestMatch(art ^ 0xFFFFFFFFUL, ocrResult: Read("54/204", "1"));
        Assert.Null(misread);
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);

        // A few bits off (scan vs catalog image) is the same card: the read stands.
        var read = svc.FindClosestMatch(art ^ 0xFFUL, ocrResult: Read("54/204", "1"));
        Assert.Equal("501405", read?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    private void SetArt(int productId, ulong hash)
    {
        using var ctx = _factory.CreateDbContext();
        ctx.Cards.Where(c => c.ProductId == productId).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, hash));
    }

    private void AddRow(int productId, string setCode, string number, string name, string cardType, ulong? hash)
    {
        using var ctx = _factory.CreateDbContext();
        ctx.Cards.Add(new TcgCsvCard
        {
            ProductId = productId, Name = name, CleanName = name, SetCode = setCode, SetName = "Set " + setCode,
            CollectorNumber = number, CardType = cardType, ImageHash = hash,
        });
        ctx.SaveChanges();
    }

    [Theory]
    [InlineData("54/704", "1", "501405")]   // the total misread: the number in the read set still names Rafiki
    [InlineData("54/204", "2", "522209")]
    public async Task FindClosestMatch_MisreadTotal_StillFindsTheNumberInTheReadSet(string number, string setCode, string expectedId)
    {
        var svc = await DownloadedService();

        Assert.Equal(expectedId, svc.FindClosestMatch(0UL, ocrResult: Read(number, setCode))?.GameSpecificId);
    }

    [Fact]
    public async Task FindClosestMatch_CatalogTotalTypo_StillMatchesThePrintedNumber()
    {
        // TCGplayer lists Koda - Smallish Bear as "34/304"; the card prints 34/204.
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        AddRow(618719, "2", "34/304", "Koda - Smallish Bear", "Character", null);
        await svc.ComputeImageHashesAsync(); // reloads the read context
        Assert.Equal("618719", svc.FindClosestMatch(0UL, ocrResult: Read("34/204", "2"))?.GameSpecificId);
    }

    [Fact]
    public async Task FindClosestMatch_DisagreeingReads_TheImagePicks()
    {
        var svc = await DownloadedService();
        const ulong rafiki = 0x0123456789ABCDEFUL, mickey = ~0x0123456789ABCDEFUL;
        SetArt(501405, rafiki);
        SetArt(492369, mickey);

        // Two crops read "51", one "54": the scan is Rafiki's art, so 54 it is.
        var ocr = new OcrMatchResult
        {
            CollectorNumber = "51/204", CollectorNumberConfidence = 0.9, SetCode = "1",
            AlternateSetNumbers = [new MtgPrintedIdentity("1", "54/204", 0)],
        };
        Assert.Equal("501405", svc.FindClosestMatch(rafiki ^ 0x3UL, ocrResult: ocr)?.GameSpecificId);
    }

    [Theory]
    [InlineData(0x3UL, "501405")]     // a card one digit off ("5" → "54") whose art is the scan's wins
    [InlineData(0x3FFUL, "485364")]   // ...but not one merely like it (10 bits): the read stands
    public async Task FindClosestMatch_MisreadDigit_ACardOneSlipAwayWithTheScansArtWins(ulong neighbourBits, string expectedId)
    {
        var svc = await DownloadedService();
        const ulong scan = 0x0123456789ABCDEFUL;
        SetArt(485364, scan ^ 0x3FFFFUL);   // Hades 5/204: 18 bits — passes for the scan, but loosely
        SetArt(501405, scan ^ neighbourBits); // Rafiki 54/204

        var match = svc.FindClosestMatch(scan, ocrResult: Read("5/204", "1"));

        Assert.Equal(expectedId, match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task FindClosestMatch_Location_IsComparedWithTheScanAsALandscapeCard()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        const ulong landscapeArt = 0x0F0F0F0F0F0F0F0FUL;
        AddRow(650037, "2", "34/204", "Atlantica - Concert Hall", "Location", landscapeArt);
        await svc.ComputeImageHashesAsync();

        // The upright (portrait) scan is nothing like the landscape art; turned a quarter, it is.
        var portrait = ~landscapeArt;
        var withTurns = new OcrMatchResult
        {
            CollectorNumber = "34/204", CollectorNumberConfidence = 0.9, SetCode = "2",
            LandscapeImageHashes = () => [portrait, landscapeArt ^ 0x7UL],
        };
        Assert.Equal("650037", svc.FindClosestMatch(portrait, ocrResult: withTurns)?.GameSpecificId);

        // Turned, it still looks nothing like it: a misread.
        var unlike = new OcrMatchResult
        {
            CollectorNumber = "34/204", CollectorNumberConfidence = 0.9, SetCode = "2",
            LandscapeImageHashes = () => [portrait, portrait ^ 0x1UL],
        };
        svc.FindClosestMatch(portrait, ocrResult: unlike);
        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    /// <summary>End to end on the sample scans: OCR the collector line, then resolve it against the catalog —
    /// The First Chapter's row, not the next set's card with the same number.</summary>
    [Theory]
    [InlineData("54-rafiki", "501405")]
    [InlineData("36-archimedes", "501406")]
    [InlineData("51-mickey-wayward-sorcerer", "492369")]
    [InlineData("24-timon", "497197")]
    [InlineData("160-triton", "506023")]
    [InlineData("168-fishbone-quill", "508830")]
    public async Task SampleScans_ResolveToTheirPrinting(string fixture, string expectedId)
    {
        var svc = await DownloadedService();
        using var scan = Matching.LorcanaCodeOcrTests.ScanFromFixture(fixture);
        using var ocr = Matching.LorcanaCodeOcrTests.CreateService();

        var code = await ocr.ReadLorcanaCodeAsync(ImageOps.EncodePng(scan));
        var match = svc.FindClosestMatch(0UL, ocrResult: Read(code.Number!, code.SetCode));

        Assert.Equal(expectedId, match?.GameSpecificId);
    }

    [Fact]
    public void BuiltInDeckTypes_IncludeCoreConstructed()
    {
        var core = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "lorcana.core");
        Assert.Equal(CardGame.Lorcana, core.Game);
        Assert.Equal(60, core.DeckSizeMin);
        Assert.Null(core.DeckSizeMax);
        Assert.Equal(4, core.MaxCopiesPerCard);
    }

    [Fact]
    public void Finishes_ColdFoilIsTheBasicFoil()
    {
        Assert.Equal("Cold Foil", FoilTypes.BasicFoilType(CardGame.Lorcana));
        Assert.Contains("Holofoil", FoilTypes.ForGame(CardGame.Lorcana));
    }
}

file class LorcanaRoutingHandler(Func<string, string?> route) : HttpMessageHandler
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

file class LorcanaHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class LorcanaFactory(DbContextOptions<LorcanaDbContext> options) : IDbContextFactory<LorcanaDbContext>
{
    public LorcanaDbContext CreateDbContext() => new(options);
}
