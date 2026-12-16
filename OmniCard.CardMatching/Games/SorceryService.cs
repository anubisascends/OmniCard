using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.CardMatching.Search;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;

namespace OmniCard.CardMatching.Games;

/// <summary>Sorcery: Contested Realm (Erik's Curiosa; TCGCSV category 77). Catalog + prices come straight from
/// TCGCSV like the other <see cref="TcgCsvGameService{TContext}"/> games, with three differences:
/// <list type="bullet">
/// <item><b>No numbers.</b> The cards print no set code or collector number (TCGplayer has none either), so every
/// row's number is blank and checklists count printings (<see cref="ChecklistByPrinting"/>).</item>
/// <item><b>Foils are products.</b> TCGplayer sells "Scorched Earth (Foil)" beside "Scorched Earth"; the foil
/// product is folded into its printing (<see cref="TcgCsvCard.FoilProductId"/>) so a foil copy is the printing with
/// its foil flag set, priced from the foil product. Foil-only versions keep their own row. Sealed product is left
/// to the sealed catalog.</item>
/// <item><b>Matching by name.</b> The scan's printed name (<see cref="SorceryNameMatcher"/>) finds the card and the
/// image hash picks the printing (<see cref="MatchByName"/>); the image overrules the read only when it plainly shows
/// another card.</item>
/// </list></summary>
public sealed class SorceryService : TcgCsvGameService<SorceryDbContext>
{
    public SorceryService(IHttpClientFactory httpClientFactory,
        IDbContextFactory<SorceryDbContext> dbContextFactory, IPerceptualHashService hashService,
        IDataPathService dataPathService, ILogger<SorceryService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 77;
    public override CardGame Game => CardGame.Sorcery;
    protected override string GameKey => "sorcery";
    protected override bool ChecklistByPrinting => true;

    /// <summary>The suffix TCGplayer gives a printing's foil product.</summary>
    internal const string FoilSuffix = " (Foil)";

    // ── Name-phase weights ───────────────────────────────────────────────────────────────────────────────
    // Distances are bits of the 64-bit image hash. Measured on 220 fi-8170 scans (Arthurian Legends): every card
    // shares the same frame, so a scan's whole-card pHash lands a median 10-12 bits (up to 26) from its own art and
    // often as close to an unrelated card, while the name was read on nearly every scan. So the read picks the card
    // and the image picks among that card's printings; the image overrules the read only when another card's art is
    // all but identical to the scan and the named card's is clearly not.

    /// <summary>Names read within this much similarity of the best read are all candidates (a read between two
    /// names); the image then ranks them, so the closer art wins.</summary>
    internal const double NameMargin = 0.1;

    /// <summary>Bits an exact name read takes off a candidate's image distance (scaled down to 0 at
    /// <see cref="SorceryNameMatcher.MinSimilarity"/>): among the candidates the better read counts too.</summary>
    internal const int NameBonusBits = 6;

    /// <summary>An unnamed printing this close to the scan is the card itself (a fi-8170 scan of a card never came
    /// closer than 10 bits to another card's art)…</summary>
    internal const int ImageCertainBits = 4;

    /// <summary>…and overrules the read when the closest named printing is at least this much farther: the read
    /// was of some other text, or misnamed the card.</summary>
    internal const int ImageVetoBits = 6;

    /// <summary>Runners-up within this many bits of the pick are as likely: the match is flagged for review and
    /// they come back as <see cref="CardMatch.Alternatives"/> (Alpha and Beta printings share their art).</summary>
    internal const int AmbiguityBits = 2;

    /// <summary>The confidence an ambiguous match is capped at, so the review queue shows it as one to check.</summary>
    internal const double AmbiguousConfidence = 40;

    /// <summary>A learned correction counts only for a scan this close to the corrected one (a rescan of the same
    /// copy): the printings share their art, so a merely similar scan is as likely the other printing.</summary>
    internal const int CorrectionNearBits = 3;

    /// <summary>The most runners-up returned with a match.</summary>
    private const int MaxAlternatives = 4;

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV extendedData name.
    // The card's element replaces the core MTG-letter color field: c:fire / c:f.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered Ordinary < Exceptional < Elite < Unique (Promo is unranked).",
            Example = "r>=elite",
        },
        new()
        {
            Canonical = "color", Aliases = ["color", "colour", "c", "element", "el"], SourceKey = "Element",
            ListSeparator = ';',
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["a"] = "Air", ["e"] = "Earth", ["f"] = "Fire", ["w"] = "Water",
            },
            Choices = ["Air", "Earth", "Fire", "Water"],
            Description = "Element (Air, Earth, Fire, Water). Shorthands: a, e, f, w.",
            Example = "c:fire",
        },
        new() { Canonical = "cost", Aliases = ["cost", "mana", "mv"], SourceKey = "Cost", SupportedOps = NumericOps,
                Description = "Mana cost (supports <, >, <=, >=).", Example = "cost<=2" },
        new() { Canonical = "threshold", Aliases = ["threshold", "th"], SourceKey = "Threshold",
                Description = "Threshold, one letter per element symbol (A, E, F, W): th:ff, th:aefw.", Example = "th:ff" },
        new() { Canonical = "power", Aliases = ["power", "pow", "atk"], SourceKey = "Power Rating", SupportedOps = NumericOps,
                Description = "Power (supports <, >, <=, >=).", Example = "pow>=4" },
        new() { Canonical = "defense", Aliases = ["defense", "def"], SourceKey = "Defense Power", SupportedOps = NumericOps,
                Description = "Defense (supports <, >, <=, >=).", Example = "def>=3" },
        new() { Canonical = "life", Aliases = ["life"], SourceKey = "Life", SupportedOps = NumericOps,
                Description = "An Avatar's or Site's life.", Example = "life=20" },
        new() { Canonical = "category", Aliases = ["category", "cat"], SourceKey = "CardCategory",
                Choices = ["Avatar", "Site", "Spell", "Token"],
                Description = "Card category: Avatar, Site, Spell or Token.", Example = "cat:site" },
        new() { Canonical = "subtype", Aliases = ["subtype", "st"], SourceKey = "Card Subtype", ListSeparator = ';',
                Description = "Subtype (Mortal, Beast, Relic, Spirit, Undead, …).", Example = "st:beast" },
        new() { Canonical = "typeline", Aliases = ["typeline", "tl"], SourceKey = "Type Line",
                Description = "The printed type line (\"Elite Magic of dire desperation\").", Example = "tl:desperation" },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Rules text.", Example = "o:genesis" },
        new() { Canonical = "flavor", Aliases = ["flavor", "ft"], SourceKey = "Flavor Text",
                Description = "Flavor text.", Example = "ft:unicorn" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices Sorcery as "Normal" and "Foil" — each on its own product (see
    /// <see cref="PrepareGroupRows"/>), so a product usually carries just one of them.</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Foil"));
    }

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        // TCGplayer's rules and flavor text carry HTML (<br> between lines).
        StripExtendedDataHtml(product, card);
    }

    protected override IEnumerable<TcgCsvCard> PrepareGroupRows(IReadOnlyList<TcgCsvCard> rows) => FoldGroup(rows);

    /// <summary>One set's rows as stored: sealed product (no rarity, no card type — the sealed catalog holds it)
    /// dropped, and each "X (Foil)" product folded into "X" as its <see cref="TcgCsvCard.FoilProductId"/>. A foil
    /// with no plain printing of the same name in the set (a foil-only promo) keeps its own row.</summary>
    internal static List<TcgCsvCard> FoldGroup(IReadOnlyList<TcgCsvCard> rows)
    {
        var cards = rows.Where(r => !string.IsNullOrWhiteSpace(r.Rarity) || !string.IsNullOrWhiteSpace(r.CardType)).ToList();
        var plainByName = new Dictionary<string, TcgCsvCard>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards.Where(c => !c.Name.EndsWith(FoilSuffix, StringComparison.OrdinalIgnoreCase)))
            plainByName.TryAdd(card.Name.Trim(), card);

        var result = new List<TcgCsvCard>(cards.Count);
        foreach (var card in cards)
        {
            if (card.Name.EndsWith(FoilSuffix, StringComparison.OrdinalIgnoreCase)
                && plainByName.TryGetValue(card.Name[..^FoilSuffix.Length].Trim(), out var plain)
                && plain.FoilProductId is null)
            {
                plain.FoilProductId = card.ProductId;
                continue;
            }
            result.Add(card);
        }
        return result;
    }

    /// <summary>Sites are landscape cards; TCGplayer stores most of their images turned portrait (as a scanner feeds
    /// them) but some sets' landscape. Those are turned portrait before hashing, the way the portrait ones lie (bar
    /// down the left edge), so every Site's hash compares with a portrait scan.</summary>
    protected override byte[] ArtForHashing(byte[] imageBytes) => PortraitArt(imageBytes);

    internal static byte[] PortraitArt(byte[] imageBytes)
    {
        if (ImageOps.ReadSize(imageBytes) is not { } size || SorceryNameReader.ToPortrait(size.Width, size.Height) == 0)
            return imageBytes;
        using var image = ImageOps.Decode(imageBytes);
        using var portrait = ImageOps.Rotate(image, SorceryNameReader.ToPortrait(image.Width, image.Height));
        return ImageOps.EncodePng(portrait);
    }

    // ── Matching by name ─────────────────────────────────────────────────────────────────────────────────

    private sealed record NameEntry(int Id, string Name, string SetCode, decimal? Price);

    private List<NameEntry>? _nameIndex;
    private Dictionary<string, List<NameEntry>>? _byName;

    protected override void OnCatalogReloaded()
    {
        _nameIndex = null;
        _byName = null;
    }

    private Dictionary<string, List<NameEntry>> NamesIndex()
    {
        if (_byName is not null) return _byName;
        _nameIndex = ReadCards
            .Select(c => new { c.ProductId, c.Name, c.SetCode, c.MarketPrice, c.FoilMarketPrice })
            .AsEnumerable()
            .Select(c => new NameEntry(c.ProductId, SorceryNameMatcher.Normalize(SorceryNameMatcher.PrintedName(c.Name)),
                c.SetCode, c.MarketPrice ?? c.FoilMarketPrice))
            .Where(e => e.Name.Length > 0)
            .ToList();
        return _byName = _nameIndex.GroupBy(e => e.Name).ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>One scored printing (see <see cref="Score"/>).</summary>
    internal readonly record struct Candidate(int Id, double Effective, int Distance, double NameSimilarity, decimal? Price);

    /// <summary>
    /// Phase 0: the name read finds the card, the image picks the printing. The candidates are the printings of the
    /// names read best (within <see cref="NameMargin"/>), plus a printing a rescan of the same copy was corrected
    /// to. Each is scored by its image distance (the foil edge hash for a foil scan) less up to
    /// <see cref="NameBonusBits"/> for its read; the lowest wins. The image overrules the read (the plain image
    /// phases run instead) only when an unnamed printing is within <see cref="ImageCertainBits"/> of the scan and
    /// every candidate is <see cref="ImageVetoBits"/> farther. Candidates scoring within <see cref="AmbiguityBits"/>
    /// of the pick come back as alternatives and cap the confidence (<see cref="AmbiguousConfidence"/>).
    /// </summary>
    protected override CardMatch? MatchByName(OcrMatchResult ocr, ulong imageHash, IReadOnlySet<string>? setFilter,
        int maxDistance, ulong? scanEdgeHash)
    {
        var reads = ocr.NameReads.Select(SorceryNameMatcher.Normalize).Where(r => r.Length >= 3).Distinct().ToList();
        if (reads.Count == 0) return null;

        var byName = NamesIndex();
        var readSimilarity = new Dictionary<string, double>();
        foreach (var name in byName.Keys)
        {
            var best = reads.Max(r => SorceryNameMatcher.Similarity(name, r));
            if (best > 0) readSimilarity[name] = best;
        }
        if (readSimilarity.Count == 0) return null;

        DropReadPrefixes(readSimilarity);

        // The names read best; a stray read that only half-names another card doesn't count.
        var bestRead = readSimilarity.Values.Max();
        var similarity = new Dictionary<int, double>();
        foreach (var (name, sim) in readSimilarity)
        {
            if (sim < bestRead - NameMargin) continue;
            foreach (var e in byName[name]) similarity[e.Id] = sim;
        }

        // Image distance per printing: the foil edge hash for a foil scan, else the pHash (a learned correction for a
        // rescan of the same copy counts as a closer one, and makes that printing a candidate whatever was read).
        var distance = new Dictionary<int, int>();
        var corrected = new HashSet<int>();
        if (scanEdgeHash is ulong edge)
        {
            foreach (var (id, hash, _) in EdgeHashIndex)
                Keep(distance, id, PerceptualHashService.HammingDistance(edge, hash));
        }
        else
        {
            foreach (var (id, hash) in HashIndex)
                Keep(distance, id, PerceptualHashService.HammingDistance(imageHash, hash));
            foreach (var (scanHash, cardId) in CorrectionIndex)
            {
                if (!int.TryParse(cardId, out var id)) continue;
                var d = PerceptualHashService.HammingDistance(imageHash, scanHash);
                // Below zero on purpose: the user's word on this copy outranks a printing whose art is equally close.
                if (d > CorrectionNearBits) continue;
                Keep(distance, id, d - CorrectionBonusBits);
                corrected.Add(id);
            }
        }

        var setOf = _nameIndex!.ToDictionary(e => e.Id, e => (e.SetCode, e.Price));
        (string? SetCode, decimal? Price) Info(int id) => setOf.TryGetValue(id, out var x) ? x : (null, null);
        bool InFilter(int id) => setFilter is null || (Info(id).SetCode is { } code && setFilter.Contains(code));

        var candidates = similarity.Keys.Concat(corrected).Where(InFilter).ToHashSet();
        if (candidates.Count == 0) return null;
        var scored = Score(
            distance.Where(d => candidates.Contains(d.Key)).ToDictionary(),
            candidates.ToDictionary(id => id, id => similarity.GetValueOrDefault(id, bestRead)),
            Info, setFilter, maxDistance);
        if (scored.Count == 0) return null;
        var top = scored[0];

        // Art all but identical to the scan, on a card the read didn't name: the read was of something else.
        var closestOther = distance.Where(d => !candidates.Contains(d.Key) && InFilter(d.Key))
            .Select(d => d.Value).DefaultIfEmpty(int.MaxValue).Min();
        var closestNamed = scored.Where(c => distance.ContainsKey(c.Id)).Select(c => c.Distance).DefaultIfEmpty(int.MaxValue).Min();
        if (closestOther <= ImageCertainBits && closestNamed - closestOther >= ImageVetoBits) return null;
        if (CardById(top.Id) is not { } card) return null;

        var runnersUp = scored.Skip(1)
            .Where(c => c.Effective <= top.Effective + AmbiguityBits)
            .Take(MaxAlternatives)
            .ToList();
        var hashed = distance.ContainsKey(top.Id);
        var confidence = hashed ? ConfidenceOf(top, maxDistance) : AmbiguousConfidence;
        if (runnersUp.Count > 0) confidence = Math.Min(confidence, AmbiguousConfidence);

        LastMatchDiagnostics!.DecisionPhase = "OcrName";
        LastMatchDiagnostics.PHashDistance = top.Distance;
        var alternatives = runnersUp
            .Select(c => CardById(c.Id) is { } alt ? ToMatch(alt, Math.Min(ConfidenceOf(c, maxDistance), AmbiguousConfidence)) : null)
            .OfType<CardMatch>()
            .ToList();
        var match = ToMatch(card, confidence);
        return alternatives.Count == 0 ? match : WithAlternatives(match, alternatives);

        static void Keep(Dictionary<int, int> map, int id, int d)
        {
            if (!map.TryGetValue(id, out var current) || d < current) map[id] = d;
        }
    }

    /// <summary>The tail of a read is ignored (a Site's " - An Ordinary Site of …"), so "Hamlet" is read in full in
    /// "Hamlet's Ablaze!": drops each name that a longer name starting with it was read at least as well as.</summary>
    internal static void DropReadPrefixes(Dictionary<string, double> readSimilarity)
    {
        foreach (var name in readSimilarity.Keys.ToList())
        {
            if (readSimilarity.Any(o => o.Key.Length > name.Length && o.Key.StartsWith(name, StringComparison.Ordinal)
                                        && o.Value >= readSimilarity[name]))
                readSimilarity.Remove(name);
        }
    }

    /// <summary>Scores printings for the name phase, best first: effective distance = image distance − the name
    /// read's bonus (<see cref="NameBonusBits"/> × how far above <see cref="SorceryNameMatcher.MinSimilarity"/> the
    /// read is). A named printing with no image hash counts as <paramref name="maxDistance"/> away. Ties go to the
    /// closer image, then the cheaper printing (an Alpha copy is never assumed over a Beta one), then the id.</summary>
    internal static List<Candidate> Score(IReadOnlyDictionary<int, int> distance, IReadOnlyDictionary<int, double> similarity,
        Func<int, (string? SetCode, decimal? Price)> info, IReadOnlySet<string>? setFilter, int maxDistance)
    {
        var ids = distance.Keys.Union(similarity.Keys);
        var scored = new List<Candidate>();
        foreach (var id in ids)
        {
            var (setCode, price) = info(id);
            if (setFilter is not null && (setCode is null || !setFilter.Contains(setCode))) continue;
            var d = distance.TryGetValue(id, out var dist) ? dist : maxDistance;
            var sim = similarity.GetValueOrDefault(id);
            // Clamped: an exact read is worth exactly NameBonusBits, not a rounding error more.
            var bonus = sim <= 0 ? 0 : NameBonusBits * Math.Clamp(
                (sim - SorceryNameMatcher.MinSimilarity) / (1 - SorceryNameMatcher.MinSimilarity), 0, 1);
            scored.Add(new Candidate(id, d - bonus, d, sim, price));
        }
        return scored
            .OrderBy(c => c.Effective)
            .ThenBy(c => c.Distance)
            .ThenBy(c => c.Price ?? decimal.MaxValue)
            .ThenBy(c => c.Id)
            .ToList();
    }

    /// <summary>Half from the read (an exact read 50, a read at <see cref="SorceryNameMatcher.MinSimilarity"/> 0),
    /// half from how well the art agrees (the scan's own art 50, falling to 0 at twice <paramref name="maxDistance"/>
    /// — real scans land up to ~26 bits from their own art). A corrected rescan counts as the art itself.</summary>
    private static double ConfidenceOf(Candidate c, int maxDistance)
    {
        var read = Math.Clamp((c.NameSimilarity - SorceryNameMatcher.MinSimilarity) / (1 - SorceryNameMatcher.MinSimilarity), 0, 1);
        var art = Math.Clamp(1.0 - Math.Max(0, c.Distance) / (2.0 * maxDistance), 0, 1);
        return Math.Round(50 * read + 50 * art);
    }

    private static CardMatch WithAlternatives(CardMatch m, IReadOnlyList<CardMatch> alternatives) => new()
    {
        Name = m.Name,
        SetCode = m.SetCode,
        SetName = m.SetName,
        CollectorNumber = m.CollectorNumber,
        Rarity = m.Rarity,
        ImageUri = m.ImageUri,
        GameSpecificId = m.GameSpecificId,
        LocalImagePath = m.LocalImagePath,
        Language = m.Language,
        Confidence = m.Confidence,
        Source = m.Source,
        Alternatives = alternatives,
    };
}
