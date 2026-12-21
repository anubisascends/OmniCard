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
/// Local-only, end to end: fi-8170 scans of Digimon Card Game cards ("0001.jpg" …) through the scan normalizer and
/// <see cref="WebScanMatchingService"/> against the real Digimon catalog, as the app runs a watched-folder batch. Set
/// <c>OMNICARD_DIGIMON_E2E_SCANS</c> to the scan folder and <c>OMNICARD_DIGIMON_E2E_CATALOG</c> to a SQLite file: when
/// it doesn't exist yet it is built from TCGCSV (catalog download + image hashes), else reused (no hash corrections,
/// so earlier hand fixes can't help). Without both the test does nothing.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class DigimonEndToEndTests(ITestOutputHelper output)
{
    private static byte[] Normalized(string file) =>
        ScanNormalizer.Normalize(File.ReadAllBytes(file), CardGame.Digimon, ScannerCalibration.Reference).Image;

    /// <summary>Every scan matches the card it shows (TestData/DigimonCode/truth.tsv: the user's Digimon_DeckBox
    /// batch of 2026-12-20 by printed number and name).</summary>
    [Fact]
    public async Task SampleScans_MatchTheirCard()
    {
        if (await SetupAsync() is not var (scans, svc, hasher, _)) return;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);
        var truth = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", "DigimonCode", "truth.tsv"))
            .Where(l => !l.StartsWith('#')).Select(l => l.Split('\t'))
            .Where(p => File.Exists(Path.Combine(scans, p[0] + ".jpg")))
            .ToList();

        var results = await ParallelImages.MapAsync(truth, async t =>
        {
            var dto = await matcher.MatchAsync(Normalized(Path.Combine(scans, t[0] + ".jpg")), CardGame.Digimon, isFoil: false);
            var ok = dto.CollectorNumber == t[1] && dto.Name is { } name && name.StartsWith(t[2], StringComparison.Ordinal);
            return (ok, Line: $"{t[0]} want {t[1]} {t[2]} got {dto.CollectorNumber} {dto.Name} ({dto.Confidence:F0})");
        });

        foreach (var r in results.Where(r => !r.ok)) output.WriteLine("MISS " + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    /// <summary>Every scan's match, its art distance and number reads, one line each, for a look by hand
    /// (<c>OMNICARD_DIGIMON_E2E_OUT</c> writes them to a file too).</summary>
    [Fact]
    public async Task SampleScans_Report()
    {
        if (await SetupAsync() is not var (scans, svc, hasher, factory)) return;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);

        Dictionary<int, ulong> hashes;
        using (var ctx = factory.CreateDbContext())
            hashes = ctx.Cards.Where(c => c.ImageHash != null).Select(c => new { c.ProductId, c.ImageHash })
                .AsEnumerable().ToDictionary(c => c.ProductId, c => c.ImageHash!.Value);
        var files = Directory.GetFiles(scans, "*.jpg").OrderBy(f => f).ToList();
        var results = await ParallelImages.MapAsync(files, async f =>
        {
            var image = Normalized(f);
            var dto = await matcher.MatchAsync(image, CardGame.Digimon, isFoil: false);
            var (numbers, _) = ocr.ReadDigimonNumbersWithReads(image);
            var distance = ulong.TryParse(dto.ScanHash, out var scanHash) && int.TryParse(dto.GameCardId, out var id)
                           && hashes.TryGetValue(id, out var art)
                ? PerceptualHashService.HammingDistance(scanHash, art) : -1;
            return $"{Path.GetFileNameWithoutExtension(f)}\t{dto.SetCode}\t{dto.CollectorNumber}\t{dto.Name}\t{dto.Confidence:F0}\t{dto.GameCardId}\t{distance}\t{string.Join(",", numbers.Take(4))}";
        });
        foreach (var r in results) output.WriteLine(r);
        if (Environment.GetEnvironmentVariable("OMNICARD_DIGIMON_E2E_OUT") is { Length: > 0 } outFile)
            File.WriteAllLines(outFile, results);
    }

    private static async Task<(string Scans, DigimonService Service, PerceptualHashService Hasher, IDbContextFactory<DigimonDbContext> Factory)?> SetupAsync()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_DIGIMON_E2E_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_DIGIMON_E2E_CATALOG") is not { Length: > 0 } catalog) return null;

        var dataDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(catalog))!, "digimon-e2e-data");
        Directory.CreateDirectory(dataDir);
        var factory = new DigimonE2eFactory(new DbContextOptionsBuilder<DigimonDbContext>()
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
        var svc = new DigimonService(new DigimonE2eHttp(), factory, hasher, dataPath.Object, NullLogger<DigimonService>.Instance);
        using (var ctx = factory.CreateDbContext())
            if (!ctx.Cards.Any()) await svc.DownloadBulkDataAsync();
        using (var ctx = factory.CreateDbContext())
            if (ctx.Cards.Any(c => c.ImageUrl != null && c.ImageHash == null))
                await svc.ComputeImageHashesAsync();
        return (scans, svc, hasher, factory);
    }
}

file class DigimonE2eFactory(DbContextOptions<DigimonDbContext> options) : IDbContextFactory<DigimonDbContext>
{
    public DigimonDbContext CreateDbContext() => new(options);
}

file class DigimonE2eHttp : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMinutes(2) };
}
