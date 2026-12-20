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
/// <see cref="TcgCsvGameService{TContext}"/> games. The number printed on the top-right tab ("GD03-083", read by
/// <c>GundamNumberReader</c>) names the card and the image picks its printing; with no usable read the image
/// decides alone. Set codes are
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

    // --- OCR ---

    /// <summary>Rows an OCR read names whose art is farther than this from the scan are taken as a misread ("ST03-005"
    /// for ST09-005: the 9 of the condensed print reads as 3 or 5; "GD03-118" for GD03-111). On the 770 fi-8170 scans of
    /// Gundam_Bulk_01 brought into the reference layout the right card's catalog image was at most 14 bits away (median
    /// 6), the misreads 18–22: other Gundam cards share the frame, so unrelated art is nearer than the ~32 bits of
    /// other games.</summary>
    internal const int UnrelatedArtDistance = 16;

    // Printed number → the rows carrying it (a card's parallels, promos and reprints share it).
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

    // The prefixes the catalog's numbers start with, set digits included (GD03, ST14, R, EXB …).
    private HashSet<string> Prefixes => _prefixLetters ??= NumberIndex.Keys
        .Select(k => k.Split('-')[0])
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>The rows every OCR read names, the reads in vote order (<see cref="OcrMatchResult.CollectorNumber"/>,
    /// then <see cref="OcrMatchResult.CollectorTexts"/>): first the reads the catalog holds, then reads whose prefix is
    /// one glyph off a catalog prefix ("GO02-116" → GD02-116). <see cref="NarrowOcrCandidates"/> then keeps the first
    /// read whose art looks like the scan, and the image picks among that number's printings.</summary>
    protected override List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr)
    {
        var numbers = ResolveReads(ocr.CollectorTexts.Prepend(ocr.CollectorNumber ?? ""), NumberIndex, Prefixes);
        if (numbers.Count == 0) return [];
        var ids = numbers.SelectMany(n => NumberIndex[n]).ToHashSet();
        var rows = ReadCards.Where(c => ids.Contains(c.ProductId)).ToList();
        var order = numbers.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        return rows.OrderBy(c => order[c.CollectorNumber.ToUpperInvariant()]).ToList();
    }

    /// <summary>See <see cref="FindOcrNumberCandidates"/>: the catalog numbers the reads name, most likely first.</summary>
    internal static List<string> ResolveReads(IEnumerable<string> reads, IReadOnlyDictionary<string, List<int>> index,
        IReadOnlySet<string> prefixes)
    {
        var list = reads.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim().ToUpperInvariant()).Distinct().ToList();
        var result = list.Where(index.ContainsKey).ToList();
        foreach (var read in list)
        {
            var dash = read.IndexOf('-');
            if (dash <= 0) continue;
            var (prefix, rest) = (read[..dash], read[dash..]);
            if (prefix.Length < 2) continue;   // "R-": one glyph is too little to snap from
            foreach (var p in prefixes.Where(p => p.Length == prefix.Length && EditDistance(p, prefix) == 1).Order())
                if (index.ContainsKey(p + rest) && !result.Contains(p + rest)) result.Add(p + rest);
        }
        return result;
    }

    /// <summary>The first number (in read order) whose art looks like the scan: a read whose rows all have art far
    /// from it named another card. Rows without art can't be judged and keep the read.</summary>
    protected override List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance) =>
        FirstPlausible(candidates, imageHash);

    internal static List<TcgCsvCard> FirstPlausible(List<TcgCsvCard> candidates, ulong imageHash)
    {
        foreach (var group in candidates.GroupBy(c => c.CollectorNumber.ToUpperInvariant()))
        {
            var rows = group.ToList();
            if (imageHash == 0 || !rows.All(c => c.ImageHash is ulong h
                    && OmniCard.Imaging.PerceptualHashService.HammingDistance(imageHash, h) > UnrelatedArtDistance))
                return rows;
        }
        return [];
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
