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

/// <summary>Dragon Ball Super CCG (Bandai, 2017 on; "Dragon Ball Super Card Game Masters" since 2025; TCGCSV category
/// 27). Fusion World (category 80) is a separate game and isn't part of it.
/// <para><b>Numbers.</b> The printed number ("BT14-041") names the card; TCGplayer sometimes adds a printing tag
/// ("BT6-004_PR", "P-001 PR"), which is dropped (<see cref="PrintedNumber"/>). Pre-release stamps, second editions,
/// SPR versions and reprints are their own products with the same number, so the deck rule (at most four of a number)
/// counts them together and the image picks the printing.</para>
/// <para><b>Set codes.</b> TCGplayer writes "DBS-B14", "DBS-TB01", "DBS-BE03" for what the cards print as BT14, TB1,
/// EX03. A set whose cards mostly print the number its abbreviation names takes the printed code, with "_PR" for its
/// pre-release cards and "_RE" for a second edition (<see cref="SetCodeFromNumbers"/>). Mixed sets keep
/// TCGplayer's.</para>
/// <para><b>Leaders</b> are double-faced and print the number on both faces. TCGplayer's product image is the awakened
/// face, its second image the front; both are hashed.</para></summary>
public sealed partial class DragonBallSuperService : TcgCsvGameService<DragonBallSuperDbContext>
{
    public DragonBallSuperService(IHttpClientFactory httpClientFactory,
        IDbContextFactory<DragonBallSuperDbContext> dbContextFactory, IPerceptualHashService hashService,
        IDataPathService dataPathService, ILogger<DragonBallSuperService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 27;
    public override CardGame Game => CardGame.DragonBallSuper;
    protected override string GameKey => "dbs";

    /// <summary>The attribute added for the energy cost alone ("2" of TCGplayer's "2(RR)").</summary>
    public const string EnergyCostKey = "Energy Cost";
    private const string PrintedCostKey = "EnergyColor Cost";
    public const string TraitKey = "SpecialTrait";

    /// <summary>Rows an unsure read names whose art is farther than this from the scan are taken as a misread.
    /// Across the catalog unrelated art is a median 30 bits apart, but 5% of pairs are within 22 and 1% within 18
    /// (the cards share their frame), so a near art alone doesn't prove a read: see <see cref="NearerArtMargin"/>.</summary>
    internal const int UnrelatedArtDistance = 22;

    /// <summary>A later read wins over an earlier one when its art is at least this many bits nearer the scan
    /// (the glyphs of "BT24-085" and "BT24-055" fitting a poor print about equally).</summary>
    internal const int NearerArtMargin = 6;

    /// <summary>Printings of a number whose art is within this many bits of the nearest one show the same picture (a
    /// pre-release stamp, a second edition, a reprint): the image can't choose, so the regular printing is taken.</summary>
    internal const int SameArtDistance = 4;

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV extendedData name.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered C < U < R < SR < SPR < SCR < GDR. Expansion, Starter, Promo and the one-set " +
                          "chase rarities are unranked.",
            Example = "r>=sr",
        },
        new()
        {
            Canonical = "color", Aliases = ["color", "colour", "c"], SourceKey = "Color", ListSeparator = ';',
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["r"] = "Red", ["u"] = "Blue", ["g"] = "Green", ["y"] = "Yellow", ["b"] = "Black", ["w"] = "White",
            },
            Choices = ["Black", "Blue", "Green", "Red", "White", "Yellow"],
            Description = "Colour (Red, Blue, Green, Yellow, Black, White); a two-colour card has both. " +
                          "Shorthands: r, u (blue), g, y, b (black), w.",
            Example = "c:red",
        },
        new() { Canonical = "cost", Aliases = ["cost", "energy", "e"], SourceKey = EnergyCostKey, SupportedOps = NumericOps,
                Description = "Energy cost (supports <, >, <=, >=). Cards that cost X have none.", Example = "cost<=3" },
        new() { Canonical = "power", Aliases = ["power", "pow"], SourceKey = "Power", ListSeparator = ';',
                ValueKind = SearchValueKind.Number, SupportedOps = NumericOps,
                Description = "Power; a Leader has the power of each side.", Example = "power>=20000" },
        new() { Canonical = "combo", Aliases = ["combo", "combopower"], SourceKey = "Combo Power", SupportedOps = NumericOps,
                Description = "Combo power.", Example = "combo>=10000" },
        new() { Canonical = "combocost", Aliases = ["combocost", "comboenergy"], SourceKey = "Combo Energy",
                SupportedOps = NumericOps, Description = "Combo cost.", Example = "combocost=0" },
        new() { Canonical = "zcost", Aliases = ["zcost", "zenergy"], SourceKey = "Z Energy Cost", SupportedOps = NumericOps,
                Description = "Z-Energy cost of a Z-Card.", Example = "zcost<=2" },
        new() { Canonical = "character", Aliases = ["character", "char"], SourceKey = "Character", ListSeparator = ';',
                Description = "Character (Son Goku, Vegeta, Trunks: Future, …).", Example = "char:\"son goku\"" },
        new() { Canonical = "trait", Aliases = ["trait", "traits"], SourceKey = TraitKey, ListSeparator = ';',
                Description = "Special trait (Saiyan, Android, Frieza's Army, Universe 7, …).", Example = "trait:saiyan" },
        new() { Canonical = "era", Aliases = ["era", "saga"], SourceKey = "Era",
                Description = "Era (Frieza Saga, Universe Survival Saga, …).", Example = "era:frieza" },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Skill text; a Leader's covers both sides.", Example = "o:blocker" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices the game as "Normal" and "Foil".</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Foil"));
    }

    [GeneratedRegex(@"^\s*([0-9]+)")]
    private static partial Regex LeadingNumber();

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        card.CollectorNumber = PrintedNumber(card.CollectorNumber);

        // "2(RR)" → an "Energy Cost" of 2; "X(RRR)" has no number to compare.
        TcgCsvExtendedData? Attribute(string name) => product.ExtendedData.FirstOrDefault(e =>
            string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (Attribute(PrintedCostKey)?.Value is { } cost && LeadingNumber().Match(cost) is { Success: true } m
            && Attribute(EnergyCostKey) is null)
            product.ExtendedData.Add(new TcgCsvExtendedData { Name = EnergyCostKey, DisplayName = EnergyCostKey, Value = m.Groups[1].Value });
        // Several characters, traits or powers (a Leader's two sides) come joined by '/'.
        foreach (var name in new[] { TraitKey, "Character", "Power" })
            if (Attribute(name) is { } attribute) attribute.Value = NormalizeList(attribute.Value);
        card.ExtendedDataJson = JsonSerializer.Serialize(product.ExtendedData, TcgCsvJsonOptions);
        // TCGplayer's rules text carries HTML (<br> between skills, <strong> around a Leader's awakened name).
        StripExtendedDataHtml(product, card);
    }

    /// <summary>TCGplayer's "Son Goku : GT/Vegeta" as "Son Goku: GT;Vegeta": one entry per value, the colon spaced
    /// one way.</summary>
    public static string NormalizeList(string? value) => string.Join(";", (value ?? "")
        .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(v => v.Replace(" :", ":")));

    /// <summary>Drops sealed product (no number, no card type, rarity "None"), which the sealed catalog holds. Tokens and
    /// merit cards have no number either but do have a rarity.</summary>
    protected override IEnumerable<TcgCsvCard> PrepareGroupRows(IReadOnlyList<TcgCsvCard> rows) =>
        rows.Where(r => !IsSealed(r));

    internal static bool IsSealed(TcgCsvCard row) =>
        row.CollectorNumber == "" && row.CardType == ""
        && (string.IsNullOrWhiteSpace(row.Rarity) || row.Rarity.Equals("None", StringComparison.OrdinalIgnoreCase));

    // --- Numbers ---

    // "BT14-041", "BT6-004_PR", "P-001 PR", "Bt26-016", "BT31-EM03" (an energy marker).
    [GeneratedRegex(@"^([A-Z]+[0-9]*)\s*-\s*((?:EM)?[0-9]+)")]
    private static partial Regex NumberShape();

    /// <summary>The printed card number in TCGplayer's <c>Number</c> ("BT6-004_PR" → "BT6-004"). A value of another
    /// shape is kept, trimmed.</summary>
    public static string PrintedNumber(string? value)
    {
        var text = (value ?? "").Trim();
        var m = NumberShape().Match(text.ToUpperInvariant());
        return m.Success ? $"{m.Groups[1].Value}-{m.Groups[2].Value}" : text;
    }

    /// <summary>The set prefix of a printed number ("BT14-041" → "BT14", "P-001" → "P"), or null.</summary>
    internal static string? NumberPrefix(string? number)
    {
        var m = NumberShape().Match((number ?? "").Trim().ToUpperInvariant());
        return m.Success ? m.Groups[1].Value : null;
    }

    // --- Set codes ---

    // TCGplayer's abbreviation: "DBS-B14", "DBS-TB01", "DBS-BE03", "EB-01", "BT26", with "PRE"/"_PR" or "-RE" after it.
    [GeneratedRegex(@"^(?:DBS-)?(BT|TB|BE|EB|DB|B)-?0*([0-9]+)(PRE|_PR|-RE)?$")]
    private static partial Regex AbbreviationShape();

    [GeneratedRegex(@"\b(Pre-Release|Release Event)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EventSetName();

    // What an abbreviation's letters may print as.
    private static readonly Dictionary<string, string[]> PrintedLetters = new()
    {
        ["B"] = ["BT"], ["BT"] = ["BT"], ["TB"] = ["TB"], ["DB"] = ["DB"], ["BE"] = ["EX"], ["EB"] = ["EX", "EB"],
    };

    protected override string? AutomaticSetCode(string upstreamCode, string setName, IReadOnlyList<string> collectorNumbers) =>
        SetCodeFromNumbers(upstreamCode, setName, collectorNumbers);

    /// <summary>The code a set's cards print ("DBS-B14" → "BT14", "DBS-BE03" → "EX03") when the prefix most of its
    /// numbers carry is the one its abbreviation names; "_PR" marks its pre-release or release-event cards (also when
    /// TCGplayer files them under the main set's code: "BT26" "Ultimate Advent Pre-Release Cards") and "_RE" a second
    /// edition. Null (keep TCGplayer's) when that is already the code, for a set of mixed numbers, one without numbers
    /// yet, or an abbreviation of another shape.</summary>
    internal static string? SetCodeFromNumbers(string upstreamCode, string setName, IReadOnlyList<string> collectorNumbers)
    {
        var upstream = (upstreamCode ?? "").Trim();
        var m = AbbreviationShape().Match(upstream.ToUpperInvariant());
        if (!m.Success) return null;
        var dominant = collectorNumbers.Select(NumberPrefix).OfType<string>()
            .GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        if (dominant is null) return null;
        var letters = dominant.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        if (!PrintedLetters[m.Groups[1].Value].Contains(letters)
            || dominant[letters.Length..].TrimStart('0') != m.Groups[2].Value) return null;
        var tag = m.Groups[3].Value switch
        {
            "-RE" => "_RE",
            "" when !EventSetName().IsMatch(setName ?? "") => "",
            _ => "_PR",
        };
        var code = dominant + tag;
        return string.Equals(code, upstream, StringComparison.OrdinalIgnoreCase) ? null : code;
    }

    // --- Leaders' front ---

    // TCGplayer's product image of a Leader is its awakened face; the front is the second image.
    protected override bool HasBackImages => true;

    protected override string? BackImageUrl(int productId, string? imageUrl, string cardType) =>
        string.Equals(cardType, "Leader", StringComparison.OrdinalIgnoreCase)
            ? $"https://tcgplayer-cdn.tcgplayer.com/product/{productId}_1_400w.jpg"
            : null;

    // --- OCR ---

    /// <summary>From this confidence on a read holds even when the scan looks unlike the number's art.</summary>
    public const double SureReadConfidence = 0.95;

    // Printed number → the rows carrying it, for the OCR lookup.
    private Dictionary<string, List<int>>? _numberIndex;

    protected override void OnCatalogReloaded() => _numberIndex = null;

    private Dictionary<string, List<int>> NumberIndex => _numberIndex ??= ReadCards
        .Where(c => c.CollectorNumber != "")
        .Select(c => new { c.ProductId, c.CollectorNumber })
        .AsEnumerable()
        .GroupBy(c => c.CollectorNumber.ToUpperInvariant())
        .ToDictionary(g => g.Key, g => g.Select(c => c.ProductId).ToList());

    /// <summary>The rows of every number the tab may read as and the catalog holds, the likeliest number first.
    /// <see cref="NarrowOcrCandidates"/> settles on one of them.</summary>
    protected override List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr)
    {
        var order = ocr.CollectorTexts.Prepend(ocr.CollectorNumber ?? "").Where(NumberIndex.ContainsKey).Distinct()
            .Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i);
        if (order.Count == 0) return [];
        var ids = order.Keys.SelectMany(n => NumberIndex[n]).ToHashSet();
        return ReadCards.Where(c => ids.Contains(c.ProductId)).AsEnumerable()
            .OrderBy(c => order[c.CollectorNumber.ToUpperInvariant()]).ToList();
    }

    protected override List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance) =>
        PickPrinting(candidates, imageHash, ocr.CollectorNumberConfidence >= SureReadConfidence) is { } card ? [card] : [];

    /// <summary>The printing the reads and the image agree on. The reads come likeliest first; one whose art is all far
    /// from the scan (on either face) was a misread unless the read is <paramref name="sure"/>, and a later one whose art
    /// is clearly nearer (<see cref="NearerArtMargin"/>) replaces an earlier one. Of the number settled on, the printing
    /// whose art is nearest; among printings of the same picture, the regular one (<see cref="IsRegularPrinting"/>).
    /// Null when every number was a misread.</summary>
    internal static TcgCsvCard? PickPrinting(IEnumerable<TcgCsvCard> candidates, ulong imageHash, bool sure = false)
    {
        List<(TcgCsvCard Card, int? Distance)>? best = null;
        var bestDistance = int.MaxValue;
        foreach (var number in candidates.GroupBy(c => c.CollectorNumber.ToUpperInvariant()))
        {
            var rows = number.Select(c => (Card: c, Distance: imageHash == 0 ? null : ArtDistance(c, imageHash))).ToList();
            if (rows.Min(r => r.Distance) is int nearest && (sure || nearest <= UnrelatedArtDistance))
            {
                if (best is not null && nearest > bestDistance - NearerArtMargin) continue;
                (best, bestDistance) = (rows, nearest);
            }
            // Rows without art can't be judged and keep the read, unless a read with near art comes along.
            else if (best is null && rows.Where(r => r.Distance is null).ToList() is { Count: > 0 } unjudged)
                (best, bestDistance) = (unjudged, UnrelatedArtDistance + NearerArtMargin);
        }
        return best?
            .Where(r => r.Distance is null ? bestDistance > UnrelatedArtDistance : r.Distance <= bestDistance + SameArtDistance)
            .OrderByDescending(r => IsRegularPrinting(r.Card)).ThenBy(r => r.Distance)
            .Select(r => r.Card).FirstOrDefault();
    }

    /// <summary>Bits between the scan and the nearer face of the card, or null when it has no art.</summary>
    private static int? ArtDistance(TcgCsvCard card, ulong imageHash)
    {
        int? D(ulong? hash) => hash is ulong h ? PerceptualHashService.HammingDistance(imageHash, h) : null;
        return (D(card.ImageHash), D(card.BackImageHash)) switch
        {
            (int front, int back) => Math.Min(front, back),
            var (front, back) => front ?? back,
        };
    }

    /// <summary>True for the plain printing in the card's own set: not a pre-release, second-edition or promo set, and no
    /// version tag in the name ("… (Reprint)", "… (Gold Stamped)"). Starter-deck cards are filed in the booster set
    /// they came out with.</summary>
    internal static bool IsRegularPrinting(TcgCsvCard card) =>
        !card.Name.Contains('(')
        && (NumberPrefix(card.CollectorNumber) is { } prefix
            && (string.Equals(prefix, card.SetCode, StringComparison.OrdinalIgnoreCase)
                || (prefix.StartsWith("SD", StringComparison.Ordinal) || prefix.StartsWith("XD", StringComparison.Ordinal))
                   && !card.SetCode.Contains('_')));
}
