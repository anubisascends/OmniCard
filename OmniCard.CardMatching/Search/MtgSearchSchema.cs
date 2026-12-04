namespace OmniCard.CardMatching.Search;

/// <summary>
/// Magic: The Gathering's Scryfall-style search vocabulary. Two schemas are exposed because MTG is
/// searched two ways:
/// <list type="bullet">
/// <item><see cref="Catalog"/> — used by <c>ScryfallService.SearchCards</c> against the full Scryfall
/// catalog. It splits <c>c:</c> (colours) from <c>id:</c> (colour identity) as Scryfall does.</item>
/// <item><see cref="Public"/> — exposed via <c>IGameFieldResolver.SearchSchema</c> for the syntax-help
/// popover and owned-collection search. It keeps the shared core's merged <c>color</c> field (so the
/// existing single-column collection colour filter keeps working) and adds the catalog-only fields as
/// game-specific so they route through the collection's id-resolution path.</item>
/// </list>
/// </summary>
public static class MtgSearchSchema
{
    private static readonly ComparisonOp[] AllOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    /// <summary>Scryfall's format names (for f:/banned:/restricted:).</summary>
    private static readonly string[] Formats =
    [
        "standard", "pioneer", "modern", "legacy", "vintage", "commander", "pauper", "historic", "timeless",
        "explorer", "alchemy", "brawl", "standardbrawl", "oathbreaker", "paupercommander", "penny", "gladiator",
        "duel", "predh", "premodern", "oldschool", "future",
    ];

    /// <summary>Catalog-only fields (everything beyond the shared core name/set/cn/type/rarity/color/…).
    /// Marked <see cref="SearchFieldKind.GameSpecific"/> so the collection query routes them through
    /// <c>ResolveFieldCardIds</c>.</summary>
    public static IReadOnlyList<SearchFieldDefinition> GameFields { get; } =
    [
        F("oracle", ["oracle", "o"], "Rules text (use ~ for the card's own name).", "o:\"draw a card\""),
        F("fulloracle", ["fulloracle", "fo"], "Rules text including reminder text.", "fo:trample"),
        F("keyword", ["keyword", "kw"], "Keyword ability.", "kw:flying"),
        F("mana", ["mana", "m", "manacost"], "Mana cost symbols.", "m:{2}{W}{W}"),
        N("cmc", ["cmc", "mv", "manavalue"], "Mana value (supports <, >, <=, >=).", "cmc>=7"),
        N("power", ["power", "pow"], "Creature power (supports <, >, <=, >=; also pow>tou).", "pow>=5"),
        N("toughness", ["toughness", "tou"], "Creature toughness.", "tou<3"),
        N("loyalty", ["loyalty", "loy"], "Planeswalker starting loyalty.", "loy>=5"),
        N("defense", ["defense", "def"], "Battle defense.", "def>=4"),
        F("pt", ["pt", "powtou"], "Combined power/toughness.", "pt:2/2"),
        F("produces", ["produces"], "Mana colours the card can produce.", "produces:g"),
        N("devotion", ["devotion"], "Devotion (number of coloured pips).", "devotion>=3"),
        F("artist", ["artist", "a"], "Illustrator.", "a:\"rebecca guay\""),
        F("flavor", ["flavor", "ft"], "Flavor text.", "ft:goblin"),
        F("watermark", ["watermark", "wm"], "Watermark.", "wm:azorius"),
        F("border", ["border"], "Border colour (black, white, silver, borderless).", "border:borderless") with { Choices = ["black", "white", "borderless", "silver", "gold", "yellow"] },
        F("frame", ["frame"], "Frame year or effect (2015, showcase, extendedart).", "frame:showcase") with { Choices = ["1993", "1997", "2003", "2015", "future", "showcase", "extendedart", "legendary", "colorshifted", "enchantment", "etched", "inverted", "tombstone"] },
        F("stamp", ["stamp"], "Security stamp (oval, triangle, acorn, …).", "stamp:acorn") with { Choices = ["oval", "acorn", "triangle", "arena", "heart", "circle"] },
        F("layout", ["layout"], "Card layout (normal, split, transform, …).", "layout:transform") with { Choices = ["normal", "split", "flip", "transform", "modal_dfc", "meld", "leveler", "class", "case", "saga", "adventure", "mutate", "prototype", "battle", "planar", "scheme", "vanguard", "token", "double_faced_token", "emblem", "augment", "host", "art_series", "reversible_card"] },
        F("game", ["game"], "Availability (paper, mtgo, arena).", "game:arena") with { Choices = ["paper", "mtgo", "arena"] },
        F("lang", ["lang", "language"], "Language (en, ja, de, …).", "lang:ja") with { ValueKind = SearchValueKind.Language },
        N("year", ["year"], "Release year (supports <, >, <=, >=).", "year>=2020"),
        N("usd", ["usd"], "Price in US dollars.", "usd<1") with { ValueKind = SearchValueKind.Money },
        N("eur", ["eur"], "Price in euros.", "eur<1") with { ValueKind = SearchValueKind.Money },
        N("tix", ["tix"], "Price in MTGO tickets.", "tix<5") with { ValueKind = SearchValueKind.Money },
        N("edhrec", ["edhrec"], "EDHREC popularity rank (lower = more popular).", "edhrec<1000"),
        F("format", ["format", "f", "legal"], "Legal (or restricted) in a format.", "f:modern") with { Choices = Formats },
        F("banned", ["banned"], "Banned in a format.", "banned:legacy") with { Choices = Formats },
        F("restricted", ["restricted"], "Restricted in a format.", "restricted:vintage") with { Choices = Formats },
        F("st", ["st", "settype"], "Set type (expansion, masters, commander, …).", "st:masters") with { Choices = ["core", "expansion", "masters", "commander", "draft_innovation", "funny", "starter", "duel_deck", "from_the_vault", "spellbook", "premium_deck", "masterpiece", "arsenal", "planechase", "archenemy", "alchemy", "treasure_chest", "box", "promo", "token", "memorabilia", "minigame", "vanguard"] },
        F("in", ["in"], "Printed for a game (paper, mtgo, arena).", "in:paper") with { Choices = ["paper", "mtgo", "arena"] },
        F("has", ["has"], "Presence flags: has:watermark, has:indicator.", "has:watermark") with { Choices = ["watermark", "indicator"] },
    ];

