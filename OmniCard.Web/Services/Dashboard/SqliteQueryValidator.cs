namespace OmniCard.Web.Services.Dashboard;

/// <summary>
/// Checks that SQLite query text (OmniCard Personal) is one read-only query before it is prepared: a
/// <c>SELECT</c>, <c>WITH … SELECT</c> or <c>VALUES</c>, alone (a trailing <c>;</c> is fine), with no writing
/// or administrative keyword outside string literals, quoted names and comments.
///
/// <para>SQLite has no parser in .NET, so this is a tokenizer rather than a grammar: it gives clear errors
/// for the usual mistakes. The guarantee is <see cref="SqliteReadGuard"/>: the statement is prepared under an
/// authorizer that lets SQLite itself refuse anything but reading (and reading the
/// <see cref="DashboardSqlValidator.DeniedTables"/>), on a connection opened read-only, in a transaction that
/// is always rolled back.</para>
/// </summary>
public static class SqliteQueryValidator
{
    /// <summary>Words that never belong in a read-only query. <c>REPLACE</c> is only refused as a statement
    /// (<c>REPLACE INTO</c>): <c>replace(x, y, z)</c> is an ordinary string function.</summary>
    private static readonly HashSet<string> DeniedWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "UPSERT", "DROP", "ALTER", "CREATE", "TRUNCATE", "EXEC", "EXECUTE",
        "MERGE", "GRANT", "REVOKE", "ATTACH", "DETACH", "PRAGMA", "VACUUM", "REINDEX", "ANALYZE", "BEGIN",
        "COMMIT", "ROLLBACK", "SAVEPOINT", "RELEASE", "RETURNING", "LOAD_EXTENSION",
    };

    private static readonly HashSet<string> FirstWords = new(StringComparer.OrdinalIgnoreCase) { "SELECT", "WITH", "VALUES" };

    /// <summary>Null when <paramref name="sql"/> is an allowed query; otherwise why it isn't.</summary>
    public static string? Validate(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return "Enter a SELECT query.";
        if (sql.Length > DashboardSqlValidator.MaxLength)
            return $"Queries can be at most {DashboardSqlValidator.MaxLength:N0} characters.";

        var tokens = new List<Token>();
        if (Tokenize(sql, tokens) is { } problem)
            return problem;
        if (tokens.Count == 0)
            return "Enter a SELECT query.";

        // One statement: a ';' may only end the text.
        var end = tokens.Count;
        while (end > 0 && tokens[end - 1].Kind == TokenKind.Semicolon)
            end--;
        if (end == 0)
            return "Enter a SELECT query.";
        if (tokens.Take(end).Any(t => t.Kind == TokenKind.Semicolon))
            return "Enter exactly one query: several statements separated by ';' aren't allowed.";

        if (tokens[0].Kind != TokenKind.Word || !FirstWords.Contains(tokens[0].Text))
            return "Only SELECT queries are allowed (a query starts with SELECT or WITH).";

        for (var i = 0; i < end; i++)
        {
            var token = tokens[i];
            if (token.Kind != TokenKind.Word)
                continue;
            if (DeniedWords.Contains(token.Text))
                return $"{token.Text.ToUpperInvariant()} isn't allowed: reports and widgets only read.";
            if (string.Equals(token.Text, "REPLACE", StringComparison.OrdinalIgnoreCase)
                && (i + 1 >= end || tokens[i + 1].Kind != TokenKind.OpenParen))
                return "REPLACE isn't allowed: reports and widgets only read.";
            if (string.Equals(token.Text, "INTO", StringComparison.OrdinalIgnoreCase))
                return "SELECT … INTO isn't allowed: queries can't create tables.";
        }
        return null;
    }

    private enum TokenKind { Word, QuotedName, Text, Semicolon, OpenParen, Other }

    private readonly record struct Token(TokenKind Kind, string Text);

    /// <summary>Splits <paramref name="sql"/> into words, quoted names, string literals and punctuation,
    /// dropping whitespace and comments. Returns why it can't, else null.</summary>
    private static string? Tokenize(string sql, List<Token> tokens)
    {
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '-' && At(sql, i + 1, '-'))
            {
                while (i < sql.Length && sql[i] != '\n')
                    i++;
            }
            else if (c == '/' && At(sql, i + 1, '*'))
            {
                var close = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (close < 0)
                    return "A /* comment */ isn't closed.";
                i = close + 2;
            }
            else if (c is '\'' or '"' or '`')
            {
                var start = i;
                if (!SkipQuoted(sql, ref i, c))
                    return c == '\'' ? "A 'string' isn't closed." : $"A {c}quoted name{c} isn't closed.";
                tokens.Add(new Token(c == '\'' ? TokenKind.Text : TokenKind.QuotedName, sql[(start + 1)..(i - 1)]));
            }
            else if (c == '[')
            {
                var close = sql.IndexOf(']', i + 1);
                if (close < 0)
                    return "A [bracketed name] isn't closed.";
                tokens.Add(new Token(TokenKind.QuotedName, sql[(i + 1)..close]));
                i = close + 1;
            }
            else if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] is '_' or '$'))
                    i++;
                tokens.Add(new Token(TokenKind.Word, sql[start..i]));
            }
            else
            {
                tokens.Add(new Token(c switch { ';' => TokenKind.Semicolon, '(' => TokenKind.OpenParen, _ => TokenKind.Other }, c.ToString()));
                i++;
            }
        }
        return null;
    }

    /// <summary>Moves past a quoted run starting at <paramref name="i"/> (a doubled quote is an escaped one).</summary>
    private static bool SkipQuoted(string sql, ref int i, char quote)
    {
        i++;
        while (i < sql.Length)
        {
            if (sql[i] == quote)
            {
                if (At(sql, i + 1, quote))
                {
                    i += 2;
                    continue;
                }
                i++;
                return true;
            }
            i++;
        }
        return false;
    }

    private static bool At(string s, int i, char c) => i < s.Length && s[i] == c;
}
