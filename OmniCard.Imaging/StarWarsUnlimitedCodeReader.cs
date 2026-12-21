using System.Text.RegularExpressions;
using OmniCard.Shared.Matching;

namespace OmniCard.Imaging;

/// <summary>
/// Star Wars: Unlimited prints its identity on the bottom-right of the black frame, right of the copyright:
/// <c>TWI • EN [rarity icon] 080/257</c> — set code, language, number over set size (tokens print
/// <c>T1/T4</c>). The set code is TCGplayer's set abbreviation. The text is small, white on black; the rarity
/// icon between the language and the number is a coloured or white shape that OCR turns into junk, and its
/// position shifts with the set code's length. So the line is located on the scan
/// (<see cref="FindSegments"/>: the three runs of bright, unsaturated ink — set + language, icon, number) and
/// each part is read on its own as well as the whole line (see <c>OcrMatchingService.ReadStarWarsUnlimitedCode</c>).
/// Measured on fi-8170 scans: text band y ≈ 0.936–0.960, set + language x ≈ 0.72–0.81, icon ≈ 0.81–0.85,
/// number ≈ 0.85–0.94.
/// </summary>
public static partial class StarWarsUnlimitedCodeReader
{
    /// <summary>Where to look for the line (fractions of the upright card): the bottom-right of the frame,
    /// right of the copyright, with room for framing drift.</summary>
    internal static readonly (double X, double Y, double W, double H) SearchArea = (0.68, 0.915, 0.285, 0.080);

    /// <summary>Whole-line crops used when the line's runs can't be found.</summary>
    internal static readonly (double X, double Y, double W, double H)[] FallbackRegions =
    [
        (0.69, 0.932, 0.265, 0.032),
        (0.69, 0.926, 0.265, 0.044),
    ];

    internal const string LineWhitelist = "0123456789/ABCDEFGHIJKLMNOPQRSTUVWXYZ•·.-* ";
    internal const string NumberWhitelist = "0123456789/TIO";
    internal const string SetWhitelist = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ•·.-* ";

    // Language markers printed on the line (anything else is treated as unread).
    private static readonly HashSet<string> Languages =
        new(StringComparer.Ordinal) { "EN", "FR", "DE", "IT", "ES", "JA", "JP", "ZH", "KO", "PT" };

    // "{SET} [sep] {LANG}": a code of 2–5 letters/digits starting with a letter ("SOR", "TS26", "LAW").
    [GeneratedRegex(@"(?<![A-Z0-9])([A-Z][A-Z0-9]{1,4})[^A-Z0-9]{0,4}(EN|FR|DE|IT|ES|JA|JP|ZH|KO|PT)(?![A-Z])")]
    private static partial Regex SetPattern();

    // "{n}/{total}": up to three digits each, a token's T prefix; 'O' and 'I' are misread digits.
    [GeneratedRegex(@"(?<![0-9A-Z])(T?[0-9OI]{1,3})\s*/\s*(T?[0-9OI]{1,3})(?![0-9])")]
    private static partial Regex NumberPattern();

    /// <summary>The set code + language in one read, or null.</summary>
    public static (string Set, string Language)? ParseSet(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (Match m in SetPattern().Matches(text.ToUpperInvariant()))
        {
            var set = SetCode(m.Groups[1].Value);
            if (set is null || !Languages.Contains(m.Groups[2].Value)) continue;
            return (set, m.Groups[2].Value);
        }
        return null;
    }

