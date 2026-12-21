using System.Text.RegularExpressions;

namespace OmniCard.Imaging;

/// <summary>
/// Where a Digimon Card Game card prints its number and how an OCR read becomes one. The number ("BT1-065",
/// "EX13-005", "ST1-04", "P-115") sits at the right end of the name bar, with the rarity mark just after it. The bar
/// moves with the frame: above the inherited effect on a Digimon, above the security effect on an Option or Tamer,
/// near the bottom on a full art; its text is dark on the white frames and white on the coloured ones. So a tall
/// block and a band over the lower right are read (<see cref="Regions"/>), and the pattern picks the number out
/// of the name, traits and rarity mark around it.
/// </summary>
public static partial class DigimonNumberReader
{
    /// <summary>The block over the lower right first (it holds the number on every frame), then a band through the
    /// name bar of the common frames (one line reads cleaner, and the ink's polarity is easier to tell). Fractions
    /// of the card.</summary>
    public static readonly IReadOnlyList<(double X, double Y, double W, double H)> Regions =
    [
        (0.62, 0.70, 0.36, 0.22),
        (0.62, 0.78, 0.36, 0.08),
    ];

    public const string Whitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-";

    // Letters (+ the set's digits), a hyphen, the number — with the look-alikes Tesseract gives on small print (a B
    // read as 8 or an S as 5 opening the prefix; O, I, S, B … in the digits). Up to four "digits": the rarity mark
    // just after the number often reads as one more.
    [GeneratedRegex(@"(?<![A-Z0-9])([A-Z58][A-Z]{0,2}[0-9OIL]{0,2}) ?- ?([0-9OISBZGQDL]{2,4})", RegexOptions.IgnoreCase)]
    private static partial Regex Token();

    private static readonly Dictionary<char, char> DigitLookalikes = new()
    {
        ['O'] = '0', ['Q'] = '0', ['D'] = '0', ['I'] = '1', ['L'] = '1', ['S'] = '5', ['B'] = '8', ['Z'] = '2', ['G'] = '6',
    };

    private static readonly Dictionary<char, char> LetterLookalikes = new()
    {
        ['8'] = 'B', ['5'] = 'S', ['0'] = 'O', ['1'] = 'I', ['2'] = 'Z', ['6'] = 'G',
    };

    /// <summary>Every number a block of OCR text may hold, most likely first: each code-shaped token, read as
    /// printed and then through its look-alikes (<see cref="Variants"/>).</summary>
    public static List<string> Numbers(string? text)
    {
        var result = new List<string>();
        foreach (Match m in Token().Matches((text ?? "").ToUpperInvariant()))
            foreach (var v in Variants(m.Groups[1].Value, m.Groups[2].Value))
                if (!result.Contains(v)) result.Add(v);
        return result;
    }

    /// <summary>The numbers one read may mean ("BT1-065" as read first): digits read as letters are put back
    /// ("BT1-O65" → "BT1-065", "EXI3-005" → "EX13-005"); a prefix starting with a digit is tried as the letter it
    /// looks like ("8T1-065" → "BT1-065"); a stray glyph before the prefix is dropped ("AEX7-073" → "EX7-073"); a
    /// number followed by a stray glyph (the rarity mark: "ST1-040") is tried at three and two digits; a set number
    /// with a leading zero is tried as read, then without it ("SD01-03" is printed so, "BT1-065" never "BT01") — the
    /// catalog tells which exists.</summary>
    public static List<string> Variants(string prefix, string number)
    {
        var result = new List<string>();
        var digits = new string(number.ToUpperInvariant().Select(c => DigitLookalikes.GetValueOrDefault(c, c)).ToArray());
        if (digits.Length < 2 || !digits.All(char.IsAsciiDigit)) return result;
        var lengths = new[] { 3, 2 }.Where(n => n <= digits.Length).ToList();
        if (digits.Length == 2) lengths = [2];

        var left = prefix.ToUpperInvariant();
        var prefixes = new List<string> { left };
        if (left.Length > 0 && LetterLookalikes.TryGetValue(left[0], out var letter))
            prefixes.Add(letter + left[1..]);
        // "EXI3": the set's "1" read as a letter. Try the last letter of a long letter run as a digit.
        var run = left.TakeWhile(char.IsAsciiLetter).Count();
        if (run >= 3 && DigitLookalikes.TryGetValue(left[run - 1], out var digit))
            prefixes.Add(left[..(run - 1)] + digit + left[run..]);
        // "AEX7": a glyph of the frame read just before the prefix. Try the run's last two letters and its last one
        // (every prefix is BT, EX, ST … or P), after every reading above.
        var trimmed = new List<string>();
        foreach (var p in prefixes)
        {
            var letters = p.TakeWhile(char.IsAsciiLetter).Count();
            foreach (var keep in new[] { 2, 1 })
                if (keep < letters) trimmed.Add(p[(letters - keep)..]);
        }

        foreach (var group in new[] { prefixes, trimmed })
            foreach (var n in lengths)
                foreach (var p in group)
                    foreach (var set in Normalize(p))
                        if ($"{set}-{digits[..n]}" is var v && !result.Contains(v))
                            result.Add(v);
        return result;
    }

    // Letters, then the set's digits (look-alikes mapped once the letters end): as read, then without a leading
    // zero. The newer products print one (SD01, ED01, BD01), the boosters and decks before them don't (BT1, ST1).
    private static IEnumerable<string> Normalize(string prefix)
    {
        var letters = new string(prefix.TakeWhile(char.IsAsciiLetter).ToArray());
        var digits = new string(prefix[letters.Length..].Select(c => DigitLookalikes.GetValueOrDefault(c, c)).ToArray());
        if (letters.Length == 0 || !digits.All(char.IsAsciiDigit)) yield break;
        yield return letters + digits;
        var trimmed = digits.TrimStart('0');
        if (trimmed != digits) yield return letters + trimmed;
    }
}
