using OmniCard.CardMatching.Games;
using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the card name off real Sorcery: Contested Realm fi-8170 scans (Arthurian Legends). Fixtures
/// are the strip of each scan the name is printed in, named "{card}_{scan width}x{scan height}_{edge}.jpg" (top =
/// the title bar, right = a Site's name bar down its long edge as the scanner takes it in), pasted back into a blank
/// canvas of the scan's size since the reader works in fractions of the card. They cover a bright picture right up
/// to the title bar (Lake Afanc, Squeakers: the light-ink mask floods without the tighter title crop), a short name
/// whose "u" reads as "a" (Duel → "Dael"), a name that begins with another card's (Hamlet's Ablaze!) and a Site.
/// </summary>
public class SorceryNameOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "SorceryName");

    private static SKBitmap ScanFromFixture(string name)
    {
        var path = Directory.GetFiles(DataDir, $"{name}_*.jpg").Single();
        var parts = Path.GetFileNameWithoutExtension(path).Split('_');
        var size = parts[1].Split('x').Select(int.Parse).ToArray();
        var scan = ImageOps.Create(size[0], size[1], SKColors.White);
        using var strip = ImageOps.Decode(File.ReadAllBytes(path));
        if (parts[2] == "right") ImageOps.DrawOver(scan, strip, size[0] - strip.Width, 0);
        else ImageOps.DrawOver(scan, strip, 0, 0);
        return scan;
    }

    public static TheoryData<string, string> Samples => new()
    {
        { "arc-lightning", "Arc Lightning" },
        { "bog", "Bog" },
        { "duel", "Duel" },
        { "hamlets-ablaze", "Hamlet's Ablaze!" },
        { "lake-afanc", "Lake Afanc" },
        { "squeakers", "Squeakers" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task ReadsTheName(string fixture, string name)
    {
        using var scan = ScanFromFixture(fixture);
        using var service = LorcanaCodeOcrTests.CreateService();

        var reads = await service.ReadSorceryNamesAsync(ImageOps.EncodePng(scan));
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        var best = reads.Select(r => SorceryNameMatcher.Similarity(SorceryNameMatcher.Normalize(name), SorceryNameMatcher.Normalize(r)))
            .DefaultIfEmpty(0).Max();
        Assert.True(best >= 0.8, $"{name}: best read similarity {best}");
    }
}
