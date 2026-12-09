using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Web.Services;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Collection.ImportExport;
using OmniCard.Collection.Inventory;
using OmniCard.Web.Api.Controllers;
using OmniCard.Tests.Fakes;

namespace OmniCard.Tests.Web;

/// <summary>
/// Covers the SPA's server-side scan endpoints: upload validation, catalog correction search, and the
/// commit-to-location write. The matching pipeline itself (pHash/OCR) is exercised by the desktop
/// matching tests and verified live against real card art; these tests pin the HTTP contract.
/// </summary>
public class CardScanControllerTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly WebBinderCardService _binderCards;
    private readonly StorageContainerService _containers;
    private readonly Mock<ICardService> _cardService = new();
    private readonly Mock<ITagService> _tagService = new();

    public CardScanControllerTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();

        var factory = new MockFactory(_opts);
        _binderCards = new WebBinderCardService(factory, new StubDataPath());
        _containers = new StorageContainerService(factory);
    }

    public void Dispose() => _conn.Dispose();

    // Match is constructed with a null matcher for the validation cases below — they all short-circuit
    // before the matcher is ever invoked (no image / bad type / oversized / unknown game).
    private CardScanController CreateController(OmniCard.Web.Services.Grading.ConditionGradingService? grading = null) =>
        new(matcher: null!, normalizer: null!, _cardService.Object, _binderCards, _tagService.Object,
            new CsvExportImportService(null, null, NullLogger<CsvExportImportService>.Instance),
            new ScanCommitService(_cardService.Object, _binderCards, _tagService.Object, BuyListServices.Create(new MockFactory(_opts)),
                NullLogger<ScanCommitService>.Instance),
            TagRuleServices.Create(new MockFactory(_opts)),
            BuyListServices.Create(new MockFactory(_opts)),
            siteAccess: null!, // only read when a commit asks for the Buy List; these don't
            NullLogger<CardScanController>.Instance,
            grading);

    private static IFormFile CreateFormFile(byte[]? content = null, string contentType = "image/jpeg",
        string fileName = "test.jpg", long? overrideLength = null)
    {
        content ??= [0xFF, 0xD8, 0xFF, 0xE0];
        var stream = new MemoryStream(content);
        return new FormFile(stream, 0, overrideLength ?? content.Length, "image", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
    }

    [Fact]
    public async Task Match_NoImage_Returns400()
    {
        var result = await CreateController().Match(null!, "Mtg", false, null, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    [Trait("Category", OmniCard.Tests.Services.Matching.ParallelImages.SlowCategory)]
    public async Task Match_GradingOn_ACardBackIsMarked_AndNeverMatched()
    {
        // The matcher is null: reaching it would throw.
        var file = CreateFormFile(OmniCard.Tests.Services.Grading.SyntheticScans.Scan(), "image/png", "0002.png");
        var result = await CreateController(Grading.ConditionGradingServiceTests.Create())
            .Match(file, "Mtg", false, null, CancellationToken.None, grade: true);

        var dto = Assert.IsType<ScanMatchDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(dto.IsCardBack);
        Assert.False(dto.Matched);
    }

    [Fact]
    public async Task Grade_ChecksItsInput()
    {
        var file = CreateFormFile();
        Assert.IsType<ObjectResult>((await CreateController().Grade(file, "Mtg", CancellationToken.None)).Result);
        var grading = Grading.ConditionGradingServiceTests.Create();
        Assert.IsType<BadRequestObjectResult>((await CreateController(grading).Grade(file, "Nope", CancellationToken.None)).Result);
        Assert.IsType<BadRequestObjectResult>((await CreateController(grading)
            .Grade(file, "Mtg", CancellationToken.None, back: CreateFormFile(contentType: "text/plain", fileName: "b.txt"))).Result);
    }

    [Fact]
    public async Task Match_WrongContentType_Returns400()
    {
        var file = CreateFormFile(contentType: "text/plain", fileName: "x.txt");
        var result = await CreateController().Match(file, "Mtg", false, null, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task Match_Oversized_Returns400()
    {
        var file = CreateFormFile(content: [0xFF], overrideLength: 31L * 1024 * 1024);
        var result = await CreateController().Match(file, "Mtg", false, null, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Theory]
    [InlineData("image/jpeg", "card.jpg", true)]
    [InlineData("image/png", "card.png", true)]
    [InlineData("image/tiff", "card.tif", true)]
    [InlineData("image/tiff", "card.tiff", true)]
    // Some OSes hand a .tif up as octet-stream / blank — the extension must still let it through.
    [InlineData("application/octet-stream", "scan.tif", true)]
    [InlineData(null, "scan.tiff", true)]
    [InlineData("text/plain", "notes.txt", false)]
    [InlineData("application/pdf", "sheet.pdf", false)]
    [InlineData(null, "", false)]
    public void IsAcceptedImage_AllowsImagesByTypeOrExtension(string? contentType, string fileName, bool expected)
        => Assert.Equal(expected, CardScanController.IsAcceptedImage(contentType, fileName));

    [Fact]
    public async Task Match_UnknownGame_Returns400()
    {
        var file = CreateFormFile(new byte[1024]);
        var result = await CreateController().Match(file, "Nonsense", false, null, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public void Search_BlankQuery_ReturnsEmptyWithoutHittingGameService()
    {
        var result = CreateController().Search("Mtg", "   ");
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<ScanSearchResultDto>>(ok.Value));
        _cardService.Verify(c => c.GetGameService(It.IsAny<CardGame>()), Times.Never);
    }

    [Fact]
    public void Search_UnknownGame_Returns400()
    {
        var result = CreateController().Search("Nonsense", "bolt");
        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public void Search_MapsGameServiceResults()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards("bolt", 500)).Returns([
            new CardMatch { Name = "Lightning Bolt", SetCode = "lea", SetName = "Alpha",
                CollectorNumber = "161", Rarity = "common", GameSpecificId = "abc", ImageUri = "u" }
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var result = CreateController().Search("Mtg", "bolt");
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(ok.Value);
        Assert.Single(list);
        Assert.Equal("Lightning Bolt", list[0].Name);
        Assert.Equal("abc", list[0].GameCardId);
    }

    // A game service whose catalog tracks language (lang: is only applied to those).
    private static Mock<ICardGameService> LanguageAwareGame()
    {
        var game = new Mock<ICardGameService>();
        game.As<ICatalogLanguageAware>();
        return game;
    }

    [Fact]
    public void Search_OneLanguage_FoldsLangIntoTheQuery()
    {
        var game = LanguageAwareGame();
        game.Setup(s => s.SearchCards("bolt lang:ja", 500)).Returns([
            new CardMatch { Name = "Lightning Bolt", SetCode = "m10", GameSpecificId = "ja1", Language = "ja" }
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        // Printed/ISO spellings normalize like everywhere else (japanese → ja).
        var result = CreateController().Search("Mtg", "bolt", lang: ["japanese"]);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("ja1", Assert.Single(list).GameCardId);
        Assert.Equal("ja", list[0].Language);
    }

    [Fact]
    public void Search_SeveralLanguages_UnionsOneSearchPerLanguage()
    {
        var game = LanguageAwareGame();
        game.Setup(s => s.SearchCards("bolt lang:en", 500)).Returns([
            new CardMatch { Name = "Lightning Bolt", SetCode = "m10", CollectorNumber = "146", GameSpecificId = "en1", Language = "en" }
        ]);
        game.Setup(s => s.SearchCards("bolt lang:ja", 500)).Returns([
            new CardMatch { Name = "Lightning Bolt", SetCode = "m10", CollectorNumber = "146", GameSpecificId = "ja1", Language = "ja" }
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var result = CreateController().Search("Mtg", "bolt", lang: ["en", "ja", "bogus"]);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(["en1", "ja1"], list.Select(r => r.GameCardId).Order());
        // An unrecognized language is dropped, not searched as a literal.
        game.Verify(s => s.SearchCards(It.Is<string>(q => q.Contains("bogus")), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void Search_SetsAndLanguages_SearchesEveryPair()
    {
        var game = LanguageAwareGame();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), 500)).Returns([]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        CreateController().Search("Mtg", "bolt", set: ["m10", "lea"], lang: ["en", "ja"]);

        // set= is the exact code — set: would also take sets whose name contains it.
        foreach (var q in new[] { "bolt set=m10 lang:en", "bolt set=m10 lang:ja", "bolt set=lea lang:en", "bolt set=lea lang:ja" })
            game.Verify(s => s.SearchCards(q, 500), Times.Once);
    }

    [Fact]
    public void Search_LanguageOnACatalogWithoutLanguages_IsIgnored()
    {
        var game = new Mock<ICardGameService>(); // e.g. Riftbound: no lang: field
        game.Setup(s => s.SearchCards("jinx", 500)).Returns([
            new CardMatch { Name = "Jinx", SetCode = "ogn", GameSpecificId = "r1" }
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Riftbound)).Returns(game.Object);

        var result = CreateController().Search("Riftbound", "jinx", lang: ["en"]);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("r1", Assert.Single(list).GameCardId);
    }

    [Fact]
    public void Search_NameOrNumber_PrintedNumberFindsThePrintingsWithThatNumber()
    {
        var game = LanguageAwareGame();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        // cn: is a substring match in some catalogs, so the candidates include 119 and 190 too.
        game.Setup(s => s.SearchCards("cn:\"19\" set=dsk lang:en", It.IsAny<int>())).Returns([
            new CardMatch { Name = "Keep Out", SetCode = "dsk", SetName = "Duskmourn", CollectorNumber = "19", GameSpecificId = "k" },
            new CardMatch { Name = "Other", SetCode = "dsk", SetName = "Duskmourn", CollectorNumber = "119", GameSpecificId = "o1" },
            new CardMatch { Name = "Another", SetCode = "dsk", SetName = "Duskmourn", CollectorNumber = "190", GameSpecificId = "o2" },
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var result = CreateController().Search("Mtg", "0019", set: ["dsk"], lang: ["en"], nameOrNumber: true);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("k", Assert.Single(list).GameCardId);
        // Still scoped to the chosen sets and languages, and the name search still ran.
        game.Verify(s => s.SearchCards("0019 set=dsk lang:en", 500), Times.Once);
        game.Verify(s => s.SearchCards(It.Is<string>(q => !q.Contains("set=dsk") || !q.Contains("lang:en")), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void Search_NameOrNumber_ListsNumberMatchesBeforeNameMatches()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        game.Setup(s => s.SearchCards("Porygon2", 500)).Returns([
            new CardMatch { Name = "Porygon2", SetCode = "neo", CollectorNumber = "33/111", GameSpecificId = "p2" },
        ]);
        game.Setup(s => s.SearchCards("cn:\"Porygon2\"", It.IsAny<int>())).Returns([]);
        _cardService.Setup(c => c.GetGameService(CardGame.Pokemon)).Returns(game.Object);

        // A name that looks like a number still finds the card by name.
        var result = CreateController().Search("Pokemon", "Porygon2", nameOrNumber: true);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("p2", Assert.Single(list).GameCardId);
    }

    [Fact]
    public void Search_NameOrNumber_TextNumberMatchesTheWholeNumber()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        // A substring catalog search: "EN019" also finds LOB-EN0190-style neighbours, which are dropped.
        game.Setup(s => s.SearchCards("cn:\"lob-en019\"", It.IsAny<int>())).Returns([
            new CardMatch { Name = "Kuriboh", SetCode = "LOB", CollectorNumber = "LOB-EN019", GameSpecificId = "y" },
            new CardMatch { Name = "Not it", SetCode = "LOB", CollectorNumber = "LOB-EN0190", GameSpecificId = "n" },
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.YuGiOh)).Returns(game.Object);

        var result = CreateController().Search("YuGiOh", "lob-en019", nameOrNumber: true);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("y", Assert.Single(list).GameCardId);
    }

    [Fact]
    public void Search_WithoutNameOrNumber_SearchesTheNameOnly()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        CreateController().Search("Mtg", "0019");

        game.Verify(s => s.SearchCards("0019", 500), Times.Once);
        game.Verify(s => s.SearchCards(It.Is<string>(q => q.Contains("cn:")), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void Search_SeveralSets_ListsSetBySetInTheChosenOrder()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        game.Setup(s => s.SearchCards("spider set=msh", 500)).Returns([
            new CardMatch { Name = "Alpha Spider", SetCode = "msh", CollectorNumber = "1", GameSpecificId = "h1" },
        ]);
        game.Setup(s => s.SearchCards("spider set=msc", 500)).Returns([
            new CardMatch { Name = "Zeta Spider", SetCode = "msc", CollectorNumber = "2", GameSpecificId = "c2" },
            new CardMatch { Name = "Beta Spider", SetCode = "msc", CollectorNumber = "1", GameSpecificId = "c1" },
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        static string[] Ids(ActionResult<IReadOnlyList<ScanSearchResultDto>> r) =>
            [.. Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(r.Result).Value)
                .Select(x => x.GameCardId)];

        // Every MSC card before MSH (by name within a set) — and the other way round.
        Assert.Equal(["c1", "c2", "h1"], Ids(CreateController().Search("Mtg", "spider", set: ["msc", "msh"])));
        Assert.Equal(["h1", "c1", "c2"], Ids(CreateController().Search("Mtg", "spider", set: ["msh", "msc"])));
    }

    [Fact]
    public void Search_NameOrNumber_SeveralSets_NumberMatchesStaySetBySet()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        game.Setup(s => s.SearchCards("cn:\"19\" set=msc", It.IsAny<int>())).Returns([
            new CardMatch { Name = "Ant", SetCode = "msc", CollectorNumber = "19", GameSpecificId = "c19" },
        ]);
        game.Setup(s => s.SearchCards("cn:\"19\" set=msh", It.IsAny<int>())).Returns([
            new CardMatch { Name = "Aardvark", SetCode = "msh", CollectorNumber = "19", GameSpecificId = "h19" },
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var result = CreateController().Search("Mtg", "19", set: ["msc", "msh"], nameOrNumber: true);
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(["c19", "h19"], list.Select(x => x.GameCardId));
    }

    [Fact]
    public void Search_TypedSet_OverridesTheChosenSets_NumberSearchIncluded()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        game.Setup(s => s.SearchCards("cn:\"19\" set:ecl", It.IsAny<int>())).Returns([
            new CardMatch { Name = "Keep Out", SetCode = "ecl", CollectorNumber = "19", GameSpecificId = "k" },
        ]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var result = CreateController().Search("Mtg", "0019", set: ["msc", "msh"], nameOrNumber: true, setQuery: "ecl");
        var list = Assert.IsAssignableFrom<IReadOnlyList<ScanSearchResultDto>>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("k", Assert.Single(list).GameCardId);
        // The chosen sets aren't searched at all.
        game.Verify(s => s.SearchCards("0019 set:ecl", 500), Times.Once);
        game.Verify(s => s.SearchCards(It.Is<string>(q => q.Contains("msc") || q.Contains("msh")), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void Search_TypedSetName_IsQuoted()
    {
        var game = new Mock<ICardGameService>();
        game.Setup(s => s.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns([]);
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        CreateController().Search("Mtg", "bolt", setQuery: "Time Spiral");

        game.Verify(s => s.SearchCards("bolt set:\"Time Spiral\"", 500), Times.Once);
    }

    [Fact]
    public void Commit_NoLocation_Returns400()
    {
        var req = new ScanCommitRequest { ContainerId = 0, Items = [new ScanCommitItem { Game = "Mtg", GameCardId = "x" }] };
        Assert.IsType<BadRequestObjectResult>(CreateController().Commit(req).Result);
    }

    [Fact]
    public void Commit_NoItems_Returns400()
    {
        var req = new ScanCommitRequest { ContainerId = 1, Items = [] };
        Assert.IsType<BadRequestObjectResult>(CreateController().Commit(req).Result);
    }

    [Fact]
    public void Commit_UnknownGameInItem_Returns400()
    {
        var loc = _containers.Create("Box", ContainerType.Box).Id;
        var req = new ScanCommitRequest { ContainerId = loc, Items = [new ScanCommitItem { Game = "Nope", GameCardId = "x" }] };
        Assert.IsType<BadRequestObjectResult>(CreateController().Commit(req).Result);
    }

    [Fact]
    public void Commit_WritesLotsToLocation()
    {
        var loc = _containers.Create("Box", ContainerType.Box).Id;
        var req = new ScanCommitRequest
        {
            ContainerId = loc,
            Items = [
                new ScanCommitItem { Game = "Mtg", GameCardId = "id-1", Name = "Bolt", SetCode = "lea",
                    SetName = "Alpha", CollectorNumber = "161", Rarity = "common", Condition = "NM", Quantity = 2 },
                new ScanCommitItem { Game = "Pokemon", GameCardId = "id-2", Name = "Pikachu", SetCode = "base",
                    SetName = "Base", CollectorNumber = "58", Rarity = "common", IsFoil = true },
            ],
        };

        var ok = Assert.IsType<OkObjectResult>(CreateController().Commit(req).Result);
        var result = Assert.IsType<ScanCommitResultDto>(ok.Value);
        Assert.Equal(2, result.Imported);

        using var ctx = new OmniCardDbContext(_opts);
        var lots = ctx.Lots.Where(l => l.LocationId == loc).ToList();
        Assert.Equal(2, lots.Count);
        Assert.Contains(lots, l => l.Quantity == 2);
        // The created lot ids come back in input order (the Add card dialog's undo deletes by them).
        Assert.NotNull(result.LotIds);
        Assert.Equal(2, ctx.Lots.Single(l => l.Id == result.LotIds[0]).Quantity);
        Assert.Equal(1, ctx.Lots.Single(l => l.Id == result.LotIds[1]).Quantity);
    }

    [Fact]
    public void Commit_RecordsCorrection_ForItemsWithScanHash()
    {
        var loc = _containers.Create("Box", ContainerType.Box).Id;
        var game = new Mock<ICardGameService>();
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var req = new ScanCommitRequest
        {
            ContainerId = loc,
            Items = [
                new ScanCommitItem { Game = "Mtg", GameCardId = "id-1", Name = "Bolt", SetCode = "lea",
                    SetName = "Alpha", CollectorNumber = "161", Rarity = "common", Condition = "NM",
                    ScanHash = "123" },
            ],
        };

        Assert.IsType<OkObjectResult>(CreateController().Commit(req).Result);
        // The confirmed identity is taught to the matcher so the same card auto-matches next time.
        game.Verify(g => g.RecordCorrection(123UL, "id-1", null), Times.Once);
    }

    [Fact]
    public void Commit_DoesNotRecordCorrection_WhenNoScanHash()
    {
        var loc = _containers.Create("Box", ContainerType.Box).Id;
        var game = new Mock<ICardGameService>();
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var req = new ScanCommitRequest
        {
            ContainerId = loc,
            Items = [
                new ScanCommitItem { Game = "Mtg", GameCardId = "id-1", Name = "Bolt", SetCode = "lea",
                    SetName = "Alpha", CollectorNumber = "161", Rarity = "common", Condition = "NM" },
            ],
        };

        Assert.IsType<OkObjectResult>(CreateController().Commit(req).Result);
        game.Verify(g => g.RecordCorrection(It.IsAny<ulong>(), It.IsAny<string>(), It.IsAny<ulong?>()), Times.Never);
    }

    private static ScanCommitItem BoltItem(int quantity = 1) => new()
    {
        Game = "Mtg", GameCardId = "id-1", Name = "Lightning Bolt", SetCode = "2x2", SetName = "Double Masters 2022",
        CollectorNumber = "117", Rarity = "uncommon", Condition = "LP", Quantity = quantity, Tags = ["video"],
    };

    private void SetupBoltPrice(decimal price)
    {
        var game = new Mock<ICardGameService>();
        game.Setup(g => g.GetCurrentPrices(It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
            .Returns(new Dictionary<string, decimal> { ["id-1"] = price });
        _cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);
    }

    [Fact]
    public void Export_Ticker_UsesLiveMarketPrice()
    {
        SetupBoltPrice(2.50m);
        var req = new ScanExportRequest { Formats = ["ticker"], Items = [BoltItem()] };

        var file = Assert.IsType<FileContentResult>(CreateController().Export(req));
        Assert.Contains("Lightning Bolt,2.50", System.Text.Encoding.UTF8.GetString(file.FileContents));
    }

    [Fact]
    public void Export_NoItems_Returns400()
    {
        var req = new ScanExportRequest { Formats = ["moxfield"], Items = [] };
        Assert.IsType<BadRequestObjectResult>(CreateController().Export(req));
    }

    [Fact]
    public void Export_UnknownGameInItem_Returns400()
    {
        var req = new ScanExportRequest { Formats = ["moxfield"], Items = [new ScanCommitItem { Game = "Nope", GameCardId = "x" }] };
        Assert.IsType<BadRequestObjectResult>(CreateController().Export(req));
    }

    [Fact]
    public void Export_SingleFormat_ReturnsCsv_OneRowPerCopy_AndWritesNothing()
    {
        SetupBoltPrice(2.50m);
        var req = new ScanExportRequest { Formats = ["moxfield"], Items = [BoltItem(quantity: 3)], FileName = "scan-2026-10-06-1432" };

        var file = Assert.IsType<FileContentResult>(CreateController().Export(req));
        Assert.Equal("text/csv", file.ContentType);
        Assert.Equal("scan-2026-10-06-1432-moxfield.csv", file.FileDownloadName);

        var lines = System.Text.Encoding.UTF8.GetString(file.FileContents)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(4, lines.Length); // header + 3 copies
        Assert.All(lines.Skip(1), l => Assert.StartsWith("1,Lightning Bolt,2X2,117", l));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Empty(ctx.Lots); // export never touches the collection
    }

    [Fact]
    public void Export_SeveralFormats_ReturnsZipWithOneEntryPerFormat()
    {
        SetupBoltPrice(2.50m);
        var req = new ScanExportRequest
        {
            Formats = ["moxfield", "text", "ticker", "moxfield"], Items = [BoltItem()], FileName = "audit-Red Binder",
        };

        var file = Assert.IsType<FileContentResult>(CreateController().Export(req));
        Assert.Equal("application/zip", file.ContentType);
        Assert.Equal("audit-Red Binder.zip", file.FileDownloadName);

        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(file.FileContents));
        Assert.Equal(
            ["audit-Red Binder-moxfield.csv", "audit-Red Binder-text.txt", "audit-Red Binder-ticker.csv"],
            zip.Entries.Select(e => e.FullName).Order().ToArray());
    }

    [Theory]
    [InlineData("scan-2026", "scan-2026")]
    [InlineData("../../etc/passwd", "etc-passwd")]
    [InlineData("audit-Box:1", "audit-Box-1")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void SafeFileName_StripsPathAndInvalidCharacters(string? input, string? expected)
        => Assert.Equal(expected, CardScanController.SafeFileName(input));

    private sealed class MockFactory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }

    private sealed class StubDataPath : IDataPathService
    {
        public string DataDirectory => Path.GetTempPath();
        public string ScansDirectory => Path.GetTempPath();
        public string TempScansDirectory => Path.GetTempPath();
        public string SymbolsCacheDirectory => Path.GetTempPath();
        public string LogsDirectory => Path.GetTempPath();
        public string TradesDirectory => Path.GetTempPath();
        public string? PendingDataDirectory => null;
        public bool IsMigrationPending => false;
        public void SetPendingDataDirectory(string path) { }
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}
