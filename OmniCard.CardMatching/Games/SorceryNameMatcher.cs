using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OmniCard.CardMatching.Games;

/// <summary>
/// Compares an OCR read of a Sorcery: Contested Realm card's name with catalog names. The cards print no set
/// code or number, so the name (read off the title bar, or a Site's sideways name bar) is the only text that
/// names the card; it is set in a decorative typeface that Tesseract reads loosely, so names are compared
/// fuzzily: letters and digits only, case- and accent-insensitive, and the name may sit anywhere near the start
/// of the read with more text after it (a Site's bar reads "Arid Desert - An Ordinary Site of ruin").
/// </summary>
public static partial class SorceryNameMatcher
{
    /// <summary>Lowest similarity at which a read names a card at all.</summary>
    public const double MinSimilarity = 0.6;

    /// <summary>Characters of the read that may come before the name for free (a stray mark read off the frame).</summary>
    private const int LeadingSlack = 3;

    /// <summary>Names this short must be read exactly: one wrong letter is a different word.</summary>
    private const int ShortNameLength = 4;

    [GeneratedRegex(@"\s*\([^()]*\)\s*$")]
    private static partial Regex TrailingParenthesized();

    /// <summary>The name a product prints: TCGplayer's product name without the trailing tags it adds to tell
    /// versions apart ("Foot Soldier (1) (Box Topper)" → "Foot Soldier", "Scorched Earth (Foil)" → "Scorched Earth").</summary>
    public static string PrintedName(string productName)
    {
        var name = productName.Trim();
        while (TrailingParenthesized().Match(name) is { Success: true } m && m.Index > 0)
            name = name[..m.Index];
        return name.Trim();
    }

    /// <summary>A name or read reduced to lowercase ASCII letters and digits ("Séverine's Lot" → "severineslot").</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var lower = char.ToLowerInvariant(ch);
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(lower);
        }
        return sb.ToString();
    }

    /// <summary>How well a normalized <paramref name="read"/> names the normalized <paramref name="name"/>: 1 for an
    /// exact read (a "u" read as "a" counts as exact), falling with each letter wrong (1 − edits / name length), 0 when it doesn't name it at all
    /// (below <see cref="MinSimilarity"/>, or a short name read inexactly). The name is looked for at the start of
    /// the read; text after it is ignored.</summary>
    public static double Similarity(string name, string read)
    {
        if (name.Length == 0 || read.Length == 0) return 0;
        // Tesseract reads this typeface's "u" as "a" (Duel → "Dael", Burning → "Barning"), so that one costs nothing.
        var edits = Math.Min(PrefixDistance(name, read), PrefixDistance(FoldU(name), FoldU(read)));
        if (name.Length <= ShortNameLength && edits > 0) return 0;
        var similarity = 1.0 - (double)edits / name.Length;
        return similarity >= MinSimilarity ? similarity : 0;
    }

    private static string FoldU(string text) => text.Replace('u', 'a');

    /// <summary>The fewest edits that turn <paramref name="name"/> into some stretch of <paramref name="read"/> that
    /// starts within the first few characters (<see cref="LeadingSlack"/>) and ends anywhere: an approximate
    /// substring match anchored near the start.</summary>
    internal static int PrefixDistance(string name, string read)
    {
        int n = name.Length, m = read.Length;
        var prev = new int[m + 1];
        var cur = new int[m + 1];
        // Skipping the read's first characters costs nothing up to the slack, one edit each after it.
        for (int j = 0; j <= m; j++) prev[j] = Math.Max(0, j - LeadingSlack);
        for (int i = 1; i <= n; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= m; j++)
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1),
                    prev[j - 1] + (name[i - 1] == read[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        // The name may end anywhere in the read.
        var best = int.MaxValue;
        for (int j = 0; j <= m; j++) best = Math.Min(best, prev[j]);
        return best;
    }
}
