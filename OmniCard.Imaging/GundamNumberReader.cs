using System.Text.RegularExpressions;

namespace OmniCard.Imaging;

/// <summary>
/// Where a Gundam Card Game card prints its number and how an OCR read becomes one. The number ("GD03-083",
/// "ST14-009", resources "R-025", EX bases "EXB-002", tokens "T-030") is white on the dark tab in the top right
/// corner, followed by the rarity box ("C") and a circled count. It is the same on every card type, so one block
/// over the tab is read (<see cref="Regions"/>, fractions of the card in the reference layout), and the pattern
/// picks the number out of the rarity marks after it.
/// </summary>
public static partial class GundamNumberReader
{
    /// <summary>The number on the tab: from just left of the longest number ("GD03-122") to just before the
    /// rarity box, which sits at the same place on every card; then a looser band in case the framing drifts.
    /// Fractions of the card in the reference layout, measured on fi-8170 scans (Gundam_Bulk_01).</summary>
    public static readonly IReadOnlyList<(double X, double Y, double W, double H)> Regions =
    [
        (0.735, 0.026, 0.165, 0.034),
        (0.715, 0.018, 0.19, 0.050),
    ];

    /// <summary>The share of each region's height the glyphs fill (for scaling them to a readable size).</summary>
    internal static readonly double[] TextShare = [0.75, 0.5];

    public const string Whitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-";

    // Letters (+ the set's two digits), a hyphen, three digits — with the look-alikes Tesseract gives on the narrow
    // condensed print (6 for G and 0 for D in "GD", O/I/S/B … among the digits; the Tesseract of Linux distributions
    // also gives U for 0, 7 for T and 3 for S: "S5714-004", "3114-UU5" for ST14-004).
    [GeneratedRegex(@"(?<![A-Z0-9])([A-Z0-9]{1,6}) ?[-~=] ?([0-9OISBZGQDLTU]{3})", RegexOptions.IgnoreCase)]
    private static partial Regex Token();

    private static readonly Dictionary<char, char> DigitLookalikes = new()
    {
        ['O'] = '0', ['Q'] = '0', ['D'] = '0', ['I'] = '1', ['L'] = '1', ['T'] = '1', ['S'] = '5', ['B'] = '8',
        ['Z'] = '2', ['G'] = '6', ['U'] = '0',
    };

    // A digit among the prefix's letters, as each letter it may be (the commonest first).
    private static readonly Dictionary<char, string> LetterLookalikes = new()
    {
        ['8'] = "B", ['5'] = "SG", ['0'] = "DO", ['1'] = "TI", ['2'] = "Z", ['6'] = "G", ['9'] = "G", ['7'] = "T",
        ['3'] = "S",
    };

    /// <summary>Every number a block of OCR text may hold, most likely first: each code-shaped token as read, then
    /// through its look-alikes (<see cref="Variants"/>).</summary>
    public static List<string> Numbers(string? text)
    {
        var result = new List<string>();
        foreach (Match m in Token().Matches((text ?? "").ToUpperInvariant()))
            foreach (var v in Variants(m.Groups[1].Value, m.Groups[2].Value))
                if (!result.Contains(v)) result.Add(v);
        return result;
    }

    /// <summary>The numbers one read may mean, the plainest first: the three digits with letters read as digits put
    /// back ("GD03-O83" → "GD03-083"); the prefix as letters then at most two digits ("GD03", "ST9" is never a
    /// prefix: sets print two), with a digit among the letters read as the letter it looks like ("6D03" → "GD03",
    /// "G003" → "GD03") and a letter among the set digits as the digit ("GDO3" → "GD03"); a stray glyph before the
    /// prefix dropped ("1GD03" → "GD03"). The catalog tells which exists.</summary>
    public static List<string> Variants(string prefix, string number)
    {
        var result = new List<string>();
        var digits = new string(number.ToUpperInvariant().Select(c => DigitLookalikes.GetValueOrDefault(c, c)).ToArray());
        if (digits.Length != 3 || !digits.All(char.IsAsciiDigit)) return result;

        var p = prefix.ToUpperInvariant();
        var candidates = new List<string> { p };
        // A stray glyph of the tab's edge read before the prefix.
        if (p.Length > 2) candidates.Add(p[1..]);
        var sets = candidates.SelectMany(Prefixes).Distinct().ToList();
        foreach (var set in sets)
            if (!result.Contains($"{set}-{digits}")) result.Add($"{set}-{digits}");

        // Then the condensed print's known confusions, after every plain reading: the set's 9 read as 3 or 5 ("ST09"
        // as "ST03"), and a last 1 read as 8, 0, 4 or 7 where it touches the rarity box ("GD03-111" as "GD03-118").
        // The catalog and the art check (GundamService) tell whether one is the card.
        var numbers = new List<string> { digits };
        if (LastOneLookalikes.Contains(digits[2])) numbers.Add(digits[..2] + "1");
        var confusions = sets.SelectMany(set => numbers.Skip(1).Select(n => $"{set}-{n}"))
            .Concat(sets.SelectMany(NineReadings).SelectMany(set => numbers.Select(n => $"{set}-{n}")));
        foreach (var v in confusions)
            if (!result.Contains(v)) result.Add(v);
        return result;
    }

    private const string LastOneLookalikes = "8047";

    // A set prefix with each 3 or 5 among its set digits read as 9 ("ST03" → "ST09").
    private static IEnumerable<string> NineReadings(string set)
    {
        var digitsAt = set.TakeWhile(char.IsAsciiLetter).Count();
        for (int i = digitsAt; i < set.Length; i++)
            if (set[i] is '3' or '5')
                yield return set[..i] + '9' + set[(i + 1)..];
    }

    // "GD03" splits as letters + the set's two digits when it has four or more glyphs and ends in a digit-like one
    // (GD03, ST14, EB01; "STI4"); shorter prefixes (R, T, RP, EXB, EXBP) are letters only. Each split is mapped
    // through the look-alikes: digits among the letters (to every letter each may be), letters among the digits.
    private static IEnumerable<string> Prefixes(string p)
    {
        if (p.Length == 0) yield break;
        var splits = new List<int>();
        if (p.Length >= 4 && (char.IsAsciiDigit(p[^1]) || DigitLookalikes.ContainsKey(p[^1]))) splits.Add(2);
        splits.Add(0);
        foreach (var n in splits)
        {
            if (n >= p.Length) continue;
            var letters = p[..^n];
            if (n == 0) letters = p;
            var setDigits = n == 0 ? "" : new string(p[^n..].Select(c => DigitLookalikes.GetValueOrDefault(c, c)).ToArray());
            if (letters.Length is < 1 or > 4 || !setDigits.All(char.IsAsciiDigit)) continue;
            foreach (var l in LetterReadings(letters))
                yield return l + setDigits;
        }
    }

    // Every all-letter reading of a prefix's letters: each digit as each letter it may be.
    private static IEnumerable<string> LetterReadings(string letters)
    {
        IEnumerable<string> results = [""];
        foreach (var c in letters)
        {
            var options = char.IsAsciiLetter(c) ? c.ToString() : LetterLookalikes.GetValueOrDefault(c, "");
            if (options.Length == 0) return [];
            results = results.SelectMany(r => options.Select(o => r + o)).ToList();
        }
        return results;
    }
}
