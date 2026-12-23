using OmniCard.Shared.Cards;

namespace OmniCard.Imaging.Scanning;

/// <summary>
/// The reference scan layout every OCR region (fractions of the whole image) is calibrated on: what the
/// Ricoh / Fujitsu fi-8170 writes through PaperStream at 300 dpi with Cropping ▸ Automatic Size,
/// Background White, Output Size ▸ Margin 1 mm. Measured as medians over the 62 dark-bordered cards of
/// <c>OmniCard.Tests/TestData/ScannerMargins/Ricoh</c> (Lorcana, Riftbound, FFTCG, MTG …): a 63 × 88 mm card
/// body comes out 742 × 1048 px (the feed stretches cards ~0.9% lengthwise), with 15 px of bed on the left,
/// none above (the leading edge sits flush), 12 px on the right and 13 px below. The SPA's camera capture
/// (<c>ClientApp/src/utils/cardDetect.ts</c> ▸ <c>scanLayoutFor</c>) cuts cards into exactly this layout, since
/// captures are matched as they are (scanner profile <c>reference</c>): keep the two in step
/// (<c>ScanNormalizerTests.SpaCaptureLayout_MatchesTheReferenceLayout</c> reads the SPA's numbers back).
/// </summary>
public sealed record ScanLayout(double CardWidthMm, double CardHeightMm)
{
    public const double PxPerMmX = 742.0 / 63;
    public const double PxPerMmY = 1048.0 / 88;
    public const int PadLeft = 15;
    public const int PadTop = 0;
    public const int PadRight = 12;
    public const int PadBottom = 13;

    /// <summary>Grey level of the scanner bed around the card (median 217, p10–p90 213–226).</summary>
    public const byte BedGrey = 217;

    /// <summary>The card body's size in reference pixels.</summary>
    public int CardWidthPx => (int)Math.Round(CardWidthMm * PxPerMmX);
    public int CardHeightPx => (int)Math.Round(CardHeightMm * PxPerMmY);

    /// <summary>The whole reference image (card body plus bed).</summary>
    public int Width => PadLeft + CardWidthPx + PadRight;
    public int Height => PadTop + CardHeightPx + PadBottom;

    private static readonly ScanLayout Standard = new(63, 88);
    private static readonly ScanLayout Japanese = new(59, 86);

    /// <summary>Yu-Gi-Oh! cards are 59 × 86 mm; every other supported game's are 63 × 88 mm.</summary>
    public static ScanLayout For(CardGame game) => game == CardGame.YuGiOh ? Japanese : Standard;
}
