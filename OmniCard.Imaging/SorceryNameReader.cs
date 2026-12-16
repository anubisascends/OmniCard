namespace OmniCard.Imaging;

/// <summary>
/// Where a Sorcery: Contested Realm card prints its name. The cards print no set code or number; the name is
/// the only text that identifies them.
/// <list type="bullet">
/// <item><b>Spells, Avatars, tokens</b> (portrait): centred in the title bar along the top, between the cost and
/// threshold symbols on the left and the power box on the right.</item>
/// <item><b>Sites</b> (landscape cards): in the bar along the bottom, followed by the type line ("Arid Desert - An
/// Ordinary Site of ruin"). Scanned portrait, the bar runs down the left edge and the name reads top to bottom;
/// the card is turned to landscape (<see cref="ToPortrait"/>, then a quarter turn back) to read it.</item>
/// </list>
/// A card fed upside down puts both on the opposite side, so every region is also read with the card turned
/// half way (<see cref="Orientations"/>). The reads go to the catalog as they are; it decides which named a card
/// (<c>SorceryNameMatcher</c>). Regions are fractions of the card (after a scanner-bed margin is trimmed),
/// measured on TCGplayer's catalog images (portrait Alpha/Beta/Gothic, landscape Arthurian Legends Sites) and on
/// fi-8170 scans (Arthurian Legends, Sites taken in portrait).
/// </summary>
public static class SorceryNameReader
{
    /// <summary>The title bar's text, inside the cost/threshold symbols and the power box: as framed on TCGplayer's
    /// images, then tighter, inside the bar as a fi-8170 frames the card (the bar starts ~4% down; the first crop
    /// takes in art above it, which floods the light-ink mask on a bright picture).</summary>
    internal static readonly (double X, double Y, double W, double H)[] TitleRegions =
    [
        (0.19, 0.022, 0.65, 0.076),
        (0.19, 0.047, 0.65, 0.052),
    ];

    /// <summary>A Site's name line in its bottom bar (the card landscape), clear of the rules text under it and the
    /// threshold symbol at its right end.</summary>
    internal static readonly (double X, double Y, double W, double H) SiteNameRegion = (0.08, 0.815, 0.79, 0.078);

    /// <summary>The card as scanned, then turned half way (fed upside down).</summary>
    internal static readonly int[] Orientations = [0, 180];

    /// <summary>Upscaled width (pixels, along the text) each crop is read at.</summary>
    internal const int ReadWidth = 1400;

    /// <summary>Clockwise quarter turns that bring an image to portrait: a landscape image (a Site photographed or
    /// stored landscape, bar along the bottom) is turned so its bar runs down the left edge, as a portrait scan of
    /// a Site has it.</summary>
    public static int ToPortrait(int width, int height) => width > height ? 90 : 0;

    /// <summary>A read worth passing on: some letters, not just frame noise.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var line = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return line.Count(char.IsLetter) >= 3 ? line : null;
    }
}
