using System.Net;
using System.Text.RegularExpressions;

namespace OmniCard.CardMatching.Games;

/// <summary>Plain text from TCGplayer's HTML-marked attribute values (<c>&lt;strong&gt;Rush&lt;/strong&gt;</c>,
/// <c>&lt;br&gt;</c>, <c>&amp;#39;</c>), so <c>o:rush</c> matches and the card details read cleanly.</summary>
internal static partial class TcgCsvText
{
    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    public static string PlainText(string value)
    {
        if (!value.Contains('<') && !value.Contains('&')) return value;
        var text = Tag().Replace(LineBreak().Replace(value, "\n"), "");
        return WebUtility.HtmlDecode(text).Trim();
    }
}
