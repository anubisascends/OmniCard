using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;

namespace OmniCard.Tests.Services.Games;

public class PokemonServiceTests
{
    [Fact]
    public void Game_And_Category_AreCorrect()
    {
        var svc = Create();
        Assert.Equal(CardGame.Pokemon, svc.Game);
    }

    [Fact]
    public void SubtypePrices_PrefersHolofoil_OverReverseHolofoil_ForFoil()
    {
        var rows = new List<TcgCsvPrice>
        {
            new() { ProductId = 1, SubTypeName = "Normal", MarketPrice = 1.00m },
            new() { ProductId = 1, SubTypeName = "Holofoil", MarketPrice = 5.00m },
            new() { ProductId = 1, SubTypeName = "Reverse Holofoil", MarketPrice = 3.00m },
        };
        var (normal, foil) = PokemonService.MapSubtypePricesForTest(rows);
        Assert.Equal(1.00m, normal);
        Assert.Equal(5.00m, foil);   // Holofoil preferred over Reverse Holofoil
    }

    [Fact]
    public void SubtypePrices_FallsBackToReverseHolofoil_WhenNoHolofoil()
    {
        var rows = new List<TcgCsvPrice>
        {
            new() { ProductId = 1, SubTypeName = "Normal", MarketPrice = 1.00m },
            new() { ProductId = 1, SubTypeName = "Reverse Holofoil", MarketPrice = 3.00m },
        };
        var (normal, foil) = PokemonService.MapSubtypePricesForTest(rows);
        Assert.Equal(1.00m, normal);
        Assert.Equal(3.00m, foil);
    }

    // The code line ("[POR EN] 057/088") resolves through PokemonService.FindOcrNumberCandidates: the number and
    // total within the read set, a set code one letter off snapping to the catalog's, a lost thin letter ("CR"),
    // a misread total, and a lone number only ever naming a row printed without a total.
    private static readonly TcgCsvCard[] CodeLineRows =
    [
        Row(1, "POR", "Doublade", "057/088"),
        Row(2, "POR", "Skorupi", "051/088"),
        Row(3, "POR", "Snivy", "004/088"),
        Row(4, "CRI", "Froakie", "020/086"),
        Row(5, "CRZ", "Pikachu", "020/159"),
        Row(6, "PR", "Promo", "20"),
        Row(7, "SCR", "Eldegoss", "011/142"),
        Row(8, "SCR", "Kofu", "017/142"),
        Row(9, "MEE", "Basic Grass Energy", "001"),
        Row(10, "SV", "Shiny Vault", "SV20"),
    ];

    private static TcgCsvCard Row(int id, string set, string name, string number) => new()
    {
        ProductId = id, Game = CardGame.Pokemon, SetCode = set, SetName = set, Name = name, CollectorNumber = number,
    };

    private static OcrMatchResult Read(string number, string? set, params string[] alternates) => new()
    {
        CollectorNumber = number, CollectorNumberConfidence = 0.9, SetCode = set, CollectorTexts = alternates,
    };

    [Theory]
    [InlineData("57/88", "POR", 1)]
    [InlineData("57/88", "PDR", 1)]     // a set code one letter off
    [InlineData("57/86", "POR", 1)]     // the total misread by a digit
    [InlineData("20/86", "CR", 4)]      // "CRI" with the thin "I" lost: the total tells it from CRZ
    [InlineData("20/159", "CR", 5)]
    [InlineData("20/86", "SCR", 4)]     // the wrong set read: the whole number + total still names it
    [InlineData("11/142", "SCR", 7)]
    [InlineData("1", "MEE", 9)]         // an energy's lone number
    public void CodeLine_NamesThePrinting(string number, string set, int expectedId)
    {
        var svc = Create(CodeLineRows);

        var match = svc.FindClosestMatch(0UL, ocrResult: Read(number, set));

        Assert.Equal(expectedId.ToString(), match?.GameSpecificId);
        Assert.Equal("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    [Fact]
    public void CodeLine_AlternatesRideAlong()
    {
        // "011" read as "017" by most passes: both are offered and the image picks.
        const ulong eldegossArt = 0x00FF00FF00FF00FFUL;
        var eldegoss = Row(7, "SCR", "Eldegoss", "011/142");
        eldegoss.ImageHash = eldegossArt;
        var kofu = Row(8, "SCR", "Kofu", "017/142");
        kofu.ImageHash = ~eldegossArt;
        var svc = Create(eldegoss, kofu);

        var match = svc.FindClosestMatch(eldegossArt ^ 0b101UL, ocrResult: Read("17/142", "SCR", "11/142"));

        Assert.Equal("7", match?.GameSpecificId);
    }

    [Theory]
    [InlineData("4", "POR")]       // a lost total: "4" alone must not name 004/088
    [InlineData("20", "SV")]       // a two-letter read never names a two-letter set
    [InlineData("20", "QQ")]       // a lone number with a set code that names no set
    public void CodeLine_DoesNotGuess(string number, string set)
    {
        var svc = Create(CodeLineRows);

        svc.FindClosestMatch(0UL, ocrResult: Read(number, set));

        Assert.NotEqual("OcrCollectorNumber", svc.LastMatchDiagnostics?.DecisionPhase);
    }

    private static PokemonService Create(params TcgCsvCard[] rows)
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<PokemonDbContext>().UseSqlite(conn).Options;
        var factory = new PkFactory(options);
        using (var ctx = factory.CreateDbContext())
        {
            ctx.Database.EnsureCreated();
            ctx.MarkMigrationComplete();
            ctx.Cards.AddRange(rows);
            ctx.SaveChanges();
        }
        var dp = new Moq.Mock<IDataPathService>();
        dp.Setup(d => d.DataDirectory).Returns(Path.Combine(Path.GetTempPath(), "pk-" + Guid.NewGuid().ToString("N")));
        return new PokemonService(new NoHttp(), factory,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance), dp.Object,
            NullLogger<PokemonService>.Instance);
    }

    private class PkFactory(DbContextOptions<PokemonDbContext> o) : IDbContextFactory<PokemonDbContext>
    { public PokemonDbContext CreateDbContext() => new(o); }
    private class NoHttp : IHttpClientFactory { public HttpClient CreateClient(string name) => new(); }
}