    /// <summary>The number and total in one read ("080/257" → ("80", "257"), "T1/T4" → ("T1", "T4")), or null.
    /// The last match wins: on a whole-line read the number is the line's end.</summary>
    public static (string Number, string Total)? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        (string, string)? found = null;
        foreach (Match m in NumberPattern().Matches(text.ToUpperInvariant()))
        {
            var number = Digits(m.Groups[1].Value);
            var total = Digits(m.Groups[2].Value);
            if (number is null || total is null) continue;
            // A token's number and total both carry the T; a card's neither.
            if (number.StartsWith('T') != total.StartsWith('T')) continue;
            if (!number.StartsWith('T') && int.Parse(number) > int.Parse(total) + 400) continue;
            found = (number, total);
        }
        return found;
    }

    // A number printed without a total: the variants TCGplayer sells as their own products (foils "… (Foil)",
    // Hyperspace, Hyperspace Foil, Showcase, Prestige) print their own number alone ("SEC • EN [rarity] 721").
    // Those numbers follow the set's own cards, so they always have three or four digits (Showcase 1034); a
    // shorter read is part of one ("72" of "721").
    [GeneratedRegex(@"^[0-9][0-9OI]{2,3}$")]
    private static partial Regex BareNumberPattern();

    /// <summary>A number read on its own from the line's number run ("721" → ("721", null)), or null. Only a read
    /// of nothing but the number counts: a "211/264" whose slash was lost reads "211264" or "211 264", never a
    /// bare number.</summary>
    public static (string Number, string? Total)? ParseBareNumber(string? text) => BareToken(text);

    // The set code + language opening a line, the rarity icon may be read stuck to the language ("SEC-ENG").
    [GeneratedRegex(@"(?<![A-Z0-9])([A-Z][A-Z0-9]{1,4})[^A-Z0-9]{0,4}(?:EN|FR|DE|IT|ES|JA|JP|ZH|KO|PT)")]
    private static partial Regex LineStartPattern();

    /// <summary>A number printed without a total in a whole-line read ("SEC-EN 721", "SEC-ENG - 781", "SEC-EN 849 S")
    /// after its set code + language, or null: the last token of three or four digits, junk around it allowed. A
    /// number of two or more digits beside it ("SEC-EN 211 264") means a total whose slash was lost.</summary>
    public static (string Number, string? Total)? ParseLineBareNumber(string? text)
    {
        var upper = (text ?? "").ToUpperInvariant();
        var set = LineStartPattern().Matches(upper).FirstOrDefault(m => SetCode(m.Groups[1].Value) is not null);
        if (set is null) return null;
        var tokens = upper[(set.Index + set.Length)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim('.', ',', '*', ':', ';', '-', '•', '·')).Where(t => t.Length > 0).ToList();
        static bool Numeric(string t) => t.Length >= 2 && char.IsDigit(t[0]) && t.All(c => char.IsDigit(c) || c is 'O' or 'I');
        var at = tokens.FindLastIndex(t => BareToken(t) is not null);
        if (at < 0) return null;
        if ((at > 0 && Numeric(tokens[at - 1])) || tokens.Skip(at + 1).Any(Numeric)) return null;
        return BareToken(tokens[at]);
    }

    private static (string Number, string? Total)? BareToken(string? text)
    {
        var t = (text ?? "").Trim().ToUpperInvariant();
        if (!BareNumberPattern().IsMatch(t)) return null;
        return Digits(t) is { } number ? (number, null) : null;
    }

    /// <summary>Parses one whole-line read.</summary>
    public static StarWarsUnlimitedPrintedCode Parse(string? text)
    {
        var set = ParseSet(text);
        var number = ParseNumber(text);
        return new StarWarsUnlimitedPrintedCode(set?.Set, set?.Language, number?.Number, number?.Total);
    }

    /// <summary>Canonical form of a catalog or printed number part for comparison: leading zeros dropped,
    /// a token's "T01" → "T1". "030/262 // T04/T04" (a base with a token on its back) keeps its front.</summary>
    public static string CanonicalNumber(string number)
    {
        var front = number.Split("//")[0].Trim().ToUpperInvariant();
        return string.Join('/', front.Split('/').Select(p =>
        {
            p = p.Trim();
            var t = p.StartsWith('T') ? "T" : "";
            var digits = p[t.Length..].TrimStart('0');
            return t + (digits.Length == 0 ? "0" : digits);
        }));
    }

    private static string? Digits(string token)
    {
        var t = token.StartsWith('T') ? "T" : "";
        var digits = token[t.Length..].Replace('O', '0').Replace('I', '1').TrimStart('0');
        if (digits.Length == 0 || !digits.All(char.IsDigit)) return null;
        return t + digits;
    }

    // A bare digit-like code is a misread; codes always start with a letter. An 'O' after the first
    // letter is kept (no such code prints a zero), digits in the tail stay digits ("TS26").
    private static string? SetCode(string token) =>
        token.Length is >= 2 and <= 5 && char.IsLetter(token[0]) ? token : null;

    /// <summary>One run of ink on the line, in pixels of the searched area.</summary>
    internal readonly record struct Segment(int X0, int X1, int Y0, int Y1)
    {
        public int Width => X1 - X0 + 1;
    }

    /// <summary>The runs of bright, unsaturated ink on the code line in a BGRA area of the frame, left to right:
    /// normally set + language, rarity icon, number. Finds the line's rows first (rows holding ink, but not a
    /// frame line that spans the area), then splits the columns at gaps wider than ~0.7% of the card.</summary>
    internal static List<Segment> FindSegments(byte[] bgra, int width, int height, int cardWidth)
    {
        var ink = new bool[width * height];
        var rowCount = new int[height];
        var darkCount = new int[height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
                int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                if (min > 140 && max - min < 70)
                {
                    ink[y * width + x] = true;
                    rowCount[y]++;
                }
                else if (max < 110) darkCount[y]++;
            }

        // Text rows: some ink on the dark bar, not a frame line running across. The line is the tallest run of
        // such rows whose height is a text height (~1.2–3.5% of the card width). The bar's dark background tells
        // it from bright art just above it (Hyperspace frames), which would otherwise join the line's rows.
        int minInk = Math.Max(3, width / 60), lineInk = width * 6 / 10, minDark = width * 35 / 100;
        int minH = Math.Max(4, cardWidth * 12 / 1000), maxH = Math.Max(minH + 2, cardWidth * 40 / 1000);
        (int Y0, int Y1)? best = null;
        int start = -1;
        for (int y = 0; y <= height; y++)
        {
            bool text = y < height && rowCount[y] >= minInk && rowCount[y] < lineInk && darkCount[y] >= minDark;
            if (text && start < 0) start = y;
            if (!text && start >= 0)
            {
                int h = y - start;
                if (h >= minH && h <= maxH && (best is null || h > best.Value.Y1 - best.Value.Y0 + 1))
                    best = (start, y - 1);
                start = -1;
            }
        }
        if (best is not { } band) return [];

        int maxGap = Math.Max(3, cardWidth * 7 / 1000);
        var segments = new List<Segment>();
        int segStart = -1, last = -1;
        for (int x = 0; x < width; x++)
        {
            bool any = false;
            for (int y = band.Y0; y <= band.Y1 && !any; y++) any = ink[y * width + x];
            if (!any) continue;
            if (segStart >= 0 && x - last > maxGap)
            {
                segments.Add(new Segment(segStart, last, band.Y0, band.Y1));
                segStart = -1;
            }
            if (segStart < 0) segStart = x;
            last = x;
        }
        if (segStart >= 0) segments.Add(new Segment(segStart, last, band.Y0, band.Y1));
        // Specks (a stray light pixel) aren't text.
        int minW = Math.Max(2, cardWidth * 6 / 1000);
        return segments.Where(s => s.Width >= minW).ToList();
    }
}
