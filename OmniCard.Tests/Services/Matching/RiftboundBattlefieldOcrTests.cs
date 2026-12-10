using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the collector line ("RAD • 158/167 • EN", a token's "UNL • T03") of Riftbound
/// Battlefields scanned sideways on an fi-8170, turned upright the way the scan matcher turns them. Fixtures
/// are the half of the edge strip that holds the line (named "{line}_{scan}{side}_{width}x{height}.png";
/// side r = fed one way, the line up the right edge, l = the other, down the left), pasted back into a
/// blank canvas of the scan's size since the reader works in fractions of the card. The scanner bed's
/// margin lifts the line to ~0.92 of the upright height, above the one crop the reader used to try.
/// </summary>
public class RiftboundBattlefieldOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "RiftboundBattlefield");

    public static TheoryData<string> Fixtures => new(Directory.GetFiles(DataDir, "*.png").Select(Path.GetFileName).Order()!);

    /// <summary>The scan rebuilt from its fixture, turned upright (line along the bottom-left).</summary>
    private static (SKBitmap Upright, string Line) UprightScan(string fixture)
    {
        var parts = Path.GetFileNameWithoutExtension(fixture).Split('_');
        var size = parts[2].Split('x').Select(int.Parse).ToArray();
        var fedRight = parts[1].EndsWith('r');
        using var scan = ImageOps.Create(size[0], size[1], SKColors.White);
        using (var strip = ImageOps.Decode(File.ReadAllBytes(Path.Combine(DataDir, fixture))))
            ImageOps.DrawOver(scan, strip, fedRight ? size[0] - strip.Width : 0, fedRight ? size[1] - strip.Height : 0);
        return (ImageOps.Rotate(scan, fedRight ? 90 : 270), parts[0]);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void ReadsTheLineOfASidewaysBattlefield(string fixture)
    {
        var (upright, line) = UprightScan(fixture);
        using var _ = upright;
        using var ocr = LorcanaCodeOcrTests.CreateService();

        var (number, confidence, reads) = ocr.ReadRiftboundLandscape(upright);
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        Assert.Equal(line, number);
        Assert.True(confidence >= 0.95, $"agreed read expected, got {confidence}");
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public async Task DetectRiftboundCollectorNumber_ReadsTheUprightBattlefield(string fixture)
    {
        var (upright, line) = UprightScan(fixture);
        using var _ = upright;
        using var ocr = LorcanaCodeOcrTests.CreateService();

        var (number, _) = await ocr.DetectRiftboundCollectorNumberAsync(ImageOps.EncodePng(upright));

        Assert.Equal(line, number);
    }

    [Fact]
    public void BlankCard_ReadsNothing()
    {
        using var blank = ImageOps.Create(1069, 773, SKColors.Black);
        using var ocr = LorcanaCodeOcrTests.CreateService();

        Assert.Null(ocr.ReadRiftboundLandscape(blank).CollectorNumber);
    }
}
