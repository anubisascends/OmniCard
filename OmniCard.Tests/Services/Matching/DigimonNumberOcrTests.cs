using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the number at the right end of a Digimon Card Game card's name bar. Fixtures are the lower
/// right of TCGplayer's card images (x from 0.60, y from 0.68 to 0.94 of the card; named
/// "{number}-{card}_{width}x{height}.png"), pasted back onto a blank card of the original size since the reader works
/// in fractions of the card. They cover the old and new frames, dark ink on white and white ink on colour, a
/// starter's two-digit number with the rarity mark just after it, a promo, a Digi-Egg, a Tamer and a gold full art.
/// </summary>
public class DigimonNumberOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "DigimonCode");

    private static SKBitmap CardFromFixture(string name)
    {
        var path = Directory.GetFiles(DataDir, $"{name}_*.png").Single();
        var size = Path.GetFileNameWithoutExtension(path).Split('_')[1].Split('x').Select(int.Parse).ToArray();
        var card = ImageOps.Create(size[0], size[1], SKColors.White);
        using var corner = ImageOps.Decode(File.ReadAllBytes(path));
        ImageOps.DrawOver(card, corner, (int)(0.60 * size[0]), (int)(0.68 * size[1]));
        return card;
    }

    public static TheoryData<string, string> Samples => new()
    {
        { "BT2-020-greymon", "BT2-020" },
        { "ST1-04-agumon", "ST1-04" },
        { "P-115-promo", "P-115" },
        { "BT13-005-digi-egg", "BT13-005" },
        { "EX13-075-tamer", "EX13-075" },
        { "EX7-073-full-art", "EX7-073" },
        { "BT26-039-sunflowmon", "BT26-039" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void ReadsTheNumber(string fixture, string number)
    {
        using var card = CardFromFixture(fixture);
        using var service = LorcanaCodeOcrTests.CreateService();

        var (numbers, reads) = service.ReadDigimonNumbersWithReads(ImageOps.EncodePng(card));
        output.WriteLine($"numbers: {string.Join(", ", numbers)}");
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        // The catalog takes the first read it holds; among these, only the right number with a stray glyph around it
        // (the rarity mark after a two-digit one: "ST1-040"; a frame glyph before the prefix: "AEX7-073", "AEX7-07"),
        // which the catalog doesn't hold, may come before it.
        var at = numbers.IndexOf(number);
        Assert.True(at >= 0, $"{number} not among {string.Join(", ", numbers)}");
        Assert.All(numbers.Take(at), n =>
            Assert.True(n.Contains(number) || (n.Length >= number.Length && n.Contains(number[..^1])), n));
    }

    [Fact]
    public void BlankCard_ReadsNothing()
    {
        using var card = ImageOps.Create(430, 600, SKColors.White);
        using var service = LorcanaCodeOcrTests.CreateService();
        Assert.Empty(service.ReadDigimonNumbersWithReads(ImageOps.EncodePng(card)).Numbers);
    }

    [Fact]
    public void LandscapeImage_IsNotRead()
    {
        using var card = ImageOps.Create(600, 430, SKColors.White);
        using var service = LorcanaCodeOcrTests.CreateService();
        Assert.Empty(service.ReadDigimonNumbersWithReads(ImageOps.EncodePng(card)).Numbers);
    }
}

/// <summary>How an OCR read becomes Digimon card numbers (<see cref="DigimonNumberReader"/>).</summary>
public class DigimonNumberReaderTests
{
    [Theory]
    [InlineData("BT1-065", "BT1-065")]
    [InlineData("Mushroomon BT1-065 C", "BT1-065")]
    [InlineData("EX13-005 U 06", "EX13-005")]
    [InlineData("ST1-04", "ST1-04")]
    [InlineData("P-115", "P-115")]
    [InlineData("LM-021", "LM-021")]
    [InlineData("BT1 - 065", "BT1-065")]
    [InlineData("BT1-O65", "BT1-065")]   // a 0 read as O
    [InlineData("BTI-065", "BT1-065")]   // the set's 1 read as I
    [InlineData("EXI3-005", "EX13-005")]
    [InlineData("8T1-065", "BT1-065")]   // B read as 8
    [InlineData("BT01-065", "BT1-065")]  // no leading zero in the set's number
    [InlineData("SD01-03", "SD01-03")]   // the newer products print one
    [InlineData("ED01-01 R 06", "ED01-01")]
    [InlineData("AEX7-073", "EX7-073")]  // a frame glyph read before the prefix (Linux Tesseract)
    [InlineData("ABT1-065", "BT1-065")]
    [InlineData("IP-115", "P-115")]
    public void Numbers_TheReadingAmongThem(string text, string expected) =>
        Assert.Contains(expected, DigimonNumberReader.Numbers(text));

    [Fact]
    public void Numbers_AsReadFirst()
    {
        Assert.Equal("BT1-065", DigimonNumberReader.Numbers("BT1-065")[0]);
        Assert.Equal("BT26-039", DigimonNumberReader.Numbers("In-Training BT26-039 C 06")[0]);
        // A set number read with a leading zero: as read first (SD01-03 Liskmon), then without (a BT1 read as BT01).
        Assert.Equal(["SD01-03", "SD1-03"], DigimonNumberReader.Numbers("SD01-03").Take(2));
    }

    [Fact]
    public void Numbers_AStrayGlyphAfterTheNumber_TriedAtThreeAndTwoDigits()
    {
        // "ST1-04" followed by its rarity mark read as a 0: the catalog holds only the two-digit number.
        var numbers = DigimonNumberReader.Numbers("ST1-040");
        Assert.Equal(["ST1-040", "ST1-04"], numbers.Take(2));
        // A three-digit number with the mark read after it: three digits first.
        Assert.Equal("BT1-065", DigimonNumberReader.Numbers("BT1-0650")[0]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Lv.3 Mushroomon")]
    [InlineData("In-Training")]       // a hyphenated word isn't a number
    [InlineData("Rookie | Virus")]
    [InlineData("BT1-")]
    public void Numbers_NothingCodeShaped(string? text) => Assert.Empty(DigimonNumberReader.Numbers(text));
}
