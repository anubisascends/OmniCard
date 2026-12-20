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
/// Local-only, end to end: 220 fi-8170 scans of Sorcery: Contested Realm Arthurian Legends cards (55 cards, mostly
/// four copies each, Sites included, as "0001.jpg" …) through <see cref="WebScanMatchingService"/> against the real
/// Sorcery catalog. Set <c>OMNICARD_SORCERY_E2E_SCANS</c> to the scan folder and <c>OMNICARD_SORCERY_E2E_CATALOG</c>
/// to a SQLite file: when it doesn't exist yet it is built from TCGCSV (catalog download + image hashes, a few
/// minutes), else reused (no hash corrections, so earlier hand fixes can't help). Without both the test does nothing.
/// Whole-card pHash alone is weak here (every card shares the frame: the right art lands a median 10-12 bits away,
/// another card's often as close), so this is mainly the name read at work.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class SorceryEndToEndTests(ITestOutputHelper output)
{
    /// <summary>The card each scan shows, read by eye: "first-last=Name" ranges of scan numbers.</summary>
    private static readonly Dictionary<string, string> Truth = new[]
    {
        "1-4=Arc Lightning", "5-8=Band of Thieves", "9-12=Blacksmith Family", "13-16=Bog", "17-20=Bonfire",
        "21-24=Brown Bears", "25-28=Burning Hands", "29-32=Castle Servants", "33-36=Charge", "37-40=Common Cottagers",
        "41-44=Common Village", "45-48=Duel", "49-52=Field Laborers", "53-56=Finwife", "57-60=Fisherman's Family",
        "61-64=Forge", "65-68=Grain Sparrow", "69-72=Grievous Insult", "73-76=Hamlet", "77-80=Hamlet's Ablaze!",
        "81-84=Harassing Ruffians", "85-88=Helpful Hob", "89-92=Hunter's Lodge", "93-96=Hyter Sprites", "97-100=Joust!",
        "101-104=Just a Rock", "105-108=Keening Banshee", "109-112=Kettletop Leprechaun", "113-115=Lake Afanc",
        "116-116=Led Astray", "117-117=Lake Afanc", "118-120=Led Astray", "121-124=Leyline Henge", "125-128=Lookout",
        "129-132=Lumbering Giant", "133-136=Magic Missiles", "137-140=Ominous Owl", "141-144=Pond",
        "145-148=Power of Flight", "149-152=Reckless Squire", "153-156=Redbreast Robin", "157-160=Rescue",
        "161-164=Saracen Scout", "165-168=Shameless Squire", "169-172=Shellycoat", "173-176=Sherwood Huntress",
        "177-180=Sly Fox", "181-184=Squeakers", "185-188=Swindler Troupe", "189-192=Tactical Move",
        "193-196=Tax Collector", "197-200=Thankless Squire", "201-204=Thieving Magpie", "205-208=Treetop Hideout",
        "209-212=Vikings", "213-216=Wall of Brambles", "217-220=Weightless Squire",
    }
    .SelectMany(r =>
    {
        var (range, name) = (r[..r.IndexOf('=')], r[(r.IndexOf('=') + 1)..]);
        var (first, last) = (int.Parse(range.Split('-')[0]), int.Parse(range.Split('-')[1]));
        return Enumerable.Range(first, last - first + 1).Select(i => (Key: i.ToString("D4"), Name: name));
    })
    .ToDictionary(x => x.Key, x => x.Name);

    /// <summary>Every scan matches its card's Arthurian Legends printing. A card also printed with the same art in a
    /// preconstructed deck may be flagged with that printing as the alternative, never more than amber.</summary>
    [Fact]
    public async Task SampleScans_MatchTheirCard()
    {
        if (await SetupAsync() is not var (scans, svc, hasher)) return;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);

        var results = await ParallelImages.MapAsync(Truth.OrderBy(t => t.Key).ToList(), async t =>
        {
            // As the app does: the scan first goes through the normalizer (most of these fi-8170 scans carry
            // PaperStream's side padding, which it cuts back off; see ScanFill).
            var scan = ScanNormalizer.Normalize(File.ReadAllBytes(Path.Combine(scans, t.Key + ".jpg")), CardGame.Sorcery,
                ScannerCalibration.Reference).Image;
            var dto = await matcher.MatchAsync(scan, CardGame.Sorcery, isFoil: false);
            var ok = dto.Matched && dto.SetCode == "ART" && SorceryNameMatcher.PrintedName(dto.Name ?? "") == t.Value
                     && (dto.Alternatives is not { Count: > 0 } || dto.Confidence <= SorceryService.AmbiguousConfidence);
            var alts = dto.Alternatives is { Count: > 0 } a ? " alt: " + string.Join(", ", a.Select(x => $"{x.SetCode} {x.Name}")) : "";
            return (ok, Line: $"{t.Key} want \"{t.Value}\" got {dto.SetCode} \"{dto.Name}\" ({dto.Confidence:F0}){alts}");
        });

        foreach (var r in results.Where(r => !r.ok)) output.WriteLine("MISS " + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    private static async Task<(string Scans, SorceryService Service, PerceptualHashService Hasher)?> SetupAsync()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_SORCERY_E2E_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_SORCERY_E2E_CATALOG") is not { Length: > 0 } catalog) return null;

        var dataDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(catalog))!, "sorcery-e2e-data");
        Directory.CreateDirectory(dataDir);
        var build = !File.Exists(catalog);
        var factory = new SorceryE2eFactory(new DbContextOptionsBuilder<SorceryDbContext>()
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
        var svc = new SorceryService(new SorceryE2eHttp(), factory, hasher, dataPath.Object, NullLogger<SorceryService>.Instance);
        if (build)
        {
            await svc.DownloadBulkDataAsync();
            await svc.ComputeImageHashesAsync();
        }
        return (scans, svc, hasher);
    }
}

file class SorceryE2eFactory(DbContextOptions<SorceryDbContext> options) : IDbContextFactory<SorceryDbContext>
{
    public SorceryDbContext CreateDbContext() => new(options);
}

file class SorceryE2eHttp : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMinutes(2) };
}
