namespace OmniCard.Shared.Matching;

public class CardMatch
{
    public string Name { get; init; } = "";
    public string SetCode { get; init; } = "";
    public string SetName { get; init; } = "";
    public string CollectorNumber { get; init; } = "";
    public string Rarity { get; init; } = "";
    public string? ImageUri { get; init; }
    public string GameSpecificId { get; init; } = "";
    public string? LocalImagePath { get; init; }

    /// <summary>The catalog row's language (<see cref="OmniCard.Shared.Games.CardLanguages"/> code), when the
    /// game's catalog tracks it; null for English-only catalogs.</summary>
    public string? Language { get; init; }

    /// <summary>Confidence percentage (0-100) based on match distance.</summary>
    public double? Confidence { get; init; }

    /// <summary>
    /// The full game-specific card object (Card for MTG, OptcgCard for One Piece).
    /// Used by the detail panel DataTemplates to display game-specific fields.
    /// </summary>
    public object Source { get; init; } = null!;

    /// <summary>Other printings that matched about as well as this one — the runners-up a reviewer should check
    /// (Sorcery's Alpha and Beta printings share their art). Null or empty when the match was clear.</summary>
    public IReadOnlyList<CardMatch>? Alternatives { get; init; }
}
