using System.Net;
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

/// <summary>Disney Lorcana (Ravensburger; TCGCSV category 71). Catalog + prices come straight from TCGCSV
/// like the other <see cref="TcgCsvGameService{TContext}"/> games. A card prints "54/204 • EN • 1" on its
/// bottom-left line (<c>OcrMatchingService.ReadLorcanaCodeAsync</c>): the number is stored as TCGplayer has it
/// ("54/204"), but every 204-card set repeats it, so the printed set number — which is TCGplayer's set
/// abbreviation and so the catalog set code — picks the row (<see cref="NarrowOcrCandidates"/>).</summary>
public sealed partial class LorcanaService : TcgCsvGameService<LorcanaDbContext>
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
        // TCGplayer's rules and flavor text carry HTML (<strong>Rush</strong> <em>(…)</em>). Keep plain text so
        // o:rush matches and the card details read cleanly.
        var changed = false;
        foreach (var e in product.ExtendedData)
        {
            var plain = PlainText(e.Value);
            if (plain == e.Value) continue;
            e.Value = plain;
            changed = true;
        }
        if (changed) card.ExtendedDataJson = JsonSerializer.Serialize(product.ExtendedData, TcgCsvJsonOptions);
    }

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    internal static string PlainText(string value)
    {
        if (!value.Contains('<') && !value.Contains('&')) return value;
        var text = Tag().Replace(LineBreak().Replace(value, "\n"), "");
        return WebUtility.HtmlDecode(text).Trim();
    }

    /// <summary>The OCR'd number ("54/204") is shared by every set of that size, so keep the rows of the
    /// printed set ("1" → The First Chapter). Among those, the "(Oversized)" box-topper reprint shares the
    /// number and the art, and a scanned card is the regular one. A read whose rows' art is nothing like the
    /// scan (a misread digit naming another card) is dropped so the image decides instead.</summary>
    protected override List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance)
    {
        var pool = candidates;
        if (!string.IsNullOrWhiteSpace(ocr.SetCode))
        {
            var inSet = candidates.Where(c => string.Equals(c.SetCode, ocr.SetCode, StringComparison.OrdinalIgnoreCase)).ToList();
            if (inSet.Count > 0) pool = inSet;
        }

        if (pool.Count > 1)
        {
            var regular = pool.Where(c => !IsOversized(c.Name)).ToList();
            if (regular.Count > 0) pool = regular;
        }

        return LooksUnrelated(pool, imageHash) ? [] : pool;
    }

    /// <summary>True when every row has catalog art and none of it is anywhere near the scan — the read named
    /// a different card. Rows without art can't be judged and keep the read.</summary>
    internal static bool LooksUnrelated(IReadOnlyCollection<TcgCsvCard> rows, ulong imageHash) =>
        imageHash != 0 && rows.Count > 0 && rows.All(c => c.ImageHash is ulong h
            && OmniCard.Imaging.PerceptualHashService.HammingDistance(imageHash, h) > UnrelatedArtDistance);

    internal static bool IsOversized(string name) => name.EndsWith("(Oversized)", StringComparison.OrdinalIgnoreCase);
}
