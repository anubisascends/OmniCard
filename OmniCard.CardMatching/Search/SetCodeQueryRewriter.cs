using System.Text;
using System.Text.RegularExpressions;

namespace OmniCard.CardMatching.Search;

/// <summary>
/// Moves the <c>set:</c> terms of a stored search (tag rule, lane rule, scan validation rule, saved view)
/// to a set's new code. A rename swaps the code. A split — the old code still names another set — keeps
/// the search matching exactly what it did by widening it to both codes: <c>set:28</c> becomes
/// <c>(set:28 or set:27)</c>, <c>-set:28</c> becomes <c>-set:28 -set:27</c>. Every set alias
/// (<c>set s e edition</c>) and operator (<c>: = !=</c>) is handled; quoted text is left alone.
/// </summary>
public static class SetCodeQueryRewriter
{
    private static readonly Regex SetTerm = new(
        @"\G(?<neg>-?)(?<field>set|s|e|edition)(?<op>!=|:|=)(?:""(?<quoted>[^""]*)""|(?<bare>[^\s()""]+))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>The query with its <paramref name="oldCode"/> set terms moved to <paramref name="newCode"/>;
    /// null when nothing changed.</summary>
    public static string? Rewrite(string? query, string oldCode, string newCode, bool split)
    {
        if (string.IsNullOrWhiteSpace(query) || string.IsNullOrWhiteSpace(oldCode) || string.IsNullOrWhiteSpace(newCode))
            return null;

        var sb = new StringBuilder(query.Length + 32);
        var changed = false;
        var i = 0;
        while (i < query.Length)
        {
            var ch = query[i];
            var atBoundary = i == 0 || char.IsWhiteSpace(query[i - 1]) || query[i - 1] == '(';
            if (atBoundary && SetTerm.Match(query, i) is { Success: true } m && IsCode(m, oldCode))
            {
                sb.Append(Replacement(m, newCode, split));
                changed = true;
                i += m.Length;
                continue;
            }
            if (ch == '"')
            {
                // Copy a quoted value whole so a set-like word inside it is never touched.
                var end = query.IndexOf('"', i + 1);
                end = end < 0 ? query.Length : end + 1;
                sb.Append(query, i, end - i);
                i = end;
                continue;
            }
            sb.Append(ch);
            i++;
        }
        return changed ? sb.ToString() : null;
    }

    private static bool IsCode(Match m, string code)
    {
        var value = m.Groups["quoted"].Success ? m.Groups["quoted"].Value : m.Groups["bare"].Value;
        return string.Equals(value.Trim(), code.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string Replacement(Match m, string newCode, bool split)
    {
        var negated = m.Groups["neg"].Value == "-";
        var field = m.Groups["field"].Value;
        var op = m.Groups["op"].Value;
        var oldTerm = $"{field}{op}{(m.Groups["quoted"].Success ? $"\"{m.Groups["quoted"].Value}\"" : m.Groups["bare"].Value)}";
        var newTerm = $"{field}{op}{Format(newCode)}";

        if (!split)
            return (negated ? "-" : "") + newTerm;

        if (op == "!=")
            // set!=28 → neither code; -set!=28 (= is 28) → either code.
            return negated ? $"-({oldTerm} {newTerm})" : $"{oldTerm} {newTerm}";
        return negated ? $"-{oldTerm} -{newTerm}" : $"({oldTerm} or {newTerm})";
    }

    private static string Format(string code)
    {
        code = code.Trim();
        return code.Any(c => char.IsWhiteSpace(c) || c is '(' or ')' or '"') ? $"\"{code.Replace("\"", "")}\"" : code;
    }
}
