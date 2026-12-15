using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Search;
using OmniCard.Data.Catalogs;

namespace OmniCard.CardMatching.Games;

/// <summary>Gundam Card Game (Bandai; TCGCSV category 86). Catalog + prices come straight from TCGCSV like the other
/// <see cref="TcgCsvGameService{TContext}"/> games; cards are matched by image (no code-line OCR yet). Set codes are
/// TCGplayer's abbreviations, which match what the cards print (GD01, ST01, EB01, GCG-PR, GD01_b for Edition Beta).
/// <para>A card's number ("GD01-070") is what names it: the parallels (C+, R+, LR+, LR++ …), promo versions and
/// reprints are their own products with the same number, so the deck rule — at most four of a card number — counts
/// every printing together.</para>
/// <para><b>Traits.</b> TCGplayer lists them as "(Earth Federation) (White Base Team)"; they are stored as
/// "Earth Federation;White Base Team" (<see cref="NormalizeTraits"/>) so <c>trait:zeon</c> finds Zeon cards and not
/// Neo Zeon ones.</para></summary>
public sealed partial class GundamService : TcgCsvGameService<GundamDbContext>
{
    public GundamService(IHttpClientFactory httpClientFactory,
        IDbContextFactory<GundamDbContext> dbContextFactory, IPerceptualHashService hashService,
        IDataPathService dataPathService, ILogger<GundamService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 86;
    public override CardGame Game => CardGame.Gundam;
    protected override string GameKey => "gundam";

    /// <summary>The TCGCSV attribute holding a card's traits.</summary>
    public const string TraitKey = "Trait";

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV extendedData name.
    // The card's colour replaces the core MTG-letter color field: c:blue / c:u.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered C < U < R < LR with each parallel just above its base " +
                          "(C < C+ < C++ < U < U+ < R < R+ < LR < LR+ < LR++). Promo is unranked.",
            Example = "r>=lr",
        },
        new()
        {
            Canonical = "color", Aliases = ["color", "colour", "c"], SourceKey = "Color",
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["b"] = "Blue", ["u"] = "Blue", ["g"] = "Green", ["r"] = "Red", ["w"] = "White", ["p"] = "Purple",
            },
            Choices = ["Blue", "Green", "Purple", "Red", "White"],
            Description = "Colour (Blue, Green, Purple, Red, White). Shorthands: b (or u), g, p, r, w.",
            Example = "c:blue",
        },
        new() { Canonical = "level", Aliases = ["level", "lv", "lvl"], SourceKey = "Level", SupportedOps = NumericOps,
                Description = "Level: resources needed to play the card (supports <, >, <=, >=).", Example = "lv<=3" },
        new() { Canonical = "cost", Aliases = ["cost"], SourceKey = "Cost", SupportedOps = NumericOps,
                Description = "Cost (supports <, >, <=, >=).", Example = "cost=2" },
        new() { Canonical = "ap", Aliases = ["ap", "attack", "power", "pow"], SourceKey = "Attack Points",
                SupportedOps = NumericOps, Description = "Attack points (AP).", Example = "ap>=4" },
        new() { Canonical = "hp", Aliases = ["hp", "health"], SourceKey = "Hit Points", SupportedOps = NumericOps,
                Description = "Hit points (HP).", Example = "hp>=5" },
        new() { Canonical = "trait", Aliases = ["trait", "traits"], SourceKey = TraitKey, ListSeparator = ';',
                Description = "Trait (Earth Federation, Zeon, Newtype, Academy, …).", Example = "trait:zeon" },
        new() { Canonical = "zone", Aliases = ["zone"], SourceKey = "Zone", ListSeparator = ';',
                Description = "Zone a Unit can fight in (Space, Earth).", Example = "zone:space" },
        new() { Canonical = "link", Aliases = ["link"], SourceKey = "Link Condition",
                Description = "Link condition: the Pilot or trait a Unit links with.", Example = "link:\"amuro ray\"" },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Rules text.", Example = "o:repair" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices Gundam Card Game as "Normal" and "Holofoil". Rares, Legend Rares, parallels and
    /// most promos are foil-only.</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Holofoil") ?? P("Foil"));
    }

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        // TCGplayer's rules text carries HTML (<br> between abilities).
        StripExtendedDataHtml(product, card);
        var trait = product.ExtendedData.FirstOrDefault(e =>
            string.Equals(e.Name, TraitKey, StringComparison.OrdinalIgnoreCase));
        if (trait is not null && NormalizeTraits(trait.Value) is var traits && traits != trait.Value)
        {
            trait.Value = traits;
            card.ExtendedDataJson = JsonSerializer.Serialize(product.ExtendedData, TcgCsvJsonOptions);
        }
    }

    [GeneratedRegex(@"\(([^()]+)\)")]
    private static partial Regex Parenthesized();

    /// <summary>TCGplayer's "(Earth Federation) (White Base Team)" as "Earth Federation;White Base Team". A value
    /// without parentheses is kept as it is.</summary>
    public static string NormalizeTraits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? "";
        var traits = Parenthesized().Matches(value).Select(m => m.Groups[1].Value.Trim()).Where(t => t.Length > 0).ToList();
        return traits.Count == 0 ? value.Trim() : string.Join(";", traits);
    }
}
