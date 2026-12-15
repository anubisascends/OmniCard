using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the bottom-left code line ("[J] [POR EN] 051/088 [rarity]") from real fi-8170 scans of
/// Scarlet &amp; Violet and Mega Evolution cards. Fixtures are the bottom-left of each scan (the lowest 15%, the
/// left 45%; named "{set}-{number}-{card}_{scan width}x{scan height}.png"), pasted back into a blank canvas of the
/// original size since the reader works in fractions of the card. They cover the black box with a dark number,
/// a dark box outlined in white with the number white on a dark band (Skorupi), a white box with the number on a
/// white backing (Rattata), an energy's lone number, a set code whose thin "I" is lost ("CR"), and italic "1"s that
/// Tesseract reads as "7" (Eldegoss 011, Area Zero Underdepths 131, Octillery 017).
/// <para>An expected set "A|B" takes either read: whether Tesseract keeps a thin "I" differs between engine
/// builds (Windows reads Octillery's "CRI", the Linux distribution's Tesseract "CR"). Both resolve to the same set
/// downstream (<c>PokemonServiceTests</c>: "CR" with a total of 86 is Crimson Invasion).</para>
/// </summary>
public class PokemonCodeOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "PokemonCode");

    internal static OcrMatchingService CreateService() =>
        new(new PerceptualHashService(NullLogger<PerceptualHashService>.Instance),
            NullLogger<OcrMatchingService>.Instance);

    internal static SKBitmap ScanFromFixture(string name)
    {
        var path = Directory.GetFiles(DataDir, $"{name}_*.png").Single();
        var size = Path.GetFileNameWithoutExtension(path).Split('_')[1].Split('x').Select(int.Parse).ToArray();
        var scan = ImageOps.Create(size[0], size[1], SKColors.White);
        using var strip = ImageOps.Decode(File.ReadAllBytes(path));
        ImageOps.DrawOver(scan, strip, 0, (int)(0.85 * size[1]));
        return scan;
    }

    public static TheoryData<string, string, string> Samples => new()
    {
        { "por-043-barbaracle", "POR", "43/88" },
        { "por-051-skorupi", "POR", "51/88" },
        { "por-060-rattata", "POR", "60/88" },
        { "cri-079", "CR", "79/86" },
        { "mee-001-grass-energy", "MEE", "1" },
        { "scr-011-eldegoss", "SCR", "11/142" },
        { "scr-131-area-zero-underdepths", "SCR", "131/142" },
        { "cri-017-octillery", "CRI|CR", "17/86" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void ReadsSetAndNumber(string fixture, string set, string number)
    {
        using var scan = ScanFromFixture(fixture);
        using var service = CreateService();

        var (code, reads) = service.ReadPokemonCodeWithReads(ImageOps.EncodePng(scan));
        output.WriteLine($"{code.SetCode} {code.Language} {code.CatalogNumber} (alternates {string.Join(", ", code.AlternateNumbers)}); reads: {string.Join(" | ", reads)}");

        Assert.Contains(code.SetCode, set.Split('|'));
        Assert.Equal(number, code.CatalogNumber);
    }

    [Fact]
    public void BlankCard_ReadsNothing()
    {
        using var blank = ImageOps.Create(772, 1055, SKColors.White);
        using var service = CreateService();

        var (code, _) = service.ReadPokemonCodeWithReads(ImageOps.EncodePng(blank));

        Assert.Null(code.SetCode);
        Assert.Null(code.Number);
    }

    [Fact]
    public void LandscapeScan_ReadsNothing()
    {
        using var scan = ScanFromFixture("por-043-barbaracle");
        using var landscape = ImageOps.Create(scan.Height, scan.Width, SKColors.White);
        ImageOps.DrawOver(landscape, scan, 0, 0);
        using var service = CreateService();

        var (code, _) = service.ReadPokemonCodeWithReads(ImageOps.EncodePng(landscape));

        Assert.Null(code.SetCode);
    }
}
