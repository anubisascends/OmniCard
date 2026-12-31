using OmniCard.Collection;
using OmniCard.Api.Contracts;
using OmniCard.CardMatching.Search;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Sales;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Services.Search;

/// <summary>Which search bar a query is for: each understands a different set of fields.</summary>
public enum SearchContext
{
    /// <summary>Owned-card search (Collection, Location, Locations, Binder, dashboard widgets).</summary>
    Collection,
    /// <summary>Sales ▸ Listings: collection search plus top-level <c>channel:</c>/<c>status:</c> (<see cref="ListingGrid"/>).</summary>
    Listings,
    /// <summary>Tag rules — strict, see <see cref="TagRuleQueryValidator"/>.</summary>
    TagRule,
    /// <summary>Lane rules — the tag-rule syntax.</summary>
    LaneRule,
    /// <summary>Scan validation rules — the tag-rule syntax plus <c>tag:</c>.</summary>
    ScanValidation,
    /// <summary>A search of the game catalog (the binder foil rule): printing fields only, no copy fields.</summary>
    Catalog,
    /// <summary>Pricing rules — strict like tag rules, but where a copy is, its tags, price and date are allowed
    /// (<see cref="TagRuleQueryValidator.ValidatePricing"/>).</summary>
    PricingRule,
}

/// <summary>
/// The fields each <see cref="SearchContext"/> offers the query builder and syntax help, and the strict
/// checks the rule bars run. The rule bars' own validators stay the source of truth on save.
/// </summary>
public static class SearchContexts
{
    /// <summary>The copy's own is: flags in owned-card search (<c>CollectionQueryBuilder.OwnedIsFlags</c>).</summary>
    private static readonly string[] OwnedFlags = ["foil", "nonfoil", "missing", "missingdb", "buylist", "bulk", "graded"];

    /// <summary>Copy fields a catalog search can't answer.</summary>
    private static readonly HashSet<string> CatalogExcluded = new(StringComparer.OrdinalIgnoreCase)
        { "location", "site", "lane", "tag", "price", "date", "condition", "foil", "grader", "grade", "cert" };

    public static SearchContext Parse(string? context) => (context ?? "").Trim().ToLowerInvariant() switch
    {
        "listings" => SearchContext.Listings,
        "tagrule" => SearchContext.TagRule,
        "lanerule" => SearchContext.LaneRule,
        "scanvalidation" => SearchContext.ScanValidation,
        "catalog" => SearchContext.Catalog,
        "pricingrule" => SearchContext.PricingRule,
        _ => SearchContext.Collection,
    };

    public static string Id(SearchContext context) => context switch
    {
        SearchContext.Listings => "listings",
        SearchContext.TagRule => "tagRule",
        SearchContext.LaneRule => "laneRule",
        SearchContext.ScanValidation => "scanValidation",
        SearchContext.Catalog => "catalog",
        SearchContext.PricingRule => "pricingRule",
        _ => "collection",
    };

    public static bool IsStrict(SearchContext context) =>
        context is SearchContext.TagRule or SearchContext.LaneRule or SearchContext.ScanValidation or SearchContext.PricingRule;

    /// <summary>The schema a bar parses with: the game's own (MTG's catalog flavour for catalog search), or
    /// the shared core one with no game.</summary>
    public static SearchSchema SchemaFor(CardGame? game, SearchContext context, IEnumerable<ICardGameService> games)
    {
        if (game == CardGame.Mtg && context == SearchContext.Catalog) return MtgSearchSchema.Catalog;
        return game is { } g && games.FirstOrDefault(s => s.Game == g) is IGameFieldResolver r
            ? r.SearchSchema
            : SharedSearchSchema.Default;
    }

