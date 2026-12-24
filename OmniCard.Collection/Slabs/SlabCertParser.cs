using System.Text.RegularExpressions;
using OmniCard.Shared.Slabs;

namespace OmniCard.Collection.Slabs;

/// <summary>Reads a certification number from whatever a scanner or a person puts in the box: the label's 1D barcode,
/// its QR code (a link to the certificate's page) or the number typed by hand.</summary>
public static partial class SlabCertParser
{
    private const int MinDigits = 5;
    private const int MaxDigits = 10;

    /// <summary>The certification number in <paramref name="code"/>, or null when there isn't exactly one. PSA's is
    /// digits only; other companies' may hold letters and dashes and are kept as typed.</summary>
    public static string? Parse(GradingCompany company, string? code)
    {
        var text = code?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 500) return null;
        // A scanner set to announce the symbology puts it in front ("]C0", "]Q1").
        text = AimPrefix().Replace(text, "").Trim();

        var link = CertLink().Match(text);
        if (link.Success) text = link.Groups["cert"].Value;
        else if (text.Contains("://", StringComparison.Ordinal)) return null; // a link to something else

        return company == GradingCompany.Psa ? PsaNumber(text) : OtherNumber(text);
    }

    private static string? PsaNumber(string text)
    {
        // Spaces and dashes are how people group digits; "PSA", "Cert #" and a scanner's own prefix go too.
        var digits = PrefixWords().Replace(Separators().Replace(text, ""), "");
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit)) return null;
        digits = digits.TrimStart('0');
        return digits.Length is >= MinDigits and <= MaxDigits ? digits : null;
    }

    private static string? OtherNumber(string text)
    {
        var cert = Whitespace().Replace(text, "").TrimStart('#').ToUpperInvariant();
        return cert.Length is > 0 and <= SlabInfo.MaxCertLength && cert.Any(char.IsAsciiDigit)
               && cert.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? cert
            : null;
    }

    [GeneratedRegex(@"^\][A-Za-z][0-9A-Za-z]")]
    private static partial Regex AimPrefix();

    [GeneratedRegex(@"/cert/(?<cert>[A-Za-z0-9-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CertLink();

    [GeneratedRegex(@"[\s\-]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"\s")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^[A-Za-z#:.]+")]
    private static partial Regex PrefixWords();
}
