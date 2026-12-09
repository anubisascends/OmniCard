using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the bottom-right code line ("TWI • EN [rarity] 080/257") from real Star Wars: Unlimited
/// fi-8170 scans. Fixtures are the bottom tenth of each scan (named "{name}_{scan width}x{scan height}.png"),
/// pasted back into a blank canvas of the original size since the reader works in fractions of the card; the
/// sideways base keeps its right edge ("…_right.png"). They cover every set's code (TS26, SOR, SHD, TWI, JTL,
/// LOF, SEC, LAW), padded and unpadded numbers, and two cards whose leading digit one pass drops ("17/84",
/// "77/84") — the right number must then still be among the alternates.
/// </summary>
public class StarWarsUnlimitedCodeOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "StarWarsUnlimitedCode");

    internal static OcrMatchingService CreateService() =>
        new(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            NullLogger<OcrMatchingService>.Instance);

    internal static SKBitmap ScanFromFixture(string name)
    {
        var path = Directory.GetFiles(DataDir, $"{name}_*.png").Single();
        var parts = Path.GetFileNameWithoutExtension(path).Split('_');
        var size = parts[1].Split('x').Select(int.Parse).ToArray();
        var scan = ImageOps.Create(size[0], size[1], SKColors.White);
        using var strip = ImageOps.Decode(File.ReadAllBytes(path));
        if (parts.Length > 2 && parts[2] == "right")
            ImageOps.DrawOver(scan, strip, size[0] - strip.Width, 0);
        else
            ImageOps.DrawOver(scan, strip, 0, size[1] - strip.Height);
        return scan;
    }

    public static TheoryData<string, string, string> Samples => new()
    {
        { "ts26-16-king-katuunko", "TS26", "16/84" },
        { "twi-080", "TWI", "80/257" },
        { "jtl-191", "JTL", "191/262" },
        { "jtl-71", "JTL", "71/262" },
        { "jtl-229", "JTL", "229/262" },
        { "sor-038", "SOR", "38/252" },
        { "sor-092", "SOR", "92/252" },
        { "law-097", "LAW", "97/264" },
        { "sec-215", "SEC", "215/264" },
        { "sec-91", "SEC", "91/264" },
        { "shd-029", "SHD", "29/262" },
        { "shd-071", "SHD", "71/262" },
        { "lof-110", "LOF", "110/264" },
        { "ts26-17", "TS26", "17/84" },
        { "ts26-77", "TS26", "77/84" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void ReadsSetLanguageAndNumber(string fixture, string set, string number)
    {
        using var scan = ScanFromFixture(fixture);
        using var service = CreateService();

        var (code, reads) = service.ReadStarWarsUnlimitedCodeWithReads(ImageOps.EncodePng(scan));
        output.WriteLine($"{code.SetCode} {code.Language} {code.CatalogNumber} alt [{string.Join(", ", code.AlternateNumbers)}]");
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        Assert.Equal(set, code.SetCode);
        Assert.Equal("EN", code.Language);
        Assert.Contains(number, code.AlternateNumbers.Prepend(code.CatalogNumber));
    }

    [Fact]
    public void Token_ReadsItsSet()
    {
        using var scan = ScanFromFixture("ts26-token-t3");
        using var service = CreateService();

        var (code, reads) = service.ReadStarWarsUnlimitedCodeWithReads(ImageOps.EncodePng(scan));
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        Assert.Equal("TS26", code.SetCode);
        // A token's "T3/T4" names no catalog card in Twin Suns; whatever is read must not look like a card number.
        Assert.True(code.Number is null || code.Number.StartsWith('T'), code.CatalogNumber);
    }

    [Fact]
    public void SidewaysBase_ReadsOnceTurned()
    {
        using var scan = ScanFromFixture("ts26-10-base-sideways");
        using var turned = ImageOps.Rotate(scan, 90);
        using var service = CreateService();

        var (upright, _) = service.ReadStarWarsUnlimitedCodeWithReads(ImageOps.EncodePng(scan));
        var (code, reads) = service.ReadStarWarsUnlimitedCodeWithReads(ImageOps.EncodePng(turned));
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        Assert.Null(upright.Number);
        Assert.Equal("TS26", code.SetCode);
        Assert.Contains("10/84", code.AlternateNumbers.Prepend(code.CatalogNumber));
    }

    [Fact]
    public void BlankCard_ReadsNothing()
    {
        using var blank = ImageOps.Create(768, 1055, SKColors.White);
        using var service = CreateService();

        var (code, _) = service.ReadStarWarsUnlimitedCodeWithReads(ImageOps.EncodePng(blank));

        Assert.Null(code.Number);
        Assert.Null(code.SetCode);
    }
}
