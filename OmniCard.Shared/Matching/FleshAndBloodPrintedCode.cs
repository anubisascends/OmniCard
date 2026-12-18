namespace OmniCard.Shared.Matching;

/// <summary>What a Flesh and Blood card prints on its bottom line: the card's number ("CRU038", "PEN210": set
/// prefix + three digits, one per pitch colour) and, from 2025 on, the language before it ("EN | PEN210").</summary>
/// <param name="Numbers">The numbers the reads could be, most voted first (empty when the line wasn't read). Each is
/// as printed, upper case; the catalog decides which exist.</param>
/// <param name="Language">The printed language marker, e.g. "EN" (not normalized); null on older frames.</param>
/// <param name="Pitch">The colour of the pitch strip along the top of the title bar ("Red", "Yellow", "Blue"), or
/// null when there is none or it couldn't be told. Read even when the line wasn't.</param>
public sealed record FleshAndBloodPrintedCode(IReadOnlyList<string> Numbers, string? Language, string? Pitch = null)
{
    public static readonly FleshAndBloodPrintedCode Empty = new([], null);
}
