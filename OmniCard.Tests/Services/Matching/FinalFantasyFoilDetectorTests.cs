using System.Globalization;
using System.Text;
using System.Text.Json;
using OmniCard.Imaging;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// <see cref="FinalFantasyFoilDetector"/> on fi-8170 scans from the user's "Final Fantasy H" batch (2026-12-22):
/// foils and plain copies of the same cards, a dark foil (29-076H Roche), and plain cards whose art is busy
/// enough to fool a texture-only measure (30-072C's blue, 30-030C's magenta halftone). Each scan sits beside its
/// card's TCGplayer art (<c>art-*.jpg</c>), as the matcher compares them.
/// </summary>
public class FinalFantasyFoilDetectorTests(ITestOutputHelper output)
{
    private static string Dir => Path.Combine(AppContext.BaseDirectory, "TestData", "FinalFantasyFoil");

    private static FoilEvidence Measure(string scan, string number)
    {
        using var s = ImageOps.Decode(File.ReadAllBytes(Path.Combine(Dir, scan)));
        using var a = ImageOps.Decode(File.ReadAllBytes(Path.Combine(Dir, $"art-{number}.jpg")));
        return FinalFantasyFoilDetector.Measure(s, a);
    }

    [Theory]
    [InlineData("foil-30-008C.jpg", "30-008C")]
    [InlineData("foil-29-076H.jpg", "29-076H")]
    [InlineData("foil-30-036L.jpg", "30-036L")]
    public void PremiumFoil_IsFoil(string scan, string number)
    {
        var e = Measure(scan, number);
        output.WriteLine($"{scan}: {e} score {e.Score:F2}");
        Assert.True(FinalFantasyFoilDetector.Decide(e));
    }

    [Theory]
    [InlineData("plain-30-008C.jpg", "30-008C")]
    [InlineData("plain-30-072C.jpg", "30-072C")]
    [InlineData("plain-30-030C.jpg", "30-030C")]
    public void PlainCard_IsPlain(string scan, string number)
    {
        var e = Measure(scan, number);
        output.WriteLine($"{scan}: {e} score {e.Score:F2}");
        Assert.False(FinalFantasyFoilDetector.Decide(e));
    }

    [Fact]
    public void FoilScansDarkerAndGrainierThanThePlainCopy()
    {
        var foil = Measure("foil-30-008C.jpg", "30-008C");
        var plain = Measure("plain-30-008C.jpg", "30-008C");
        Assert.True(foil.Brightness < plain.Brightness - 10, $"{foil} vs {plain}");
        Assert.True(foil.Sparkle > plain.Sparkle * 2, $"{foil} vs {plain}");
    }

    [Theory]
    [InlineData(-1.0, true)]
    [InlineData(-2.0, null)]
    [InlineData(-3.0, false)]
    public void Decide_LeavesTheMiddleUndecided(double score, bool? expected)
    {
        // Sparkle chosen so the score lands on `score` with zero brightness difference.
        var sparkle = (score - FinalFantasyFoilDetector.Bias) / FinalFantasyFoilDetector.SparkleWeight;
        var e = new FoilEvidence(0, sparkle, 0);
        Assert.Equal(score, e.Score, 6);
        Assert.Equal(expected, FinalFantasyFoilDetector.Decide(e));
    }

    /// <summary>
    /// Local-only: every card of a scan-batch Diagnostics zip (extracted) through the detector, one line each
    /// (<c>seq, number, reviewer's foil, brightness, sparkle, blue, score, verdict</c>). Set
    /// <c>OMNICARD_FFTCG_FOIL_DIAG</c> to the extracted folder; <c>OMNICARD_FFTCG_FOIL_OUT</c> writes the lines to a
    /// file too, for refitting the weights. Without the folder the test does nothing.
    /// </summary>
    [Fact]
    public void DiagnosticsZip_Report()
    {
        var root = Environment.GetEnvironmentVariable("OMNICARD_FFTCG_FOIL_DIAG");
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "items.json")));
        var items = doc.RootElement.EnumerateArray().ToList();
        var lines = new string?[items.Count];
        Parallel.For(0, items.Count, i =>
        {
            var it = items[i];
            var scan = it.GetProperty("images").GetProperty("scan").GetString();
            var final = it.GetProperty("final");
            if (scan is null || final.ValueKind != JsonValueKind.Object) return;
            var art = Path.Combine(root, "catalog", final.GetProperty("gameCardId").GetString() + ".jpg");
            if (!File.Exists(art)) return;
            using var s = ImageOps.Decode(File.ReadAllBytes(Path.Combine(root, scan)));
            using var a = ImageOps.Decode(File.ReadAllBytes(art));
            var e = FinalFantasyFoilDetector.Measure(s, a);
            var foil = it.GetProperty("copy").GetProperty("isFoil").GetBoolean();
            lines[i] = string.Join('\t',
                it.GetProperty("sequence").GetInt32().ToString(CultureInfo.InvariantCulture),
                final.GetProperty("collectorNumber").GetString(),
                foil ? "1" : "0",
                e.Brightness.ToString("F3", CultureInfo.InvariantCulture),
                e.Sparkle.ToString("F3", CultureInfo.InvariantCulture),
                e.BlueShift.ToString("F3", CultureInfo.InvariantCulture),
                e.Score.ToString("F3", CultureInfo.InvariantCulture),
                FinalFantasyFoilDetector.Decide(e) switch { true => "foil", false => "plain", null => "?" });
        });
        var text = new StringBuilder("seq\tnumber\tmarked\tbrightness\tsparkle\tblue\tscore\tverdict\n");
        foreach (var l in lines.OfType<string>()) text.Append(l).Append('\n');
        output.WriteLine(text.ToString());
        if (Environment.GetEnvironmentVariable("OMNICARD_FFTCG_FOIL_OUT") is { Length: > 0 } outFile)
            File.WriteAllText(outFile, text.ToString());
    }
}
