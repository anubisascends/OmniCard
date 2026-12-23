namespace OmniCard.Shared.Inventory;

/// <summary>
/// Barcode normalization shared by every lookup (inventory intake, the counter, purchasing, pre-orders, the sealed
/// catalog). A scanner set up one way sends a 12-digit UPC-A, set up another way the same code as a 13-digit EAN-13
/// with a leading zero (or an EAN-8 padded out): <see cref="Key"/> drops leading zeros so all of them compare equal.
/// </summary>
public static class Barcodes
{
    /// <summary>The digits of a numeric barcode typed or scanned with spaces or dashes; null when it has no digit.
    /// Letters are dropped too (use <see cref="IsNumeric"/> first when they matter).</summary>
    public static string? Digits(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var digits = new string(code.Where(char.IsAsciiDigit).ToArray());
        return digits.Length == 0 ? null : digits;
    }

    /// <summary>The comparison key: the digits without leading zeros ("" when there are none).</summary>
    public static string Key(string? code) => Digits(code)?.TrimStart('0') ?? "";

    /// <summary>Whether <paramref name="code"/> is a numeric barcode: only digits, spaces and dashes, with at least
    /// <paramref name="minDigits"/> digits.</summary>
    public static bool IsNumeric(string? code, int minDigits = 6) =>
        !string.IsNullOrWhiteSpace(code)
        && code.All(c => char.IsAsciiDigit(c) || c is ' ' or '-')
        && code.Count(char.IsAsciiDigit) >= minDigits;

    /// <summary>A barcode as it's saved: a numeric one as its digits, anything else trimmed; null when blank.</summary>
    public static string? Clean(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var trimmed = code.Trim();
        return IsNumeric(trimmed, minDigits: 1) ? Digits(trimmed) : trimmed;
    }

    /// <summary>Whether <paramref name="code"/> is a GTIN (UPC-A, EAN-13, EAN-8, GTIN-14) whose check digit adds up.
    /// Informational: stores also key their own codes, so a bad check digit is never refused.</summary>
    public static bool HasValidCheckDigit(string? code)
    {
        var digits = Digits(code);
        if (digits is null || code!.Any(char.IsAsciiLetter) || digits.Length is not (8 or 12 or 13 or 14)) return false;
        var sum = 0;
        for (var i = 0; i < digits.Length - 1; i++)
        {
            // Weights 3,1,3,1… counted from the digit next to the check digit.
            var fromRight = digits.Length - 2 - i;
            sum += (digits[i] - '0') * (fromRight % 2 == 0 ? 3 : 1);
        }
        return (10 - sum % 10) % 10 == digits[^1] - '0';
    }
}
