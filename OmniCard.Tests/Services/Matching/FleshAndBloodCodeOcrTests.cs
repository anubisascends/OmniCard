using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the bottom line ("CRU038 …", "EN | PEN210 …") and the pitch strip of real Flesh and Blood
/// fi-8170 scans. Fixtures keep the top and bottom 12% of each scan stacked ("{scan}-{number}_{width}x{height}.jpg")
/// and are pasted back into a blank canvas of the original size, since the reader works in fractions of the card.
/// They cover the centred 2020-24 line (common and rare icons, a gold Light frame) and the left-aligned 2025 one,
/// with 8 and 9 that the letter pass reads as S / 0. A line's number only has to be among the reads: the catalog
/// picks between them (FleshAndBloodService).
/// </summary>
public class FleshAndBloodCodeOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "FleshAndBloodCode");

    internal static SKBitmap ScanFromFixture(string scan)
    {
        var path = Directory.GetFiles(DataDir, $"{scan}-*.jpg").Single();
        var size = Path.GetFileNameWithoutExtension(path).Split('_')[1].Split('x').Select(int.Parse).ToArray();
        var canvas = ImageOps.Create(size[0], size[1], SKColors.White);
        using var strips = ImageOps.Decode(File.ReadAllBytes(path));
        var band = strips.Height / 2;
        using var top = ImageOps.Crop(strips, new System.Drawing.Rectangle(0, 0, strips.Width, band));
        using var bottom = ImageOps.Crop(strips, new System.Drawing.Rectangle(0, band, strips.Width, band));
        ImageOps.DrawOver(canvas, top, 0, 0);
        ImageOps.DrawOver(canvas, bottom, 0, size[1] - band);
        return canvas;
    }

    public static TheoryData<string, string, string?, string> Samples => new()
    {
        { "0001", "CRU038", null, "Red" },      // 2021 centred line, common icon
        { "0309", "WTR054", null, "Red" },      // rare (blue) icon
        { "0313", "IAR215", "EN", "Red" },      // 2026 left-aligned line
        { "0028", "PEN089", "EN", "Red" },      // 8 and 9: read again as digits only
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void ReadsNumberLanguageAndPitch(string scan, string number, string? language, string pitch)
    {
        using var canvas = ScanFromFixture(scan);
        using var service = LorcanaCodeOcrTests.CreateService();

        var (code, reads) = service.ReadFleshAndBloodCodeWithReads(ImageOps.EncodePng(canvas));
        output.WriteLine($"numbers: {string.Join(", ", code.Numbers)}; reads: {string.Join(" | ", reads)}");

        Assert.Contains(number, code.Numbers);
        Assert.Equal(language, code.Language);
        Assert.Equal(pitch, code.Pitch);
    }

    /// <summary>Lines the reads get wrong (MON081 as MON051, PEN090 as PEN050: the catalog's digit look-alikes and
    /// the image fix those) or not at all still give the pitch, which moves an image match to the right colour.</summary>
    [Theory]
    [InlineData("0500", "Red")]        // gold Light frame
    [InlineData("0838", "Yellow")]
    [InlineData("0991", "Yellow")]
    public void ReadsPitch(string scan, string pitch)
    {
        using var canvas = ScanFromFixture(scan);
        using var service = LorcanaCodeOcrTests.CreateService();

        Assert.Equal(pitch, service.ReadFleshAndBloodCodeWithReads(ImageOps.EncodePng(canvas)).Code.Pitch);
    }

    [Fact]
    public void BlankCard_ReadsNothing()
    {
        using var blank = ImageOps.Create(770, 1060, SKColors.White);
        using var service = LorcanaCodeOcrTests.CreateService();

        var code = service.ReadFleshAndBloodCodeWithReads(ImageOps.EncodePng(blank)).Code;

        Assert.Empty(code.Numbers);
        Assert.Null(code.Pitch);
    }
}
