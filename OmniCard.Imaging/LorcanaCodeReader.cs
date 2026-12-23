using System.Text.RegularExpressions;
using OmniCard.Shared.Matching;

namespace OmniCard.Imaging;

/// <summary>
/// Disney Lorcana prints its identity on the bottom-left of the black frame, under the artist credit:
/// <c>54/204 • EN • 1</c> — collector number over set size, language, set number. The set number is what
/// TCGplayer uses as the set's abbreviation, so the line names the exact catalog row (the number alone
/// repeats in every 204-card set). The line is small white text on black; it is read as a single line from
/// a few overlapping crops (the scan's framing drifts a few pixels) and the parsed reads vote (see
/// <c>OcrMatchingService.ReadLorcanaCodeAsync</c>).
/// </summary>
public static partial class LorcanaCodeReader
{
    /// <summary>Crops (fractions of the card) around the collector line: a tight one, one shifted up for
    /// scans framed with less bottom border, and a taller one. All stop well left of the rarity icon.</summary>
    internal static readonly (double X, double Y, double W, double H)[] Regions =
    [
        (0.03, 0.944, 0.30, 0.032),
        (0.03, 0.936, 0.30, 0.032),
        (0.03, 0.938, 0.30, 0.044),
    ];

    /// <summary>The same crops for a Location — a landscape card, fed sideways and turned upright before reading:
    /// the line sits at ≈0.93–0.95 of the landscape card's height, starting ≈0.047 across (fi-8170 scans).</summary>
    internal static readonly (double X, double Y, double W, double H)[] LandscapeRegions =
    [
        (0.035, 0.924, 0.25, 0.034),
        (0.035, 0.916, 0.25, 0.034),
        (0.035, 0.918, 0.25, 0.046),
    ];

    /// <summary>The crops for an image of this shape: <see cref="LandscapeRegions"/> when it is wider than tall.</summary>
    internal static (double X, double Y, double W, double H)[] RegionsFor(int width, int height) =>
        width > height ? LandscapeRegions : Regions;

    /// <summary>Characters the line can hold. The bullets often read as '.', '-', '*' or nothing.</summary>
    internal const string Whitelist = "0123456789/ABCDEFGHIJKLMNOPQRSTUVWXYZ•·.-* ";

    // Language markers printed on the line (anything else is treated as unread).
    private static readonly HashSet<string> Languages =
        new(StringComparer.Ordinal) { "EN", "FR", "DE", "IT", "JA", "JP", "ZH", "ES", "PT", "KO" };

    // "{number}/{total} [sep] {LANG} [sep] {set}". The number may carry a variant letter ("4a/204") and a
    // '1' can read as 'I', a '0' as 'O'. The total is a count ("204") or a promo series ("P1", "C2").
    [GeneratedRegex(@"(?<![0-9A-Z])([0-9IO]{1,3}[A-E]?)\s*/\s*([A-Z]{0,3}[0-9IO]{1,3})[^A-Z0-9]*([A-Z]{2})[^A-Z0-9]*([A-Z]{0,4}[0-9IO]{1,3})(?![0-9])")]
    private static partial Regex LinePattern();

    /// <summary>Parses one OCR read of the line, or null when it doesn't have the line's shape.</summary>
    public static LorcanaPrintedCode? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (Match m in LinePattern().Matches(text.ToUpperInvariant()))
        {
            var language = m.Groups[3].Value;
            if (!Languages.Contains(language)) continue;
            var number = Number(m.Groups[1].Value);
            var total = Total(m.Groups[2].Value);
            var set = SetCode(m.Groups[4].Value);
            if (set is null) continue;
            return new LorcanaPrintedCode($"{number}/{total}", language, set);
        }
        return null;
    }

    private static string Map(string digits) => digits.Replace('I', '1').Replace('O', '0');

    // "54", "4A" → "4a" (TCGplayer stores variant letters lower-case).
    private static string Number(string token) =>
        token.Length > 1 && token[^1] is >= 'A' and <= 'E'
            ? Map(token[..^1]) + char.ToLowerInvariant(token[^1])
            : Map(token);

    // "204", "P1" (a promo series keeps its letters), "2O4" → "204".
    private static string Total(string token)
    {
        var letters = token.TakeWhile(char.IsLetter).Count();
        var prefix = token[..letters];
        return prefix.All(c => c is 'I' or 'O') ? Map(token) : prefix + Map(token[letters..]);
    }

    // The set number ("1", "12") or a lettered code ("Q1", "D23"). A bare run of I/O reads as digits.
    private static string? SetCode(string token)
    {
        if (token.Length == 0) return null;
        if (token.All(c => c is >= '0' and <= '9' or 'I' or 'O'))
        {
            var digits = Map(token).TrimStart('0');
            return digits.Length is > 0 and <= 2 ? digits : null;
        }
        var letters = token.TakeWhile(char.IsLetter).Count();
        var tail = Map(token[letters..]);
        return letters is > 0 and <= 4 && tail.Length > 0 && tail.All(char.IsDigit) ? token[..letters] + tail : null;
    }
}
