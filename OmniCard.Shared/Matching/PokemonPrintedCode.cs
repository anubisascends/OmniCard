namespace OmniCard.Shared.Matching;

/// <summary>What a Scarlet &amp; Violet-era (2023+) Pokémon card prints on the bottom-left: "[H] [SCR EN] 017/142"
/// — the set code and language in a box (black; on a dark band white, or outlined in white), then the number over
/// the set size. Any part can be null when it
/// couldn't be read; older cards print no such line and read as <see cref="Empty"/>.</summary>
/// <param name="SetCode">The printed set code, e.g. "SCR" or "POR" — TCGplayer's set abbreviation.</param>
/// <param name="Language">The printed language marker, e.g. "EN" (not normalized).</param>
/// <param name="Number">The number without leading zeros: "17".</param>
/// <param name="Total">The set size without leading zeros: "142"; null for a lone number (promos, energies).</param>
public sealed record PokemonPrintedCode(string? SetCode, string? Language, string? Number, string? Total)
{
    public static readonly PokemonPrintedCode Empty = new(null, null, null, null);

    /// <summary>Other numbers the OCR passes read, most votes first. The catalog lookup tries them all and lets
    /// the scan's image pick, so one misread digit can't name the wrong card on its own.</summary>
    public IReadOnlyList<string> AlternateNumbers { get; init; } = [];

    /// <summary>"17/142", or just "17" when no total was printed or read; null without a number.</summary>
    public string? CatalogNumber => Number is null ? null : Total is null ? Number : $"{Number}/{Total}";
}
