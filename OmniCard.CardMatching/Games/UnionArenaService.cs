using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Search;
using OmniCard.Data.Catalogs;

namespace OmniCard.CardMatching.Games;

/// <summary>Union Arena (Bandai; TCGCSV category 81). Catalog + prices come straight from TCGCSV like the other
/// <see cref="TcgCsvGameService{TContext}"/> games. Set codes are TCGplayer's abbreviations (UE01BT, UE01ST,
/// UEX01BT, UEPR, UE01BT_RE, …), each its own group.
/// <para>A card prints its code as <c>{product}/{card number}</c> ("UE01BT/BLC-1-001"). The card number is what
/// names the card: a release-event reprint prints "UEPR/BLC-1-001", and the star parallels (R★, SR★★ …) are their
/// own products with the same code. So the catalog's collector number is the card number alone
/// (<see cref="CardNumber"/>), which also makes the deck rule — at most four of a card number — count every
/// printing together. The full printed code stays in the attributes (<c>Number</c>).</para></summary>
public sealed class UnionArenaService : TcgCsvGameService<UnionArenaDbContext>
{
    public UnionArenaService(IHttpClientFactory httpClientFactory,
        IDbContextFactory<UnionArenaDbContext> dbContextFactory, IPerceptualHashService hashService,
        IDataPathService dataPathService, ILogger<UnionArenaService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 81;
    public override CardGame Game => CardGame.UnionArena;
    protected override string GameKey => "unionarena";

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV extendedData name.
    // The card's colour (its activation energy) replaces the core MTG-letter color field: c:purple / c:p.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered C < U < R < SR < UR with each parallel (★) just above its base " +
                          "(R < R* < R** < SR). AP, SP and the Precious Booster rarities (PcC, PcR, …) are unranked.",
            Example = "r>=sr",
        },
        new()
        {
            Canonical = "color", Aliases = ["color", "colour", "c"], SourceKey = "ActivationEnergy", ListSeparator = ';',
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["p"] = "Purple", ["y"] = "Yellow", ["g"] = "Green", ["r"] = "Red", ["b"] = "Blue", ["u"] = "Blue",
            },
            Choices = ["Blue", "Green", "Purple", "Red", "Yellow"],
            Description = "Colour (Blue, Green, Purple, Red, Yellow). Shorthands: b (or u), g, p, r, y.",
            Example = "c:purple",
        },
        new()
        {
            Canonical = "series", Aliases = ["series", "title"], SourceKey = "SeriesName",
            Description = "The series a card comes from (BLEACH, Jujutsu Kaisen, HUNTER X HUNTER, …).",
            Example = "series:bleach",
        },
        new() { Canonical = "energy", Aliases = ["energy", "need"], SourceKey = "RequiredEnergy", SupportedOps = NumericOps,
                Description = "Energy needed to play the card (supports <, >, <=, >=).", Example = "energy<=2" },
        new() { Canonical = "ap", Aliases = ["ap", "apcost"], SourceKey = "ActionPointCost", SupportedOps = NumericOps,
                Description = "Action points it costs to play (1 or 2).", Example = "ap=2" },
        new() { Canonical = "bp", Aliases = ["bp", "power", "pow"], SourceKey = "BattlePointBP", SupportedOps = NumericOps,
                Description = "Battle points (a \"3000+\" card counts as 3000).", Example = "bp>=3500" },
        new() { Canonical = "generates", Aliases = ["generates", "gen"], SourceKey = "GeneratedEnergy",
                Description = "Energy the card generates, as printed (P, YY, G+ …).", Example = "gen:pp" },
        new() { Canonical = "affinity", Aliases = ["affinity", "affinities", "trait", "traits"], SourceKey = "Affinities",
                ListSeparator = '/',
                Description = "Affinity (Stern Ritters, Phantom Troupe, Survey Corps, …).", Example = "affinity:\"phantom troupe\"" },
        new() { Canonical = "trigger", Aliases = ["trigger", "trig"], SourceKey = "Trigger",
                Description = "Trigger (Draw, Active, Get, Raid, Color, Special, Final) or its text.", Example = "trigger:raid" },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Rules text.", Example = "o:\"step\"" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices Union Arena as "Normal" and "Foil". Parallels and most promos are foil-only.</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Foil"));
    }

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        card.CollectorNumber = CardNumber(card.CollectorNumber);
        // TCGplayer's rules text carries HTML (<em>(During your movement phase, …)</em>).
        StripExtendedDataHtml(product, card);
    }

    /// <summary>The card number of a printed code: "UE01BT/BLC-1-001" → "BLC-1-001", "UEPR/OPM-AP01" →
    /// "OPM-AP01". A value without a product prefix is kept as it is.</summary>
    public static string CardNumber(string? printedCode)
    {
        if (string.IsNullOrWhiteSpace(printedCode)) return "";
        var code = printedCode.Trim();
        var slash = code.LastIndexOf('/');
        return slash >= 0 && slash < code.Length - 1 ? code[(slash + 1)..].Trim() : code;
    }
}
