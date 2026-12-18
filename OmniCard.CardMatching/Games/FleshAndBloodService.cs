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

    // Every printed number → the rows carrying it ("WTR040 // WTR039" under both), for the code-line lookup.
    private Dictionary<string, List<int>>? _numberIndex;

    protected override void OnCatalogReloaded() => _numberIndex = null;

    /// <summary>The rows the code-line reads name (<see cref="OcrMatchResult.CollectorNumber"/> first, then the
    /// other reads in vote order in <see cref="OcrMatchResult.CollectorTexts"/>; see <see cref="ResolveNumbers"/>),
    /// together with the rows of the same number with a digit read as a look-alike ("PEN089" read "PEN055"), which
    /// <see cref="NarrowOcrCandidates"/> keeps only when the image clearly prefers them. A number is one printing of
    /// one pitch colour; the rows sharing it are its art variants (Marvel, Extended Art), which the image settles.</summary>
    protected override List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr)
    {
        var (read, lookalikes) = ResolveRead(ocr);
        var ids = read.Concat(lookalikes).Distinct().ToList();
        return ids.Count == 0 ? [] : ReadCards.Where(c => ids.Contains(c.ProductId)).ToList();
    }

    /// <summary>Art distance (bits) under which the read number's own art confirms it.</summary>
    internal const int ReadArtAgrees = 12;

    /// <summary>The read number's rows, unless their art is far from the scan (over <see cref="ReadArtAgrees"/>)
    /// while a digit look-alike's is close (within 10 bits and at least 6 nearer): a misread digit names another
    /// card, whose art gives it away. Among close look-alikes one that a pass read wins, then the nearest. A read whose art agrees is never overruled, since a card's red, yellow and
    /// blue versions can share art and the image can't tell them apart.</summary>
    protected override List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance)
    {
        var (read, _) = ResolveRead(ocr);
        int Distance(TcgCsvCard c) => c.ImageHash is { } h ? PerceptualHashService.HammingDistance(imageHash, h) : 64;
        var asRead = candidates.Where(c => read.Contains(c.ProductId)).ToList();
        var others = candidates.Where(c => !read.Contains(c.ProductId)).ToList();
        if (asRead.Count == 0) return candidates;
        var readBest = asRead.Min(Distance);
        if (readBest <= ReadArtAgrees || others.Count == 0) return asRead;
        var close = others.Where(c => Distance(c) <= 10 && Distance(c) + 6 <= readBest).ToList();
        if (close.Count == 0) return asRead;
        // A card's pitch versions can share art: a number one of the passes read beats a nearer look-alike.
        var readTexts = new[] { ocr.CollectorNumber }.Concat(ocr.CollectorTexts)
            .Where(r => r is not null).Select(r => r!.ToUpperInvariant()).ToHashSet();
        var closest = close.Where(c => PrintedNumbers(c.CollectorNumber).Any(readTexts.Contains)).MinBy(Distance)
                      ?? close.MinBy(Distance)!;
        // Every row of that number (its art variants), for the image to settle.
        var numbers = PrintedNumbers(closest.CollectorNumber).ToHashSet();
        return others.Where(c => PrintedNumbers(c.CollectorNumber).Any(numbers.Contains)).ToList();
    }

    /// <summary>
    /// An image match moved to the printing of the scan's pitch: the same card (name without its colour) in the same
    /// set in <paramref name="pitch"/>, when the match is another colour and the sibling's art is about as close
    /// (the red, yellow and blue versions of many cards share art, so the image alone picks among them by chance).
    /// Null when the match already has that pitch, has none, or no such sibling exists. For matches the image
    /// decided only: a printed number names the pitch already.
    /// </summary>
    public CardMatch? WithPitch(CardMatch match, string pitch, ulong scanHash)
    {
        if (match.Source is not TcgCsvCard row || PitchOf(row) is not { } rowPitch
            || string.Equals(rowPitch, pitch, StringComparison.OrdinalIgnoreCase)) return null;
        var name = WithoutPitch(row.Name);
        var rowDistance = row.ImageHash is { } rh ? PerceptualHashService.HammingDistance(scanHash, rh) : 64;
        var sibling = ReadCards.Where(c => c.SetCode == row.SetCode && c.Name.StartsWith(name)).AsEnumerable()
            .Where(c => c.ProductId != row.ProductId && c.ImageHash is not null && WithoutPitch(c.Name) == name
                        && string.Equals(PitchOf(c), pitch, StringComparison.OrdinalIgnoreCase))
            .Select(c => (Card: c, Distance: PerceptualHashService.HammingDistance(scanHash, c.ImageHash!.Value)))
            .Where(c => c.Distance <= Math.Max(rowDistance + 4, 10))
            .OrderBy(c => c.Distance)
            .FirstOrDefault();
        return sibling.Card is null ? null : ToMatch(sibling.Card, match.Confidence);
    }

    // "Chokeslam (Red)" → Red. TCGplayer's name is trusted over its Pitch Value, which is sometimes wrong (Life of
    // the Party (Red) carries 2); a card whose name has no colour falls back to the attribute.
    internal static string? PitchOf(TcgCsvCard card) =>
        PitchInName().Match(card.Name ?? "") is { Success: true } m
            ? char.ToUpperInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value[1..].ToLowerInvariant()
            : PitchColor(ExtendedValue(card.ExtendedDataJson, "Pitch Value"));

    internal static string WithoutPitch(string? name) => PitchInName().Replace(name ?? "", "").Trim();

    [GeneratedRegex(@"\s*\((Red|Yellow|Blue)\)", RegexOptions.IgnoreCase)]
    private static partial Regex PitchInName();

    private static string? ExtendedValue(string? json, string key)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var e in doc.RootElement.EnumerateArray())
                if (e.TryGetProperty("name", out var n) && string.Equals(n.GetString(), key, StringComparison.OrdinalIgnoreCase))
                    return e.TryGetProperty("value", out var v) ? v.ToString() : null;
        }
        catch (JsonException) { }
        return null;
    }

    private (List<int> Read, List<int> Lookalikes) ResolveRead(OcrMatchResult ocr)
    {
        var reads = new[] { ocr.CollectorNumber }.Concat(ocr.CollectorTexts)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r!.Trim().ToUpperInvariant())
            .Distinct().ToList();
        if (reads.Count == 0) return ([], []);
        var index = _numberIndex ??= BuildNumberIndex();
        var numbers = ResolveNumbers(reads, index);
        var read = numbers.SelectMany(n => index[n]).Distinct().ToList();
        var lookalikes = numbers.SelectMany(DigitVariants).Distinct()
            .Where(index.ContainsKey).SelectMany(n => index[n]).Where(id => !read.Contains(id)).Distinct().ToList();
        return (read, lookalikes);
    }

    // What this font's digits read as when Tesseract gets them wrong: 8 and 9 as 5, 0 or 3, and back.
    private static readonly Dictionary<char, char[]> DigitLookalikes = new()
    {
        ['0'] = ['8', '9', '6'], ['3'] = ['8', '9'], ['5'] = ['8', '9', '6'], ['6'] = ['5', '8'],
        ['8'] = ['5', '0', '3', '6'], ['9'] = ['5', '0', '3'], ['1'] = ['7'], ['7'] = ['1'],
    };

    // A number with any of its three digits swapped for a look-alike.
    private static IEnumerable<string> DigitVariants(string number)
    {
        if (number.Length < 5) yield break;
        var (prefix, digits) = (number[..^3], number[^3..]);
        IEnumerable<string> results = [""];
        foreach (var c in digits)
        {
            var options = DigitLookalikes.TryGetValue(c, out var alikes) ? [c, .. alikes] : new[] { c };
            results = results.SelectMany(r => options.Select(o => r + o)).ToList();
        }
        foreach (var v in results)
            if (v != digits) yield return prefix + v;
    }

    // What a set prefix's letters read as: "IAR" as "1AR", "ELE" as "E1E", "EVR" as "EV8", "OUT" as "0UT".
    private static readonly Dictionary<char, char[]> PrefixLookalikes = new()
    {
        ['1'] = ['I', 'L'], ['0'] = ['O', 'D'], ['8'] = ['B', 'R'], ['5'] = ['S'], ['6'] = ['G'], ['2'] = ['Z'],
        ['I'] = ['1', 'L', 'T'], ['J'] = ['I'], ['L'] = ['I', '1'], ['O'] = ['0', 'D'], ['D'] = ['O', '0'], ['B'] = ['8'], ['S'] = ['5'],
        ['G'] = ['6'], ['T'] = ['I'], ['V'] = ['U'], ['U'] = ['V'], ['W'] = ['M'], ['M'] = ['W'],
    };

    /// <summary>The catalog numbers the reads name, most voted read first: a read as it stands; else the first
    /// read whose set prefix, with letters swapped for their look-alikes, is a number the catalog holds (every such
    /// number of that read, for the image to settle).</summary>
    internal static List<string> ResolveNumbers(IReadOnlyList<string> reads, IReadOnlyDictionary<string, List<int>> index)
    {
        foreach (var read in reads)
            if (index.ContainsKey(read)) return [read];
        foreach (var read in reads)
        {
            if (read.Length < 5) continue;
            var (prefix, digits) = (read[..^3], read[^3..]);
            var found = Variants(prefix).Select(v => v + digits).Where(index.ContainsKey).Distinct().ToList();
            if (found.Count > 0) return found;
        }
        return [];
    }

    // The prefix with any of its characters swapped for a look-alike (up to all of them).
    private static IEnumerable<string> Variants(string prefix)
    {
        IEnumerable<string> results = [""];
        foreach (var c in prefix)
        {
            var options = PrefixLookalikes.TryGetValue(c, out var alikes) ? [c, .. alikes] : new[] { c };
            results = results.SelectMany(r => options.Select(o => r + o)).ToList();
        }
        return results.Where(v => v != prefix);
    }

    private Dictionary<string, List<int>> BuildNumberIndex()
    {
        var index = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in ReadCards.Where(c => c.CollectorNumber != "")
                     .Select(c => new { c.ProductId, c.CollectorNumber }).AsEnumerable())
            foreach (var number in PrintedNumbers(row.CollectorNumber))
            {
                if (!index.TryGetValue(number, out var ids)) index[number] = ids = [];
                if (!ids.Contains(row.ProductId)) ids.Add(row.ProductId);
            }
        return index;
    }

    /// <summary>The printed numbers in a catalog number: "CRU038" → CRU038; a double-faced
    /// "WTR040 // WTR039" → both.</summary>
    internal static IEnumerable<string> PrintedNumbers(string? collectorNumber) =>
        AnyPrintedNumber().Matches(collectorNumber ?? "").Select(m => m.Value.ToUpperInvariant()).Distinct();

    [GeneratedRegex(@"(?<![A-Z0-9])[A-Z0-9]{2,4}\d{3}(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex AnyPrintedNumber();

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