    /// <summary>Colour identity — catalog-only (the owned Product's Color column holds the card's
    /// colours, so a land's identity would be lost), resolved through <c>ResolveFieldCardIds</c>.</summary>
    public static SearchFieldDefinition IdentityField { get; } =
        new() { Canonical = "identity", Aliases = ["identity", "id", "ci", "commander"], Kind = SearchFieldKind.GameSpecific, ValueKind = SearchValueKind.Color,
                SupportedOps = AllOps, Description = "Colour identity (WUBRG, colorless, multicolor, or a count).", Example = "id<=wu" };

    /// <summary>Colour fields split the way the catalog stores them (Colors vs ColorIdentity).</summary>
    private static readonly SearchFieldDefinition[] SplitColorFields =
    [
        new() { Canonical = "colors", Aliases = ["colors", "color", "c"], Kind = SearchFieldKind.GameSpecific, ValueKind = SearchValueKind.Color,
                SupportedOps = AllOps, Description = "Card colours (WUBRG, colorless, multicolor, or a count).", Example = "c:rg" },
        IdentityField,
    ];

    /// <summary>Schema for catalog search — splits <c>c</c> (colours) from <c>id</c> (identity). The
    /// split colour fields are appended last so their aliases win over the core merged <c>color</c>.</summary>
    public static SearchSchema Catalog { get; } =
        new(SharedSearchSchema.CoreFields.Concat(GameFields).Concat(SplitColorFields));

    /// <summary>Schema for the popover + owned-collection search — core (merged colour, owned column)
    /// plus the catalog-only game fields and <see cref="IdentityField"/>, whose <c>id</c>/<c>ci</c>
    /// aliases override the core colour field's.</summary>
    public static SearchSchema Public { get; } = SharedSearchSchema.WithGameFields(GameFields.Append(IdentityField));

    private static SearchFieldDefinition F(string canonical, string[] aliases, string desc, string example) =>
        new() { Canonical = canonical, Aliases = aliases, Kind = SearchFieldKind.GameSpecific, Description = desc, Example = example };

    private static SearchFieldDefinition N(string canonical, string[] aliases, string desc, string example) =>
        new() { Canonical = canonical, Aliases = aliases, Kind = SearchFieldKind.GameSpecific, SupportedOps = AllOps, Description = desc, Example = example };
}
