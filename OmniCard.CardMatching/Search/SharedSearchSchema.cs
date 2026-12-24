namespace OmniCard.CardMatching.Search;

/// <summary>
/// The MTG-agnostic core search fields every game inherits — the ones backed by columns on
/// <c>CollectionCard</c> or handled by dedicated builders (tag/is/price/date). Mirrors the aliases in
/// <see cref="ScryfallQueryParser.NormalizeField"/>. Game schemas are built as <see cref="Default"/>
/// plus their own game-specific fields via <see cref="WithGameFields"/>.
/// </summary>
public static class SharedSearchSchema
{
    private static readonly ComparisonOp[] OrderedOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    /// <summary>The core fields, in the order shown in the syntax-help popover.</summary>
    public static IReadOnlyList<SearchFieldDefinition> CoreFields { get; } =
    [
        new() { Canonical = "name", Aliases = ["name", "n"], Kind = SearchFieldKind.Core,
                Description = "Card name (also matches bare words). Use !name for an exact match.", Example = "name:bolt" },
        new() { Canonical = "set", Aliases = ["set", "s", "e", "edition"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Set,
                Description = "Set / edition code.", Example = "set:dom" },
        new() { Canonical = "cn", Aliases = ["cn", "number"], Kind = SearchFieldKind.Core,
                Description = "Collector number.", Example = "cn:123" },
        new() { Canonical = "type", Aliases = ["type", "t"], Kind = SearchFieldKind.Core,
                Description = "Card type line.", Example = "t:creature" },
        new() { Canonical = "rarity", Aliases = ["rarity", "r"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Rarity,
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
                    ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual],
                Description = "Rarity (supports <, >, <=, >= ordering).", Example = "r>=rare" },
        new() { Canonical = "color", Aliases = ["color", "c", "id", "identity", "ci", "commander"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Color,
                Description = "Colors (WUBRG letters, or colorless/multicolor).", Example = "c:u" },
        new() { Canonical = "condition", Aliases = ["condition", "cond"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Condition, Choices = ["NM", "LP", "MP", "HP", "DMG"],
                Description = "Card condition (NM, LP, …).", Example = "cond:nm" },
        new() { Canonical = "lang", Aliases = ["lang", "language"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Language,
                Description = "Card language (en, ja, de, fr, it, es, pt, ko, zhs, …).", Example = "lang:ja" },
        new() { Canonical = "location", Aliases = ["location", "loc"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Location,
                Description = "Storage location name.", Example = "loc:binder" },
        new() { Canonical = "site", Aliases = ["site"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Site,
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual],
                Description = "Site (a home, a shop) the card's location belongs to.", Example = "site:shop" },
        new() { Canonical = "lane", Aliases = ["lane"], Kind = SearchFieldKind.Core,
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual],
                Description = "Lane of a multi-lane box (exact name).", Example = "lane:2" },
        new() { Canonical = "grader", Aliases = ["grader"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Choice,
                Choices = ["PSA", "BGS", "CGC", "SGC", "TAG", "Other"],
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual],
                Description = "Company that graded the slab.", Example = "grader:psa" },
        new() { Canonical = "grade", Aliases = ["grade"], Kind = SearchFieldKind.Core, ValueKind = SearchValueKind.Number,
                SupportedOps = OrderedOps,
                Description = "Grade of a slab (supports <, >, <=, >=).", Example = "grade>=9" },
        new() { Canonical = "cert", Aliases = ["cert"], Kind = SearchFieldKind.Core,
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual],
                Description = "Certification number on a slab's label (exact).", Example = "cert:12345678" },
        new() { Canonical = "is", Aliases = ["is", "not"], Kind = SearchFieldKind.Special, ValueKind = SearchValueKind.Flag,
                Description = "Boolean flags: is:foil, is:missing. Use not: to negate.", Example = "is:foil" },
        new() { Canonical = "foil", Aliases = ["foil"], Kind = SearchFieldKind.Special, ValueKind = SearchValueKind.Boolean, Choices = ["true", "false"],
                Description = "Foil filter (foil:true / foil:false).", Example = "foil:true" },
        new() { Canonical = "tag", Aliases = ["tag", "tags"], Kind = SearchFieldKind.Special, ValueKind = SearchValueKind.Tag,
                Description = "User tag on the card.", Example = "tag:trade" },
        new() { Canonical = "price", Aliases = ["price"], Kind = SearchFieldKind.Special, ValueKind = SearchValueKind.Money,
                SupportedOps = OrderedOps,
                Description = "Market price (supports <, >, <=, >=).", Example = "price>=5" },
        new() { Canonical = "date", Aliases = ["date"], Kind = SearchFieldKind.Special, ValueKind = SearchValueKind.Date,
                SupportedOps = OrderedOps,
                Description = "Date the copy was added: a day, month or year (supports <, >, <=, >=).", Example = "date>=2024-01-01" },
    ];

    /// <summary>Shared schema with only the core fields — used for MTG (whose flavor these already
    /// match) and for the "All Games" collection view.</summary>
    public static SearchSchema Default { get; } = new(CoreFields);

    /// <summary>Compose a game schema: the core fields plus the game's own fields. Game fields are
    /// appended last so their aliases win any collision (e.g. FFTCG's <c>e</c>→element beats core
    /// <c>e</c>→set) — see <see cref="SearchSchema"/>'s alias map. A claimed alias is also dropped
    /// from the core field's list (or the core field dropped, when the game redefines it outright) so
    /// the syntax-help popover doesn't show it twice. A game field of kind <see cref="SearchFieldKind.Core"/>
    /// with a core field's name is that game's wording of the same field (FFTCG's rarity ladder in the help
    /// text): it takes the core field's place.</summary>
    public static SearchSchema WithGameFields(IEnumerable<SearchFieldDefinition> gameFields)
    {
        var games = gameFields.ToList();
        var restated = games
            .Where(g => g.Kind == SearchFieldKind.Core && CoreFields.Any(c => c.Canonical == g.Canonical))
            .ToDictionary(g => g.Canonical, StringComparer.OrdinalIgnoreCase);
        var added = games.Where(g => !restated.ContainsKey(g.Canonical)).ToList();
        var claimed = added.SelectMany(f => f.Aliases.Append(f.Canonical)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var core = CoreFields
            .Select(f => restated.GetValueOrDefault(f.Canonical) ?? f)
            .Where(f => !claimed.Contains(f.Canonical))
            .Select(f => f.Aliases.Any(claimed.Contains)
                ? f with { Aliases = f.Aliases.Where(a => !claimed.Contains(a)).ToList() }
                : f);
        return new(core.Concat(added));
    }
}
