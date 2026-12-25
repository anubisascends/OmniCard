namespace OmniCard.Shared.Cards;

/// <summary>
/// Single source of truth for foil-finish vocabulary per game. A card's <c>FoilType</c> is a
/// sub-classification of the boolean foil flag (a Rainbow Foil and a Cold Foil of the same print
/// are different finishes with different values). The lists here are curated starters shown in the
/// finish dropdowns — the field itself is free-text, so users can add finishes not listed.
/// </summary>
public static class FoilTypes
{
    // "Other" is appended so users have an escape hatch in the dropdown; the field also accepts
    // any typed value. The first "real" entry of each list is the game's basic/most-common finish.
    private static readonly IReadOnlyList<string> Mtg =
        ["Foil", "Etched", "Rainbow", "Textured", "Galaxy", "Surge", "Halo", "Confetti",
         "Neon Ink", "Gilded", "Serialized", "Oil Slick", "Other"];

    private static readonly IReadOnlyList<string> Pokemon =
        ["Holofoil", "Reverse Holofoil", "Cosmos Holo", "Poké Ball Holo", "Master Ball Holo",
         "Confetti", "Other"];

    // Yu-Gi-Oh! foiling is expressed through rarities; "Foil" is the generic basic finish used for
    // backfill, followed by the specific holo rarities.
    private static readonly IReadOnlyList<string> YuGiOh =
        ["Foil", "Ultra Rare", "Secret Rare", "Ultimate Rare", "Ghost Rare", "Starlight Rare",
         "Gold Rare", "Prismatic Secret Rare", "Other"];

    private static readonly IReadOnlyList<string> FinalFantasy = ["Premium"];

    private static readonly IReadOnlyList<string> Riftbound = ["Foil", "Other"];

    private static readonly IReadOnlyList<string> Cyberpunk = ["Foil", "Other"];

    // Lorcana's foil is Cold Foil; Enchanted (and some promos) are full holofoil.
    private static readonly IReadOnlyList<string> Lorcana = ["Cold Foil", "Holofoil", "Other"];

    // Star Wars: Unlimited sells its foil variants (Hyperspace Foil, Prestige Foil) as their own products.
    private static readonly IReadOnlyList<string> StarWarsUnlimited =
        ["Foil", "Hyperspace Foil", "Prestige Foil", "Serialized", "Other"];

    // Union Arena's star parallels (R★, SR★★ …) and gold/box-topper foils are their own products; a plain
    // card's foil printing is "Foil".
    private static readonly IReadOnlyList<string> UnionArena =
        ["Foil", "Gold Foil", "Box Topper Foil", "Serial Numbered", "Other"];

    // Flesh and Blood's everyday foil is Rainbow Foil; Cold Foil (and its gold-stamped version) is the premium
    // finish. Marvels and Extended Arts are their own products.
    private static readonly IReadOnlyList<string> FleshAndBlood =
        ["Rainbow Foil", "Cold Foil", "Gold Cold Foil", "Other"];

    // Gundam Card Game's parallels (C+, R+, LR+ …) and promo versions are their own products; a card's foil
    // printing is "Foil".
    private static readonly IReadOnlyList<string> Gundam = ["Foil", "Other"];

    // Sorcery: Contested Realm has one foil finish; box toppers, precon and promo versions are their own products.
    private static readonly IReadOnlyList<string> Sorcery = ["Foil", "Other"];

    // Digimon Card Game's alternate arts, box toppers and event versions are their own products; a card's foil
    // printing is "Foil".
    private static readonly IReadOnlyList<string> Digimon = ["Foil", "Other"];

    // Dragon Ball Super CCG sells its special printings (SPR, gold-stamped, pre-release) as their own products; a
    // card's foil printing is "Foil".
    private static readonly IReadOnlyList<string> DragonBallSuper = ["Foil", "Gold Stamped", "Silver Foil", "Other"];

    private static readonly IReadOnlyList<string> OnePiece =
        ["Foil", "Alternate Art", "Manga", "Parallel", "Other"];

    /// <summary>Curated finish presets for the given game (for dropdowns). Never empty.</summary>
    public static IReadOnlyList<string> ForGame(CardGame game) => game switch
    {
        CardGame.Mtg => Mtg,
        CardGame.Pokemon => Pokemon,
        CardGame.YuGiOh => YuGiOh,
        CardGame.FinalFantasy => FinalFantasy,
        CardGame.Riftbound => Riftbound,
        CardGame.OnePiece => OnePiece,
        CardGame.Cyberpunk => Cyberpunk,
        CardGame.Lorcana => Lorcana,
        CardGame.StarWarsUnlimited => StarWarsUnlimited,
        CardGame.UnionArena => UnionArena,
        CardGame.FleshAndBlood => FleshAndBlood,
        CardGame.Gundam => Gundam,
        CardGame.Sorcery => Sorcery,
        CardGame.Digimon => Digimon,
        CardGame.DragonBallSuper => DragonBallSuper,
        _ => ["Foil"],
    };

    /// <summary>
    /// The finish assigned to existing/imported foil cards that have no explicit finish yet — the
    /// most common foil for the game. Used by the one-time backfill and as a sensible fallback.
    /// </summary>
    public static string BasicFoilType(CardGame game) => game switch
    {
        CardGame.Pokemon => "Holofoil",
        CardGame.FinalFantasy => "Premium",
        CardGame.Lorcana => "Cold Foil",
        CardGame.FleshAndBlood => "Rainbow Foil",
        _ => "Foil",
    };
}
