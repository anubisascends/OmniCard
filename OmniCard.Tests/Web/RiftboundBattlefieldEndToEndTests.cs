using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Services.Matching;
using OmniCard.Web.Services;
using Xunit.Abstractions;

namespace OmniCard.Tests.Web;

/// <summary>
/// Local-only, end to end: 254 fi-8170 scans of Riftbound Battlefields (landscape cards fed sideways, both
/// ways round; OGN, SFD, UNL, RAD, VEN and the UNL token battlefields Brush and Baron Pit) through
/// <see cref="WebScanMatchingService"/> against a copy of the real Riftbound catalog. Set
/// <c>OMNICARD_RB_SCANS</c> to the scan folder ("0001.png" …) and <c>OMNICARD_RB_CATALOG</c> to a SQL Server
/// connection string for a Riftbound catalog DB with its hashes computed; the cards are copied into a scratch
/// SQLite file (no hash corrections, so earlier hand fixes can't help). Without both the tests do nothing.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class RiftboundBattlefieldEndToEndTests(ITestOutputHelper output)
{
    /// <summary>The collector line printed on each scan, read by eye: "{SET}-{number}", a token "{SET}-T{nn}".</summary>
    private static readonly Dictionary<string, string> Truth = string.Join(' ',
        "0001=RAD-158 0002=RAD-163 0003=RAD-166 0004=VEN-159 0005=VEN-166 0006=RAD-161 0007=RAD-165 0008=RAD-163 0009=RAD-159 0010=RAD-164",
        "0011=RAD-160 0012=RAD-157 0013=RAD-166 0014=RAD-157 0015=RAD-159 0016=RAD-161 0017=RAD-165 0018=RAD-166 0019=RAD-162 0020=RAD-158",
        "0021=RAD-162 0022=RAD-165 0023=RAD-159 0024=RAD-160 0025=RAD-157 0026=RAD-163 0027=RAD-160 0028=RAD-157 0029=RAD-163 0030=RAD-159",
        "0031=RAD-165 0032=RAD-163 0033=RAD-164 0034=RAD-166 0035=RAD-157 0036=RAD-162 0037=RAD-161 0038=RAD-165 0039=RAD-159 0040=VEN-160",
        "0041=VEN-165 0042=VEN-166 0043=VEN-159 0044=VEN-164 0045=VEN-163 0046=VEN-159 0047=VEN-166 0048=VEN-157 0049=VEN-163 0050=VEN-161",
        "0051=VEN-162 0052=VEN-165 0053=VEN-158 0054=VEN-159 0055=VEN-158 0056=VEN-165 0057=VEN-165 0058=VEN-161 0059=VEN-166 0060=VEN-166",
        "0061=VEN-159 0062=VEN-164 0063=VEN-164 0064=VEN-163 0065=VEN-157 0066=VEN-162 0067=VEN-162 0068=VEN-160 0069=VEN-162 0070=VEN-166",
        "0071=VEN-158 0072=VEN-164 0073=VEN-159 0074=VEN-165 0075=VEN-157 0076=VEN-160 0077=VEN-159 0078=VEN-159 0079=VEN-164 0080=VEN-165",
        "0081=VEN-162 0082=VEN-166 0083=VEN-161 0084=VEN-163 0085=OGN-289 0086=OGN-287 0087=OGN-277 0088=OGN-295 0089=OGN-283 0090=OGN-294",
        "0091=OGN-296 0092=OGN-282 0093=OGN-293 0094=OGN-298 0095=OGN-291 0096=OGN-297 0097=OGN-288 0098=OGN-276 0099=OGN-284 0100=OGN-285",
        "0101=OGN-279 0102=OGN-292 0103=OGN-278 0104=OGN-290 0105=OGN-286 0106=UNL-207 0107=UNL-213 0108=UNL-211 0109=UNL-212 0110=UNL-205",
        "0111=UNL-208 0112=UNL-207 0113=UNL-211 0114=UNL-215 0115=UNL-209 0116=UNL-218 0117=UNL-210 0118=UNL-216 0119=UNL-216 0120=UNL-219",
        "0121=UNL-215 0122=UNL-208 0123=UNL-213 0124=UNL-T03 0125=UNL-206 0126=UNL-214 0127=UNL-212 0128=UNL-214 0129=UNL-T03 0130=UNL-217",
        "0131=UNL-210 0132=UNL-219 0133=UNL-214 0134=UNL-208 0135=UNL-213 0136=UNL-207 0137=UNL-218 0138=UNL-213 0139=UNL-205 0140=UNL-208",
        "0141=UNL-215 0142=UNL-214 0143=UNL-217 0144=UNL-T03 0145=UNL-219 0146=UNL-212 0147=UNL-216 0148=UNL-206 0149=UNL-217 0150=UNL-T01",
        "0151=UNL-211 0152=UNL-215 0153=UNL-T01 0154=UNL-207 0155=UNL-214 0156=UNL-210 0157=UNL-209 0158=UNL-209 0159=UNL-218 0160=UNL-206",
        "0161=RAD-163 0162=RAD-159 0163=OGN-283 0164=OGN-295 0165=OGN-290 0166=OGN-293 0167=OGN-291 0168=OGN-297 0169=OGN-277 0170=OGN-285",
        "0171=OGN-292 0172=OGN-280 0173=OGN-294 0174=OGN-281 0175=OGN-285 0176=OGN-275 0177=OGN-290 0178=OGN-284 0179=OGN-287 0180=OGN-289",
        "0181=OGN-275 0182=OGN-288 0183=OGN-276 0184=OGN-282 0185=OGN-298 0186=RAD-164 0187=RAD-166 0188=RAD-157 0189=RAD-161 0190=RAD-162",
        "0191=RAD-157 0192=RAD-160 0193=UNL-205 0194=UNL-211 0195=RAD-159 0196=RAD-159 0197=RAD-160 0198=RAD-165 0199=RAD-163 0200=UNL-T01",
        "0201=UNL-219 0202=UNL-217 0203=UNL-211 0204=UNL-218 0205=UNL-205 0206=UNL-209 0207=UNL-215 0208=UNL-206 0209=UNL-212 0210=UNL-208",
        "0211=UNL-207 0212=UNL-214 0213=UNL-216 0214=UNL-211 0215=UNL-T03 0216=UNL-210 0217=UNL-213 0218=RAD-166 0219=RAD-158 0220=RAD-161",
        "0221=RAD-163 0222=RAD-164 0223=RAD-158 0224=RAD-161 0225=RAD-159 0226=RAD-157 0227=RAD-163 0228=UNL-T01 0229=RAD-160 0230=RAD-164",
        "0231=RAD-158 0232=RAD-157 0233=RAD-157 0234=RAD-163 0235=RAD-159 0236=RAD-166 0237=UNL-218 0238=RAD-158 0239=RAD-162 0240=RAD-164",
        "0241=RAD-166 0242=RAD-165 0243=VEN-164 0244=VEN-165 0245=VEN-166 0246=SFD-217 0247=SFD-218 0248=SFD-221 0249=UNL-211 0250=UNL-208",
        "0251=UNL-218 0252=OGN-293 0253=OGN-292 0254=OGN-276")
        .Split(' ').Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);

    // Token battlefields: their catalog rows store the bare number (UNL-T03 "Brush // Buff" is UNL 3).
    private static string Stored(string printed) => printed.Replace("-T0", "-").Replace("-T", "-");

    /// <summary>Every scan matches the printing its collector line names, read in whichever quarter turn it was fed.</summary>
    [Fact]
    public async Task SampleScans_MatchTheirPrinting()
    {
        if (Setup() is not var (scans, svc, hasher)) return;
        using var _ = svc;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);

        var results = await ParallelImages.MapAsync(Truth.OrderBy(t => t.Key).ToList(), async t =>
        {
            var dto = await matcher.MatchAsync(File.ReadAllBytes(Path.Combine(scans, t.Key + ".png")), CardGame.Riftbound, isFoil: false);
            var got = dto.Matched ? $"{dto.SetCode}-{dto.CollectorNumber}" : "none";
            var ok = string.Equals(Stored(t.Value), got, StringComparison.OrdinalIgnoreCase);
            return (ok, Line: $"{t.Key} want {t.Value} got {got} \"{dto.Name}\" ({dto.Confidence:F0})");
        });

        foreach (var r in results.Where(r => !r.ok)) output.WriteLine("MISS " + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    /// <summary>With the collector line unreadable (OCR off), the sideways artwork alone still finds the card.
    /// Scored by name: same-art reprints (OGN vs. its promos) can't be told apart without the line, and the
    /// tokens have no art in the catalog (TCGplayer serves none), so they are reported, not scored.</summary>
    [Fact]
    public async Task SampleScans_ImageOnly_MatchTheirCard()
    {
        if (Setup() is not var (scans, svc, hasher)) return;
        using var _ = svc;
        var names = NamesByPrinting(svc);
        var matcher = new WebScanMatchingService(hasher, new NoOcr(), [svc], NullLogger<WebScanMatchingService>.Instance);

        var results = await ParallelImages.MapAsync(Truth.OrderBy(t => t.Key).ToList(), async t =>
        {
            var dto = await matcher.MatchAsync(File.ReadAllBytes(Path.Combine(scans, t.Key + ".png")), CardGame.Riftbound, isFoil: false);
            var want = names.GetValueOrDefault(Stored(t.Value));
            var token = t.Value.Contains("-T");
            var ok = token || (want is not null && dto.Name == want);
            return (ok, Line: $"{t.Key} want {t.Value} \"{want}\" got {dto.SetCode}-{dto.CollectorNumber} \"{dto.Name}\" ({dto.Confidence:F0})");
        });

        foreach (var r in results.Where(r => !r.ok)) output.WriteLine("MISS " + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched by art");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    // The card each printing names, through the service's own OCR lookup (tokens by their stored number).
    private static Dictionary<string, string> NamesByPrinting(RiftboundService svc) =>
        Truth.Values.Distinct()
            .Select(p => (Key: Stored(p), Name: svc.FindClosestMatch(0, ocrResult: new OcrMatchResult { CollectorNumber = p, CollectorNumberConfidence = 1 })?.Name))
            .Where(x => x.Name is not null).DistinctBy(x => x.Key).ToDictionary(x => x.Key, x => x.Name!);

    private static (string Scans, RiftboundService Service, PerceptualHashService Hasher)? Setup()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_RB_SCANS") is not { Length: > 0 } scans || !Directory.Exists(scans)
            || Environment.GetEnvironmentVariable("OMNICARD_RB_CATALOG") is not { Length: > 0 } catalog) return null;

        var dataDir = Path.Combine(Path.GetTempPath(), "omnicard-rb-e2e", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var options = new DbContextOptionsBuilder<RiftboundDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataDir, "riftbound.db")};Pooling=False").Options;
        var factory = new RbFactory(options);
        using (var src = new RiftboundDbContext(new DbContextOptionsBuilder<RiftboundDbContext>().UseSqlServer(catalog).Options))
        using (var dst = factory.CreateDbContext())
        {
            dst.Database.EnsureCreated();
            dst.ApplySchemaUpgrades();
            dst.MarkMigrationComplete();
            dst.Cards.AddRange(src.Cards.AsNoTracking().ToList());
            dst.SaveChanges();
        }

        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(dataDir);
        var hasher = new PerceptualHashService(NullLogger<PerceptualHashService>.Instance);
        return (scans, new RiftboundService(new HttpClientFactoryStub(), factory, hasher, dataPath.Object,
            NullLogger<RiftboundService>.Instance), hasher);
    }
}

