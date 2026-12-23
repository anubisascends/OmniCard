namespace OmniCard.Shared.Matching;

/// <summary>What a Disney Lorcana card prints on its bottom-left collector line, below the artist credit:
/// "54/204 • EN • 1" — the collector number over the set size, the card's language and the set number.
/// Any part can be null when it couldn't be read.</summary>
/// <param name="Number">The number as TCGplayer stores it: "54/204" (main sets) or a bare "8" (promos).</param>
/// <param name="Language">The printed language marker, e.g. "EN" or "FR" (not normalized).</param>
/// <param name="SetCode">The set number, e.g. "1" (The First Chapter); TCGplayer uses it as the set's
/// abbreviation, so it is the catalog set code as printed. Quest sets print e.g. "Q1".</param>
public sealed record LorcanaPrintedCode(string? Number, string? Language, string? SetCode)
{
    public static readonly LorcanaPrintedCode Empty = new(null, null, null);

    /// <summary>The other (number, set) pairs the OCR passes read, most votes first, besides this one. A digit
    /// often reads differently on one of the crops ("94/204" beside "54/204"), so each is looked up and the
    /// image picks between them (<c>LorcanaService.NarrowOcrCandidates</c>).</summary>
    public IReadOnlyList<LorcanaPrintedCode> Alternates { get; init; } = [];
}
