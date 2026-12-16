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
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;

namespace OmniCard.Tests.Services.Games;

/// <summary>Sorcery: Contested Realm (TCGCSV category 77): no collector numbers; each "X (Foil)" product folded into
/// "X" (its price is the foil price), sealed product left out, foil-only versions kept; checklists count printings;
/// the game search fields and rarity ladder; and the name phase — the printed name finds the card, the image picks
/// the printing and overrules the read only when it plainly shows another card, near-equal printings (Alpha/Beta)
/// come back as alternatives with a capped confidence, and a rescan's correction settles them. Shapes and product ids mirror the real TCGCSV data.</summary>
public class SorceryServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<SorceryDbContext> _factory;
    private readonly string _dataDir;

    public SorceryServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<SorceryDbContext>().UseSqlite(_connection).Options;
        _factory = new SorceryFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.MarkMigrationComplete();
        _dataDir = Path.Combine(Path.GetTempPath(), "sorcery-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    // Product ids (real ones where the card exists).
    private const int AlphaScorched = 521713, AlphaScorchedFoil = 521714;
    private const int AlphaUnicorn = 521512, AlphaUnicornPrecon = 521513;
    private const int AlphaArid = 521768, AlphaAvatarOfAirFoil = 520100, AlphaBox = 520001;
    private const int BetaScorched = 522739, BetaScorchedFoil = 522740, BetaUnicorn = 523247;
    private const int KitSorcerer = 724000;

    private const string GroupsJson = """
    {"results":[
      {"groupId":23335,"name":"Alpha","abbreviation":"A"},
      {"groupId":23336,"name":"Beta","abbreviation":"B"},
      {"groupId":24871,"name":"Welcome Kit Promos","abbreviation":""}
    ],"success":true,"errors":[]}
    """;

    private static string Ext(string name, string value) =>
        $$"""{"name":"{{name}}","displayName":"{{name}}","value":"{{value}}"}""";

    private static string Product(int id, int groupId, string name, params string[] ext) =>
        $$"""{"productId":{{id}},"name":"{{name}}","cleanName":"{{name}}","imageUrl":"https://cdn/{{id}}_200w.jpg","groupId":{{groupId}},"url":"https://tcg/{{id}}","extendedData":[{{string.Join(",", ext)}}]}""";

    private static string[] Magic(string rarity, string element, string cost, string threshold, string typeLine, string text) =>
    [
        Ext("Rarity", rarity), Ext("Description", text), Ext("Cost", cost), Ext("Threshold", threshold), Ext("Element", element),
        Ext("Type Line", typeLine), Ext("CardCategory", "Spell"), Ext("CardType", "Magic"),
    ];

    private static string[] Minion(string rarity, string element, string cost, string power, string subtype) =>
    [
        Ext("Rarity", rarity), Ext("Cost", cost), Ext("Threshold", "EE"), Ext("Element", element), Ext("Power Rating", power),
        Ext("Defense Power", power), Ext("Type Line", $"An {rarity} {subtype} renowned in legend"),
        Ext("CardCategory", "Spell"), Ext("CardType", "Minion"), Ext("Card Subtype", subtype),
        Ext("Flavor Text", "Concerning the fair unicorn,<br>sundry notions do abide."),
    ];

    private static string[] Site(string rarity, string element, string text) =>
    [
        Ext("Rarity", rarity), Ext("Description", text), Ext("Threshold", "F"), Ext("Element", element),
        Ext("Type Line", $"An {rarity} Site of ruin"), Ext("CardCategory", "Site"), Ext("CardType", "Site"),
    ];

    private static string[] Avatar() =>
    [
        Ext("Rarity", "Unique"), Ext("Life", "20"), Ext("Power Rating", "1"), Ext("Type Line", "An Avatar"),
        Ext("CardCategory", "Avatar"), Ext("CardType", "Avatar"), Ext("Description", "Tap → Play or draw a site."),
    ];

    private static readonly string[] Scorched = Magic("Elite", "Fire", "3", "F", "Elite Magic of dire desperation",
        "Choose any number of sites you control.<br>Destroy each of those sites and everything there.");

    private static string ProductsFor(string uri)
    {
        string[] products =
            uri.Contains("/23335/") ?
            [
                Product(AlphaScorched, 23335, "Scorched Earth", Scorched),
                Product(AlphaScorchedFoil, 23335, "Scorched Earth (Foil)", Scorched),
                Product(AlphaUnicorn, 23335, "Autumn Unicorn", Minion("Exceptional", "Earth", "3", "4", "Beast")),
                Product(AlphaUnicornPrecon, 23335, "Autumn Unicorn (Preconstructed Deck)", Minion("Exceptional", "Earth", "3", "4", "Beast")),
                Product(AlphaArid, 23335, "Arid Desert", Site("Ordinary", "Fire", "Genesis → Deal 1 damage to each minion atop target nearby site.")),
                Product(AlphaAvatarOfAirFoil, 23335, "Avatar of Air (Foil)", Avatar()),
                // Sealed product: no attributes at all.
                Product(AlphaBox, 23335, "Alpha Booster Box"),
            ]
            : uri.Contains("/23336/") ?
            [
                Product(BetaScorched, 23336, "Scorched Earth", Scorched),
                Product(BetaScorchedFoil, 23336, "Scorched Earth (Foil)", Scorched),
                Product(BetaUnicorn, 23336, "Autumn Unicorn", Minion("Exceptional", "Earth;Water", "3", "4", "Beast")),
            ]
            : uri.Contains("/24871/") ?
            [
                Product(KitSorcerer, 24871, "Sorcerer", Avatar()),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", products)}}],"success":true,"errors":[]}""";
    }

    private static string Price(int id, string subtype, decimal market, decimal low) =>
        $$"""{"productId":{{id}},"lowPrice":{{low}},"midPrice":null,"highPrice":null,"marketPrice":{{market}},"directLowPrice":null,"subTypeName":"{{subtype}}"}""";

    private static string PricesFor(string uri)
    {
        string[] rows =
            uri.Contains("/23335/") ?
            [
                Price(AlphaScorched, "Normal", 50m, 45m), Price(AlphaScorchedFoil, "Foil", 400m, 350m),
                Price(AlphaUnicorn, "Normal", 2m, 1.5m), Price(AlphaAvatarOfAirFoil, "Foil", 90m, 80m),
            ]
            : uri.Contains("/23336/") ?
            [
                Price(BetaScorched, "Normal", 5m, 4m), Price(BetaScorchedFoil, "Foil", 40m, 35m),
            ]
            : [];
        return $$"""{"results":[{{string.Join(",", rows)}}],"success":true,"errors":[]}""";
    }

    private SorceryService CreateService()
    {
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        return new SorceryService(
            new SorceryHttpClientFactory(new SorceryRoutingHandler(uri =>
                uri.EndsWith("/groups") ? GroupsJson
                : uri.EndsWith("/products") ? ProductsFor(uri)
                : uri.EndsWith("/prices") ? PricesFor(uri)
                : null)),
            _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object,
            NullLogger<SorceryService>.Instance);
    }

    private async Task<SorceryService> DownloadedService()
    {
        var svc = CreateService();
        await svc.DownloadBulkDataAsync();
        return svc;
    }

    // ── Catalog ──────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Download_FoldsFoilProducts_DropsSealed_KeepsFoilOnlyVersions()
    {
        await DownloadedService();

        using var ctx = _factory.CreateDbContext();
        var ids = ctx.Cards.Select(c => c.ProductId).OrderBy(i => i).ToList();
        Assert.Equal(new[] { AlphaAvatarOfAirFoil, AlphaUnicorn, AlphaUnicornPrecon, AlphaScorched, AlphaArid, BetaScorched, BetaUnicorn, KitSorcerer }
            .OrderBy(i => i), ids);

        var alpha = ctx.Cards.Single(c => c.ProductId == AlphaScorched);
        Assert.Equal(AlphaScorchedFoil, alpha.FoilProductId);
        Assert.Equal(("A", "Alpha", "", "Elite", "Magic"), (alpha.SetCode, alpha.SetName, alpha.CollectorNumber, alpha.Rarity, alpha.CardType));
        Assert.Equal(BetaScorchedFoil, ctx.Cards.Single(c => c.ProductId == BetaScorched).FoilProductId);
        Assert.Null(ctx.Cards.Single(c => c.ProductId == AlphaUnicorn).FoilProductId);
        // A foil with no plain printing of its name keeps its row.
        Assert.Null(ctx.Cards.Single(c => c.ProductId == AlphaAvatarOfAirFoil).FoilProductId);
        // A group without an abbreviation is coded by its id.
        Assert.Equal("24871", ctx.Cards.Single(c => c.ProductId == KitSorcerer).SetCode);

        var attrs = ExtendedDataParser.ParseToLookup(alpha.ExtendedDataJson);
        Assert.DoesNotContain("<br>", attrs["Description"]);
    }

    [Fact]
    public async Task UpdatePrices_FoilPriceComesFromTheFoilProduct()
    {
        var svc = await DownloadedService();
        await svc.UpdatePricesAsync();

        using var ctx = _factory.CreateDbContext();
        var alpha = ctx.Cards.Single(c => c.ProductId == AlphaScorched);
        Assert.Equal((50m, 400m, 45m, 350m), (alpha.MarketPrice, alpha.FoilMarketPrice, alpha.LowPrice, alpha.FoilLowPrice));
        var beta = ctx.Cards.Single(c => c.ProductId == BetaScorched);
        Assert.Equal((5m, 40m), (beta.MarketPrice, beta.FoilMarketPrice));
        var avatar = ctx.Cards.Single(c => c.ProductId == AlphaAvatarOfAirFoil);
        Assert.Equal((null, 90m), (avatar.MarketPrice, avatar.FoilMarketPrice));

        Assert.Equal(400m, svc.GetCurrentPrice(AlphaScorched.ToString(), isFoil: true));
        Assert.Equal(50m, svc.GetCurrentPrice(AlphaScorched.ToString(), isFoil: false));
    }

    [Fact]
    public async Task Redownload_KeepsTheFoldAndThePrices()
    {
        var svc = await DownloadedService();
        await svc.UpdatePricesAsync();
        await svc.DownloadBulkDataAsync();

        using var ctx = _factory.CreateDbContext();
        Assert.False(ctx.Cards.Any(c => c.ProductId == AlphaScorchedFoil));
        var alpha = ctx.Cards.Single(c => c.ProductId == AlphaScorched);
        Assert.Equal((AlphaScorchedFoil, 400m), (alpha.FoilProductId, alpha.FoilMarketPrice));
    }

    [Fact]
    public async Task Checklist_CountsEveryPrinting_ListedByName()
    {
        var svc = await DownloadedService();

        var alpha = svc.GetSetCards("A");
        Assert.Equal(new[] { "Arid Desert", "Autumn Unicorn", "Autumn Unicorn (Preconstructed Deck)", "Avatar of Air (Foil)", "Scorched Earth" },
            alpha.Select(c => c.Name));

        var owned = new[]
        {
            new CollectionCard { Game = CardGame.Sorcery, GameCardId = AlphaScorched.ToString(), SetCode = "A" },
            new CollectionCard { Game = CardGame.Sorcery, GameCardId = AlphaScorched.ToString(), SetCode = "A" },
            new CollectionCard { Game = CardGame.Sorcery, GameCardId = AlphaUnicorn.ToString(), SetCode = "A" },
        };
        var summary = (await svc.GetSetCompletionAsync(owned)).Single(s => s.SetCode == "A");
        Assert.Equal((5, 2, 3), (summary.TotalCount, summary.OwnedCount, summary.OwnedPhysicalCount));
    }

    [Theory]
    [InlineData("c:fire", new[] { AlphaScorched, AlphaArid, BetaScorched })]
    [InlineData("c:w", new[] { BetaUnicorn })]
    [InlineData("c:earth", new[] { AlphaUnicorn, AlphaUnicornPrecon, BetaUnicorn })]
    [InlineData("cost<=3 t:minion", new[] { AlphaUnicorn, AlphaUnicornPrecon, BetaUnicorn })]
    [InlineData("th:f t:magic", new[] { AlphaScorched, BetaScorched })]
    [InlineData("cat:site", new[] { AlphaArid })]
    [InlineData("cat:avatar life=20", new[] { AlphaAvatarOfAirFoil, KitSorcerer })]
    [InlineData("st:beast pow>=4", new[] { AlphaUnicorn, AlphaUnicornPrecon, BetaUnicorn })]
    [InlineData("o:genesis", new[] { AlphaArid })]
    [InlineData("tl:desperation", new[] { AlphaScorched, BetaScorched })]
    [InlineData("ft:unicorn", new[] { AlphaUnicorn, AlphaUnicornPrecon, BetaUnicorn })]
    [InlineData("r>=elite", new[] { AlphaScorched, AlphaAvatarOfAirFoil, BetaScorched, KitSorcerer })]
    [InlineData("r=e", new[] { AlphaUnicorn, AlphaUnicornPrecon, BetaUnicorn })]
    [InlineData("set:b", new[] { BetaScorched, BetaUnicorn })]
    public async Task Search_GameFields(string query, int[] expected)
    {
        var svc = await DownloadedService();
        var ids = svc.SearchCards(query, 50).Select(m => int.Parse(m.GameSpecificId)).OrderBy(i => i);
        Assert.Equal(expected.OrderBy(i => i), ids);
    }

    // ── Matching by name ─────────────────────────────────────────────────────────────────────────────────

    // Image hashes: the Scorched Earth art (Alpha and Beta alike), the Unicorn art, the Arid Desert art (13 bits
    // from Scorched Earth) and the Sorcerer art, the rest far apart.
    private const ulong ScorchedArt = 0UL;
    private const ulong AridArt = 0x1FFFUL;
    private const ulong UnicornArt = 0xFFFFFFFF00000000UL;
    private const ulong SorcererArt = 0xFFFF0000FFFF0000UL;

    private async Task<SorceryService> HashedService(bool hashes = true)
    {
        var svc = await DownloadedService();
        await svc.UpdatePricesAsync();
        if (hashes)
        {
            using var ctx = _factory.CreateDbContext();
            void Hash(int id, ulong h) => ctx.Cards.Where(c => c.ProductId == id).ExecuteUpdate(s => s.SetProperty(c => c.ImageHash, h));
            Hash(AlphaScorched, ScorchedArt);
            Hash(BetaScorched, ScorchedArt);
            Hash(AlphaArid, AridArt);
            Hash(AlphaUnicorn, UnicornArt);
            Hash(BetaUnicorn, UnicornArt ^ 0x3UL);
            Hash(AlphaUnicornPrecon, UnicornArt ^ 0xF0000UL);
            Hash(KitSorcerer, SorcererArt);
            Hash(AlphaAvatarOfAirFoil, ~SorcererArt);
        }
        return CreateService(); // fresh caches
    }

    private static OcrMatchResult Named(params string[] reads) => new() { NameReads = reads };

    [Fact]
    public async Task NameRead_SettlesCloseArt_ForTheNamedCard()
    {
        var svc = await HashedService();
        // 8 bits from Scorched Earth, 5 from Arid Desert: the image alone says Arid Desert.
        const ulong scan = 0xFFUL;
        Assert.Equal(AlphaArid.ToString(), svc.FindClosestMatch(scan)?.GameSpecificId);

        var match = svc.FindClosestMatch(scan, ocrResult: Named("Scorcbed Earth"));

        Assert.Equal("OcrName", svc.LastMatchDiagnostics?.DecisionPhase);
        Assert.Equal("Scorched Earth", match?.Name);
    }

    [Fact]
    public async Task NameRead_BeatsLooseArt_OnAnotherCard()
    {
        var svc = await HashedService();
        // Like a real fi-8170 scan: 15 bits from its own art (Scorched Earth), 10 from an unrelated card's.
        const ulong scan = 0x3F01FF0UL;
        Assert.Equal(15, PerceptualHashService.HammingDistance(scan, ScorchedArt));
        Assert.Equal(10, PerceptualHashService.HammingDistance(scan, AridArt));

        var match = svc.FindClosestMatch(scan, ocrResult: Named("Scorched Earth"));

        Assert.Equal("OcrName", svc.LastMatchDiagnostics?.DecisionPhase);
        Assert.Equal("Scorched Earth", match?.Name);
        Assert.NotNull(match!.Alternatives); // Alpha and Beta share the art
    }

    [Fact]
    public async Task Image_OutweighsAMisreadName()
    {
        var svc = await HashedService();
        // The scan is the Scorched Earth art exactly; the read names Arid Desert (13 bits away).
        var match = svc.FindClosestMatch(ScorchedArt, ocrResult: Named("Arid Desert - An Ordinary Site of ruin"));

        Assert.Equal("Scorched Earth", match?.Name);
        Assert.NotEqual("OcrName", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task SameArtPrintings_AreFlagged_TheCheaperPicked_TheOtherAnAlternative()
    {
        var svc = await HashedService();

        var match = svc.FindClosestMatch(ScorchedArt ^ 0x1UL, ocrResult: Named("Scorched Earth"));

        Assert.Equal(BetaScorched.ToString(), match?.GameSpecificId);
        Assert.True(match!.Confidence <= SorceryService.AmbiguousConfidence);
        var alternative = Assert.Single(match.Alternatives!);
        Assert.Equal((AlphaScorched.ToString(), "A"), (alternative.GameSpecificId, alternative.SetCode));
    }

    [Fact]
    public async Task ClearlyCloserPrinting_IsNotFlagged()
    {
        var svc = await HashedService();
        // The Alpha precon version's art differs by 4 bits from the Alpha one; the scan is the precon art.
        var match = svc.FindClosestMatch(UnicornArt ^ 0xF0000UL, ocrResult: Named("Autumn Unicorn"));

        Assert.Equal(AlphaUnicornPrecon.ToString(), match?.GameSpecificId);
        Assert.Null(match!.Alternatives);
        Assert.Equal(100, match.Confidence);
    }

    [Fact]
    public async Task RescanOfACorrectedCopy_PicksTheCorrectedPrinting()
    {
        var svc = await HashedService();
        const ulong scan = ScorchedArt ^ 0x5UL;
        svc.RecordCorrection(scan, AlphaScorched.ToString());

        var same = svc.FindClosestMatch(scan, ocrResult: Named("Scorched Earth"));
        Assert.Equal(AlphaScorched.ToString(), same?.GameSpecificId);
        Assert.Null(same!.Alternatives);

        // Another copy (its scan 6 bits off) is as likely Beta: the correction doesn't carry over.
        var other = svc.FindClosestMatch(ScorchedArt ^ 0x3F00UL, ocrResult: Named("Scorched Earth"));
        Assert.Equal(BetaScorched.ToString(), other?.GameSpecificId);
        Assert.NotNull(other!.Alternatives);
    }

    [Fact]
    public async Task SetFilter_LimitsThePrintings()
    {
        var svc = await HashedService();

        var match = svc.FindClosestMatch(ScorchedArt, ocrResult: Named("Scorched Earth"), setFilter: new HashSet<string> { "A" });

        Assert.Equal(AlphaScorched.ToString(), match?.GameSpecificId);
        Assert.Null(match!.Alternatives);
    }

    [Fact]
    public async Task SiteRead_WithItsTypeLine_NamesTheSite()
    {
        var svc = await HashedService();

        var match = svc.FindClosestMatch(AridArt ^ 0x30000UL, ocrResult: Named("a Arid Desert - an Ordinary Site of rain"));

        Assert.Equal(AlphaArid.ToString(), match?.GameSpecificId);
        Assert.Equal("OcrName", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public async Task Unhashed_Catalog_NameAloneStillFindsTheCard()
    {
        var svc = await HashedService(hashes: false);

        var match = svc.FindClosestMatch(SorcererArt, ocrResult: Named("‘Sorcerer,"));

        Assert.Equal(KitSorcerer.ToString(), match?.GameSpecificId);
        Assert.True(match!.Confidence < 50);
    }

    [Fact]
    public async Task UnreadableName_LeavesItToTheImage()
    {
        var svc = await HashedService();

        var match = svc.FindClosestMatch(UnicornArt, ocrResult: Named("ee ws ae on 6 bel"));

        Assert.Equal(AlphaUnicorn.ToString(), match?.GameSpecificId);
        Assert.Equal("PHashConfident", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public void ALongerNameReadInFull_BeatsItsOwnBeginning()
    {
        // "Hamlet's Ablaze!" read: both names match it in full (the tail is ignored).
        var hamletsAblaze = new Dictionary<string, double> { ["hamlet"] = 1.0, ["hamletsablaze"] = 1.0 };
        SorceryService.DropReadPrefixes(hamletsAblaze);
        Assert.Equal(["hamletsablaze"], hamletsAblaze.Keys);

        // A "Hamlet" Site read: the longer name isn't read as well, so Hamlet stays.
        var hamlet = new Dictionary<string, double> { ["hamlet"] = 1.0, ["hamletsablaze"] = 0.62 };
        SorceryService.DropReadPrefixes(hamlet);
        Assert.Equal(2, hamlet.Count);
    }

    [Fact]
    public void Score_NameIsWorthAtMostNameBonusBits()
    {
        var scored = SorceryService.Score(
            distance: new Dictionary<int, int> { [1] = 9, [2] = 3 },
            similarity: new Dictionary<int, double> { [1] = 1.0 },
            _ => ("A", null), setFilter: null, maxDistance: 14);

        // 9 − 6 = 3 ties the unnamed card's 3: the closer image wins the tie.
        Assert.Equal(new[] { 2, 1 }, scored.Select(c => c.Id));
        Assert.Equal(3, scored[1].Effective, 6);
    }

    // ── Hashing, ladder, deck type, names ────────────────────────────────────────────────────────────────

    [Fact]
    public void PortraitArt_TurnsLandscapeSitesPortrait_LeavesPortraitAlone()
    {
        var landscape = OmniCard.Tests.Fakes.TestImages.Png(100, 70, SkiaSharp.SKColors.White);
        var turned = SorceryService.PortraitArt(landscape);
        Assert.Equal((70, 100), ImageOps.ReadSize(turned));

        var portrait = OmniCard.Tests.Fakes.TestImages.Png(70, 100, SkiaSharp.SKColors.White);
        Assert.Same(portrait, SorceryService.PortraitArt(portrait));
    }

    [Fact]
    public void RarityLadder_OrdinaryToUnique()
    {
        int Rank(string r) => RarityScale.Rank(CardGame.Sorcery, r);
        Assert.True(Rank("Exceptional") > Rank("Ordinary"));
        Assert.True(Rank("Elite") > Rank("Exceptional"));
        Assert.True(Rank("Unique") > Rank("Elite"));
        Assert.Equal(-1, Rank("Promo"));
        Assert.Equal("Elite", RarityScale.Normalize(CardGame.Sorcery, "el"));
    }

    [Fact]
    public async Task ExtractElement_AndType()
    {
        var svc = await DownloadedService();
        var unicorn = new CardMatch { Source = svc.FindCardById(BetaUnicorn.ToString())! };
        Assert.Equal("Earth;Water", CardAttributeExtractor.ExtractColor(unicorn, CardGame.Sorcery));
        Assert.Equal("Minion", CardAttributeExtractor.ExtractCardType(unicorn, CardGame.Sorcery));
    }

    [Fact]
    public void SubtypePrices_NormalAndFoil()
    {
        Assert.Equal((5m, (decimal?)null), SorceryService.MapSubtypePricesForTest(
            [new() { ProductId = BetaScorched, SubTypeName = "Normal", MarketPrice = 5m }]));
        Assert.Equal(((decimal?)null, 40m), SorceryService.MapSubtypePricesForTest(
            [new() { ProductId = BetaScorchedFoil, SubTypeName = "Foil", MarketPrice = 40m }]));
    }

    [Fact]
    public void BuiltInDeckType_AvatarSpellbookAndAtlas()
    {
        var constructed = DeckTypeService.BuiltIns.Single(d => d.BuiltInKey == "sorcery.constructed");
        Assert.Equal(CardGame.Sorcery, constructed.Game);
        Assert.Equal((91, (int?)null, 4, 1), (constructed.DeckSizeMin, constructed.DeckSizeMax, constructed.MaxCopiesPerCard, constructed.CommanderSlots));
    }

    [Fact]
    public void Names_Finishes_AndLanguages()
    {
        Assert.Equal("Sorcery: Contested Realm", CardGame.Sorcery.DisplayName());
        Assert.Equal("Foil", FoilTypes.BasicFoilType(CardGame.Sorcery));
        Assert.Equal("Foil", FoilTypes.ForGame(CardGame.Sorcery)[0]);
        Assert.Equal(new[] { "en" }, CardLanguages.ForGame(CardGame.Sorcery));
        Assert.Equal("sorcery", CardBackAssets.Slug(CardGame.Sorcery));
        Assert.Contains(CatalogDatabases.All, c => c.Game == CardGame.Sorcery && c.ContextType == typeof(SorceryDbContext));
    }
}

file class SorceryRoutingHandler(Func<string, string?> route) : HttpMessageHandler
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

file class SorceryHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler);
}

file class SorceryFactory(DbContextOptions<SorceryDbContext> options) : IDbContextFactory<SorceryDbContext>
{
    public SorceryDbContext CreateDbContext() => new(options);
}
