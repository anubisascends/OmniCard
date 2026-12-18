using System.Text.RegularExpressions;

namespace OmniCard.Imaging;

/// <summary>
/// Flesh and Blood prints its identity on the bottom line of the black frame: the rarity icon, then the card's
/// number — set prefix + three digits, "CRU038", "1HP123" — then the artist and the copyright. Up to 2024 the line is
/// centred ("(C) CRU038 bimawithpencil © 2021 Legend Story Studios"); from 2025 it starts at the left and carries
/// the language ("(C) EN | PEN210 Mariusz Gandzel … © 2025 Legend Story Studios"). The number names the printing
/// (each pitch colour has its own), so the line is read from a few wide crops that cover both layouts and the
/// reads vote (see <c>OcrMatchingService.ReadFleshAndBloodCodeAsync</c>).
/// </summary>
public static partial class FleshAndBloodCodeReader
{
    /// <summary>Where the line is looked for (fractions of the card): the bottom band, wide enough for both the
    /// centred and the left-aligned layout, tall enough for scans framed a little differently. It also catches the
    /// bottom of the text box and the frame's bevels, which <see cref="FindLine"/> leaves out.</summary>
    internal static readonly (double X, double Y, double W, double H) SearchArea = (0.04, 0.912, 0.76, 0.066);

    // A pixel is ink when its darkest channel is above this: the line's white letters, not the coloured rarity
    // icon or the dark frame.
    internal const int InkLevel = 150;

