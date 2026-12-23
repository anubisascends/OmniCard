using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the bottom-left collector line ("54/204 • EN • 1") from real Disney Lorcana flatbed
/// scans (The First Chapter starter deck). Fixtures are the bottom tenth of each scan (named
/// "{number}-{card}_{scan width}x{scan height}.png"), pasted back into a blank canvas of the original size
/// since the reader works in fractions of the card. They cover one-, two- and three-digit numbers and a
/// read that's often garbled on one of the crops (Mickey Mouse, "J/204").
/// </summary>
public class LorcanaCodeOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "LorcanaCode");

    internal static OcrMatchingService CreateService() =>
        new(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            NullLogger<OcrMatchingService>.Instance);

    internal static SKBitmap ScanFromFixture(string name)
    {
        var path = Directory.GetFiles(DataDir, $"{name}_*.png").Single();
        var size = Path.GetFileNameWithoutExtension(path).Split('_')[1].Split('x').Select(int.Parse).ToArray();
        var scan = ImageOps.Create(size[0], size[1], SKColors.White);
        using var strip = ImageOps.Decode(File.ReadAllBytes(path));
        ImageOps.DrawOver(scan, strip, 0, (int)(0.9 * size[1]));
        return scan;
    }

    public static TheoryData<string, string> Samples => new()
    {
        { "54-rafiki", "54/204" },
        { "36-archimedes", "36/204" },
        { "51-mickey-wayward-sorcerer", "51/204" },
        { "24-timon", "24/204" },
        { "160-triton", "160/204" },
        { "168-fishbone-quill", "168/204" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void ReadsNumberLanguageAndSet(string fixture, string number)
    {
        using var scan = ScanFromFixture(fixture);
        using var service = CreateService();

        var (code, reads) = service.ReadLorcanaCodeWithReads(ImageOps.EncodePng(scan));
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        Assert.Equal(number, code.Number);
        Assert.Equal("EN", code.Language);
        Assert.Equal("1", code.SetCode);
    }

    /// <summary>A Location is a landscape card fed sideways; turned the right way up (wider than tall) its line is
    /// read in the landscape crops. Fixtures are the bottom tenth of fi-8170 scans turned 90°.</summary>
    [Theory]
    [InlineData("34-atlantica-location", "34/204", "9")]
    [InlineData("67-casa-madrigal-location", "67/204", "4")]
    [InlineData("204-the-bayou-location", "204/204", "3")]
    public void Location_TurnedUpright_ReadsInTheLandscapeCrops(string fixture, string number, string set)
    {
        using var scan = ScanFromFixture(fixture);
        Assert.True(scan.Width > scan.Height);
        using var service = CreateService();

        var (code, reads) = service.ReadLorcanaCodeWithReads(ImageOps.EncodePng(scan));
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        Assert.Equal((number, "EN", set), (code.Number, code.Language, code.SetCode));
    }

    [Fact]
    public void BlankCard_ReadsNothing()
    {
        using var blank = ImageOps.Create(768, 1055, SKColors.White);
        using var service = CreateService();

        var (code, _) = service.ReadLorcanaCodeWithReads(ImageOps.EncodePng(blank));

        Assert.Null(code.Number);
        Assert.Null(code.SetCode);
    }
}
