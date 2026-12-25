using OmniCard.Imaging;
using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;
using SkiaSharp;
using Xunit.Abstractions;

namespace OmniCard.Tests.Services.Matching;

/// <summary>
/// Reads the number on the tab at the bottom right of a Dragon Ball Super CCG card. Fixtures are the lower right corner
/// (x from 0.76, y from 0.92 of the card, 0.88 of a sideways one; named "{number}-{card}_{width}x{height}.png"), pasted
/// back onto a blank card of the original size since the reader works in fractions of the card: TCGplayer's card images,
/// read as they are and in the reference scan layout, and real 300 dpi scans (batch "DBSuper", 2026-12-24).
/// </summary>
public class DragonBallSuperNumberOcrTests(ITestOutputHelper output)
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "TestData", "DragonBallSuperCode");

    /// <summary>The card resized into the reference scan layout: the size a scanner gives it, bed around it.</summary>
    internal static byte[] InScanLayout(SKBitmap card)
    {
        var layout = ScanLayout.For(CardGame.DragonBallSuper);
        using var scan = ImageOps.Create(layout.Width, layout.Height, new SKColor(ScanLayout.BedGrey, ScanLayout.BedGrey, ScanLayout.BedGrey));
        using var body = ImageOps.Resize(card, layout.CardWidthPx, layout.CardHeightPx);
        ImageOps.DrawOver(scan, body, ScanLayout.PadLeft, ScanLayout.PadTop);
        return ImageOps.EncodePng(scan);
    }

    internal static SKBitmap CardFromFixture(string name)
    {
        var path = Directory.GetFiles(DataDir, $"{name}_*.png").Single();
        var size = Path.GetFileNameWithoutExtension(path).Split('_')[1].Split('x').Select(int.Parse).ToArray();
        var card = ImageOps.Create(size[0], size[1], SKColors.White);
        using var corner = ImageOps.Decode(File.ReadAllBytes(path));
        ImageOps.DrawOver(card, corner, (int)(0.76 * size[0]), (int)((size[0] > size[1] ? 0.88 : 0.92) * size[1]));
        return card;
    }

    [Theory]
    [InlineData("BT14-041-battle", "BT14-041")]
    [InlineData("BT17-130-black-extra", "BT17-130")]
    [InlineData("BT17-002-leader-awakened", "BT17-002")]
    [InlineData("BT17-002-leader-front", "BT17-002")]
    [InlineData("SD18-03-starter", "SD18-03")]
    [InlineData("EX22-02-z-leader", "EX22-02")]
    [InlineData("P-554-promo", "P-554")]
    [InlineData("DB2-126-yellow", "DB2-126")]
    [InlineData("BT25-144-dbr", "BT25-144")]
    public void ReadsTheNumber(string fixture, string number)
    {
        using var card = CardFromFixture(fixture);
        AssertReads(card, number);
        using var scan = ImageOps.Decode(InScanLayout(card));
        AssertReads(scan, number);
    }

    // Tesseract read next to none of these: the art around the tab, a yellow tab's halftone dots, and the line squeezed
    // to make room for "UC".
    [Theory]
    [InlineData("BT20-102-scan-yellow", "BT20-102")]
    [InlineData("BT20-085-scan-yellow-uc", "BT20-085")]
    [InlineData("BT16-010-scan-red-uc", "BT16-010")]
    [InlineData("BT20-146-scan-two-colour", "BT20-146")]
    [InlineData("BT20-123-scan-black", "BT20-123")]
    [InlineData("BT16-093-scan-yellow-extra", "BT16-093")]
    [InlineData("BT20-046-scan-blue", "BT20-046")]
    [InlineData("BT22-060-scan-sideways", "BT22-060")]
    public void ReadsTheNumber_OnRealScans(string fixture, string number)
    {
        using var card = CardFromFixture(fixture);
        AssertReads(card, number);
        // The tab only reads the right way round.
        foreach (var turn in new[] { 90, 180, 270 })
        {
            using var turned = ImageOps.Rotate(card, turn);
            Assert.Empty(DragonBallSuperNumberReader.Read(turned).Numbers);
        }
    }

    private void AssertReads(SKBitmap card, string number)
    {
        var read = DragonBallSuperNumberReader.Read(card);
        output.WriteLine($"{string.Join(", ", read.Numbers)}  ({read.Agreement:F2}{(read.IsSure ? ", sure" : "")})");
        Assert.Equal(number, read.Numbers.FirstOrDefault());
        Assert.True(read.IsSure);
    }

    [Theory]
    [InlineData(430, 600)]
    [InlineData(600, 430)]
    [InlineData(20, 30)]
    public void Blank_ReadsNothing(int width, int height)
    {
        using var card = ImageOps.Create(width, height, SKColors.White);
        Assert.Empty(DragonBallSuperNumberReader.Read(card).Numbers);
    }
}
