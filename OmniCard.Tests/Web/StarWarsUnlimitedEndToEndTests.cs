using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Services.Matching;
using OmniCard.Web.Services;
using Xunit.Abstractions;

namespace OmniCard.Tests.Web;

/// <summary>
/// Local-only, end to end: the 90 fi-8170 sample scans through <see cref="WebScanMatchingService"/> against the
/// real Star Wars: Unlimited catalog (TCGCSV group/product JSON saved in <c>OMNICARD_SWU_TCGCSV</c> as
/// <c>groups.json</c> + <c>p{groupId}.json</c>) with the real TCGplayer art hashed into a SQLite catalog kept in
/// <c>OMNICARD_SWU_E2E_DATA</c> (first run downloads ~10k images; later runs reuse them). Needs
/// <c>OMNICARD_SWU_SCANS</c> too; without all three the test does nothing.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class StarWarsUnlimitedEndToEndTests(ITestOutputHelper output)
{
    [Fact]
    public async Task SampleScans_MatchTheirPrinting()
    {
        if (StarWarsUnlimitedSampleScanTests.Folder is not { } scans || await SetupAsync() is not var (svc, hasher)) return;
        using var owned = svc;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);

        // TCGCSV numbers a few Twin Suns cards ".../64" (Galactic Escalation even "58/64" for the printed 56/84):
        // the card is right when its name is, since no row carries the printed number.
        Dictionary<string, string> upstreamMistyped = new()
        {
            ["0061"] = "Barriss Offee - It's Only a Matter of Time",
            ["0073"] = "Galactic Escalation",
            ["0074"] = "Mislead",
        };
        var items = StarWarsUnlimitedSampleScanTests.Truth.OrderBy(t => t.Key).ToList();
        var results = await ParallelImages.MapAsync(items, async t =>
        {
            var dto = await matcher.MatchAsync(File.ReadAllBytes(Path.Combine(scans, t.Key + ".png")), CardGame.StarWarsUnlimited, isFoil: false);
            var got = $"{dto.SetCode} {dto.CollectorNumber} \"{dto.Name}\" ({dto.Confidence:F0})";
            bool ok;
            if (t.Value is null)
                ok = dto.Name is { } n && (n.StartsWith("Count Dooku") || n.StartsWith("Asajj Ventress"));
            else if (t.Value.Value.Number.StartsWith('T'))
                ok = true;   // tokens: no Twin Suns token in the catalog — reported, not scored
            else if (upstreamMistyped.TryGetValue(t.Key, out var name))
                ok = string.Equals(dto.SetCode, t.Value.Value.Set, StringComparison.OrdinalIgnoreCase) && dto.Name == name;
            else
                ok = string.Equals(dto.SetCode, t.Value.Value.Set, StringComparison.OrdinalIgnoreCase)
                     && dto.CollectorNumber is { } cn
                     && StarWarsUnlimitedCodeReader.CanonicalNumber(cn) == t.Value.Value.Number;
            return (t.Key, ok, Line: $"{t.Key} want {t.Value?.Set ?? "leader"} {t.Value?.Number} got {got}");
        });

        foreach (var r in results) output.WriteLine((r.ok ? "ok   " : "MISS ") + r.Line);
        var scored = results.Length;
        output.WriteLine($"{results.Count(r => r.ok)}/{scored} matched");
        Assert.All(results, r => Assert.True(r.ok, r.Line));
    }

    /// <summary>Foils sold as their own products (JTL, LOF, SEC "… (Foil)"; every newer set's "… (Hyperspace Foil)"),
    /// printed with their own number alone ("SEC • EN [rarity] 721"), match their foil product and come back foil;
    /// foils of the other sets match their one product. TestData/StarWarsUnlimitedCode/foils-truth.tsv lists the printed set + number of each
    /// scan of the user's SWU-01-Foils batch (2026-12-20); <c>OMNICARD_SWU_FOIL_SCANS</c> is that folder
    /// ("0001.jpg" …). Needs the catalog of <see cref="SampleScans_MatchTheirPrinting"/>. Scans marked <c>miss</c>
    /// aren't matched yet (126 of 146 are): they're reported, the rest must match.</summary>
    [Fact]
    public async Task FoilScans_MatchTheirFoilPrinting()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_SWU_FOIL_SCANS") is not { Length: > 0 } scans
            || !Directory.Exists(scans) || await SetupAsync() is not var (svc, hasher)) return;
        using var owned = svc;
        using var ocr = new OcrMatchingService(hasher, NullLogger<OcrMatchingService>.Instance);
        var matcher = new WebScanMatchingService(hasher, ocr, [svc], NullLogger<WebScanMatchingService>.Instance);
        var truthFile = Path.Combine(AppContext.BaseDirectory, "TestData", "StarWarsUnlimitedCode", "foils-truth.tsv");
        var truth = File.ReadAllLines(truthFile).Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t')).ToDictionary(p => p[0], p => (Set: p[1], Number: p[2], KnownMiss: p[3] == "miss"));

        var files = Directory.GetFiles(scans, "*.jpg").OrderBy(f => f).ToList();
        var results = await ParallelImages.MapAsync(files, async f =>
        {
            var key = Path.GetFileNameWithoutExtension(f);
            var image = File.ReadAllBytes(f);
            var dto = await matcher.MatchAsync(image, CardGame.StarWarsUnlimited, isFoil: false);
            var (code, _) = ocr.ReadStarWarsUnlimitedCodeWithReads(image);
            var got = $"{dto.SetCode} {dto.CollectorNumber} \"{dto.Name}\" ({dto.Confidence:F0}) foil={dto.FoilDetected}";
            var reads = $"read {code.SetCode} {code.CatalogNumber} alt [{string.Join(",", code.AlternateNumbers)}]";
            if (!truth.TryGetValue(key, out var want)) return (key, ok: false, miss: false, Line: $"{key} (no truth) got {got} {reads}");
            // A foil product ("… (Foil)", "… (Hyperspace Foil)") must also come back foil.
            var ok = string.Equals(dto.SetCode, want.Set, StringComparison.OrdinalIgnoreCase)
                     && dto.CollectorNumber is { } cn
                     && StarWarsUnlimitedCodeReader.CanonicalNumber(cn).Split('/')[0] == want.Number
                     && (!PrintingFinish.IsStarWarsUnlimitedFoilName(dto.Name) || dto.FoilDetected == true);
            return (key, ok, miss: want.KnownMiss, Line: $"{key} want {want.Set} {want.Number} got {got} {reads}");
        });

        foreach (var r in results) output.WriteLine((r.ok ? "ok   " : r.miss ? "known " : "MISS ") + r.Line);
        output.WriteLine($"{results.Count(r => r.ok)}/{results.Length} matched ({results.Count(r => r.miss && !r.ok)} known misses)");
        Assert.All(results.Where(r => !r.miss), r => Assert.True(r.ok, r.Line));
    }

    private static async Task<(StarWarsUnlimitedService Service, PerceptualHashService Hasher)?> SetupAsync()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_SWU_TCGCSV") is not { Length: > 0 } tcgcsv
            || Environment.GetEnvironmentVariable("OMNICARD_SWU_E2E_DATA") is not { Length: > 0 } dataDir) return null;
        Directory.CreateDirectory(dataDir);

        var options = new DbContextOptionsBuilder<StarWarsUnlimitedDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataDir, "swu.db")}").Options;
        var factory = new E2eFactory(options);
        using (var ctx = factory.CreateDbContext())
        {
            ctx.Database.EnsureCreated();
            ctx.ApplySchemaUpgrades();
            ctx.MarkMigrationComplete();
        }
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(dataDir);
        var hasher = new PerceptualHashService(NullLogger<PerceptualHashService>.Instance);
        var svc = new StarWarsUnlimitedService(new E2eClientFactory(tcgcsv), factory, hasher, dataPath.Object,
            NullLogger<StarWarsUnlimitedService>.Instance);

        using (var ctx = factory.CreateDbContext())
            if (!ctx.Cards.Any()) await svc.DownloadBulkDataAsync();
        using (var ctx = factory.CreateDbContext())
            if (ctx.Cards.Any(c => c.ImageUrl != null && c.ImageHash == null)
                || ctx.Cards.Any(c => c.CardType == "Leader" && c.BackImageHash == null))
                await svc.ComputeImageHashesAsync();
        return (svc, hasher);
    }
}

/// <summary>TCGCSV from the saved JSON (prices: none); everything else (card art) from the network.</summary>
file class E2eClientFactory(string tcgcsvDir) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new E2eHandler(tcgcsvDir)) { Timeout = TimeSpan.FromMinutes(2) };
}

file class E2eHandler(string tcgcsvDir) : DelegatingHandler(new HttpClientHandler())
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        if (uri.Host != "tcgcsv.com")
        {
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0");
            return base.SendAsync(request, ct);
        }
        var parts = uri.AbsolutePath.Trim('/').Split('/');   // tcgplayer/79/groups | tcgplayer/79/{gid}/products
        string? file = parts[^1] switch
        {
            "groups" => Path.Combine(tcgcsvDir, "groups.json"),
            "products" => Path.Combine(tcgcsvDir, $"p{parts[^2]}.json"),
            _ => null,
        };
        return Task.FromResult(file is not null && File.Exists(file)
            ? new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new StringContent(File.ReadAllText(file), System.Text.Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }
}

file class E2eFactory(DbContextOptions<StarWarsUnlimitedDbContext> options) : IDbContextFactory<StarWarsUnlimitedDbContext>
{
    public StarWarsUnlimitedDbContext CreateDbContext() => new(options);
}
