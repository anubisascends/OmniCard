using System.Globalization;

namespace OmniCard.CardMatching.Search;

/// <summary>
/// Shared in-memory evaluation of a single field predicate against a candidate string value. Used by
/// the TCGCSV blob-search path and by <c>CollectionCardMatcher</c>'s game-field path so both apply
/// identical operator semantics. Numeric operators (&lt;, &gt;, &lt;=, &gt;=) compare numerically when
/// both sides parse as numbers, else fall back to case-insensitive string comparison.
/// </summary>
public static class FieldOperatorEvaluator
{
    /// <summary>Does <paramref name="candidate"/> (a card's actual value for the field) satisfy
    /// <paramref name="op"/>/<paramref name="term"/>? A null/absent candidate never matches (positive
    /// semantics — "include missing" is handled by negation upstream).</summary>
    public static bool Matches(string? candidate, ComparisonOp op, string term) => Matches(candidate, op, term, numeric: false);

    /// <summary>
    /// As <see cref="Matches(string?, ComparisonOp, string)"/>; with <paramref name="numeric"/> (a number field
    /// such as cost or power) and both sides numbers, every operator compares the numbers — so <c>cost:1</c> is
    /// cost 1, not 10, and <c>power:500</c> isn't 5000.
    /// </summary>
    public static bool Matches(string? candidate, ComparisonOp op, string term, bool numeric)
    {
        if (candidate is null) return false;

        if (numeric && TryParseNumber(candidate, out var a) && TryParseNumber(term, out var b))
        {
            var cmp = a.CompareTo(b);
            return op switch
            {
                ComparisonOp.NotEqual => cmp != 0,
                ComparisonOp.LessThan => cmp < 0,
                ComparisonOp.GreaterThan => cmp > 0,
                ComparisonOp.LessOrEqual => cmp <= 0,
                ComparisonOp.GreaterOrEqual => cmp >= 0,
                _ => cmp == 0,
            };
        }

        switch (op)
        {
            case ComparisonOp.Contains:
                return candidate.Contains(term, StringComparison.OrdinalIgnoreCase);
            case ComparisonOp.Exact:
                return string.Equals(candidate, term, StringComparison.OrdinalIgnoreCase);
            case ComparisonOp.NotEqual:
                return !string.Equals(candidate, term, StringComparison.OrdinalIgnoreCase);
            default:
                return CompareOrdered(candidate, op, term);
        }
    }

    /// <summary>
    /// A multi-value field (FFTCG Element "Earth;Fire", Category "VII;DFF") — <paramref name="separator"/>
    /// splits both the card's value and the term. <c>:</c> matches a card holding that entry, by whole entry
    /// when the term is one of the field's <paramref name="knownEntries"/> (so <c>element:light</c> isn't
    /// Lightning and <c>category:vi</c> isn't VII), else as a substring of an entry (a partial word still
    /// finds something). <c>=</c> is exactly those entries in any order (<c>element=fire</c> is mono-Fire),
    /// <c>!=</c> its opposite; ordering operators hold when any entry satisfies them.
    /// </summary>
    public static bool MatchesList(string? candidate, char separator, ComparisonOp op, string term,
        IReadOnlySet<string> knownEntries)
    {
        if (candidate is null) return false;
        var entries = SplitEntries(candidate, separator);
        var wanted = term.Trim();

        switch (op)
        {
            case ComparisonOp.Contains:
                return knownEntries.Contains(wanted)
                    ? entries.Contains(wanted, StringComparer.OrdinalIgnoreCase)
                    : entries.Any(e => e.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            case ComparisonOp.Exact:
            case ComparisonOp.NotEqual:
                // The term may list several entries, with the field's separator or a comma: element="fire,water".
                var terms = wanted.Split([separator, ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var same = terms.SetEquals(entries);
                return op == ComparisonOp.Exact ? same : !same;
            default:
                return entries.Any(e => Matches(e, op, wanted));
        }
    }

    /// <summary>The entries of a multi-value cell, trimmed, blanks dropped.</summary>
    public static IReadOnlyList<string> SplitEntries(string cell, char separator) =>
        cell.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool CompareOrdered(string candidate, ComparisonOp op, string term)
    {
        int cmp;
        if (TryParseNumber(candidate, out var a) && TryParseNumber(term, out var b))
            cmp = a.CompareTo(b);
        else
            cmp = string.Compare(candidate, term, StringComparison.OrdinalIgnoreCase);

        return op switch
        {
            ComparisonOp.LessThan => cmp < 0,
            ComparisonOp.GreaterThan => cmp > 0,
            ComparisonOp.LessOrEqual => cmp <= 0,
            ComparisonOp.GreaterOrEqual => cmp >= 0,
            _ => false,
        };
    }

    /// <summary>Parses a leading number out of a value (e.g. "1-001H" → no; "7" → 7; "1500" → 1500).
    /// Extracts the leading numeric run so values like "3+" still compare.</summary>
    public static bool TryParseNumber(string value, out double number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;

        var span = value.AsSpan().Trim();
        int i = 0;
        if (i < span.Length && (span[i] == '+' || span[i] == '-')) i++;
        int digitsStart = i;
        while (i < span.Length && (char.IsDigit(span[i]) || span[i] == '.')) i++;
        if (i == digitsStart) return false;

        return double.TryParse(span[..i], NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }
}