    /// <summary>The fields <paramref name="context"/> offers, as the SPA's schema.</summary>
    public static SearchSchemaDto Describe(SearchSchema schema, CardGame? game, SearchContext context)
    {
        var excluded = Excluded(context);
        var fields = new List<SearchFieldDto>();
        foreach (var f in schema.Fields)
        {
            if (excluded.Contains(f.Canonical)) continue;
            var dto = DtoMapping.ToDto(f);
            if (f.Canonical == "is")
            {
                var flags = Flags(game, context);
                if (flags.Count == 0) continue;
                dto = dto with { Choices = flags };
            }
            fields.Add(dto);
        }

        if (context == SearchContext.Listings)
        {
            fields.Add(ListingToken("channel", [.. Enum.GetValues<SalesChannel>().Where(c => c is not SalesChannel.CardNexus).Select(c => c.ToString())],
                "Where the copy is listed (Sales ▸ Listings only).", "channel:ebay"));
            fields.Add(ListingToken("status", Enum.GetNames<ListingStatus>(),
                "Listing status (Sales ▸ Listings only).", "status:picked"));
        }

        return new SearchSchemaDto(game is { } g ? DtoMapping.GameId(g) : "all", fields)
        {
            Context = Id(context),
            Strict = IsStrict(context),
        };
    }

    /// <summary>The bar's own complaints about <paramref name="query"/> (rule bars only, a chosen game only).</summary>
    public static IReadOnlyList<string> Validate(CardGame? game, SearchContext context, string query, SearchSchema schema)
    {
        if (!IsStrict(context) || game is not { } g || string.IsNullOrWhiteSpace(query)) return [];
        if (context == SearchContext.PricingRule) return TagRuleQueryValidator.ValidatePricing(g, query, schema);
        return TagRuleQueryValidator.Validate(g, query, schema, allowTags: context == SearchContext.ScanValidation);
    }

    private static IReadOnlySet<string> Excluded(SearchContext context) => context switch
    {
        SearchContext.TagRule or SearchContext.LaneRule =>
            TagRuleQueryValidator.DisallowedFields.ToHashSet(StringComparer.OrdinalIgnoreCase),
        SearchContext.ScanValidation =>
            TagRuleQueryValidator.DisallowedFields.Where(f => f != "tag").ToHashSet(StringComparer.OrdinalIgnoreCase),
        SearchContext.Catalog => CatalogExcluded,
        SearchContext.PricingRule => TagRuleQueryValidator.DisallowedFields
            .Where(f => !TagRuleQueryValidator.PricingFields.Contains(f)).ToHashSet(StringComparer.OrdinalIgnoreCase),
        _ => new HashSet<string>(),
    };

    private static List<string> Flags(CardGame? game, SearchContext context)
    {
        IEnumerable<string> owned = context switch
        {
            SearchContext.Catalog => [],
            SearchContext.PricingRule => [.. TagRuleQueryValidator.AllowedOwnedFlags, CollectionQueryBuilder.BulkFlag],
            SearchContext.TagRule or SearchContext.LaneRule or SearchContext.ScanValidation
                => TagRuleQueryValidator.AllowedOwnedFlags,
            _ => OwnedFlags,
        };
        IEnumerable<string> catalog = game == CardGame.Mtg ? ScryfallCardFilter.IsFlags.Order(StringComparer.OrdinalIgnoreCase) : [];
        return owned.Concat(catalog).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static SearchFieldDto ListingToken(string name, IReadOnlyList<string> values, string description, string example) =>
        new(name, [name], [], description, example, "special")
        {
            Ops = [":"],
            ValueKind = "choice",
            Choices = values.Select(v => v.ToLowerInvariant()).ToList(),
            TopLevelOnly = true,
        };

    /// <summary>A parsed query as the SPA's tree.</summary>
    public static SearchNodeDto? ToDto(FilterNode? node) => node switch
    {
        null => null,
        FieldFilter f => new SearchNodeDto("field", f.Field, OpToken(f.Op), f.Value, f.Negated),
        AndFilter a => new SearchNodeDto("and", Children: a.Children.Select(c => ToDto(c)!).ToList()),
        OrFilter o => new SearchNodeDto("or", Children: o.Children.Select(c => ToDto(c)!).ToList()),
        NotFilter n => new SearchNodeDto("not", Children: [ToDto(n.Inner)!]),
        _ => null,
    };

    public static string OpToken(ComparisonOp op) => op switch
    {
        ComparisonOp.Exact => "=",
        ComparisonOp.NotEqual => "!=",
        ComparisonOp.LessThan => "<",
        ComparisonOp.GreaterThan => ">",
        ComparisonOp.LessOrEqual => "<=",
        ComparisonOp.GreaterOrEqual => ">=",
        _ => ":",
    };
}
