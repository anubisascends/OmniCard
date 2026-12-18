using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Services.Matching;
using OmniCard.Web.Services;
using Xunit.Abstractions;

namespace OmniCard.Tests.Web;

/// <summary>
/// Local-only, end to end: fi-8170 scans of Flesh and Blood cards ("0001.jpg" …) through
/// <see cref="WebScanMatchingService"/> against the real Flesh and Blood catalog. Set <c>OMNICARD_FAB_E2E_SCANS</c> to
/// the scan folder and <c>OMNICARD_FAB_E2E_CATALOG</c> to a SQLite file: when it doesn't exist yet it is built from
/// TCGCSV (catalog download + image hashes), else reused (no hash corrections, so earlier hand fixes can't help).
/// Without both the test does nothing.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class FleshAndBloodEndToEndTests(ITestOutputHelper output)
{
    /// <summary>Every scan matches the printing it shows (TestData/FleshAndBloodCode/truth.tsv: the user's 1,133
    /// scans of 2026-12-17 by printed number). Image alone got 539 right: 509 more were the right card in another
    /// pitch or printing.</summary>
    [Fact]
    public async Task SampleScans_MatchTheirPrinting()
    {
        if (await SetupAsync() is not var (scans, svc, hasher, _)) return;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);
        var truth = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", "FleshAndBloodCode", "truth.tsv"))
            .Where(l => !l.StartsWith('#')).Select(l => l.Split('\t'))
            .Where(p => File.Exists(Path.Combine(scans, p[0] + ".jpg")))
            .ToList();

        var results = await ParallelImages.MapAsync(truth, async t =>
        {
            var dto = await matcher.MatchAsync(File.ReadAllBytes(Path.Combine(scans, t[0] + ".jpg")), CardGame.FleshAndBlood, isFoil: false);
            return (ok: dto.CollectorNumber == t[1], Line: $"{t[0]} want {t[1]} {t[2]} got {dto.CollectorNumber} {dto.Name} ({dto.Confidence:F0})");
        });

        foreach (var r in results.Where(r => !r.ok)) output.WriteLine("MISS " + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    /// <summary>Every scan's match, one line each, for a look by hand.</summary>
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
        if (Environment.GetEnvironmentVariable("OMNICARD_FAB_E2E_LIMIT") is { Length: > 0 } limit)
            files = files.Take(int.Parse(limit)).ToList();
        var results = await ParallelImages.MapAsync(files, async f =>
        {
            var dto = await matcher.MatchAsync(File.ReadAllBytes(f), CardGame.FleshAndBlood, isFoil: false);
            var distance = ulong.TryParse(dto.ScanHash, out var scanHash) && int.TryParse(dto.GameCardId, out var id)
                           && hashes.TryGetValue(id, out var art)
                ? PerceptualHashService.HammingDistance(scanHash, art) : -1;
            return $"{Path.GetFileNameWithoutExtension(f)}\t{dto.SetCode}\t{dto.CollectorNumber}\t{dto.Name}\t{dto.Confidence:F0}\t{dto.GameCardId}\t{distance}";
        });
        foreach (var r in results) output.WriteLine(r);
        if (Environment.GetEnvironmentVariable("OMNICARD_FAB_E2E_OUT") is { Length: > 0 } outFile)
            File.WriteAllLines(outFile, results);
    }

    /// <summary>The code-line reads of every scan (no catalog needed), for tuning the reader.</summary>
    [Fact]
    public async Task SampleScans_CodeLineReads()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_FAB_E2E_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_FAB_E2E_READS") is not { Length: > 0 } outFile) return;
        var hasher = new PerceptualHashService(NullLogger<PerceptualHashService>.Instance);
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var files = Directory.GetFiles(scans, "*.jpg").OrderBy(f => f).ToList();
        var lines = await ParallelImages.MapAsync(files, f =>
        {
            var (code, reads) = ocr.ReadFleshAndBloodCodeWithReads(File.ReadAllBytes(f));
            return Task.FromResult($"{Path.GetFileNameWithoutExtension(f)}\t{string.Join(",", code.Numbers)}\t{code.Language}\t{string.Join(" || ", reads)}");
        });
        File.WriteAllLines(outFile, lines);
        output.WriteLine($"{lines.Count(l => l.Split('\t')[1].Length > 0)}/{lines.Length} read");
    }

    private static async Task<(string Scans, FleshAndBloodService Service, PerceptualHashService Hasher, IDbContextFactory<FleshAndBloodDbContext> Factory)?> SetupAsync()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_FAB_E2E_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_FAB_E2E_CATALOG") is not { Length: > 0 } catalog) return null;

        var dataDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(catalog))!, "fab-e2e-data");
        Directory.CreateDirectory(dataDir);
        var factory = new FabE2eFactory(new DbContextOptionsBuilder<FleshAndBloodDbContext>()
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
        var svc = new FleshAndBloodService(new FabE2eHttp(), factory, hasher, dataPath.Object, NullLogger<FleshAndBloodService>.Instance);
        using (var ctx = factory.CreateDbContext())
            if (!ctx.Cards.Any()) await svc.DownloadBulkDataAsync();
        using (var ctx = factory.CreateDbContext())
            if (ctx.Cards.Any(c => c.ImageUrl != null && c.ImageHash == null))
                await svc.ComputeImageHashesAsync();
        return (scans, svc, hasher, factory);
    }
}

file class FabE2eFactory(DbContextOptions<FleshAndBloodDbContext> options) : IDbContextFactory<FleshAndBloodDbContext>
{
    public FleshAndBloodDbContext CreateDbContext() => new(options);
}

file class FabE2eHttp : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMinutes(2) };
}
