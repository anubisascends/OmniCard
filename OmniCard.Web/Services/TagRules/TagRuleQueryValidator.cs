using OmniCard.Collection;
using OmniCard.CardMatching.Search;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Tags;

namespace OmniCard.Web.Services.TagRules;

/// <summary>
/// Strict checks for a tag rule's search query. The search box forgives mistakes (an unknown field
/// quietly becomes a name search), but a rule writes tags to every card it matches, so a typo must be
/// an error instead. Rules may only test what a card <i>is</i> — its printing (catalog fields) and the
/// copy's foil/condition/language — not where it sits, what it's tagged or what it's worth: location
/// and tags aren't settled while a scan is being reviewed, and prices move after the tag is applied.
/// </summary>
public static class TagRuleQueryValidator
{
    private const string NoSlabs = "Rules can't use a slab's grade — they look at raw cards.";

    private static readonly Dictionary<string, string> Disallowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["location"] = "Rules can't use location (loc:) — a scanned card's location isn't known until it's saved.",
        ["site"] = "Rules can't use site: — a scanned card's site isn't known until it's saved.",
        ["lane"] = "Rules can't use lane: — a scanned card's lane isn't known until it's saved.",
        ["tag"] = "Rules can't use tag: — rules only look at the card itself.",
        ["price"] = "Rules can't use prices — prices change after a tag is applied.",
        ["usd"] = "Rules can't use prices — prices change after a tag is applied.",
        ["eur"] = "Rules can't use prices — prices change after a tag is applied.",
        ["tix"] = "Rules can't use prices — prices change after a tag is applied.",
        ["grader"] = NoSlabs,
        ["grade"] = NoSlabs,
        ["cert"] = NoSlabs,
        ["date"] = "Rules can't use date: — use year: for a printing's release year.",
    };

    /// <summary>Fields a rule may not use (the query builder leaves them out).</summary>
    public static IReadOnlyCollection<string> DisallowedFields => Disallowed.Keys;

    /// <summary>The copy's own is: flags a rule may use.</summary>
    public static IReadOnlyCollection<string> AllowedOwnedFlags => OwnedIsFlags;

    private static readonly HashSet<string> Directives = new(StringComparer.OrdinalIgnoreCase)
        { "order", "direction", "unique", "display", "prefer" };

    /// <summary>The copy's own is: flags (from the lot). is:missing / is:missingdb are bookkeeping flags,
    /// not card properties, so rules can't use them.</summary>
    private static readonly HashSet<string> OwnedIsFlags = new(StringComparer.OrdinalIgnoreCase) { "foil", "nonfoil" };

    /// <summary>Problems with <paramref name="query"/> for a rule of <paramref name="game"/>, parsed with
    /// that game's <paramref name="schema"/>. Empty = valid. Scan validation rules pass
    /// <paramref name="allowTags"/>: they check a scan's tags as the reviewer left them.</summary>
    public static IReadOnlyList<string> Validate(CardGame game, string? query, SearchSchema schema, bool allowTags = false)
    {
        if (string.IsNullOrWhiteSpace(query))
            return ["Enter a search query."];
        if (query.Length > TagRule.MaxQueryLength)
            return [$"The query is too long (max {TagRule.MaxQueryLength} characters)."];

        var node = ScryfallQueryParser.ParseFilter(query, schema);
        if (node is null)
            return ["Enter a search query."];

        return Errors(game, node, schema, allowTags ? TagsOnly : NoExtraFields);
    }

    /// <summary>Copy fields a pricing rule may use on top of a tag rule's: a reprice looks at stock already in
    /// place, so where a copy is, how it's tagged, what it's worth and when it came in are all settled.</summary>
    public static readonly IReadOnlySet<string> PricingFields =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "location", "site", "lane", "tag", "price", "date" };

    private static readonly IReadOnlySet<string> TagsOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "tag" };
    private static readonly IReadOnlySet<string> NoExtraFields = new HashSet<string>();

    /// <summary>Problems with a pricing rule's <paramref name="query"/>: the tag-rule checks, except that
    /// <see cref="PricingFields"/> are allowed and an empty query is a catch-all (every copy of the game).</summary>
    public static IReadOnlyList<string> ValidatePricing(CardGame game, string? query, SearchSchema schema)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        if (query.Length > OmniCard.Shared.Pricing.PricingRule.MaxQueryLength)
            return [$"The query is too long (max {OmniCard.Shared.Pricing.PricingRule.MaxQueryLength} characters)."];
        var node = ScryfallQueryParser.ParseFilter(query, schema);
        return node is null ? [] : Errors(game, node, schema, PricingFields);
    }

    private static List<string> Errors(CardGame game, FilterNode node, SearchSchema schema, IReadOnlySet<string> allowed)
    {
        var errors = new List<string>();
        foreach (var f in Fields(node))
        {
            var error = Check(game, f, schema, allowed);
            if (error is not null && !errors.Contains(error)) errors.Add(error);
        }
        return errors;
    }

    private static string? Check(CardGame game, FieldFilter f, SearchSchema schema, IReadOnlySet<string> allowed)
    {
        if (allowed.Contains(f.Field))
            return string.IsNullOrWhiteSpace(f.Value) ? $"'{f.Field}:' needs a value." : null;
        if (Disallowed.TryGetValue(f.Field, out var why)) return why;
        if (Directives.Contains(f.Field)) return $"'{f.Field}:' sorts results; it isn't allowed in a rule.";
        if (string.IsNullOrWhiteSpace(f.Value)) return $"'{f.Field}:' needs a value.";

        if (f.Field == "is")
        {
            var v = f.Value.Trim();
            if (OwnedIsFlags.Contains(v)) return null;
            // is:bulk is decided from the market price: a pricing rule (which may use prices) can ask it.
            if (v.Equals(CollectionQueryBuilder.BulkFlag, StringComparison.OrdinalIgnoreCase))
                return allowed.Contains("price") ? null : "Rules can't use is:bulk — prices change after a tag is applied.";
            if (v.Equals("missing", StringComparison.OrdinalIgnoreCase) || v.Equals("missingdb", StringComparison.OrdinalIgnoreCase)
                || v.Equals("buylist", StringComparison.OrdinalIgnoreCase)
                || v.Equals("graded", StringComparison.OrdinalIgnoreCase) || v.Equals("slab", StringComparison.OrdinalIgnoreCase))
                return $"Rules can't use is:{v}.";
            return game == CardGame.Mtg && ScryfallCardFilter.IsFlags.Contains(v) ? null : $"Unknown flag 'is:{v}'.";
        }

        // Bare words parse as name searches; anything else must be a field this game declares.
        return f.Field == "name" || schema.Find(f.Field) is not null ? null : $"Unknown field '{f.Field}'.";
    }

    private static IEnumerable<FieldFilter> Fields(FilterNode node) => node switch
    {
        FieldFilter f => [f],
        AndFilter a => a.Children.SelectMany(Fields),
        OrFilter o => o.Children.SelectMany(Fields),
        NotFilter n => Fields(n.Inner),
        _ => [],
    };
}
