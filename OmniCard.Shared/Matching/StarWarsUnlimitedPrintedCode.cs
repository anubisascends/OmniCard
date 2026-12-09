namespace OmniCard.Shared.Matching;

/// <summary>What a Star Wars: Unlimited card prints on the bottom-right of its frame: "TWI • EN [rarity] 080/257"
/// — the set code, the card's language and the number over the set size (tokens: "T1/T4"). Any part can be
/// null when it couldn't be read.</summary>
/// <param name="SetCode">The printed set code, e.g. "TWI" or "TS26" — TCGplayer's set abbreviation.</param>
/// <param name="Language">The printed language marker, e.g. "EN" or "FR" (not normalized).</param>
/// <param name="Number">The number without leading zeros: "80", or a token's "T1".</param>
/// <param name="Total">The set size without leading zeros: "257", or a token series' "T4".</param>
public sealed record StarWarsUnlimitedPrintedCode(string? SetCode, string? Language, string? Number, string? Total)
{
    public static readonly StarWarsUnlimitedPrintedCode Empty = new(null, null, null, null);

    /// <summary>Other numbers the OCR passes read ("1/84" beside "17/84"), most votes first. The catalog lookup
    /// tries them all and lets the scan's image pick, so one dropped digit can't name the wrong card.</summary>
    public IReadOnlyList<string> AlternateNumbers { get; init; } = [];

    /// <summary>"80/257", or just "80" when the total wasn't read; null without a number.</summary>
    public string? CatalogNumber => Number is null ? null : Total is null ? Number : $"{Number}/{Total}";
}
