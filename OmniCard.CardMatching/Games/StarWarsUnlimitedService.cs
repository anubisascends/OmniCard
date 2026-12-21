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

    // Rows an OCR read names whose art is farther than this from the scan are taken as a misread (see
    // NarrowOcrCandidates). Unrelated art sits near 32 bits; the same card's catalog image stays well under it.
    internal const int UnrelatedArtDistance = 22;

    // Every printing's set code and canonical number ("33/262", a variant's bare "285"), for the OCR lookup.
    private sealed record NumberEntry(int ProductId, string SetCode, string Number, string? Total);
    private List<NumberEntry>? _numberIndex;
    private HashSet<string>? _setCodes;

    protected override void OnCatalogReloaded()
    {
        _numberIndex = null;
        _setCodes = null;
    }

    /// <summary>The rows a code-line read names. The card prints "33/262" where TCGplayer may store "033/262"
    /// (and a variant just "285"), so numbers compare without leading zeros. Every number the OCR passes read
    /// (<see cref="OcrMatchResult.CollectorNumber"/> + <see cref="OcrMatchResult.CollectorTexts"/>) is looked up
    /// and the image settles between the cards they name, so a dropped digit ("1/84" for "17/84") can't win on
    /// its own. Tried in turn, the first that finds rows wins: (1) the read set — or the set codes a letter
    /// away ("TS28" → TS26) — with number and total; (2) the same sets with the total a digit off ("71/282");
    /// (3) every set with number and total (a promo printing another set's code). A number printed alone (a
    /// variant sold as its own product: "721" for "Faith in Your Friends (Foil)") also names the read sets' numbers
    /// a digit off it (variants only), since this font reads 6 as 8 ("873" for 673) or adds a digit ("6851" for 651);
    /// <see cref="NarrowOcrCandidates"/> keeps those only when no exact one looks like the scan.</summary>
    protected override List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr)
    {
        var reads = Reads(ocr);
        if (reads.Count == 0) return [];

        var index = _numberIndex ??= ReadCards.Where(c => c.CollectorNumber != "")
            .Select(c => new { c.ProductId, c.SetCode, c.CollectorNumber })
            .AsEnumerable()
            .Select(c =>
            {
                var (number, total) = SplitNumber(StarWarsUnlimitedCodeReader.CanonicalNumber(c.CollectorNumber));
                return new NumberEntry(c.ProductId, c.SetCode, number, total);
            })
            .ToList();
        var known = _setCodes ??= index.Select(e => e.SetCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sets = CandidateSets(ocr.SetCode, known);

        bool InSets(NumberEntry e) => sets is null || sets.Contains(e.SetCode);
        static bool Exact(NumberEntry e, (string Number, string? Total) r) =>
            e.Number == r.Number && (e.Total is null || r.Total is null || e.Total == r.Total);
        static bool TotalNear(NumberEntry e, (string Number, string? Total) r) =>
            e.Number == r.Number && e.Total is not null && r.Total is not null
            && e.Total.Length == r.Total.Length && e.Total.Zip(r.Total).Count(p => p.First != p.Second) == 1;

        var ids = index.Where(e => InSets(e) && reads.Any(r => Exact(e, r))).Select(e => e.ProductId).ToList();
        if (ids.Count == 0 && sets is not null)
            ids = index.Where(e => InSets(e) && reads.Any(r => TotalNear(e, r))).Select(e => e.ProductId).ToList();
        if (ids.Count == 0 && sets is not null)
            ids = index.Where(e => reads.Any(r => r.Total is not null && Exact(e, r))).Select(e => e.ProductId).ToList();
        var bare = reads.Where(r => r.Total is null && r.Number.Length >= 3).ToList();
        if (bare.Count > 0 && sets is not null)
            ids.AddRange(index.Where(e => InSets(e) && IsVariantNumber(e.Number, e.Total)
                                          && bare.Any(r => DigitOff(e.Number, r.Number))).Select(e => e.ProductId));
        if (ids.Count == 0) return [];

        var distinct = ids.Distinct().ToList();
        return ReadCards.Where(c => distinct.Contains(c.ProductId)).ToList();
    }

    // Every number the OCR passes read, canonical and split ("33/262" → ("33", "262"), "721" → ("721", null)).
    private static List<(string Number, string? Total)> Reads(OcrMatchResult ocr) =>
        new[] { ocr.CollectorNumber }.Concat(ocr.CollectorTexts)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => SplitNumber(StarWarsUnlimitedCodeReader.CanonicalNumber(r!)))
            .Distinct().ToList();

    /// <summary>A variant's own number, the only kind printed without a total: none stored ("721"), or past the set's
    /// cards ("414/194", TCGplayer's IC27 Hyperspace Foils). A set's own card ("181/262") never prints alone.</summary>
    private static bool IsVariantNumber(string number, string? total) =>
        total is null || (int.TryParse(number, out var n) && int.TryParse(total, out var t) && n > t);

    /// <summary>Two numbers one digit apart: one digit different ("873" / "673"), or one digit more or less
    /// ("6851" / "651").</summary>
    internal static bool DigitOff(string a, string b)
    {
        if (a == b) return false;
        if (a.Length == b.Length) return a.Zip(b).Count(p => p.First != p.Second) == 1;
        var (longer, shorter) = a.Length > b.Length ? (a, b) : (b, a);
        if (longer.Length != shorter.Length + 1) return false;
        for (var i = 0; i < longer.Length; i++)
            if (longer.Remove(i, 1) == shorter) return true;
        return false;
    }

    private static (string Number, string? Total) SplitNumber(string canonical)
    {
        var slash = canonical.IndexOf('/');
        return slash < 0 ? (canonical, null) : (canonical[..slash], canonical[(slash + 1)..]);
    }

    /// <summary>A read whose rows' art is nothing like the scan (a misread digit naming another card) is dropped
    /// so the image decides instead. Rows without art can't be judged and keep the read. The rows a digit off a
    /// bare read (see <see cref="FindOcrNumberCandidates"/>) are a guess: they count only with art as near as the
    /// same card's (<see cref="NeighbourArtDistance"/>), and beat the rows the read names only when clearly nearer
    /// (<see cref="NeighbourArtMargin"/>): a misread names another card of the same frame, often 20-22 bits away.</summary>
    protected override List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance)
    {
        var reads = Reads(ocr);
        var bareRead = reads.Any(r => r.Total is null && r.Number.Length >= 3);
        bool Named(TcgCsvCard c)
        {
            var (number, total) = SplitNumber(StarWarsUnlimitedCodeReader.CanonicalNumber(c.CollectorNumber));
            return reads.Any(r => r.Number == number && (r.Total is null || total is null || r.Total == total
                                                         || r.Total.Length == total.Length));
        }
        var named = candidates.Where(c => !bareRead || Named(c)).ToList();
        var neighbours = candidates.Except(named).ToList();
        if (imageHash == 0) return named;

        int? Distance(TcgCsvCard c) => c.ImageHash is ulong h
            ? OmniCard.Imaging.PerceptualHashService.HammingDistance(imageHash, h) : null;
        var nearNamed = named.Where(c => Distance(c) is not int d || d <= UnrelatedArtDistance).ToList();
        var nearNeighbours = neighbours.Where(c => Distance(c) is int d && d <= NeighbourArtDistance).ToList();
        if (nearNeighbours.Count == 0) return nearNamed;
        var bestNeighbour = nearNeighbours.Min(c => Distance(c)!.Value);
        var bestNamed = nearNamed.Select(Distance).OfType<int>().DefaultIfEmpty(int.MaxValue).Min();
        if (nearNamed.Count > 0 && (nearNamed.Any(c => Distance(c) is null) || bestNamed < bestNeighbour + NeighbourArtMargin))
            return nearNamed;
        return nearNeighbours;
    }

    // How near a row a digit off a bare read must be: the same card's art (a foil and its plain printing share it)
    // measured 2-12 bits on fi-8170 scans, other cards of the same frame 20 and more.
    internal const int NeighbourArtDistance = 16;

    // How much nearer a row a digit off the read must be to beat the row the read names.
    internal const int NeighbourArtMargin = 8;

    // A leader's unit side is TCGplayer's second product image ("{id}_1_400w.jpg"); it prints no code line, so
    // a leader scanned on that side can only be found by its art.
    protected override bool HasBackImages => true;

    protected override string? BackImageUrl(int productId, string? imageUrl, string cardType) =>
        string.Equals(cardType, "Leader", StringComparison.OrdinalIgnoreCase)
            ? $"https://tcgplayer-cdn.tcgplayer.com/product/{productId}_1_400w.jpg"
            : null;

    /// <summary>Leaders (their front, which is the catalog image) and Bases are printed landscape.</summary>
    public static bool IsLandscape(TcgCsvCard? card) =>
        card is not null && (string.Equals(card.CardType, "Leader", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(card.CardType, "Base", StringComparison.OrdinalIgnoreCase));
}