    /// <summary>
    /// The rows and columns of the text line inside <see cref="SearchArea"/>'s crop (BGRA, <paramref name="width"/>
    /// × <paramref name="height"/>), or null when there is none. Text rows are told apart by how often they go
    /// from dark to ink across the crop: many times through letters, a few times through a bevel, hardly at all
    /// through the solid white text box. The band is the run of busy rows around the busiest, a pixel or two
    /// wider; the columns run from its first ink to its last.
    /// </summary>
    internal static (int X, int Y, int Width, int Height)? FindLine(byte[] bgra, int width, int height)
    {
        if (width < 20 || height < 8) return null;
        var crossings = new int[height];
        for (var y = 0; y < height; y++)
        {
            var wasInk = true;
            for (var x = 0; x < width; x++)
            {
                var ink = IsInk(bgra, (y * width + x) * 4);
                if (ink && !wasInk) crossings[y]++;
                wasInk = ink;
            }
        }
        // A row counts by the quietest of it and its neighbours: a lone dotted row (the edge of the text box, a
        // bevel's texture) can cross more often than any text row, but its neighbours don't.
        var steady = new int[height];
        for (var y = 1; y < height - 1; y++)
            steady[y] = Math.Min(crossings[y - 1], Math.Min(crossings[y], crossings[y + 1]));
        var busiest = Array.IndexOf(steady, steady.Max());
        var min = Math.Max(8, steady[busiest] * 35 / 100);
        if (steady[busiest] < 12) return null;
        int top = busiest, bottom = busiest;
        while (top > 0 && crossings[top - 1] >= min) top--;
        while (bottom < height - 1 && crossings[bottom + 1] >= min) bottom++;
        // Letters' tops and bottoms cross less often than their middles: take two more rows each way.
        top = Math.Max(0, top - 2);
        bottom = Math.Min(height - 1, bottom + 2);

        int left = width, right = -1;
        for (var y = top; y <= bottom; y++)
            for (var x = 0; x < width; x++)
                if (IsInk(bgra, (y * width + x) * 4)) { left = Math.Min(left, x); right = Math.Max(right, x); }
        if (right < left) return null;
        var pad = Math.Max(2, (bottom - top + 1) / 3);
        left = Math.Max(0, left - pad);
        right = Math.Min(width - 1, right + pad);
        return (left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>Where the pitch strip is looked for (fractions of the card): the coloured line along the top of the
    /// title bar, red / yellow / blue by pitch, away from the frame's corners.</summary>
    internal static readonly (double X, double Y, double W, double H) PitchArea = (0.28, 0.035, 0.44, 0.045);

    /// <summary>
    /// The pitch colour of the strip in <see cref="PitchArea"/>'s crop (BGRA): "Red", "Yellow", "Blue", or null when
    /// there is no clear strip (heroes, equipment, a frame that hides it). The strip is the row (with its neighbours)
    /// whose pixels are most often strongly coloured; it must be coloured three quarters of the way across, and
    /// three quarters of it one hue.
    /// </summary>
    internal static string? ReadPitch(byte[] bgra, int width, int height)
    {
        if (width < 20 || height < 3) return null;
        var bestRow = -1; var bestCount = 0;
        for (var y = 0; y < height; y++)
        {
            var count = 0;
            for (var x = 0; x < width; x++) if (Hue(bgra, (y * width + x) * 4) is not null) count++;
            if (count > bestCount) { bestCount = count; bestRow = y; }
        }
        if (bestRow < 0 || bestCount < width * 3 / 4) return null;

        var votes = new Dictionary<string, int>();
        var total = 0;
        for (var y = Math.Max(0, bestRow - 1); y <= Math.Min(height - 1, bestRow + 1); y++)
            for (var x = 0; x < width; x++)
            {
                if (Hue(bgra, (y * width + x) * 4) is not { } hue) continue;
                total++;
                var pitch = hue < 20 || hue > 330 ? "Red" : hue is > 35 and < 95 ? "Yellow" : hue is > 180 and < 260 ? "Blue" : null;
                if (pitch is not null) votes[pitch] = votes.GetValueOrDefault(pitch) + 1;
            }
        if (votes.Count == 0) return null;
        var top = votes.MaxBy(v => v.Value);
        return top.Value * 4 >= total * 3 ? top.Key : null;
    }

    // The hue (degrees) of a strongly coloured, not dark pixel; null otherwise.
    private static double? Hue(byte[] bgra, int i)
    {
        double b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        if (max < 90 || (max - min) / max < 0.45) return null;
        var d = max - min;
        var h = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
        return (h * 60 + 360) % 360;
    }

    private static bool IsInk(byte[] bgra, int i) => Math.Min(bgra[i], Math.Min(bgra[i + 1], bgra[i + 2])) > InkLevel;

    /// <summary>Characters the line can hold: the number, the language, the artist's name and the copyright.</summary>
    internal const string Whitelist = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz|-. ";

    // Languages the line can carry ("EN | PEN210").
    private static readonly HashSet<string> Languages =
        new(StringComparer.Ordinal) { "EN", "DE", "FR", "ES", "IT", "JA", "JP", "ZH", "PT", "KO" };

    // A number as read: a prefix of letters/digits, then three digit-like characters, as one word. Letters
    // that look like digits are taken as digits in the three (see Digits).
    [GeneratedRegex(@"(?<![A-Za-z0-9])([A-Za-z0-9]{2,5})([0-9ODQoIliZzSsGbBg]{3})(?![A-Za-z0-9])")]
    private static partial Regex NumberPattern();

    // A number read in two pieces: "WT R066", "UP R133". The pieces are joined and read again.
    [GeneratedRegex(@"(?<![A-Za-z0-9])([A-Z0-9]{1,3}) ([A-Z0-9]{1,3}[0-9ODQoIliZzSsGbBg]{3})(?![A-Za-z0-9])")]
    private static partial Regex SplitNumberPattern();

    // "EN |" / "EN I" / "EN l" before the number.
    [GeneratedRegex(@"(?<![A-Za-z])([A-Z]{2})\s*[|Il1]\s*[A-Z0-9]")]
    private static partial Regex LanguagePattern();

    /// <summary>The numbers one read of the line could be, best first: the prefix as read, then shorter ones
    /// (the rarity icon can read as a letter glued to the front: "CCRU038"). A read without a letter in the prefix,
    /// or with only digits, is not a number ("2021" of the copyright never has the shape).</summary>
    public static IReadOnlyList<string> Numbers(string? text)
    {
        var found = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return found;
        Collect(text, found);
        Collect(SplitNumberPattern().Replace(text, "$1$2"), found);
        return found;
    }

    private static void Collect(string text, List<string> found)
    {
        foreach (Match m in NumberPattern().Matches(text))
        {
            // Without a real digit the three must be capitals: "PENOOS" (PEN005) is a number, "Lobs" of a name
            // isn't. The prefix is compared upper case (a lower-case read is a letter or a look-alike all the
            // same: "tAR100").
            if (!m.Groups[2].Value.Any(char.IsDigit) && !m.Value.All(char.IsUpper)) continue;
            var prefix = m.Groups[1].Value.ToUpperInvariant();
            var digits = Digits(m.Groups[2].Value);
            for (var start = 0; prefix.Length - start >= 2; start++)
            {
                var p = prefix[start..];
                if (p.Length > 4 || !p.Any(char.IsLetter)) continue;
                var number = p + digits;
                if (!found.Contains(number)) found.Add(number);
            }
        }
    }

    /// <summary>The language printed before the number ("EN | PEN210"), or null (older frames print none).</summary>
    public static string? Language(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (Match m in LanguagePattern().Matches(text))
            if (Languages.Contains(m.Groups[1].Value)) return m.Groups[1].Value;
        return null;
    }

    private static string Digits(string token) => new(token.Select(c => c switch
    {
        'O' or 'D' or 'Q' or 'o' => '0', 'I' or 'l' or 'i' => '1', 'Z' or 'z' => '2', 'S' or 's' => '5',
        'G' or 'b' => '6', 'B' => '8', 'g' => '9', _ => c,
    }).ToArray());
}
