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
/// Local-only, end to end: fi-8170 scans of Gundam Card Game cards ("0001.jpg" …) through the scan normalizer and
/// <see cref="WebScanMatchingService"/> against the real Gundam catalog, as the app runs a watched-folder batch. Set
/// <c>OMNICARD_GUNDAM_E2E_SCANS</c> to the scan folder and <c>OMNICARD_GUNDAM_E2E_CATALOG</c> to a SQLite file: when
/// it doesn't exist yet it is built from TCGCSV (catalog download + image hashes), else reused (no hash corrections,
/// so earlier hand fixes can't help). Without both the test does nothing.
/// <para>PaperStream padded every one of these scans with 30–100 px of flat white down the left (see
/// <see cref="ScanFill"/>); as scanned, the image alone matched 9 of the 70 cards the reviewer named.</para>
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class GundamEndToEndTests(ITestOutputHelper output)
{
    private static byte[] Normalized(string file) =>
        ScanNormalizer.Normalize(File.ReadAllBytes(file), CardGame.Gundam, ScannerCalibration.Reference).Image;

    /// <summary>Every scan matches the card it shows (TestData/GundamCode/truth.tsv: scans of the user's
    /// Gundam_Bulk_01 batch of 2026-12-20 by printed number).</summary>
    [Fact]
    public async Task SampleScans_MatchTheirCard()
    {
        if (await SetupAsync() is not var (scans, svc, hasher, _)) return;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);
        var truth = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", "GundamCode", "truth.tsv"))
            .Where(l => !l.StartsWith('#')).Select(l => l.Split('\t'))
            .Where(p => File.Exists(Path.Combine(scans, p[0] + ".jpg")))
            .ToList();

        var results = await ParallelImages.MapAsync(truth, async t =>
        {
            var dto = await matcher.MatchAsync(Normalized(Path.Combine(scans, t[0] + ".jpg")), CardGame.Gundam, isFoil: false);
            return (ok: dto.CollectorNumber == t[1], Line: $"{t[0]} want {t[1]} {t[2]} got {dto.CollectorNumber} {dto.Name} ({dto.Confidence:F0})");
        });

        foreach (var r in results.Where(r => !r.ok)) output.WriteLine("MISS " + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    /// <summary>Every scan's match and number reads, one line each, for a look by hand
    /// (<c>OMNICARD_GUNDAM_E2E_OUT</c> writes them to a file too).</summary>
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
        if (Environment.GetEnvironmentVariable("OMNICARD_GUNDAM_E2E_LIMIT") is { Length: > 0 } limit)
            files = files.Take(int.Parse(limit)).ToList();
        var results = await ParallelImages.MapAsync(files, async f =>
        {
            var image = Normalized(f);
            var dto = await matcher.MatchAsync(image, CardGame.Gundam, isFoil: false);
            var (numbers, _) = ocr.ReadGundamNumbersWithReads(image);
            var distance = ulong.TryParse(dto.ScanHash, out var scanHash) && int.TryParse(dto.GameCardId, out var id)
                           && hashes.TryGetValue(id, out var art)
                ? PerceptualHashService.HammingDistance(scanHash, art) : -1;
            return $"{Path.GetFileNameWithoutExtension(f)}\t{dto.SetCode}\t{dto.CollectorNumber}\t{dto.Name}\t{dto.Confidence:F0}\t{dto.GameCardId}\t{distance}\t{string.Join(",", numbers.Take(4))}";
        });
        foreach (var r in results) output.WriteLine(r);
        if (Environment.GetEnvironmentVariable("OMNICARD_GUNDAM_E2E_OUT") is { Length: > 0 } outFile)
            File.WriteAllLines(outFile, results);
    }

    private static async Task<(string Scans, GundamService Service, PerceptualHashService Hasher, IDbContextFactory<GundamDbContext> Factory)?> SetupAsync()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_GUNDAM_E2E_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_GUNDAM_E2E_CATALOG") is not { Length: > 0 } catalog) return null;

        var dataDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(catalog))!, "gundam-e2e-data");
        Directory.CreateDirectory(dataDir);
        var factory = new GundamE2eFactory(new DbContextOptionsBuilder<GundamDbContext>()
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
        var svc = new GundamService(new GundamE2eHttp(), factory, hasher, dataPath.Object, NullLogger<GundamService>.Instance);
        using (var ctx = factory.CreateDbContext())
            if (!ctx.Cards.Any()) await svc.DownloadBulkDataAsync();
        using (var ctx = factory.CreateDbContext())
            if (ctx.Cards.Any(c => c.ImageUrl != null && c.ImageHash == null))
                await svc.ComputeImageHashesAsync();
        return (scans, svc, hasher, factory);
    }
}

file class GundamE2eFactory(DbContextOptions<GundamDbContext> options) : IDbContextFactory<GundamDbContext>
{
    public GundamDbContext CreateDbContext() => new(options);
}

file class GundamE2eHttp : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMinutes(2) };
}
