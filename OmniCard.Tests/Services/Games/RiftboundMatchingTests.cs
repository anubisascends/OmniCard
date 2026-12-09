using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Imaging;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;

namespace OmniCard.Tests.Services.Games;

public class RiftboundMatchingTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<RiftboundDbContext> _factory;
    private readonly RiftboundService _svc;

    public RiftboundMatchingTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<RiftboundDbContext>().UseSqlite(_connection).Options;
        _factory = new Factory(options);
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Database.EnsureCreated();
            ctx.MarkMigrationComplete();
            // Two printings of collector 310 (base + alt art) — OCR gives (OGN,310); pHash must disambiguate.
            ctx.Cards.Add(new RiftboundCard
            {
                Id = "base",
                CollectorNumber = 310,
                SetId = "OGN",
                SetName = "Origins",
                Name = "Vex",
                Rarity = "Epic",
                CardType = "Legend",
                ImageHash = 0x0UL,
                AlternateArt = false,
                CardImageUri = "u"
            });
            ctx.Cards.Add(new RiftboundCard
            {
                Id = "alt",
                CollectorNumber = 310,
                SetId = "OGN",
                SetName = "Origins",
                Name = "Vex",
                Rarity = "Epic",
                CardType = "Legend",
                ImageHash = 0xFFFFFFFFFFFFFFFFUL,
                AlternateArt = true,
                CardImageUri = "u"
            });
            // A different card for pure pHash fallback.
            ctx.Cards.Add(new RiftboundCard
            {
                Id = "solo",
                CollectorNumber = 5,
                SetId = "OGN",
                SetName = "Origins",
                Name = "Solo",
                Rarity = "Common",
                CardType = "Unit",
                ImageHash = 0x00FF00FF00FF00FFUL,
                CardImageUri = "u"
            });
            ctx.SaveChanges();
        }
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(Path.GetTempPath());
        _svc = new RiftboundService(new NullFactory(), _factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            dataPath.Object, NullLogger<RiftboundService>.Instance);
    }

    public void Dispose() { _svc.Dispose(); _connection.Dispose(); }

    [Fact]
    public void ParsesOcrCollectorNumber_IgnoringTotal()
    {
        Assert.True(RiftboundService.TryParseOcrCollectorNumber("OGN-310", out var set, out var num));
        Assert.Equal("OGN", set);
        Assert.Equal(310, num);
    }

    [Fact]
    public void Ocr_MultipleCandidates_DisambiguatesByPHash()
    {
        var ocr = new OcrMatchResult { CollectorNumber = "OGN-310", CollectorNumberConfidence = 0.95 };
        // Scan hash all-zero → nearest is the base printing (ImageHash 0x0).
        var match = _svc.FindClosestMatch(0x0UL, ocrResult: ocr);
        Assert.NotNull(match);
        Assert.Equal("base", match!.GameSpecificId);

        // Scan hash all-ones → nearest is the alt art.
        var match2 = _svc.FindClosestMatch(0xFFFFFFFFFFFFFFFFUL, ocrResult: ocr);
        Assert.Equal("alt", match2!.GameSpecificId);
    }

    [Fact]
    public void NoOcr_FallsBackToPHash()
    {
        var match = _svc.FindClosestMatch(0x00FF00FF00FF00FFUL);
        Assert.NotNull(match);
        Assert.Equal("solo", match!.GameSpecificId);
    }

    [Fact]
    public void PHash_BeyondThreshold_ReturnsNull()
    {
        // Far from every stored hash; maxDistance small.
        var match = _svc.FindClosestMatch(0x0123456789ABCDEFUL, maxDistance: 1);
        Assert.Null(match);
    }

    [Fact]
    public void SearchCards_CnTerm_FiltersToExactCollectorNumber()
    {
        // Regression: cn: previously fell through to the default name-LIKE branch and
        // never matched, so decklist set+cn resolution silently failed for Riftbound.
        var results = _svc.SearchCards("cn:5");

        Assert.Single(results);
        Assert.Equal("solo", results[0].GameSpecificId);
    }

    [Fact]
    public void SearchCards_SetAndCnTerms_MirrorsDecklistResolverQuery()
    {
        // Mirrors the exact query DecklistPrintingResolver rung-1 issues: "set:XXX cn:NNN".
        var results = _svc.SearchCards("set:OGN cn:310");

        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.Equal("310", r.CollectorNumber));
    }

    [Fact]
    public void Ocr_ResolvesLandscapeBattlefield_ByPrintedCollectorNumber()
    {
        // A landscape Battlefield printing (fed sideways at scan time, auto-rotated upstream so its
        // collector line reads). Once the "UNL • 208/219" line is OCR'd, Phase 0 resolves the exact
        // printing regardless of the (rotated) pHash — the printed set+number is ground truth.
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.Add(new RiftboundCard
            {
                Id = "battlefield",
                CollectorNumber = 208,
                SetId = "UNL",
                SetName = "Unlocked",
                Name = "Black Flame Altar",
                Rarity = "Rare",
                CardType = "Battlefield",
                Orientation = "landscape",
                ImageHash = 0x0UL,
                CardImageUri = "u",
            });
            ctx.SaveChanges();
        }

        var ocr = new OcrMatchResult { CollectorNumber = "UNL-208", CollectorNumberConfidence = 0.9 };
        var match = _svc.FindClosestMatch(0xABCDUL, ocrResult: ocr);

        Assert.NotNull(match);
        Assert.Equal("battlefield", match!.GameSpecificId);
        Assert.Equal("Black Flame Altar", match.Name);
        Assert.Equal(100, match.Confidence);
    }

    [Fact]
    public void Ocr_SingleCandidate_ReturnsExactMatch()
    {
        var ocr = new OcrMatchResult { CollectorNumber = "OGN-5", CollectorNumberConfidence = 0.95 };
        var match = _svc.FindClosestMatch(0xDEADBEEFUL, ocrResult: ocr);
        Assert.NotNull(match);
        Assert.Equal("solo", match!.GameSpecificId);
        Assert.Equal(100, match.Confidence);
    }

    [Fact]
    public void Ocr_CandidatesWithoutImageHash_FallsBackToFirstCandidate()
    {
        // Phase 0's OCR-collector-number branch queries _readContext fresh on every call
        // (unlike the pHash caches, which are memoized in _hashCache/_edgeHashCache), so a
        // row inserted through a new context sharing the same in-memory Sqlite connection
        // is visible to _svc without reconstructing the service.
        using (var ctx = _factory.CreateDbContext())
        {
            ctx.Cards.Add(new RiftboundCard
            {
                Id = "fallback1",
                CollectorNumber = 99,
                SetId = "OGN",
                SetName = "Origins",
                Name = "Nohash1",
                Rarity = "Common",
                CardType = "Unit",
                ImageHash = null,
                CardImageUri = "u"
            });
            ctx.Cards.Add(new RiftboundCard
            {
                Id = "fallback2",
                CollectorNumber = 99,
                SetId = "OGN",
                SetName = "Origins",
                Name = "Nohash2",
                Rarity = "Common",
                CardType = "Unit",
                ImageHash = null,
                CardImageUri = "u"
            });
            ctx.SaveChanges();
        }

        var ocr = new OcrMatchResult { CollectorNumber = "OGN-99", CollectorNumberConfidence = 0.95 };
        var match = _svc.FindClosestMatch(0x0UL, ocrResult: ocr);

        Assert.NotNull(match);
        Assert.Contains(match!.GameSpecificId, new[] { "fallback1", "fallback2" });
        Assert.Equal(100, match.Confidence);
    }

    private void AddCards(params RiftboundCard[] cards)
    {
        using var ctx = _factory.CreateDbContext();
        foreach (var c in cards)
        {
            c.SetName = c.SetId;
            c.Rarity = "Common";
            c.CardImageUri = "u";
            ctx.Cards.Add(c);
        }
        ctx.SaveChanges();
    }

    [Theory]
    [InlineData("UNL-T03", "UNL", "t03")]
    [InlineData("UNL-T3", "UNL", "t03")]
    public void ParsesOcrTokenNumber(string read, string set, string token)
    {
        Assert.True(RiftboundService.TryParseOcrTokenNumber(read, out var s, out var t));
        Assert.Equal(set, s);
        Assert.Equal(token, t);
        Assert.False(RiftboundService.TryParseOcrTokenNumber("UNL-3", out _, out _));
    }

    [Fact]
    public void Ocr_TokenRead_FindsTheToken_NotTheCardWithItsBareNumber()
    {
        // TCGCSV stores the Brush token battlefield ("UNL • T03", back T04) as UNL 3, the same number as a
        // regular card; the printed "T03" picks the token by its Riftbound id.
        AddCards(
            new RiftboundCard { Id = "unl3", RiftboundId = "unl-003-219", SetId = "UNL", CollectorNumber = 3, Name = "Regular Three", ImageHash = 0 },
            new RiftboundCard { Id = "brush", RiftboundId = "unl-t03-/ t04", SetId = "UNL", CollectorNumber = 3, Name = "Brush // Buff", CardType = "Battlefield", Supertype = "Token" });

        var token = _svc.FindClosestMatch(0, ocrResult: new OcrMatchResult { CollectorNumber = "UNL-T03", CollectorNumberConfidence = 0.95 });
        Assert.Equal("brush", token?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", _svc.LastMatchDiagnostics?.DecisionPhase);

        var regular = _svc.FindClosestMatch(0, ocrResult: new OcrMatchResult { CollectorNumber = "UNL-3", CollectorNumberConfidence = 0.95 });
        Assert.Equal("unl3", regular?.GameSpecificId);
    }

    [Fact]
    public void Ocr_UnknownSetCode_SnapsToTheSetOneLetterOff()
    {
        AddCards(new RiftboundCard { Id = "market", RiftboundId = "rad-158-167", SetId = "RAD", CollectorNumber = 158, Name = "Black Market" });

        var match = _svc.FindClosestMatch(0x1234UL, ocrResult: new OcrMatchResult { CollectorNumber = "RAO-158", CollectorNumberConfidence = 0.9 });

        Assert.Equal("market", match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", _svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public void Ocr_ReadNamingNothing_IsNotReportedAsAnOcrMatch()
    {
        // Noise read off a card held the wrong way round: the lookup falls through to the image, and the
        // diagnostics say so, so the caller doesn't take the image match as the read's answer.
        var match = _svc.FindClosestMatch(0x00FF00FF00FF00FFUL, ocrResult: new OcrMatchResult { CollectorNumber = "ET-41", CollectorNumberConfidence = 0.9 });

        Assert.Equal("solo", match?.GameSpecificId);
        Assert.NotEqual("OcrCollectorNumber", _svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public void LandscapeMatch_SearchesOnlyBattlefields_RankedBySummedDistanceOverTrims()
    {
        // The scan at three trims, each 2 bits off "steady" (in different bits).
        IReadOnlyList<IReadOnlyList<ulong>> scan = [[0xFFFF0003UL, 0xFFFF000CUL, 0xFFFF0030UL]];
        AddCards(
            // A portrait card identical to one trim: never a candidate for a sideways scan.
            new RiftboundCard { Id = "portrait", SetId = "UNL", CollectorNumber = 50, Name = "Unit", ImageHash = 0xFFFF0003UL },
            // Exact at one trim (a chance near-hash), 4 bits off the others: summed 8.
            new RiftboundCard { Id = "chance", SetId = "UNL", CollectorNumber = 210, Name = "Chance", Orientation = "landscape", ImageHash = 0xFFFF0003UL },
            // 2 bits off every trim: summed 6.
            new RiftboundCard { Id = "steady", SetId = "UNL", CollectorNumber = 211, Name = "Steady", Orientation = "landscape", ImageHash = 0xFFFF0000UL });

        var match = _svc.FindClosestLandscapeMatch(scan);

        Assert.Equal("steady", match?.GameSpecificId);
        // Confidence comes from the best trim (2 bits off): (1 - 2/14) * 100.
        Assert.Equal((1 - 2.0 / 14) * 100, match!.Confidence!.Value, 3);
    }

    [Fact]
    public void LandscapeMatch_NothingClose_ReturnsNull()
    {
        AddCards(new RiftboundCard { Id = "bf", SetId = "UNL", CollectorNumber = 210, Name = "Far", Orientation = "landscape", ImageHash = 0UL });

        Assert.Null(_svc.FindClosestLandscapeMatch([[0xFFFFFFFFFFFFFFFFUL]]));
    }

    private class NullFactory : IHttpClientFactory
    { public HttpClient CreateClient(string name) => new(); }
    private class Factory(DbContextOptions<RiftboundDbContext> o) : IDbContextFactory<RiftboundDbContext>
    { public RiftboundDbContext CreateDbContext() => new(o); }
}
