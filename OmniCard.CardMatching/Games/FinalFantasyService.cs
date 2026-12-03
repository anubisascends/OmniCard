using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Search;
using OmniCard.Data.Catalogs;

namespace OmniCard.CardMatching.Games;

public sealed class FinalFantasyService : TcgCsvGameService<FinalFantasyDbContext>
{
    public FinalFantasyService(IHttpClientFactory httpClientFactory, IDbContextFactory<FinalFantasyDbContext> dbContextFactory,
        IPerceptualHashService hashService, IDataPathService dataPathService, ILogger<FinalFantasyService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 24;
    public override CardGame Game => CardGame.FinalFantasy;
    protected override string GameKey => "fftcg";

    // FFTCG reprints store several printings joined by '/' (e.g. "Re-103C/11-072R"); a scanned card
    // prints only one, so match an OCR'd code against any '/'-delimited part. See FindClosestMatch.
    protected override bool SplitReprintNumbers => true;

    // Searchable FFTCG attributes (stored in ExtendedDataJson, queried in memory). SourceKey is the
    // TCGCSV extendedData name. Element is the headline field: element:fire / e:f / element:f. It is FFTCG's
    // colour, so it also takes c:/color: (the MTG WUBRG colour search means nothing here). Element and
    // Category hold several values on some cards ("Earth;Fire", "VII;DFF"), matched by entry.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        SharedSearchSchema.CoreFields.Single(f => f.Canonical == "rarity") with
        {
            Description = "Rarity, ordered Common < Rare < Hero < Legend (Starter and Promo are unranked). " +
                          "Shorthands: c, r, h, l, s, p.",
            Example = "r>=hero",
        },
        new()
        {
            Canonical = "element", Aliases = ["element", "e", "el", "color", "c"], SourceKey = "Element", ListSeparator = ';',
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["f"] = "Fire", ["i"] = "Ice", ["l"] = "Lightning",
                ["w"] = "Water", ["wi"] = "Wind", ["ea"] = "Earth", ["li"] = "Light", ["d"] = "Dark",
            },
            Description = "Element (Fire, Ice, Wind, …); also c:. Shorthands: f, i, l, w, wi, ea, li, d. " +
                          "Use = for exactly that element (element=fire).",
            Example = "element:fire",
        },
        new() { Canonical = "cost", Aliases = ["cost"], SourceKey = "Cost", Kind = SearchFieldKind.GameSpecific,
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
                    ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual],
                Description = "Casting cost (supports <, >, <=, >=).", Example = "cost>=5" },
        new() { Canonical = "power", Aliases = ["power", "pow"], SourceKey = "Power",
                SupportedOps = [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
                    ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual],
                Description = "Power.", Example = "power>=8000" },
        new() { Canonical = "job", Aliases = ["job"], SourceKey = "Job", Description = "Job.", Example = "job:warrior" },
        new() { Canonical = "category", Aliases = ["category", "cat"], SourceKey = "Category", ListSeparator = ';',
                Description = "Category (e.g. VII, XIV, DFF).", Example = "category:vii" },
    ];

    // TCGplayer sometimes gives an opus the wrong code (Journey of Discovery, Opus 27, came as "28" — the
    // same as Dreamlike Oceans). Every FFTCG card prints its opus ("27-013L"), so the numbers settle it.
    protected override string? AutomaticSetCode(string upstreamCode, IReadOnlyList<string> collectorNumbers) =>
        OpusFromNumbers(upstreamCode, collectorNumbers);

    /// <summary>Smallest number of opus-numbered cards a set needs before its numbers can overrule TCGplayer.</summary>
    internal const int MinOpusNumberedCards = 5;

    private static readonly System.Text.RegularExpressions.Regex OpusNumber =
        new(@"^(\d{1,2})-\d{3}", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// The opus a set's cards print, when TCGplayer's code is an opus number that disagrees with it: at
    /// least <see cref="MinOpusNumberedCards"/> cards numbered "{opus}-{nnn}…" and 80% of them on one opus.
    /// Null otherwise — named sets ("LGC", "W24"), sets that agree, and mixed products (starter sets,
    /// whose reprints carry older opus numbers) keep TCGplayer's code. A reprint's "29-001R/26-003R"
    /// counts as its first (new) number.
    /// </summary>
    internal static string? OpusFromNumbers(string upstreamCode, IReadOnlyList<string> collectorNumbers)
    {
        if (!int.TryParse(upstreamCode.Trim(), out var upstreamOpus)) return null;

        var opuses = collectorNumbers
            .Select(n => OpusNumber.Match(n?.Trim() ?? ""))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value))
            .ToList();
        if (opuses.Count < MinOpusNumberedCards) return null;

        var top = opuses.GroupBy(o => o).OrderByDescending(g => g.Count()).First();
        if (top.Count() * 5 < opuses.Count * 4) return null;  // under 80%
        return top.Key == upstreamOpus ? null : top.Key.ToString();
    }

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Foil"));
    }

    // FFTCG prints the set code as "{opus}-{number}{rarity}" (e.g. "29-048C", "1-001H") on the
    // bottom credit line — horizontally centred, directly below the ©/illustrator lines, over a
    // light footer (occasionally over full-art). Rather than a fragile thin band (the code's exact
    // vertical position drifts card-to-card and single-line OCR breaks if it catches the credit line
    // above), we OCR the whole bottom-left credit block as a multi-line text block and let the regex
    // isolate the code — the surrounding credit text contains no "{1-2 digits}-{3 digits}{letter}"
    // token. The wide crop stops short of the card's right edge so it excludes right-side art (e.g.
    // the large power number on some full-art cards). Tuned against real opus-29 scans (4/5 read;
    // the miss falls through to pHash). See FftcgOcrHarness for the tuning sweep.
    public static readonly OcrCollectorSpec OcrSpec = new()
    {
        PortraitRegion = (0.02, 0.900, 0.64, 0.098),
        LandscapeRegion = (0.02, 0.880, 0.60, 0.110),
        Whitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-",
        // Exact FFTCG shape: 1-2 digit opus, 3-digit card number, single rarity letter. The strict
        // \d{3} (not \d+) rejects art-noise reads that inflate the digit count (e.g. "29-1100F").
        RegexPattern = @"(\d{1,2}-\d{3}[A-Z])",
        Binarize = true,
        MultiLine = true,
    };
}
