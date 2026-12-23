using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Search;
using OmniCard.Data.Catalogs;

namespace OmniCard.CardMatching.Games;

/// <summary>Disney Lorcana (Ravensburger; TCGCSV category 71). Catalog + prices come straight from TCGCSV
/// like the other <see cref="TcgCsvGameService{TContext}"/> games. A card prints "54/204 • EN • 1" on its
/// bottom-left line (<c>OcrMatchingService.ReadLorcanaCodeAsync</c>): the number is stored as TCGplayer has it
/// ("54/204"), but every 204-card set repeats it, so the printed set number — which is TCGplayer's set
/// abbreviation and so the catalog set code — picks the row (<see cref="NarrowOcrCandidates"/>).</summary>
public sealed class LorcanaService : TcgCsvGameService<LorcanaDbContext>
{
    public LorcanaService(IHttpClientFactory httpClientFactory, IDbContextFactory<LorcanaDbContext> dbContextFactory,
        IPerceptualHashService hashService, IDataPathService dataPathService, ILogger<LorcanaService> logger)
        : base(httpClientFactory, dbContextFactory, hashService, dataPathService, logger) { }

    protected override int CategoryId => 71;
    public override CardGame Game => CardGame.Lorcana;
    protected override string GameKey => "lorcana";

    // Rows an OCR read names whose art is farther than this from the scan are taken as a misread (see
    // NarrowOcrCandidates). Unrelated art sits near 32 bits; the same card's catalog image stays well under it.
    internal const int UnrelatedArtDistance = 22;

    // A card one OCR slip from the read (a digit or the set number off: "71" for 77, "6 • 1" for "56 • 11") replaces
    // the read's row only when its art is the scan's (within this) and clearly nearer than the read's (by
    // NeighbourArtMargin). On fi-8170 scans the card in hand sits 2-6 bits from its art (the matcher's border-trimmed
    // hash) and a misread's card 12-22; but a foil's own art can sit 20 away with an unrelated neighbour at 12, and an
    // art-sharing reprint (Atlantica 4 • 33 / 9 • 34) ties, so the read stands in both.
    internal const int NeighbourArtDistance = 8;
    internal const int NeighbourArtMargin = 6;

    private static readonly ComparisonOp[] NumericOps =
    [
        ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual,
        ComparisonOp.LessThan, ComparisonOp.GreaterThan, ComparisonOp.LessOrEqual, ComparisonOp.GreaterOrEqual,
    ];

