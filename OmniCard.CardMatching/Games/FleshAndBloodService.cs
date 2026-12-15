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

/// <summary>Flesh and Blood (Legend Story Studios; TCGCSV category 62). Catalog + prices come straight from TCGCSV like
/// the other <see cref="TcgCsvGameService{TContext}"/> games; cards are matched by image (no code-line OCR yet).
/// <para><b>Set codes.</b> Every card prints its set in its number ("HNT001", "SEA043"), but TCGplayer leaves many
/// groups without an abbreviation (The Hunted, High Seas, every Outsiders / Heavy Hitters / Mistveil Blitz deck…) and
/// gives a few another one (Armory Deck: Azalea is "ADA", its cards print "AAZ"). So a set whose numbers mostly share one
/// printed prefix takes that prefix (<see cref="SetCodeFromNumbers"/>); products that mix prefixes (the Silver Age
/// chapters, 1st Strike, the promo group) keep TCGplayer's code, or its group id when it has none.</para>
/// <para><b>Pitch.</b> The red / yellow / blue versions of a card are separate products named "… (Red)" etc. with a
/// <c>Pitch Value</c> of 1 / 2 / 3; the colour is added to the attributes as <c>Pitch Color</c> so <c>c:red</c> works
/// and the copy's colour shows.</para>
/// <para><b>Prices.</b> TCGplayer prices each finish (Normal, Rainbow Foil, Cold Foil) and, for the early sets, each
/// edition (1st / Unlimited) of one product. A printing keeps one normal and one foil price: see
/// <see cref="MapSubtypePricesForTest"/>.</para></summary>
public sealed partial class FleshAndBloodService : TcgCsvGameService<FleshAndBloodDbContext>
{
    public FleshAndBloodService(IHttpClientFactory httpClientFactory,
        IDbContextFactory<FleshAndBloodDbContext> dbContextFactory, IPerceptualHashService hashService,
        IDataPathService dataPathService, ILogger<FleshAndBloodService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 62;
    public override CardGame Game => CardGame.FleshAndBlood;
    protected override string GameKey => "fab";

    /// <summary>The attribute this service adds: the pitch colour (Red / Yellow / Blue) of <c>Pitch Value</c> 1 / 2 / 3.</summary>
    public const string PitchColorKey = "Pitch Color";

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV extendedData name.
    // The pitch colour replaces the core MTG-letter color field: c:red / c:r.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered Token < Basic < Common < Rare < Super Rare < Majestic < Legendary < Fabled. " +
                          "Marvel (v), Promo (p) and the other special rarities are unranked.",
            Example = "r>=majestic",
        },
        new()
        {
            Canonical = "color", Aliases = ["color", "colour", "c"], SourceKey = PitchColorKey,
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["r"] = "Red", ["y"] = "Yellow", ["b"] = "Blue", ["u"] = "Blue",
            },
            Choices = ["Red", "Yellow", "Blue"],
            Description = "Pitch colour (Red, Yellow, Blue). Shorthands: r, y, b (or u).",
            Example = "c:red",
        },
        new() { Canonical = "pitch", Aliases = ["pitch", "pv"], SourceKey = "Pitch Value", SupportedOps = NumericOps,
                Description = "Pitch value (1 red, 2 yellow, 3 blue; supports <, >, <=, >=).", Example = "pitch=3" },
        new() { Canonical = "class", Aliases = ["class", "cls"], SourceKey = "Class", ListSeparator = ';',
                Description = "Class (Warrior, Guardian, Ninja, Generic, …).", Example = "class:ninja" },
        new() { Canonical = "talent", Aliases = ["talent", "tal"], SourceKey = "Talent", ListSeparator = ';',
                Description = "Talent (Light, Shadow, Draconic, Elemental, …).", Example = "talent:draconic" },
        new() { Canonical = "subtype", Aliases = ["subtype", "sub"], SourceKey = "CardSubType", ListSeparator = ';',
                Description = "Subtype (Attack, Aura, Item, Head, Sword (2H), Young, …).", Example = "sub:aura" },
        new() { Canonical = "cost", Aliases = ["cost"], SourceKey = "Cost", SupportedOps = NumericOps,
                Description = "Resource cost (supports <, >, <=, >=).", Example = "cost<=1" },
        new() { Canonical = "power", Aliases = ["power", "pow"], SourceKey = "Power", SupportedOps = NumericOps,
                Description = "Power.", Example = "pow>=6" },
        new() { Canonical = "defense", Aliases = ["defense", "defence", "def"], SourceKey = "Defense Value",
                SupportedOps = NumericOps, Description = "Defense.", Example = "def=3" },
        new() { Canonical = "life", Aliases = ["life", "hp"], SourceKey = "Life", SupportedOps = NumericOps,
                Description = "A hero's life (or an ally's).", Example = "life>=40" },
        new() { Canonical = "intellect", Aliases = ["intellect", "int"], SourceKey = "Intellect", SupportedOps = NumericOps,
                Description = "A hero's intellect.", Example = "int=4" },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Rules text.", Example = "o:\"go again\"" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices Flesh and Blood by finish ("Normal", "Rainbow Foil", "Cold Foil") and, for Welcome to
    /// Rathe through Crucible of War and some promos, by edition too ("1st Edition Normal", "Unlimited Edition Rainbow
    /// Foil", …). Normal is the plain finish, Unlimited before 1st Edition (the edition most copies are). Foil is the
    /// everyday Rainbow Foil the same way; Cold Foil only when a printing has no rainbow one (Marvels, Fableds, many
    /// promos) — a cold foil of a card that also comes in rainbow is priced at the rainbow price.</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        var normal = P("Normal") ?? P("Unlimited Edition Normal") ?? P("1st Edition Normal");
        var foil = P("Rainbow Foil") ?? P("Unlimited Edition Rainbow Foil") ?? P("1st Edition Rainbow Foil")
            ?? P("Cold Foil") ?? P("Unlimited Edition Cold Foil") ?? P("1st Edition Cold Foil");
        return (normal, foil);
    }

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        var pitch = product.ExtendedData.FirstOrDefault(e =>
            string.Equals(e.Name, "Pitch Value", StringComparison.OrdinalIgnoreCase))?.Value;
        if (PitchColor(pitch) is { } color
            && !product.ExtendedData.Any(e => string.Equals(e.Name, PitchColorKey, StringComparison.OrdinalIgnoreCase)))
        {
            product.ExtendedData.Add(new TcgCsvExtendedData { Name = PitchColorKey, DisplayName = PitchColorKey, Value = color });
            card.ExtendedDataJson = JsonSerializer.Serialize(product.ExtendedData, TcgCsvJsonOptions);
        }
        // TCGplayer's rules text carries HTML (<strong>Go again</strong>, <br>).
        StripExtendedDataHtml(product, card);
    }

    /// <summary>The colour of a pitch value: 1 → Red, 2 → Yellow, 3 → Blue (a double-faced "2 //" by its front).
    /// Null for no pitch ("", "-", "0").</summary>
    public static string? PitchColor(string? pitchValue)
    {
        var value = pitchValue?.Trim() ?? "";
        return value.Length == 0 ? null : value[0] switch
        {
            '1' when value.Length == 1 || !char.IsDigit(value[1]) => "Red",
            '2' when value.Length == 1 || !char.IsDigit(value[1]) => "Yellow",
            '3' when value.Length == 1 || !char.IsDigit(value[1]) => "Blue",
            _ => null,
        };
    }

    protected override string? AutomaticSetCode(string upstreamCode, IReadOnlyList<string> collectorNumbers) =>
        SetCodeFromNumbers(upstreamCode, collectorNumbers);

    /// <summary>Smallest number of cards with a printed set prefix a set needs before its numbers decide its code.</summary>
    internal const int MinPrefixedCards = 5;

    // A printed number: two to four letters/digits, then three digits ("WTR001", "1HP123"; a double-faced
    // token's "WTR040 // WTR039" by its first number).
    [GeneratedRegex(@"^([A-Z0-9]{2,4}?)\d{3}", RegexOptions.IgnoreCase)]
    private static partial Regex PrintedNumber();

    /// <summary>
    /// The set prefix a set's cards print, when it differs from TCGplayer's code: at least
    /// <see cref="MinPrefixedCards"/> numbered cards and 80% of them on one prefix ("HNT" for The Hunted, whose group
    /// has no abbreviation and so arrives as its group id). Null otherwise — sets that agree, and products that mix
    /// prefixes (a Silver Age chapter holds a deck per hero, "SBR…", "SDA…"), which keep TCGplayer's code.
    /// </summary>
    internal static string? SetCodeFromNumbers(string upstreamCode, IReadOnlyList<string> collectorNumbers)
    {
        var prefixes = collectorNumbers
            .Select(n => PrintedNumber().Match(n?.Trim() ?? ""))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value.ToUpperInvariant())
            .ToList();
        if (prefixes.Count < MinPrefixedCards) return null;

        var top = prefixes.GroupBy(p => p).OrderByDescending(g => g.Count()).First();
        if (top.Count() * 5 < prefixes.Count * 4) return null;  // under 80%
        return string.Equals(top.Key, upstreamCode.Trim(), StringComparison.OrdinalIgnoreCase) ? null : top.Key;
    }
}
