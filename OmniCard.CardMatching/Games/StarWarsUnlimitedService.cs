using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Search;
using OmniCard.Data.Catalogs;

namespace OmniCard.CardMatching.Games;

/// <summary>Star Wars: Unlimited (Fantasy Flight Games; TCGCSV category 79). Catalog + prices come straight
/// from TCGCSV like the other <see cref="TcgCsvGameService{TContext}"/> games. Set codes are TCGplayer's
/// abbreviations, which are the codes the cards print (SOR, SHD, TWI, JTL, …). Variants are their own
/// products with their own numbers ("… (Hyperspace)" 285, "… (Showcase)" 253), so a number is unique within
/// a set; the Weekly Play promo sets number "09/20". Leaders and Bases are landscape cards (<see cref="IsLandscape"/>),
/// which a sheet-fed scanner takes in sideways — <c>WebScanMatchingService</c> tries them rotated.</summary>
public sealed class StarWarsUnlimitedService : TcgCsvGameService<StarWarsUnlimitedDbContext>
{
    public StarWarsUnlimitedService(IHttpClientFactory httpClientFactory,
        IDbContextFactory<StarWarsUnlimitedDbContext> dbContextFactory, IPerceptualHashService hashService,
        IDataPathService dataPathService, ILogger<StarWarsUnlimitedService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 79;
    public override CardGame Game => CardGame.StarWarsUnlimited;
    protected override string GameKey => "swu";

    // Two different promo groups are both "P26" (Sector and Regional Promos: Season 2, Galactic Championship
    // 2026) with overlapping numbers. A new game has no stored codes yet, so this is safe to turn on.
    protected override bool DisambiguateSharedSetCodes => true;

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV extendedData name.
    // Aspect replaces the core MTG-letter color field: aspect:vigilance / c:blue.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered Common < Uncommon < Rare < Legendary (Special is unranked). " +
                          "Shorthands: c, u, r, l, s.",
            Example = "r>=rare",
        },
        new()
        {
            Canonical = "aspect", Aliases = ["aspect", "asp", "color", "c"], SourceKey = "Aspect", ListSeparator = ';',
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["blue"] = "Vigilance", ["green"] = "Command", ["red"] = "Aggression",
                ["yellow"] = "Cunning", ["white"] = "Heroism", ["black"] = "Villainy",
            },
            Choices = ["Vigilance", "Command", "Aggression", "Cunning", "Heroism", "Villainy"],
            Description = "Aspect (Vigilance, Command, Aggression, Cunning, Heroism, Villainy); also c:. " +
                          "Colours work too: blue, green, red, yellow, white, black. Use = for exactly that aspect.",
            Example = "aspect:villainy",
        },
        new() { Canonical = "cost", Aliases = ["cost"], SourceKey = "Cost", SupportedOps = NumericOps,
                Description = "Cost (supports <, >, <=, >=).", Example = "cost<=3" },
        new() { Canonical = "power", Aliases = ["power", "pow"], SourceKey = "Power", SupportedOps = NumericOps,
                Description = "Power.", Example = "power>=4" },
        new() { Canonical = "hp", Aliases = ["hp", "health"], SourceKey = "HP", SupportedOps = NumericOps,
                Description = "HP (a base's HP too).", Example = "hp>=6" },
        new()
        {
            Canonical = "arena", Aliases = ["arena"], SourceKey = "Arena Type",
            Choices = ["Ground", "Space"],
            Description = "Arena of a unit (Ground, Space).", Example = "arena:space",
        },
        new() { Canonical = "trait", Aliases = ["trait", "traits"], SourceKey = "Traits", ListSeparator = ';',
                Description = "Trait (Jedi, Imperial, Bounty Hunter, …).", Example = "trait:jedi" },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Rules text.", Example = "o:ambush" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices Star Wars: Unlimited as "Normal" and "Foil". Foil-only products (Hyperspace
    /// Foil, Prestige Foil, most promos) have just the foil price.</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Foil"));
    }

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        // TCGplayer's rules text carries HTML (<strong>When Played:</strong> …<br>).
        StripExtendedDataHtml(product, card);
    }

    /// <summary>Leaders (their front, which is the catalog image) and Bases are printed landscape.</summary>
    public static bool IsLandscape(TcgCsvCard? card) =>
        card is not null && (string.Equals(card.CardType, "Leader", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(card.CardType, "Base", StringComparison.OrdinalIgnoreCase));
}
