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

public sealed class PokemonService : TcgCsvGameService<PokemonDbContext>
{
    public PokemonService(IHttpClientFactory httpClientFactory, IDbContextFactory<PokemonDbContext> dbContextFactory,
        IPerceptualHashService hashService, IDataPathService dataPathService, ILogger<PokemonService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 3;

    // TCGCSV category 85 "Pokemon Japan": Japanese sets with their own numbering, Japanese card images
    // and real TCGplayer prices. English names (TCGplayer's listing titles).
    private const int JapaneseCategoryId = 85;
    protected override IReadOnlyDictionary<string, int> LanguageCategories => new Dictionary<string, int>
    {
        [CardLanguages.English] = CategoryId,
        ["ja"] = JapaneseCategoryId,
    };
    public override CardGame Game => CardGame.Pokemon;
    protected override string GameKey => "pokemon";

    // Searchable Pokémon attributes (from ExtendedDataJson). SourceKeys are TCGCSV extendedData names
    // (best-effort; tune against a live catalog if a field returns no matches).
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        new() { Canonical = "hp", Aliases = ["hp"], SourceKey = "HP",
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
                    ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual],
                Description = "Hit points (supports <, >, <=, >=).", Example = "hp>=200" },
        new() { Canonical = "stage", Aliases = ["stage"], SourceKey = "Stage", Description = "Evolution stage.", Example = "stage:basic" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    // Pokémon prices: Normal + (Holofoil preferred over Reverse Holofoil) as the single foil slot.
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Holofoil") ?? P("Reverse Holofoil"));
    }

    // Every printing's set code and canonical number ("9/88", an energy's bare "2"), for the code-line lookup.
    private sealed record NumberEntry(int ProductId, string SetCode, string Number, string? Total);
    private List<NumberEntry>? _numberIndex;
    private HashSet<string>? _setCodes;

    protected override void OnCatalogReloaded()
    {
        _numberIndex = null;
        _setCodes = null;
    }

    /// <summary>The rows a code-line read ("POR EN 009/088", see <c>PokemonCodeReader</c>) names. Numbers compare
    /// without leading zeros ("002" = "2"). Every number the OCR passes read is looked up and the image settles
    /// between the cards they name. Tried in turn, the first that finds rows wins: (1) the read set — or the set
    /// codes a letter away; a two-letter read lost a letter and names the three-letter codes a letter away — with
    /// number and total; (2) the same sets with the total a digit off; (3) every set with the whole number and
    /// total. The printed set code is what tells a card from its Prize Pack reprint, which shares the number and
    /// the art. Older cards print no code line and never get here (their number goes through the plain lookup).</summary>
    protected override List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr)
    {
        if (ocr.SetCode is null && ocr.CollectorTexts.Count == 0) return null;
        var reads = new[] { ocr.CollectorNumber }.Concat(ocr.CollectorTexts)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => SplitNumber(PokemonCodeReader.CanonicalNumber(r!)))
            .Distinct().ToList();
        if (reads.Count == 0) return [];

        var index = _numberIndex ??= ReadCards.Where(c => c.CollectorNumber != "")
            .Select(c => new { c.ProductId, c.SetCode, c.CollectorNumber })
            .AsEnumerable()
            .Select(c =>
            {
                var (number, total) = SplitNumber(PokemonCodeReader.CanonicalNumber(c.CollectorNumber));
                return new NumberEntry(c.ProductId, c.SetCode, number, total);
            })
            .ToList();
        var known = _setCodes ??= index.Select(e => e.SetCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Every code-line set code is three letters: a two-letter read lost one ("CR" for CRI) and names only
        // three-letter codes, never an older two-letter set (SV, PR).
        var sets = ocr.SetCode is { Length: < 3 } shortRead
            ? CandidateSets(shortRead, known.Where(k => k.Length == 3).ToHashSet(StringComparer.OrdinalIgnoreCase))
            : CandidateSets(ocr.SetCode, known);

        // A row without a total (an energy's "002") takes any read of its number; a read without one (a total the
        // OCR lost) only such rows — "4" alone must not name "004/088".
        static bool Exact(NumberEntry e, (string Number, string? Total) r) =>
            e.Number == r.Number && (e.Total is null || e.Total == r.Total);
        static bool TotalNear(NumberEntry e, (string Number, string? Total) r) =>
            e.Number == r.Number && e.Total is not null && r.Total is not null
            && e.Total.Length == r.Total.Length && e.Total.Zip(r.Total).Count(p => p.First != p.Second) == 1;
        // Outside the read's sets only the whole number + total counts (a set runs to at least ten cards), never a
        // total-less row: a lone "20" names something in dozens of sets.
        static bool Whole(NumberEntry e, (string Number, string? Total) r) =>
            r.Total is { Length: >= 2 } && e.Number == r.Number && e.Total == r.Total;

        var ids = new List<int>();
        if (sets is not null)
        {
            ids = index.Where(e => sets.Contains(e.SetCode) && reads.Any(r => Exact(e, r))).Select(e => e.ProductId).ToList();
            if (ids.Count == 0)
                ids = index.Where(e => sets.Contains(e.SetCode) && reads.Any(r => TotalNear(e, r))).Select(e => e.ProductId).ToList();
        }
        if (ids.Count == 0)
            ids = index.Where(e => reads.Any(r => Whole(e, r))).Select(e => e.ProductId).ToList();
        if (ids.Count == 0) return [];

        var distinct = ids.Distinct().ToList();
        return ReadCards.Where(c => distinct.Contains(c.ProductId)).ToList();
    }

    private static (string Number, string? Total) SplitNumber(string canonical)
    {
        var slash = canonical.IndexOf('/');
        return slash < 0 ? (canonical, null) : (canonical[..slash], canonical[(slash + 1)..]);
    }

    // Pokémon collector numbers look like "123/198"; number sits bottom-left. Used for cards older than the
    // Scarlet & Violet code line (PokemonCodeReader), which print the number without a set code.
    public static readonly OcrCollectorSpec OcrSpec = new()
    {
        PortraitRegion = (0.03, 0.90, 0.35, 0.07),
        LandscapeRegion = (0.03, 0.88, 0.30, 0.09),
        Whitelist = "0123456789/",
        RegexPattern = @"(\d+\s*/\s*\d+)"
    };
}
