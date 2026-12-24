namespace OmniCard.Shared.Cards;

/// <summary>Display names of the <see cref="CardGame"/> values, for messages and the API's game list.</summary>
public static class CardGameNames
{
    public static string DisplayName(this CardGame game) => game switch
    {
        CardGame.Mtg => "Magic: The Gathering",
        CardGame.OnePiece => "One Piece TCG",
        CardGame.Riftbound => "Riftbound",
        CardGame.Pokemon => "Pokémon",
        CardGame.YuGiOh => "Yu-Gi-Oh!",
        CardGame.FinalFantasy => "Final Fantasy TCG",
        CardGame.Cyberpunk => "Cyberpunk TCG",
        CardGame.Lorcana => "Disney Lorcana",
        CardGame.StarWarsUnlimited => "Star Wars: Unlimited",
        CardGame.UnionArena => "Union Arena",
        CardGame.FleshAndBlood => "Flesh and Blood",
        CardGame.Gundam => "Gundam Card Game",
        CardGame.Sorcery => "Sorcery: Contested Realm",
        CardGame.Digimon => "Digimon Card Game",
        CardGame.DragonBallSuper => "Dragon Ball Super CCG",
        _ => game.ToString(),
    };
}
