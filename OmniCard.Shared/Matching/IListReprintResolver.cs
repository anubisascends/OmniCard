namespace OmniCard.Shared.Matching;

/// <summary>
/// Identifies MTG's The List (plst) reprints: scans that show the List's Planeswalker glyph. A List card
/// prints the original printing's set code and number, and plst rows are keyed by them ("{SET}-{number}").
/// Implemented by the Scryfall game service.
/// </summary>
public interface IListReprintResolver
{
    /// <summary>The plst printing the scan shows: a collector-line read whose plst row looks like the scan,
    /// else the plst row nearest in art. Null when nothing in plst is a clear match.</summary>
    CardMatch? FindListReprint(ulong imageHash, ulong[]? artHashes, IReadOnlyList<MtgPrintedIdentity> reads,
        IReadOnlyCollection<ulong>? otherImageHashes = null);

    /// <summary>The plst printing of an original printing the scan was identified as. Null when plst
    /// doesn't hold it.</summary>
    CardMatch? FindListVersionOf(CardMatch original, ulong[]? artHashes);
}