file class RbFactory(DbContextOptions<RiftboundDbContext> options) : IDbContextFactory<RiftboundDbContext>
{
    public RiftboundDbContext CreateDbContext() => new(options);
}

file class HttpClientFactoryStub : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new();
}

/// <summary>An OCR service that reads nothing, so only the image decides.</summary>
file class NoOcr : IOcrMatchingService
{
    public Dictionary<string, ulong> SymbolHashes { get; set; } = [];
    public Task<OcrMatchResult> AnalyzeCardAsync(byte[] imageData) => Task.FromResult(new OcrMatchResult());
    public (List<string> SetCodes, double Confidence) DetectSetSymbol(byte[] imageData) => ([], 0);
    public Task<(string? CollectorNumber, double Confidence)> DetectOptcgCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
    public Task<(string? CollectorNumber, double Confidence)> DetectRiftboundCollectorNumberAsync(byte[] d) => Task.FromResult<(string?, double)>((null, 0));
    public Task<(string? CollectorNumber, double Confidence)> DetectCollectorNumberAsync(byte[] d, OcrCollectorSpec spec) => Task.FromResult<(string?, double)>((null, 0));
    public Task<(string? SetCode, string? CollectorNumber, double Confidence)> DetectMtgSetAndNumberAsync(byte[] d) => Task.FromResult<(string?, string?, double)>((null, null, 0));
}
