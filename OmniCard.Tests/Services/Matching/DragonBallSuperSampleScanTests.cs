using OmniCard.Imaging;
using OmniCard.Shared.Matching;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Local-only: reads the number of every Dragon Ball Super CCG image in a folder. Set <c>OMNICARD_DBS_SCANS</c> to a
/// folder of images named "{number}_{anything}.jpg" ("BT14-041_1.jpg"); each is read as it is and pasted into the
/// reference scan layout (bed margin around the card). Reports every miss. Without the variable the test does nothing.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class DragonBallSuperSampleScanTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Numbers_Report()
    {
        if (Environment.GetEnvironmentVariable("OMNICARD_DBS_SCANS") is not { Length: > 0 } dir || !Directory.Exists(dir)) return;
        var files = Directory.GetFiles(dir, "*.jpg").Where(f => new FileInfo(f).Length > 0).OrderBy(f => f).ToList();
        var results = await ParallelImages.MapAsync(files, f => Task.Run(() =>
        {
            var want = Path.GetFileNameWithoutExtension(f).Split('_')[0];
            using var card = ImageOps.Decode(File.ReadAllBytes(f));
            // The layout is an upright card's: one printed sideways is read as it is.
            using var scan = card.Width > card.Height ? card.Copy() : ImageOps.Decode(DragonBallSuperNumberOcrTests.InScanLayout(card));
            var (asIs, inLayout) = (DragonBallSuperNumberReader.Read(card), DragonBallSuperNumberReader.Read(scan));
            string Show(DragonBallSuperNumberRead r) => $"[{string.Join(",", r.Numbers)}] {r.Agreement:F2}";
            return (small: card.Width < 400, Card: asIs.Numbers.FirstOrDefault() == want, Scan: inLayout.Numbers.FirstOrDefault() == want,
                Line: $"{Path.GetFileName(f)} {card.Width}px: {Show(asIs)}  ## scan {Show(inLayout)}");
        }));
        foreach (var r in results.Where(r => !r.Card || !r.Scan)) output.WriteLine("MISS " + r.Line);
        foreach (var small in new[] { false, true })
        {
            var of = results.Where(r => r.small == small).ToList();
            output.WriteLine($"{(small ? "small" : "large")}: card {of.Count(r => r.Card)}/{of.Count}, scan layout {of.Count(r => r.Scan)}/{of.Count}");
        }
    }
}
