namespace OmniCard.Shared.Sales;

/// <summary>
/// A store gift card: a number (pre-printed on a physical card and scanned, or made by OmniCard) whose balance is
/// the sum of its <see cref="GiftCardEntry"/> rows. Loaded by selling it at the counter (a cart line), spent as a
/// payment. Entries are only ever added, so the ledger is its own audit trail. No expiry.
/// </summary>
public class GiftCard
{
    public const int MinCodeLength = 6;
    public const int MaxCodeLength = 32;

    public int Id { get; set; }
    /// <summary>The card's number, stored normalized (<see cref="GiftCards.Normalize"/>: upper case, no spaces or
    /// dashes). Unique.</summary>
    public string Code { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";
    /// <summary>A disabled card (lost, stolen) can't be spent or loaded; its balance stays on record.</summary>
    public bool Disabled { get; set; }
}

/// <summary>One movement on a gift card: loaded (positive) or spent / taken back (negative).</summary>
public class GiftCardEntry
{
    public const int MaxReasonLength = 300;

    public int Id { get; set; }
    public int GiftCardId { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>The sale that loaded or spent it, if any.</summary>
    public int? OrderId { get; set; }
}

public static class GiftCards
{
    /// <summary>Letters and digits without the look-alikes (0/O, 1/I/L) for numbers OmniCard makes.</summary>
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <summary>A typed or scanned number as stored: upper case, spaces and dashes removed. Null when it isn't
    /// a usable number (too short or long, or other characters).</summary>
    public static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var clean = new string(code.Where(c => c is not (' ' or '-' or '\t')).ToArray()).ToUpperInvariant();
        return clean.Length is >= GiftCard.MinCodeLength and <= GiftCard.MaxCodeLength && clean.All(char.IsAsciiLetterOrDigit)
            ? clean
            : null;
    }

    /// <summary>A new random 16-character number (shown in groups of four).</summary>
    public static string NewCode()
    {
        Span<char> chars = stackalloc char[16];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = Alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(chars);
    }

    /// <summary>The number for display: groups of four.</summary>
    public static string Format(string code) =>
        string.Join("-", Enumerable.Range(0, (code.Length + 3) / 4).Select(i => code.Substring(i * 4, Math.Min(4, code.Length - i * 4))));

    /// <summary>The number as printed on a receipt: only its last four characters.</summary>
    public static string Masked(string code) => "••••" + (code.Length > 4 ? code[^4..] : code);
}
