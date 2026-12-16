using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.Imaging;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Local-only check of the Sorcery name OCR over a folder of card images. Set <c>OMNICARD_SORCERY_SCANS</c>
/// to a folder of <c>*.jpg</c>/<c>*.png</c> images plus a <c>names.tsv</c> of <c>file-name-without-extension
/// TAB card name</c> lines (extra columns are ignored). Each image counts as read when one of its reads names
/// the card well enough for the matcher (<see cref="SorceryNameMatcher.MinSimilarity"/>). Every read is
/// written to <c>reads.txt</c> in the folder, so a miss can be looked at; without a <c>names.tsv</c> only the
/// reads are written. Skipped (passes) when unset.
/// </summary>
public class SorceryNameSampleScanTests(ITestOutputHelper output)
{
    /// <summary>Share of images whose name must be read. Tuned on TCGplayer catalog images (titles + Sites).</summary>
    private const double RequiredReadRate = 0.85;

    [Fact]
    public void Name_reads_name_the_card()
    {
        var dir = Environment.GetEnvironmentVariable("OMNICARD_SORCERY_SCANS");
        if (string.IsNullOrEmpty(dir)) return;

        // No names.tsv: just write every image's reads (a starting point for labelling them).
        var tsv = Path.Combine(dir, "names.tsv");
        var truth = File.Exists(tsv)
            ? File.ReadAllLines(tsv)
                .Select(l => l.Split('\t'))
                .Where(p => p.Length >= 2)
                .ToDictionary(p => p[0], p => SorceryNameMatcher.PrintedName(p[1]), StringComparer.OrdinalIgnoreCase)
            : null;

        using var ocr = new OcrMatchingService(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            NullLogger<OcrMatchingService>.Instance);
        var lines = new List<string>();
        var misses = new List<string>();
        var total = 0;
        foreach (var file in Directory.GetFiles(dir).Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                     || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Order())
        {
            var id = Path.GetFileNameWithoutExtension(file);
            var name = "";
            if (truth is not null && !truth.TryGetValue(id, out name)) continue;
            total++;
            var reads = ocr.ReadSorceryNamesWithVariants(File.ReadAllBytes(file));
            var best = reads.Count == 0 || name.Length == 0 ? 0 : reads.Max(r => SorceryNameMatcher.Similarity(name, r.Text));
            lines.Add($"== {id} {name} best={best:0.00}");
            lines.AddRange(reads.Select(r => $"   {r.Orientation,3} {(r.Site ? "site " : "title")} {r.Prepare,-8} {r.Text}"));
            if (best < SorceryNameMatcher.MinSimilarity) misses.Add($"{id} ({name})");
        }
        File.WriteAllLines(Path.Combine(dir, "reads.txt"), lines);
        if (truth is null) return;

        Assert.True(total > 0, "No image in the folder is listed in names.tsv.");
        var rate = (total - misses.Count) / (double)total;
        output.WriteLine($"Read {total - misses.Count} of {total} names ({rate:P0}). Misses: {string.Join(", ", misses)}");
        Assert.True(rate >= RequiredReadRate, $"Only {rate:P0} of names read. Misses: {string.Join(", ", misses)}");
    }
}
