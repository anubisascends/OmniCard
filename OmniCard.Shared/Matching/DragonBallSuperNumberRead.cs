namespace OmniCard.Shared.Matching;

/// <summary>What the tab of a Dragon Ball Super CCG card reads as.</summary>
/// <param name="Numbers">The numbers it may print, best first; empty when no number shows.</param>
/// <param name="Agreement">How well the first one's glyphs agree with the print (at most 1).</param>
/// <param name="IsSure">The read is as good as certain: it holds even when the art looks unlike the catalog's.</param>
public sealed record DragonBallSuperNumberRead(IReadOnlyList<string> Numbers, double Agreement, bool IsSure)
{
    public static readonly DragonBallSuperNumberRead Empty = new([], 0, false);
}
