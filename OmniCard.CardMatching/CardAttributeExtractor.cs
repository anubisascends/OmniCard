using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;

namespace OmniCard.CardMatching;

public static class CardAttributeExtractor
{
    public static string? ExtractColor(CardMatch match, CardGame game)
    {
        return game switch
        {
            CardGame.Mtg => ExtractMtgColor(match.Source as Card),
            CardGame.OnePiece => (match.Source as OptcgCard)?.CardColor,
            CardGame.Riftbound => (match.Source as RiftboundCard)?.Domain,
            CardGame.Pokemon => (match.Source as TcgCsvCard)?.CardType,
            CardGame.YuGiOh => (match.Source as TcgCsvCard)?.CardType,
            // FFTCG's colour is its element ("Fire", "Earth;Fire"), not its card type.
            CardGame.FinalFantasy => TcgCsvAttribute(match.Source as TcgCsvCard, "Element"),
            CardGame.Cyberpunk => TcgCsvAttribute(match.Source as TcgCsvCard, "Color"),
            CardGame.Lorcana => TcgCsvAttribute(match.Source as TcgCsvCard, "InkType"),
            CardGame.StarWarsUnlimited => TcgCsvAttribute(match.Source as TcgCsvCard, "Aspect"),
            CardGame.UnionArena => TcgCsvAttribute(match.Source as TcgCsvCard, "ActivationEnergy"),
            CardGame.FleshAndBlood => TcgCsvAttribute(match.Source as TcgCsvCard, Games.FleshAndBloodService.PitchColorKey),
            CardGame.Gundam => TcgCsvAttribute(match.Source as TcgCsvCard, "Color"),
            CardGame.Sorcery => TcgCsvAttribute(match.Source as TcgCsvCard, "Element"),
            CardGame.Digimon => TcgCsvAttribute(match.Source as TcgCsvCard, "Color"),
            CardGame.DragonBallSuper => TcgCsvAttribute(match.Source as TcgCsvCard, "Color"),
            _ => null
        };
    }

    /// <summary>Fills <paramref name="card"/>'s empty <see cref="CollectionCard.Color"/> /
    /// <see cref="CollectionCard.CardType"/> from its catalog printing — for paths whose payload carries
    /// only the identity (scan commits, tag-rule checks of unsaved scans). No-op when the printing isn't
    /// in the catalog.</summary>
    public static void FillFromCatalog(CollectionCard card, ICardGameService gameService)
    {
        if (string.IsNullOrEmpty(card.GameCardId)) return;
        if (gameService.FindCardById(card.GameCardId) is not { } source) return;
        var match = new CardMatch { Source = source };
        card.Color ??= ExtractColor(match, card.Game);
        card.CardType ??= ExtractCardType(match, card.Game);
    }

    public static string? ExtractCardType(CardMatch match, CardGame game)
    {
        return game switch
        {
            CardGame.Mtg => ExtractMtgCardType(match.Source as Card),
            CardGame.OnePiece => (match.Source as OptcgCard)?.CardType,
            CardGame.Riftbound => (match.Source as RiftboundCard)?.CardType,
            CardGame.Pokemon => (match.Source as TcgCsvCard)?.CardType,
            CardGame.YuGiOh => (match.Source as TcgCsvCard)?.CardType,
            CardGame.FinalFantasy => (match.Source as TcgCsvCard)?.CardType,
            CardGame.Cyberpunk => (match.Source as TcgCsvCard)?.CardType,
            CardGame.Lorcana => (match.Source as TcgCsvCard)?.CardType,
            CardGame.StarWarsUnlimited => (match.Source as TcgCsvCard)?.CardType,
            CardGame.UnionArena => (match.Source as TcgCsvCard)?.CardType,
            CardGame.FleshAndBlood => (match.Source as TcgCsvCard)?.CardType,
            CardGame.Gundam => (match.Source as TcgCsvCard)?.CardType,
            CardGame.Sorcery => (match.Source as TcgCsvCard)?.CardType,
            CardGame.Digimon => (match.Source as TcgCsvCard)?.CardType,
            CardGame.DragonBallSuper => (match.Source as TcgCsvCard)?.CardType,
            _ => null
        };
    }

    /// <summary>A TCGCSV extendedData attribute of the printing (e.g. Cyberpunk's "Color", Lorcana's "InkType"), or null.</summary>
    private static string? TcgCsvAttribute(TcgCsvCard? card, string name) =>
        card is null ? null
        : ExtendedDataParser.ParseToLookup(card.ExtendedDataJson).TryGetValue(name, out var v) && v.Length > 0 ? v : null;

    private static string ExtractMtgColor(Card? card)
    {
        if (card is null)
            return "Colorless";

        var colors = card.Colors;
        if (colors is null || colors.Count == 0)
        {
            return card.TypeLine.Contains("Land", StringComparison.OrdinalIgnoreCase)
                ? "Land"
                : "Colorless";
        }

        return string.Join("", colors);
    }

    // Store the FULL type line ("Legendary Creature — Vampire"), not a collapsed bucket. Subtypes and
    // supertypes live only in the full line, so collapsing to "Creature" would make t:vampire / t:legendary
    // unmatchable in owned-collection search. Callers that want a coarse primary type derive it on demand.
    private static string? ExtractMtgCardType(Card? card) => card?.TypeLine;
}