    // Searchable Lorcana attributes (ExtendedDataJson, queried in memory). SourceKey is the TCGCSV
    // extendedData name. Ink replaces the core MTG-letter color field: ink:ruby / c:ruby.
    protected override IEnumerable<SearchFieldDefinition> GameSearchFields =>
    [
        new() { Canonical = "ink", Aliases = ["ink", "color", "c"], SourceKey = "InkType",
                Description = "Ink (Amber, Amethyst, Emerald, Ruby, Sapphire, Steel).", Example = "ink:ruby" },
        new() { Canonical = "cost", Aliases = ["cost"], SourceKey = "Cost Ink", SupportedOps = NumericOps,
                Description = "Ink cost (supports <, >, <=, >=).", Example = "cost<=3" },
        new() { Canonical = "strength", Aliases = ["strength", "str"], SourceKey = "Strength", SupportedOps = NumericOps,
                Description = "Strength.", Example = "str>=4" },
        new() { Canonical = "willpower", Aliases = ["willpower", "will", "wp"], SourceKey = "Willpower", SupportedOps = NumericOps,
                Description = "Willpower.", Example = "will>=5" },
        new() { Canonical = "lore", Aliases = ["lore"], SourceKey = "Lore Value", SupportedOps = NumericOps,
                Description = "Lore value.", Example = "lore>=2" },
        new() { Canonical = "classification", Aliases = ["classification", "class", "trait"], SourceKey = "Classification",
                Description = "Classification (Storyborn, Hero, Villain, Princess, …).", Example = "class:villain" },
        new() { Canonical = "franchise", Aliases = ["franchise", "movie", "property"], SourceKey = "Property",
                Description = "Franchise (Lion King, Frozen, …).", Example = "franchise:\"lion king\"" },
        new() { Canonical = "version", Aliases = ["version", "subtitle"], SourceKey = "Character Version",
                Description = "Character version (the subtitle under the name).", Example = "version:\"mysterious sage\"" },
        new()
        {
            Canonical = "inkable", Aliases = ["inkable", "inkwell"], SourceKey = "InkwellIcononCard",
            ValueAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["true"] = "Yes", ["false"] = "No", ["y"] = "Yes", ["n"] = "No",
            },
            Description = "Has the inkwell (can be put into the inkwell): yes / no.", Example = "inkable:yes",
        },
        new() { Canonical = "text", Aliases = ["text", "o", "oracle"], SourceKey = "Description",
                Description = "Rules text.", Example = "o:rush" },
    ];

    protected override (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> rows) => MapSubtypePricesForTest(rows);

    /// <summary>TCGplayer prices Lorcana as "Normal" and "Cold Foil" (the regular foil); Enchanted cards and
    /// some promos only come as "Holofoil", which is then the foil price.</summary>
    internal static (decimal? Normal, decimal? Foil) MapSubtypePricesForTest(List<TcgCsvPrice> rows)
    {
        decimal? P(string name) => rows.FirstOrDefault(r =>
            string.Equals(r.SubTypeName, name, StringComparison.OrdinalIgnoreCase))?.MarketPrice;
        return (P("Normal"), P("Cold Foil") ?? P("Holofoil"));
    }

    protected override void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        base.MapExtendedData(product, card);
        // TCGplayer's rules and flavor text carry HTML (<strong>Rush</strong> <em>(…)</em>).
        StripExtendedDataHtml(product, card);
    }

    /// <summary>The rows the OCR reads name: the read itself first, then the other numbers the passes read
    /// (<see cref="OcrMatchResult.AlternateSetNumbers"/>). A read finds the row of the printed set whose number
    /// matches before the '/' — the total is often misread ("81/704") and TCGplayer has typos in it ("34/304"
    /// for Koda's 34/204). A read whose set holds no such number (a misread set) takes the rows of any set that
    /// store the full number, as before. Rows come in read order; <see cref="NarrowOcrCandidates"/> lets the
    /// image pick.</summary>
    protected override List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr)
    {
        var reads = new List<(string Number, string? Set)>();
        if (!string.IsNullOrWhiteSpace(ocr.CollectorNumber)) reads.Add((ocr.CollectorNumber, ocr.SetCode));
        reads.AddRange(ocr.AlternateSetNumbers.Select(a => (a.CollectorNumber, (string?)a.SetCode)));

        var byNumber = new Dictionary<string, List<TcgCsvCard>>(StringComparer.OrdinalIgnoreCase);
        var result = new List<TcgCsvCard>();
        foreach (var (number, set) in reads)
        {
            var part = NumberPart(number);
            if (part.Length == 0) continue;
            if (!byNumber.TryGetValue(part, out var rows))
            {
                var prefix = part + "/";
                byNumber[part] = rows = ReadCards
                    .Where(c => c.CollectorNumber == part || c.CollectorNumber.StartsWith(prefix))
                    .ToList();
            }
            var inSet = string.IsNullOrWhiteSpace(set)
                ? []
                : rows.Where(c => string.Equals(c.SetCode, set, StringComparison.OrdinalIgnoreCase)).ToList();
            var named = inSet.Count > 0
                ? inSet
                : rows.Where(c => string.Equals(c.CollectorNumber, number, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var row in named)
                if (!result.Any(r => r.ProductId == row.ProductId)) result.Add(row);
        }
        return result;
    }

    /// <summary>Settles the rows the reads named (<see cref="FindOcrNumberCandidates"/>) by the image: the
    /// "(Oversized)" box-topper reprint shares a regular card's number and art, and a scanned card is the regular
    /// one; of the rest, the row whose art is nearest the scan wins (ties go to the read with more votes). A
    /// Location's art is landscape and a scan portrait, so its rows are compared with the scan as a landscape card
    /// (<see cref="OcrMatchResult.LandscapeImageHashes"/>); a read off a landscape image names a Location, and a
    /// portrait row compared with that image's hash is far and dropped. When every row has art and none is anywhere near the
    /// scan (<see cref="UnrelatedArtDistance"/>) the reads named other cards — misread digits — and the read is
    /// dropped so the image decides. Returns the one row picked, or none.</summary>
    protected override List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance)
    {
        var pool = candidates;
        if (pool.Count > 1)
        {
            var regular = pool.Where(c => !IsOversized(c.Name)).ToList();
            if (regular.Count > 0) pool = regular;
        }
        if (pool.Count == 0) return [];

        IReadOnlyList<ulong>? landscape = null;
        int? Distance(TcgCsvCard row)
        {
            if (imageHash == 0 || row.ImageHash is not ulong art) return null;
            if (!IsLocation(row)) return OmniCard.Imaging.PerceptualHashService.HammingDistance(imageHash, art);
            landscape ??= ocr.LandscapeImageHashes?.Invoke() ?? [];
            return landscape.Count == 0
                ? null
                : landscape.Min(h => OmniCard.Imaging.PerceptualHashService.HammingDistance(h, art));
        }

        var judged = pool.Select(c => (Row: c, Distance: Distance(c))).ToList();
        var best = judged.Where(j => j.Distance is not null).OrderBy(j => j.Distance).FirstOrDefault();
        // Rows without art (or a Location with no landscape hashes) can't be judged and keep the read.
        var unjudged = judged.FirstOrDefault(j => j.Distance is null).Row;
        TcgCsvCard? picked = best.Row is not null && best.Distance <= UnrelatedArtDistance ? best.Row : unjudged;
        int? pickedDistance = picked is null ? null : picked == best.Row ? best.Distance : null;

        // A misread digit can name another card of the same frame whose art still passes for the scan's: a card one
        // slip from a read whose art is clearly nearer is the one in hand. Never over a row that can't be judged.
        if (picked is null || pickedDistance is not null)
        {
            var neighbour = Neighbours(ocr, pool)
                .Select(c => (Row: c, Distance: Distance(c)))
                .Where(n => n.Distance <= NeighbourArtDistance)
                .OrderBy(n => n.Distance)
                .FirstOrDefault();
            if (neighbour.Row is not null && (pickedDistance is null || neighbour.Distance + NeighbourArtMargin <= pickedDistance))
            {
                _logger.LogDebug("Lorcana read {Number} set {Set} overruled by {Name} ({NSet} #{NNum}): art {Near} bits vs {Far}",
                    ocr.CollectorNumber, ocr.SetCode, neighbour.Row.Name, neighbour.Row.SetCode, neighbour.Row.CollectorNumber,
                    neighbour.Distance, pickedDistance?.ToString() ?? "none near");
                return [neighbour.Row];
            }
        }
        return picked is null ? [] : [picked];
    }

    /// <summary>The hashed rows one OCR slip from any read: the number before the '/' or the set number one edit off
    /// (a digit misread, dropped or doubled), or both — never the rows the reads name themselves.</summary>
    private IEnumerable<TcgCsvCard> Neighbours(OcrMatchResult ocr, List<TcgCsvCard> named)
    {
        var reads = new List<(string Number, string Set)>();
        if (!string.IsNullOrWhiteSpace(ocr.CollectorNumber) && !string.IsNullOrWhiteSpace(ocr.SetCode))
            reads.Add((NumberPart(ocr.CollectorNumber).ToUpperInvariant(), ocr.SetCode.ToUpperInvariant()));
        reads.AddRange(ocr.AlternateSetNumbers.Select(a => (NumberPart(a.CollectorNumber).ToUpperInvariant(), a.SetCode.ToUpperInvariant())));
        if (reads.Count == 0) return [];

        return PrintedIndex()
            .Where(p => !named.Any(n => n.ProductId == p.Card.ProductId) && !IsOversized(p.Card.Name))
            .Where(p => reads.Any(r => EditDistance(p.Number, r.Number) <= 1 && EditDistance(p.Set, r.Set) <= 1))
            .Select(p => p.Card);
    }

    private sealed record PrintedRow(TcgCsvCard Card, string Number, string Set);
    private List<PrintedRow>? _printedIndex;

    // Every hashed row with its number part and set, upper-cased (built once per catalog load, under the match gate).
    private List<PrintedRow> PrintedIndex() => _printedIndex ??= ReadCards
        .Where(c => c.ImageHash != null)
        .AsEnumerable()
        .Select(c => new PrintedRow(c, NumberPart(c.CollectorNumber).ToUpperInvariant(), c.SetCode.ToUpperInvariant()))
        .ToList();

    protected override void OnCatalogReloaded() => _printedIndex = null;

    /// <summary>A Location: a landscape card, whose TCGplayer art is landscape while a scanner feeds it portrait.</summary>
    public static bool IsLocation(TcgCsvCard? card) =>
        card is not null && string.Equals(card.CardType, "Location", StringComparison.OrdinalIgnoreCase);

    // "54/204" → "54"; a promo's bare "8" stays.
    internal static string NumberPart(string number)
    {
        var slash = number.IndexOf('/');
        return (slash < 0 ? number : number[..slash]).Trim();
    }

    internal static bool IsOversized(string name) => name.EndsWith("(Oversized)", StringComparison.OrdinalIgnoreCase);
}
