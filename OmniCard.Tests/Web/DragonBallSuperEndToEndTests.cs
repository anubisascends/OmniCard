using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Services.Matching;
using OmniCard.Web.Services;
using Xunit.Abstractions;

namespace OmniCard.Tests.Web;

/// <summary>
/// Local-only, end to end: fi-8170 scans of Dragon Ball Super CCG cards (a diagnostics zip's
/// "scans" folder: "0001-104789.jpg" …) through the scan normalizer and
/// <see cref="WebScanMatchingService"/> against the real catalog, as the app runs a watched-folder batch. Set
/// <c>OMNICARD_DBS_E2E_SCANS</c> to the scan folder and <c>OMNICARD_DBS_E2E_CATALOG</c> to a SQLite file: when
/// it doesn't exist yet it is built from TCGCSV (catalog download + image hashes), else reused (no hash corrections,
/// so earlier hand fixes can't help). Without both the test does nothing.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class DragonBallSuperEndToEndTests(ITestOutputHelper output)
{
    private static byte[] Normalized(string file) =>
        ScanNormalizer.Normalize(File.ReadAllBytes(file), CardGame.DragonBallSuper, ScannerCalibration.Reference).Image;

    /// <summary>Every scan matches the card it shows (TestData/DragonBallSuperCode/truth.tsv: the user's 1,024-card
    /// batch of 2026-12-24 by printed number and name).</summary>
    [Fact]
    public async Task SampleScans_MatchTheirCard()
    {
        if (await SetupAsync() is not var (scans, svc, hasher, _)) return;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);
        var truth = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", "DragonBallSuperCode", "truth.tsv"))
            .Where(l => !l.StartsWith('#')).Select(l => l.Split('\t'))
            .Select(p => (Scan: Directory.GetFiles(scans, p[0] + "*.jpg").FirstOrDefault(), Number: p[1], Name: p[2]))
            .Where(t => t.Scan is not null)
            .ToList();

        var results = await ParallelImages.MapAsync(truth, async t =>
        {
            var dto = await matcher.MatchAsync(Normalized(t.Scan!), CardGame.DragonBallSuper, isFoil: false);
            var ok = dto.CollectorNumber == t.Number && dto.Name == t.Name;
            return (ok, Line: $"{Path.GetFileName(t.Scan)} want {t.Number} {t.Name} got {dto.CollectorNumber} {dto.Name} ({dto.Confidence:F0})");
        });

        foreach (var r in results.Where(r => !r.ok)) output.WriteLine("MISS " + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    private static async Task<(string Scans, DragonBallSuperService Service, PerceptualHashService Hasher, IDbContextFactory<DragonBallSuperDbContext> Factory)?> SetupAsync()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_DBS_E2E_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_DBS_E2E_CATALOG") is not { Length: > 0 } catalog) return null;

        var dataDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(catalog))!, "dbs-e2e-data");
        Directory.CreateDirectory(dataDir);
        var factory = new DragonBallSuperE2eFactory(new DbContextOptionsBuilder<DragonBallSuperDbContext>()
            .UseSqlite($"Data Source={catalog};Pooling=False").Options);
        using (var ctx = factory.CreateDbContext())
        {
            ctx.Database.EnsureCreated();
            ctx.ApplySchemaUpgrades();
            ctx.MarkMigrationComplete();
        }

        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(dataDir);
        var hasher = new PerceptualHashService(NullLogger<PerceptualHashService>.Instance);
        var svc = new DragonBallSuperService(new DragonBallSuperE2eHttp(), factory, hasher, dataPath.Object, NullLogger<DragonBallSuperService>.Instance);
        using (var ctx = factory.CreateDbContext())
            if (!ctx.Cards.Any()) await svc.DownloadBulkDataAsync();
        using (var ctx = factory.CreateDbContext())
            if (ctx.Cards.Any(c => c.ImageUrl != null && c.ImageHash == null))
                await svc.ComputeImageHashesAsync();
        return (scans, svc, hasher, factory);
    }
}

file class DragonBallSuperE2eFactory(DbContextOptions<DragonBallSuperDbContext> options) : IDbContextFactory<DragonBallSuperDbContext>
{
    public DragonBallSuperDbContext CreateDbContext() => new(options);
}

file class DragonBallSuperE2eHttp : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMinutes(2) };
}
