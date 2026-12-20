using OmniCard.Imaging;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Engine-backed: read the number on a Gundam Card Game card's top-right tab. Fixtures are the top right of fi-8170
/// scans brought into the reference layout (x from 0.70, y to 0.085 of the card; named
/// "{number}-{card}_{width}x{height}.png"), pasted back onto a blank card of that size since the reader works in
/// fractions of the card. They cover the long set numbers ("GD03-122"), starter decks (whose "ST09" the condensed
/// print turns into "5103"), a resource ("R-025") and the tab's black and slate-blue colours.
/// </summary>
public class GundamNumberOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "GundamCode");

    private static SKBitmap CardFromFixture(string name)
    {
        var path = Directory.GetFiles(DataDir, $"{name}_*.png").Single();
        var size = Path.GetFileNameWithoutExtension(path).Split('_')[1].Split('x').Select(int.Parse).ToArray();
        var card = ImageOps.Create(size[0], size[1], SKColors.White);
        using var corner = ImageOps.Decode(File.ReadAllBytes(path));
        ImageOps.DrawOver(card, corner, (int)(0.70 * size[0]), 0);
        return card;
    }

    public static TheoryData<string, string> Samples => new()
    {
        { "GD03-122-veteran-tactics", "GD03-122" },
        { "GD03-063-0-gundam", "GD03-063" },
        { "GD03-083-aeu-hellion", "GD03-083" },
        { "GD02-116-comrades-come-first", "GD02-116" },
        { "R-025-resource", "R-025" },
        { "ST14-004-geara-doga", "ST14-004" },
        { "ST09-008-shinn-asuka", "ST09-008" },
        { "ST07-010-tieria-erde", "ST07-010" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void ReadsTheNumber(string fixture, string number)
    {
        using var card = CardFromFixture(fixture);
        using var service = LorcanaCodeOcrTests.CreateService();

        var (numbers, reads) = service.ReadGundamNumbersWithReads(ImageOps.EncodePng(card));
        output.WriteLine($"numbers: {string.Join(", ", numbers)}");
        output.WriteLine($"reads: {string.Join(" | ", reads)}");

        // The catalog takes the first read it holds whose art looks like the scan, so the number must be among the
        // reads; look-alike readings the catalog doesn't hold ("SD03-122", "D03-122") may come before it.
        Assert.Contains(number, numbers);
    }

    [Fact]
    public void BlankCard_ReadsNothing()
    {
        using var card = ImageOps.Create(769, 1061, SKColors.White);
        using var service = LorcanaCodeOcrTests.CreateService();
        Assert.Empty(service.ReadGundamNumbersWithReads(ImageOps.EncodePng(card)).Numbers);
    }

    [Fact]
    public void LandscapeImage_IsNotRead()
    {
        using var card = ImageOps.Create(1061, 769, SKColors.White);
        using var service = LorcanaCodeOcrTests.CreateService();
        Assert.Empty(service.ReadGundamNumbersWithReads(ImageOps.EncodePng(card)).Numbers);
    }
}

/// <summary>How an OCR read becomes Gundam card numbers (<see cref="GundamNumberReader"/>).</summary>
public class GundamNumberReaderTests
{
    [Theory]
    [InlineData("GD03-083", "GD03-083")]
    [InlineData("GD03-0838", "GD03-083")]   // the rarity box's edge read as one more digit
    [InlineData("6003-083", "GD03-083")]    // G read as 6, D as 0
    [InlineData("G003-083", "GD03-083")]
    [InlineData("5003-083", "GD03-083")]    // G read as 5
    [InlineData("GD03-O83", "GD03-083")]    // a 0 read as O
    [InlineData("GDO3-083", "GD03-083")]    // the set's 0 read as O
    [InlineData("S109-008", "ST09-008")]    // ST read as S1
    [InlineData("5109-008", "ST09-008")]
    [InlineData("STI4-014", "ST14-014")]    // the set's 1 read as I
    [InlineData("R-0258", "R-025")]
    [InlineData("N R-028", "R-028")]
    [InlineData("EXB-002", "EXB-002")]
    [InlineData("T-030", "T-030")]
    [InlineData("7 GD03-078 0", "GD03-078")]
    // As the Tesseract of Ubuntu's libtesseract5 reads the ST14-004 fixture (CI): S+T read as "S57", 0 as U.
    [InlineData("3 14-UU4 | 3114-UU5 | 14-UU4 | S5714-004 | N", "ST14-004")]
    [InlineData("3114-UU4", "ST14-004")]
    [InlineData("ST14-UU4", "ST14-004")]
    public void Numbers_TakeTheNumberAndItsLookalikes(string read, string expected) =>
        Assert.Contains(expected, GundamNumberReader.Numbers(read));

    [Theory]
    [InlineData("")]
    [InlineData("C 1")]
    [InlineData("GD03")]
    [InlineData("03-1")]
    public void Numbers_NothingCodeShaped_IsNothing(string read) => Assert.Empty(GundamNumberReader.Numbers(read));

    [Fact]
    public void Numbers_AsReadFirst() => Assert.Equal("GD03-083", GundamNumberReader.Numbers("GD03-083")[0]);
}
