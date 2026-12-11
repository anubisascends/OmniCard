using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OmniCard.CardMatching;
using OmniCard.CardMatching.Games;
using OmniCard.Data;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// <see cref="ScryfallService.FindListReprint"/> / <see cref="ScryfallService.FindListVersionOf"/>: The List
/// (plst) rows are keyed "{ORIGINALSET}-{number}". A read names one only when its row looks like the scan
/// (the List glyph used to garble the collector line into another List card's key); otherwise the nearest
/// plst art does; a learned correction for a different scan never does.
/// </summary>
public class ListReprintResolutionTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<ScryfallDbContext> _factory;

    // Hashes are spread so each card sits far from the others; a "scan" is a card's hash with a few bits flipped.
    private const ulong StirHash = 0x0000_0000_0000_0000, StirArt = 0x0F0F_0F0F_0F0F_0F0F;        // plst AKH-110
    private const ulong CartoucheHash = 0xFFFF_FFFF_0000_0000, CartoucheArt = 0xF0F0_F0F0_F0F0_F0F0; // plst AKH-7
    private const ulong WoodHash = 0x0000_FFFF_FFFF_0000, WoodArt = 0x00FF_00FF_00FF_00FF;           // plst TOR-143

    private static readonly Guid Stir = Guid.Parse("00000000-0000-0000-0000-000000000110");
    private static readonly Guid Cartouche = Guid.Parse("00000000-0000-0000-0000-000000000007");
    private static readonly Guid Wood = Guid.Parse("00000000-0000-0000-0000-000000000143");

    public ListReprintResolutionTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _factory = new Factory(new DbContextOptionsBuilder<ScryfallDbContext>().UseSqlite(_connection).Options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.Cards.AddRange(
            Plst(Stir, "Stir the Sands", "AKH-110", StirHash, StirArt),
            Plst(Cartouche, "Cartouche of Solidarity", "AKH-7", CartoucheHash, CartoucheArt),
            Plst(Wood, "Tainted Wood", "TOR-143", WoodHash, WoodArt));
        ctx.SaveChanges();
    }

    private static Card Plst(Guid id, string name, string number, ulong hash, ulong art) => new()
    {
        Id = id, OracleId = Guid.NewGuid(), Name = name, Lang = "en", Layout = "normal", TypeLine = "Instant",
        SetCode = "plst", SetName = "The List", CollectorNumber = number, Rarity = "uncommon",
        ImageHash = hash, ArtHash = art,
    };

    private static ulong[] ArtNear(ulong art) => [art ^ 0b111, 0, 0];

    [Fact]
    public void Read_WhosePrintingLooksLikeTheScan_NamesTheCard()
    {
        var match = Create().FindListReprint(StirHash ^ 0b1, ArtNear(StirArt), [new MtgPrintedIdentity("AKH", "0110", 3)]);

        Assert.Equal(Stir.ToString(), match?.GameSpecificId);
        Assert.Equal("plst", match?.SetCode);
    }

    [Fact]
    public void Misread_NamingAnotherListCard_IsIgnored_AndTheArtDecides()
    {
        // "110/269" read as "7" (the glyph swallowed the digits): AKH-7 exists but looks nothing like the scan.
        var match = Create().FindListReprint(StirHash ^ 0b1, ArtNear(StirArt), [new MtgPrintedIdentity("AKH", "7", 2)]);

        Assert.Equal(Stir.ToString(), match?.GameSpecificId);
    }

    [Fact]
    public void NoRead_NearestArtWins()
    {
        var match = Create().FindListReprint(WoodHash ^ 0xFF, ArtNear(WoodArt), []);

        Assert.Equal(Wood.ToString(), match?.GameSpecificId);
    }

    [Fact]
    public void NoRead_NoArtNearEnough_IsNull()
    {
        // Far from every plst art (each card's art is 32 bits from this one).
        var match = Create().FindListReprint(0x5555_5555_5555_5555, [0x3333_3333_3333_3333, 0, 0], []);

        Assert.Null(match);
    }

    [Fact]
    public void Read_CheckedAgainstAnyFramingOfTheScan()
    {
        // The chosen framing is far from the row, another framing (edge trim) of the same scan is near it.
        var service = Create();
        var read = new MtgPrintedIdentity("AKH", "110", 2);

        Assert.NotEqual(Stir.ToString(), service.FindListReprint(0x5555_5555_5555_5555, [0x3333_3333_3333_3333, 0, 0], [read])?.GameSpecificId);
        Assert.Equal(Stir.ToString(),
            service.FindListReprint(0x5555_5555_5555_5555, [0x3333_3333_3333_3333, 0, 0], [read], [StirHash ^ 0b11])?.GameSpecificId);
    }

    [Fact]
    public void FuzzyCorrection_ForAnotherListCard_DoesNotWin()
    {
        // A committed scan of Cartouche whose hash is a few bits from this Stir the Sands scan: FindClosestMatch
        // would let it win; the List lookup only honours a correction of this exact scan.
        var service = Create();
        service.RecordCorrection(StirHash ^ 0b1111, Cartouche.ToString());
        service.FindClosestMatch(StirHash); // loads the corrections cache, as the scan pipeline's first pass does

        var match = service.FindListReprint(StirHash ^ 0b1, ArtNear(StirArt), []);

        Assert.Equal(Stir.ToString(), match?.GameSpecificId);
    }

    [Fact]
    public void ExactCorrection_OfThisScan_Wins()
    {
        var service = Create();
        service.RecordCorrection(StirHash ^ 0b1, Cartouche.ToString());
        service.FindClosestMatch(StirHash ^ 0b1);

        Assert.Equal(Cartouche.ToString(), service.FindListReprint(StirHash ^ 0b1, ArtNear(StirArt), [])?.GameSpecificId);
    }

    [Fact]
    public void ListVersionOf_OriginalPrinting_ByKey()
    {
        var original = new CardMatch { Name = "Tainted Wood", SetCode = "tor", CollectorNumber = "143", GameSpecificId = "tor-143", Confidence = 80 };

        var match = Create().FindListVersionOf(original, null);

        Assert.Equal(Wood.ToString(), match?.GameSpecificId);
        Assert.Equal(80, match?.Confidence);
    }

    [Fact]
    public void ListVersionOf_ByName_WhenThePrintingIsntTheOneOnTheList()
    {
        var original = new CardMatch { Name = "Tainted Wood", SetCode = "c20", CollectorNumber = "320", GameSpecificId = "c20-320" };

        Assert.Equal(Wood.ToString(), Create().FindListVersionOf(original, null)?.GameSpecificId);
    }

    [Fact]
    public void ListVersionOf_NotOnTheList_IsNull()
    {
        var original = new CardMatch { Name = "Lightning Bolt", SetCode = "m10", CollectorNumber = "146", GameSpecificId = "m10-146" };

        Assert.Null(Create().FindListVersionOf(original, null));
    }

    private ScryfallService Create() => new(
        new Http(), _factory, new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
        new SetSymbolCache(new Http(), new DataPathService(Path.GetTempPath()), NullLogger<SetSymbolCache>.Instance),
        Options.Create(new ScryfallSettings { Languages = ["en"] }), NullLogger<ScryfallService>.Instance,
        new DataPathService(Path.GetTempPath()));

    public void Dispose() => _connection.Dispose();

    private sealed class Factory(DbContextOptions<ScryfallDbContext> options) : IDbContextFactory<ScryfallDbContext>
    {
        public ScryfallDbContext CreateDbContext() => new(options);
    }

    private sealed class Http : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
