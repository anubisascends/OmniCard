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
using OmniCard.Imaging;

namespace OmniCard.CardMatching.Games;

/// <summary>Digimon Card Game (Bandai; TCGCSV category 63). Catalog + prices come straight from TCGCSV like the other
/// <see cref="TcgCsvGameService{TContext}"/> games.
/// <para><b>Numbers.</b> TCGplayer's <c>Number</c> carries the rarity ("BT26-052 C", sometimes "BT4-021C" or
/// "P - 214 P"); the catalog keeps only the printed card number ("BT26-052", <see cref="PrintedNumber"/>). The number
/// names the card: alternate arts, box toppers and event versions are their own products with the same number, so
/// the deck rule (at most four of a card number) counts every printing together and the image picks the printing.</para>
/// <para><b>Set codes.</b> TCGplayer writes "BT-04", "EX-01", "ST-9" for what the cards print as BT4, EX1, ST9, and
/// gives the Timeless Bonds release-event cards the main set's "BT-26". A set whose cards mostly print the code its
/// abbreviation names takes the printed code, keeping TCGplayer's "_PR"/"_RE" tag; a release-event set without one
/// gets "_PR" (<see cref="SetCodeFromNumbers"/>). Mixed sets (Release Special Boosters, promos, Limited Card Packs)
/// keep TCGplayer's code.</para>
/// <para><b>Traits.</b> TCGplayer's "Dragonkin/X Antibody" is stored as "Dragonkin;X Antibody"
/// (<see cref="NormalizeTraits"/>) so <c>trait:</c> matches one whole trait.</para>
/// <para><b>OCR.</b> The number prints at the right end of the name bar; <c>DigimonNumberReader</c> reads it in passes
/// and maps the usual OCR confusions back, the first read the catalog holds names the card
/// (<see cref="FindOcrNumberCandidates"/>), and a read is dropped when its art is nothing like the scan
/// (<see cref="NarrowOcrCandidates"/>).</para></summary>
public sealed partial class DigimonService : TcgCsvGameService<DigimonDbContext>
{
    public DigimonService(IHttpClientFactory httpClientFactory,
        IDbContextFactory<DigimonDbContext> dbContextFactory, IPerceptualHashService hashService,
        IDataPathService dataPathService, ILogger<DigimonService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 63;
    public override CardGame Game => CardGame.Digimon;
    protected override string GameKey => "digimon";

    /// <summary>The TCGCSV attribute holding a card's traits.</summary>
    public const string TraitKey = "DigimonType";

    /// <summary>Rows an OCR read names whose art is farther than this from the scan are taken as a misread.
    /// Unrelated art sits near 32 bits; the same card's catalog image stays well under it.</summary>
    internal const int UnrelatedArtDistance = 22;

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV extendedData name.
    // The card's colour replaces the core MTG-letter color field: c:red / c:r.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered C < U < R < SR < SEC < SP < UR (Special Rare and Ultimate Rare are the " +
                          "premium versions). Promo is unranked.",
            Example = "r>=sr",
        },
        new()
        {
            Canonical = "color", Aliases = ["color", "colour", "c"], SourceKey = "Color", ListSeparator = ';',
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["r"] = "Red", ["u"] = "Blue", ["y"] = "Yellow", ["g"] = "Green", ["b"] = "Black",
                ["p"] = "Purple", ["w"] = "White",
            },
            Choices = ["Black", "Blue", "Green", "Purple", "Red", "White", "Yellow"],
            Description = "Colour (Red, Blue, Yellow, Green, Black, Purple, White); a two-colour card has both. " +
                          "Shorthands: r, u (blue), y, g, b (black), p, w.",
            Example = "c:purple",
        },
        new() { Canonical = "level", Aliases = ["level", "lv", "lvl"], SourceKey = "LevelLv", SupportedOps = NumericOps,
                Description = "Level (supports <, >, <=, >=).", Example = "lv=6" },
        new() { Canonical = "cost", Aliases = ["cost", "playcost", "pc"], SourceKey = "PlayCost", SupportedOps = NumericOps,
                Description = "Play cost (Option cards: their use cost).", Example = "cost<=5" },
        new() { Canonical = "dp", Aliases = ["dp", "power", "pow"], SourceKey = "DigimonPowerDP", SupportedOps = NumericOps,
                Description = "Digimon power (DP).", Example = "dp>=12000" },
        new() { Canonical = "evocost", Aliases = ["evocost", "digivolve", "evo"], SourceKey = "Digivolve1Cost",
                SupportedOps = NumericOps, Description = "Digivolve cost (the first digivolve condition).", Example = "evo<=2" },
        new() { Canonical = "form", Aliases = ["form", "stage"], SourceKey = "DigimonForm",
                Description = "Form (In-Training, Rookie, Champion, Ultimate, Mega, Armor Form, Hybrid, …).", Example = "form:mega" },
        new() { Canonical = "attribute", Aliases = ["attribute", "attr"], SourceKey = "DigimonAttribute",
                Description = "Attribute (Vaccine, Data, Virus, Free, Variable, Unknown).", Example = "attr:vaccine" },
        new() { Canonical = "trait", Aliases = ["trait", "traits"], SourceKey = TraitKey, ListSeparator = ';',
                Description = "Trait, the card's Digimon type (Dragonkin, Royal Knight, X Antibody, …).", Example = "trait:\"royal knight\"" },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Main effect text.", Example = "o:blocker" },
        new() { Canonical = "inherited", Aliases = ["inherited", "inherit", "ie"], SourceKey = "Inherited Effect",
                Description = "Inherited effect text.", Example = "inherited:draw" },
        new() { Canonical = "security", Aliases = ["security", "sec"], SourceKey = "Security Effect",
                Description = "Security effect text.", Example = "security:\"play this card\"" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices the Digimon Card Game as "Normal" and "Foil". Super Rares, Secret Rares, alternate
    /// arts and most promos are foil-only.</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Foil") ?? P("Holofoil"));
    }

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        card.CollectorNumber = PrintedNumber(card.CollectorNumber);
        // TCGplayer's rules text carries HTML (<br>, <em> around digivolve conditions).
        StripExtendedDataHtml(product, card);
        var trait = product.ExtendedData.FirstOrDefault(e =>
            string.Equals(e.Name, TraitKey, StringComparison.OrdinalIgnoreCase));
        if (trait is not null && NormalizeTraits(trait.Value) is var traits && traits != trait.Value)
        {
            trait.Value = traits;
            card.ExtendedDataJson = JsonSerializer.Serialize(product.ExtendedData, TcgCsvJsonOptions);
        }
    }

    // --- Numbers ---

    // "BT26-052 C", "BT4-021C", "P - 214 P", "Ex6-053 U": the prefix (letters, then the set's digits) and the number.
    [GeneratedRegex(@"^([A-Z]+[0-9]*)\s*-\s*([0-9]+)")]
    private static partial Regex NumberShape();

    /// <summary>The printed card number in TCGplayer's <c>Number</c> ("BT26-052 C" → "BT26-052", "P - 214 P" →
    /// "P-214"). A value of another shape is kept, trimmed.</summary>
    public static string PrintedNumber(string? value)
    {
        var text = (value ?? "").Trim();
        var m = NumberShape().Match(text.ToUpperInvariant());
        return m.Success ? $"{m.Groups[1].Value}-{m.Groups[2].Value}" : text;
    }

    /// <summary>The set prefix of a printed number ("BT26-052" → "BT26", "P-001" → "P"), or null.</summary>
    internal static string? NumberPrefix(string? number)
    {
        var m = NumberShape().Match((number ?? "").Trim().ToUpperInvariant());
        return m.Success ? m.Groups[1].Value : null;
    }

    // --- Set codes ---

    // TCGplayer's abbreviation: letters, an optional hyphen, the set's number (leading zeros), an optional "_PR"/"_RE".
    [GeneratedRegex(@"^([A-Z]+)-?0*([0-9]+)(_[A-Z]+)?$")]
    private static partial Regex AbbreviationShape();

    [GeneratedRegex(@"\b(Pre-Release|Release Event|Celebration Event)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EventSetName();

    protected override string? AutomaticSetCode(string upstreamCode, string setName, IReadOnlyList<string> collectorNumbers) =>
        SetCodeFromNumbers(upstreamCode, setName, collectorNumbers);

    /// <summary>The code a set's cards print ("BT-04" → "BT4", "BT-25_PR" → "BT25_PR") when the prefix most of its
    /// numbers carry is the one its abbreviation names; "_PR" is added for a release-event set TCGplayer left
    /// untagged ("BT-26" "Timeless Bonds Release Event Cards" → "BT26_PR"). Null (keep TCGplayer's) when that is
    /// already the code, for a set of mixed numbers, one without numbers yet, or an abbreviation of another shape.</summary>
    internal static string? SetCodeFromNumbers(string upstreamCode, string setName, IReadOnlyList<string> collectorNumbers)
    {
        var m = AbbreviationShape().Match((upstreamCode ?? "").Trim().ToUpperInvariant());
        if (!m.Success) return null;
        var printed = m.Groups[1].Value + m.Groups[2].Value;
        var dominant = collectorNumbers.Select(NumberPrefix).OfType<string>()
            .GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        if (dominant != printed) return null;
        var tag = m.Groups[3].Value;
        if (tag.Length == 0 && EventSetName().IsMatch(setName ?? "")) tag = "_PR";
        var code = printed + tag;
        return string.Equals(code, upstreamCode?.Trim(), StringComparison.OrdinalIgnoreCase) ? null : code;
    }

    // --- Traits ---

    /// <summary>TCGplayer's "Holy Warrior/Royal Knight" as "Holy Warrior;Royal Knight".</summary>
    public static string NormalizeTraits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? "";
        var traits = value.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return traits.Length == 0 ? value.Trim() : string.Join(";", traits);
    }

    // --- OCR ---

    // Printed number → the rows carrying it, for the OCR lookup.
    private Dictionary<string, List<int>>? _numberIndex;
    private HashSet<string>? _prefixLetters;

    protected override void OnCatalogReloaded()
    {
        _numberIndex = null;
        _prefixLetters = null;
    }

    private Dictionary<string, List<int>> NumberIndex => _numberIndex ??= ReadCards
        .Where(c => c.CollectorNumber != "")
        .Select(c => new { c.ProductId, c.CollectorNumber })
        .AsEnumerable()
        .GroupBy(c => c.CollectorNumber.ToUpperInvariant())
        .ToDictionary(g => g.Key, g => g.Select(c => c.ProductId).ToList());

    // The letters the catalog's numbers start with (BT, EX, ST, P, LM …).
    private HashSet<string> PrefixLetters => _prefixLetters ??= NumberIndex.Keys
        .Select(k => new string(k.TakeWhile(char.IsAsciiLetter).ToArray()))
        .Where(l => l.Length > 0)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>The rows the OCR reads name: the first read (<see cref="OcrMatchResult.CollectorNumber"/>, then
    /// <see cref="OcrMatchResult.CollectorTexts"/> in vote order, see <see cref="DigimonNumberReader"/>) the catalog
    /// holds; failing that, the first whose letters are one letter off a catalog prefix ("BI13-030" → BT13-030; every
    /// such neighbour is kept and the image picks). The image then picks among the number's printings.</summary>
    protected override List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr)
    {
        var ids = ResolveReads(ocr.CollectorTexts.Prepend(ocr.CollectorNumber ?? ""), NumberIndex, PrefixLetters);
        return ids.Count == 0 ? [] : ReadCards.Where(c => ids.Contains(c.ProductId)).ToList();
    }

    /// <summary>See <see cref="FindOcrNumberCandidates"/>: the product ids the reads name.</summary>
    internal static List<int> ResolveReads(IEnumerable<string> reads, IReadOnlyDictionary<string, List<int>> index,
        IReadOnlySet<string> prefixLetters)
    {
        var list = reads.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim().ToUpperInvariant()).Distinct().ToList();
        foreach (var read in list)
            if (index.TryGetValue(read, out var ids)) return ids;
        foreach (var read in list)
        {
            var letters = new string(read.TakeWhile(char.IsAsciiLetter).ToArray());
            if (letters.Length < 2) continue;   // "P-": one letter is too little to snap from
            var rest = read[letters.Length..];
            var ids = prefixLetters
                .Where(p => p.Length == letters.Length && EditDistance(p, letters) == 1)
                .SelectMany(p => index.TryGetValue(p + rest, out var found) ? found : [])
                .Distinct().ToList();
            if (ids.Count > 0) return ids;
        }
        return [];
    }

    /// <summary>Drops a read whose rows all have art far from the scan: the read named another card.</summary>
    protected override List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance) =>
        LooksUnrelated(candidates, imageHash) ? [] : candidates;

    /// <summary>True when every row has catalog art and none of it is anywhere near the scan. Rows without art
    /// can't be judged and keep the read.</summary>
    internal static bool LooksUnrelated(IReadOnlyCollection<TcgCsvCard> rows, ulong imageHash) =>
        imageHash != 0 && rows.Count > 0 && rows.All(c => c.ImageHash is ulong h
            && OmniCard.Imaging.PerceptualHashService.HammingDistance(imageHash, h) > UnrelatedArtDistance);
}
