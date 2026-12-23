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
/// Local-only, end to end: fi-8170 scans of Disney Lorcana cards through the scan normalizer and
/// <see cref="WebScanMatchingService"/> against the real Lorcana catalog, as the app runs a watched-folder batch. Set
/// <c>OMNICARD_LORCANA_E2E_SCANS</c> to a folder of scans and <c>OMNICARD_LORCANA_E2E_CATALOG</c> to a SQLite file: when
/// it doesn't exist yet it is built from TCGCSV (catalog download + image hashes), else reused (no hash corrections, so
/// earlier hand fixes can't help). Without both the test does nothing. The truth is a <c>truth.tsv</c> beside the scans
/// (file name without extension, set code, number, name — tab separated), else <c>TestData/LorcanaCode/truth.tsv</c>:
/// the 88 cards the user's batches 2171 (LOR-001, files <c>a{sequence}</c>) and 2172 (LOR-002, <c>b{sequence}</c>) of
/// 2026-12-23 missed — mostly Locations fed sideways, a few upside down, a few misread digits — by what each card
/// prints (five of the batches' corrections named the wrong printing of a reprint). <c>OMNICARD_LORCANA_E2E_OUT</c>
/// writes every line (read, art distances at each turn, time) to a file.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class LorcanaEndToEndTests(ITestOutputHelper output)
{
    private static byte[] Normalized(string file) =>
        ScanNormalizer.Normalize(File.ReadAllBytes(file), CardGame.Lorcana, ScannerCalibration.Reference).Image;

    /// <summary>Every scan matches the card its truth line names (set code + number).</summary>
    [Fact]
    public async Task SampleScans_MatchTheirCard()
    {
        if (await SetupAsync() is not var (scans, svc, hasher, factory)) return;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);
        var truthFile = Path.Combine(scans, "truth.tsv");
        if (!File.Exists(truthFile)) truthFile = Path.Combine(AppContext.BaseDirectory, "TestData", "LorcanaCode", "truth.tsv");
        var truth = File.ReadAllLines(truthFile)
            .Where(l => l.Length > 0 && !l.StartsWith('#')).Select(l => l.Split('\t'))
            .Where(p => ScanFile(scans, p[0]) is not null)
            .ToList();

        Dictionary<(string Set, string Number), ulong> artByCard;
        using (var ctx = factory.CreateDbContext())
            artByCard = ctx.Cards.Where(c => c.ImageHash != null)
                .Select(c => new { c.SetCode, c.CollectorNumber, c.Name, c.ImageHash }).AsEnumerable()
                .Where(c => !LorcanaService.IsOversized(c.Name))
                .GroupBy(c => (c.SetCode, c.CollectorNumber)).ToDictionary(g => g.Key, g => g.First().ImageHash!.Value);

        var results = await ParallelImages.MapAsync(truth, async t =>
        {
            var image = Normalized(ScanFile(scans, t[0])!);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var dto = await matcher.MatchAsync(image, CardGame.Lorcana, isFoil: false);
            var ms = clock.ElapsedMilliseconds;
            var ok = dto.SetCode == t[1] && dto.CollectorNumber == t[2];
            var (code, reads) = ocr.ReadLorcanaCodeWithReads(image);
            // 0°: the hash the matcher settled on (it may be a border-trimmed one); the turns are of the whole scan.
            var turned = ((int[])[0, 90, 180, 270]).Select(r => r == 0 && ulong.TryParse(dto.ScanHash, out var used) ? used
                : hasher.ComputeHash(new MemoryStream(r == 0 ? image : Rotate(image, r)))).ToArray();
            string Distances(string set, string? number) => number is not null && artByCard.TryGetValue((set, number), out var art)
                ? string.Join("/", turned.Select(h => PerceptualHashService.HammingDistance(h, art)))
                : "-";
            var alternates = string.Join(",", code.Alternates.Select(a => $"{a.Number}@{a.SetCode}={Distances(a.SetCode ?? "", a.Number)}"));
            return (ok, Line: $"{t[0]} want {t[1]} {t[2]} {t[3]} got {dto.SetCode} {dto.CollectorNumber} {dto.Name} ({dto.Confidence:F0}) {ms}ms " +
                              $"truth-art 0/90/180/270={Distances(t[1], t[2])} got-art={Distances(dto.SetCode ?? "", dto.CollectorNumber)} " +
                              $"read={code.Number}@{code.SetCode}={Distances(code.SetCode ?? "", code.Number)} alt={alternates} [{string.Join(" | ", reads)}]");
        });

        foreach (var r in results) output.WriteLine((r.ok ? "ok   " : "MISS ") + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched");
        if (Environment.GetEnvironmentVariable("OMNICARD_LORCANA_E2E_OUT") is { Length: > 0 } outFile)
            File.WriteAllLines(outFile, results.Select(r => (r.ok ? "ok   " : "MISS ") + r.Line));
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    private static string? ScanFile(string folder, string name) =>
        new[] { ".jpg", ".png", ".tif" }.Select(e => Path.Combine(folder, name + e)).FirstOrDefault(File.Exists);

    private static byte[] Rotate(byte[] image, int degrees)
    {
        using var bmp = ImageOps.Decode(image);
        using var rotated = ImageOps.Rotate(bmp, degrees);
        return ImageOps.EncodePng(rotated);
    }

    private static async Task<(string Scans, LorcanaService Service, PerceptualHashService Hasher, IDbContextFactory<LorcanaDbContext> Factory)?> SetupAsync()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_LORCANA_E2E_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_LORCANA_E2E_CATALOG") is not { Length: > 0 } catalog) return null;

        var dataDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(catalog))!, "lorcana-e2e-data");
        Directory.CreateDirectory(dataDir);
        var factory = new LorcanaE2eFactory(new DbContextOptionsBuilder<LorcanaDbContext>()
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
        var svc = new LorcanaService(new LorcanaE2eHttp(), factory, hasher, dataPath.Object, NullLogger<LorcanaService>.Instance);
        using (var ctx = factory.CreateDbContext())
            if (!ctx.Cards.Any()) await svc.DownloadBulkDataAsync();
        using (var ctx = factory.CreateDbContext())
            if (ctx.Cards.Any(c => c.ImageUrl != null && c.ImageHash == null))
                await svc.ComputeImageHashesAsync();
        return (scans, svc, hasher, factory);
    }
}

file class LorcanaE2eFactory(DbContextOptions<LorcanaDbContext> options) : IDbContextFactory<LorcanaDbContext>
{
    public LorcanaDbContext CreateDbContext() => new(options);
}

file class LorcanaE2eHttp : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMinutes(2) };
}
