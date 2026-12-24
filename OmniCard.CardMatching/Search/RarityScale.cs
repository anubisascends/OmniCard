using OmniCard.Shared.Cards;

namespace OmniCard.CardMatching.Search;

/// <summary>
/// Each game's rarity ladder (lowest first), so <c>r&lt;hero</c> / <c>r&gt;=sr</c> order by the game's own
/// rarities instead of MTG's. A game without its own ladder uses MTG's (common → mythic), as before.
/// Rarities off the ladder (FFTCG Starter/Promo, One Piece Leader…) are unranked: they match <c>=</c> and
/// <c>!=</c> literally, <c>:</c> as a substring (3+ letters), never an ordering. Shorthands (FFTCG <c>r:h</c> → Hero,
/// Scryfall's <c>r:m</c> → mythic) apply first. Every search path (collection SQL,
/// <c>CollectionCardMatcher</c>, each catalog's search) goes through here so they agree.
/// </summary>
public static class RarityScale
{
    private sealed record Ladder(string[] Order, IReadOnlyDictionary<string, string> Aliases);

    // Scryfall's one-letter rarities.
    private static readonly Ladder Mtg = new(
        ScryfallQueryParser.RarityOrder,
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = "common", ["u"] = "uncommon", ["r"] = "rare", ["m"] = "mythic", ["s"] = "special", ["b"] = "bonus",
        });

    private static readonly Dictionary<CardGame, Ladder> Ladders = new()
    {
        // FFTCG prints the rarity letter after the card number ("1-001H").
        [CardGame.FinalFantasy] = new(
            ["Common", "Rare", "Hero", "Legend"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["c"] = "Common", ["r"] = "Rare", ["h"] = "Hero", ["l"] = "Legend", ["s"] = "Starter", ["p"] = "Promo",
            }),
        // The catalog stores One Piece's printed codes; the words work too.
        [CardGame.OnePiece] = new(
            ["C", "UC", "R", "SR", "SEC"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["common"] = "C", ["uncommon"] = "UC", ["rare"] = "R", ["super rare"] = "SR", ["secret rare"] = "SEC",
                ["secret"] = "SEC", ["leader"] = "L", ["promo"] = "P", ["treasure rare"] = "TR",
            }),
        // "Special" (starter-deck printings) is off the ladder.
        [CardGame.StarWarsUnlimited] = new(
            ["Common", "Uncommon", "Rare", "Legendary"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["c"] = "Common", ["u"] = "Uncommon", ["r"] = "Rare", ["l"] = "Legendary", ["s"] = "Special",
            }),
        // Each star parallel (TCGplayer's "R*", printed R★) ranks just above its base rarity, so r>=sr finds the
        // SR parallels too. AP (action point), SP and the Precious Booster "Pc…" rarities are off the ladder.
        [CardGame.UnionArena] = new(
            ["C", "C*", "C**", "U", "U*", "U**", "U***", "R", "R*", "R**", "SR", "SR*", "SR**", "SR***", "UR"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["common"] = "C", ["uncommon"] = "U", ["rare"] = "R", ["super rare"] = "SR", ["ultra rare"] = "UR",
                ["special"] = "SP", ["action point"] = "AP",
            }),
        // Marvels (alternate-art cold foils of cards of any rarity), Promo and set-specific extras (High Seas'
        // "Pirate Booty") are off the ladder.
        [CardGame.FleshAndBlood] = new(
            ["Token", "Basic", "Common", "Rare", "Super Rare", "Majestic", "Legendary", "Fabled"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["t"] = "Token", ["b"] = "Basic", ["c"] = "Common", ["r"] = "Rare", ["s"] = "Super Rare",
                ["sr"] = "Super Rare", ["m"] = "Majestic", ["l"] = "Legendary", ["f"] = "Fabled", ["v"] = "Marvel",
                ["p"] = "Promo",
            }),
        // Sorcery: Contested Realm's rarities double as its copy limits (Ordinary 4 … Unique 1).
        [CardGame.Sorcery] = new(
            ["Ordinary", "Exceptional", "Elite", "Unique"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["o"] = "Ordinary", ["ord"] = "Ordinary", ["e"] = "Exceptional", ["ex"] = "Exceptional",
                ["el"] = "Elite", ["u"] = "Unique", ["p"] = "Promo",
            }),
        // Each parallel (C+, R+, LR+, LR++ …) ranks just above its base rarity, so r>=lr finds the LR parallels too.
        // Promo is off the ladder.
        [CardGame.Gundam] = new(
            ["Common", "C+", "C++", "Uncommon", "U+", "Rare", "R+", "Legend Rare", "LR+", "LR++"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["c"] = "Common", ["u"] = "Uncommon", ["uc"] = "Uncommon", ["r"] = "Rare", ["lr"] = "Legend Rare",
                ["l"] = "Legend Rare", ["legend"] = "Legend Rare", ["p"] = "Promo",
            }),
        // Special Rare (the "SP" versions) and Ultimate Rare sit above Secret Rare. Promo is off the ladder.
        [CardGame.Digimon] = new(
            ["Common", "Uncommon", "Rare", "Super Rare", "Secret Rare", "Special Rare", "Ultimate Rare"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["c"] = "Common", ["u"] = "Uncommon", ["uc"] = "Uncommon", ["r"] = "Rare", ["sr"] = "Super Rare",
                ["sec"] = "Secret Rare", ["scr"] = "Secret Rare", ["sp"] = "Special Rare", ["spr"] = "Special Rare",
                ["ur"] = "Ultimate Rare", ["p"] = "Promo",
            }),
        // Special Rare (the "SPR" versions) sits between Super and Secret Rare, God Rare above both. The one-set chase
        // rarities (Giant Force Rare, Son Gohan Rare …), Expansion, Starter and Promo are off the ladder.
        [CardGame.DragonBallSuper] = new(
            ["Common", "Uncommon", "Rare", "Super Rare", "Special Rare", "Secret Rare", "God Rare"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["c"] = "Common", ["u"] = "Uncommon", ["uc"] = "Uncommon", ["r"] = "Rare", ["sr"] = "Super Rare",
                ["spr"] = "Special Rare", ["sp"] = "Special Rare", ["scr"] = "Secret Rare", ["sec"] = "Secret Rare",
                ["gdr"] = "God Rare", ["slr"] = "Special Leader Rare", ["ex"] = "Expansion Rare", ["st"] = "Starter Rare",
                ["p"] = "Promo", ["pr"] = "Promo",
            }),
        [CardGame.Riftbound] = new(
            ["Common", "Uncommon", "Rare", "Epic", "Showcase"],
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)),
    };

    private static Ladder For(CardGame? game) =>
        game is { } g && Ladders.TryGetValue(g, out var ladder) ? ladder : Mtg;

    /// <summary>Games whose ladder differs from MTG's (the "All Games" search orders each by its own).</summary>
    public static IReadOnlyCollection<CardGame> GamesWithOwnLadder => Ladders.Keys;

    /// <summary>The game's ranked rarities, lowest first (MTG's for a game without its own, or no game).</summary>
    public static IReadOnlyList<string> OrderFor(CardGame? game) => For(game).Order;

    /// <summary>The value with the game's rarity shorthand applied (FFTCG <c>h</c> → <c>Hero</c>).</summary>
    public static string Normalize(CardGame? game, string value)
    {
        var trimmed = value.Trim();
        return For(game).Aliases.TryGetValue(trimmed, out var full) ? full : trimmed;
    }

    /// <summary>Rank of <paramref name="rarity"/> on the game's ladder (case-insensitive), or -1 when unranked.</summary>
    public static int Rank(CardGame? game, string? rarity) =>
        rarity is null ? -1 : Array.FindIndex(For(game).Order, r => r.Equals(rarity.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The rarities that satisfy <paramref name="op"/> <paramref name="value"/> on the game's ladder, or null
    /// when the value (after its shorthand) isn't on the ladder — the caller then compares it literally.
    /// <c>:</c> and <c>=</c> both mean that exact rarity.
    /// </summary>
    public static IReadOnlyList<string>? Matching(CardGame? game, ComparisonOp op, string value)
    {
        var order = For(game).Order;
        var rank = Rank(game, Normalize(game, value));
        if (rank < 0) return null;

        return op switch
        {
            ComparisonOp.NotEqual => order.Where((_, i) => i != rank).ToList(), // ranked ones only — see Matches
            ComparisonOp.LessThan => order.Where((_, i) => i < rank).ToList(),
            ComparisonOp.GreaterThan => order.Where((_, i) => i > rank).ToList(),
            ComparisonOp.LessOrEqual => order.Where((_, i) => i <= rank).ToList(),
            ComparisonOp.GreaterOrEqual => order.Where((_, i) => i >= rank).ToList(),
            _ => [order[rank]],
        };
    }

    /// <summary>
    /// Does a card of <paramref name="game"/> with <paramref name="rarity"/> satisfy the filter? In-memory twin of
    /// <see cref="CatalogSearchExpressionBuilder.RarityPredicate"/> and the collection's SQL builder. <c>!=</c> is
    /// "not that rarity" (unranked and blank rarities included); the ordering operators only ever match ranked
    /// rarities. An unranked value compares literally (an ordering operator then means equality, as before),
    /// except a 3+ letter <c>:</c>, a substring match so a partial word (Pokémon <c>r:holo</c>) finds its rarities.
    /// </summary>
    public static bool Matches(CardGame? game, string? rarity, ComparisonOp op, string value)
    {
        if (op == ComparisonOp.NotEqual)
            return !Matches(game, rarity, ComparisonOp.Exact, value);

        if (IsPartial(game, op, value))
            return rarity is not null && rarity.Contains(Normalize(game, value), StringComparison.OrdinalIgnoreCase);

        var targets = Matching(game, op, value) ?? [Normalize(game, value)];
        return targets.Contains(rarity?.Trim() ?? "", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Is this a <c>:</c> search for part of a rarity's name (Pokémon <c>r:holo</c>)? Only for a value off
    /// the ladder of 3+ letters — a shorter one is a shorthand meant for another game (<c>r:m</c> under All Games
    /// must not find FFTCG's Common), so it compares literally.</summary>
    public static bool IsPartial(CardGame? game, ComparisonOp op, string value) =>
        op == ComparisonOp.Contains && Matching(game, op, value) is null && Normalize(game, value).Length >= 3;

    /// <summary>The rarities a non-<c>!=</c> filter accepts: the ladder slice, or the literal value when unranked.
    /// For <c>!=</c>, the one rarity to exclude.</summary>
    public static IReadOnlyList<string> Targets(CardGame? game, ComparisonOp op, string value) =>
        op == ComparisonOp.NotEqual
            ? Matching(game, ComparisonOp.Exact, value) ?? [Normalize(game, value)]
            : Matching(game, op, value) ?? [Normalize(game, value)];
}
