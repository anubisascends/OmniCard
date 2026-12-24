using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Settings;
using OmniCard.CardMatching.Search;
using OmniCard.Data.Catalogs;

namespace OmniCard.CardMatching.Games;

// Abstract base for all TCGCSV-backed games. Concrete games subclass this, supplying a
// category id, extended-data mapping, and sub-type→price mapping. Catalog download, image
// hashing, price refresh, matching, and queries live here — implemented once.
public abstract class TcgCsvGameService<TContext> : ICardGameService, ILowPriceSource, IGameFieldResolver, ICatalogLanguageAware, ISetCodeAware, ISearchValueSource, IDisposable
    where TContext : TcgCsvDbContext
{
    protected const string TcgCsvBaseUrl = "https://tcgcsv.com";
    private const int CorrectionTrustBonus = 5;

    protected readonly IHttpClientFactory _httpClientFactory;
    protected readonly IDbContextFactory<TContext> _dbContextFactory;
    protected readonly IPerceptualHashService _hashService;
    protected readonly ILogger _logger;
    protected readonly string _dataDirectory;
    protected TContext _readContext;

    private List<(int Id, ulong Hash)>? _hashCache;
    private List<(int Id, ulong EdgeHash, string SetCode)>? _edgeHashCache;
    private Dictionary<int, string>? _hashSetLookup;
    private List<(ulong ScanHash, string CorrectCardId)>? _correctionsCache;
    private List<(int Id, ulong? Hash, string Code, string CanonCode, string SetCode)>? _fuzzyCache;

    /// <summary>When true, OCR'd collector numbers are matched to the catalog fuzzily (tolerant of
    /// holofoil OCR confusions), disambiguated by pHash — see <see cref="FuzzyOcrMatch"/>. Yu-Gi-Oh!
    /// enables this; games with cleaner, exactly-read numbers keep the strict lookup.</summary>
    protected virtual bool UseFuzzyOcrMatch => false;

    /// <summary>When true, a catalog collector number that joins several printings with '/'
    /// (FFTCG reprints, e.g. "Re-103C/11-072R") matches an OCR token equal to any one part. Off by
    /// default — other games' numbers aren't slash-joined (and Pokémon's "123/198" is a single value,
    /// so it must stay off there to avoid matching the count as a number).</summary>
    protected virtual bool SplitReprintNumbers => false;

    /// <summary>When true, groups that share an abbreviation within a category get distinct set codes
    /// (<c>{abbreviation}-{groupId}</c>) instead of being merged under one code — Cyberpunk TCG's
    /// "Pre-Release Retail" and "Pre-Release Beta" are both <c>PRR</c> with overlapping numbers. Off by
    /// default: turning it on for a game with stored data would rewrite its existing set codes.</summary>
    protected virtual bool DisambiguateSharedSetCodes => false;

    /// <summary>The game's built-in set-code correction: given a set's source code and its card numbers,
    /// the code to use instead, or null to keep the source's. FFTCG uses the opus its numbers print (see
    /// <see cref="SetCodeResolver"/>; an admin override wins over it). Default: none.</summary>
    protected virtual string? AutomaticSetCode(string upstreamCode, IReadOnlyList<string> collectorNumbers) => null;

    /// <summary><see cref="AutomaticSetCode(string, IReadOnlyList{string})"/> for a game that also needs the set's name
    /// (Digimon: TCGplayer gives a release-event group its main set's abbreviation). Default: the name-less hook.</summary>
    protected virtual string? AutomaticSetCode(string upstreamCode, string setName, IReadOnlyList<string> collectorNumbers) =>
        AutomaticSetCode(upstreamCode, collectorNumbers);

    /// <summary>Narrows the catalog rows matching an OCR'd collector number using the rest of the read — e.g.
    /// Cyberpunk TCG's printed set code, since its bare numbers ("006") repeat across sets. Whatever is left
    /// is settled by image hash; an empty result drops the read and lets the image match alone. Called
    /// whenever the number found any row. Default keeps every candidate.</summary>
    protected virtual List<TcgCsvCard> NarrowOcrCandidates(List<TcgCsvCard> candidates, OcrMatchResult ocr,
        ulong imageHash, int maxDistance) => candidates;

    /// <summary>The catalog rows an OCR read names, for a game whose printed numbers don't match the catalog's
    /// spelling exactly (Star Wars: Unlimited prints "33/262" for TCGplayer's "033/262"), or null to use the
    /// standard lookup (the number as stored). Rows are then narrowed by <see cref="NarrowOcrCandidates"/> and,
    /// when several are left, settled by the image hash. Called on the shared read context, under the match gate.</summary>
    protected virtual List<TcgCsvCard>? FindOcrNumberCandidates(OcrMatchResult ocr) => null;

    /// <summary>Phase 0 for a game identified by its printed name instead of a number (Sorcery: Contested Realm):
    /// given the OCR reads of the name (<see cref="OcrMatchResult.NameReads"/>), the match, or null to fall through
    /// to the image-hash phases. Called on the shared read context, under the match gate, before every other phase,
    /// so it must weigh the image and the learned corrections itself (see <see cref="HashIndex"/> and
    /// <see cref="CorrectionIndex"/>). Default: no name phase.</summary>
    protected virtual CardMatch? MatchByName(OcrMatchResult ocr, ulong imageHash, IReadOnlySet<string>? setFilter,
        int maxDistance, ulong? scanEdgeHash) => null;

    /// <summary>The rows of one TCGCSV group as they will be stored, given every product of the group mapped by
    /// <see cref="MapProduct"/>. A game whose source lists products the card catalog shouldn't hold (sealed
    /// product), or sells a printing's foil as a product of its own, reshapes them here (see
    /// <see cref="TcgCsvCard.FoilProductId"/>). Default keeps every row.</summary>
    protected virtual IEnumerable<TcgCsvCard> PrepareGroupRows(IReadOnlyList<TcgCsvCard> rows) => rows;

    /// <summary>When true, set checklists and completion count every printing as its own card instead of grouping
    /// the rows by collector number — for a game whose cards print no number (Sorcery: Contested Realm), where
    /// every row's number is blank. Checklist rows are then ordered by name.</summary>
    protected virtual bool ChecklistByPrinting => false;

    /// <summary>The catalog set codes a read code may mean: itself when it exists, else those one edit away
    /// ("TS28" → TS26, "STL" → JTL, "TWIO" → TWI), else null (any set).</summary>
    internal static HashSet<string>? CandidateSets(string? read, IReadOnlySet<string> known)
    {
        if (string.IsNullOrWhiteSpace(read)) return null;
        if (known.Contains(read)) return new HashSet<string>([read], StringComparer.OrdinalIgnoreCase);
        var near = known.Where(k => EditDistance(k.ToUpperInvariant(), read.ToUpperInvariant()) <= 1).ToList();
        return near.Count > 0 ? new HashSet<string>(near, StringComparer.OrdinalIgnoreCase) : null;
    }

    internal static int EditDistance(string a, string b)
    {
        var prev = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            var cur = new int[b.Length + 1];
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            prev = cur;
        }
        return prev[b.Length];
    }

    /// <summary>Called whenever the read context is replaced (catalog download, hash computation…), so a game's
    /// own catalog caches can be dropped with the base's.</summary>
    protected virtual void OnCatalogReloaded() { }

    /// <summary>The service's shared read context (see <see cref="FindOcrNumberCandidates"/>).</summary>
    protected IQueryable<TcgCsvCard> ReadCards => _readContext.Cards.AsNoTracking();

    /// <summary>A group's set code: its abbreviation, or its GroupId when it has none. With
    /// <paramref name="abbreviationShared"/> (see <see cref="DisambiguateSharedSetCodes"/>) the GroupId is
    /// appended so each group stays its own set.</summary>
    internal static string SetCodeFor(TcgCsvGroup group, bool abbreviationShared)
    {
        if (string.IsNullOrWhiteSpace(group.Abbreviation)) return group.GroupId.ToString();
        return abbreviationShared ? $"{group.Abbreviation.Trim()}-{group.GroupId}" : group.Abbreviation;
    }

    // TCGCSV returns camelCase JSON.
    protected static readonly JsonSerializerOptions TcgCsvJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    // === Per-game hooks ===
    protected abstract int CategoryId { get; }

    /// <summary>The TCGCSV category per card language. Most games have only their English category;
    /// Pokémon adds its separate "Pokemon Japan" category. A non-English category's products are a
    /// distinct product line (own sets, own numbering, own prices), not translations of English rows.</summary>
    protected virtual IReadOnlyDictionary<string, int> LanguageCategories =>
        new Dictionary<string, int> { [CardLanguages.English] = CategoryId };

    /// <summary>Set-code prefix marking a non-English category's groups ("JP-SV11B"). Needed because
    /// those groups' abbreviations collide with English ones (Pokémon Japan reuses "SM12", "XY", …) and
    /// many have none at all.</summary>
    protected static string LanguageSetPrefix(string language) => language switch
    {
        "ja" => "JP",
        _ => language.ToUpperInvariant(),
    };

    // === ICatalogLanguageAware ===

    private IReadOnlyCollection<string> _catalogLanguages = [CardLanguages.English];

    public IReadOnlyList<string> DownloadableLanguages =>
        CardLanguages.DownloadableFor(Game).Where(LanguageCategories.ContainsKey).ToList();

    public IReadOnlyCollection<string> CatalogLanguages
    {
        get => _catalogLanguages;
        set => _catalogLanguages = CardLanguages.SanitizeCatalogSelection(Game, value)
            .Where(LanguageCategories.ContainsKey).ToList();
    }

    public string? GetCardLanguage(string gameCardId)
    {
        if (!int.TryParse(gameCardId, out var id)) return null;
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking().Where(c => c.ProductId == id).Select(c => c.Lang).FirstOrDefault();
    }

    /// <summary>Always null: a TCGCSV language category is its own product line (Pokémon Japan sets and
    /// numbers don't correspond to English ones), so there's no same-printing row to remap to. The
    /// scanned copy keeps its English match and is tagged with the language instead.</summary>
    public CardMatch? FindLanguageVariant(string gameCardId, string language) => null;
    public abstract CardGame Game { get; }
    protected abstract string GameKey { get; }   // art-dir prefix, e.g. "pokemon"

    // Fold a product's price rows into (normal, foil). Games differ in sub-type naming.
    protected abstract (decimal? Normal, decimal? Foil) MapSubtypePrices(List<TcgCsvPrice> productPriceRows);

    // Promote game-specific extendedData into columns. Default reads "Number"/"Rarity"/"CardType";
    // override when a game uses different keys.
    protected virtual void MapExtendedData(TcgCsvProduct product, TcgCsvCard card)
    {
        string? Val(string name) => product.ExtendedData
            .FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;
        card.CollectorNumber = Val("Number") ?? "";
        card.Rarity = Val("Rarity") ?? "";
        card.CardType = Val("CardType") ?? Val("Card Type") ?? "";
    }

    /// <summary>Rewrites the product's extendedData values to plain text (<see cref="PlainText"/>) and re-serializes
    /// <c>ExtendedDataJson</c> when anything changed. For games whose rules text TCGplayer marks up in HTML.</summary>
    protected static void StripExtendedDataHtml(TcgCsvProduct product, TcgCsvCard card)
    {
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

    /// <summary>A TCGplayer attribute value without its HTML markup and entities.</summary>
    internal static string PlainText(string value) => TcgCsvText.PlainText(value);

    // TCGCSV product images default to _200w; upgrade for usable perceptual hashing.
    protected virtual string? UpgradeImageUrl(string? url)
        => url is null ? null : url.Replace("_200w.", "_400w.");

    // === Per-game search fields ===

    /// <summary>Game-specific searchable fields backed by <c>ExtendedDataJson</c> attributes (queried
    /// in memory). Each field's <see cref="SearchFieldDefinition.SourceKey"/> is the extendedData name.
    /// Override per game (FFTCG element/cost/job/…, Pokémon hp/…, Yu-Gi-Oh! atk/def/level/…).</summary>
    protected virtual IEnumerable<SearchFieldDefinition> GameSearchFields => [];

    private SearchSchema? _searchSchema;
    public SearchSchema SearchSchema => _searchSchema ??= SharedSearchSchema.WithGameFields(GameSearchFields);

    protected TcgCsvGameService(
        IHttpClientFactory httpClientFactory,
        IDbContextFactory<TContext> dbContextFactory,
        IPerceptualHashService hashService,
        IDataPathService dataPathService,
        ILogger logger)
    {
        _httpClientFactory = httpClientFactory;
        _dbContextFactory = dbContextFactory;
        _hashService = hashService;
        _dataDirectory = dataPathService.DataDirectory;
        _logger = logger;

        _readContext = _dbContextFactory.CreateDbContext();
        var dbPath = _readContext.Database.GetConnectionString();
        // SQLite (desktop) bootstraps the file + schema here. On SQL Server (web) the DB/schema are
        // owned by EnsureCreated at web startup, and the connection string is not a file path.
        if (_readContext.Database.IsSqlite())
        {
            if (dbPath is not null)
            {
                var dataSource = OmniCard.Data.SqliteParity.DataSourceOf(dbPath);
                var dir = Path.GetDirectoryName(dataSource);
                if (dir is not null && dir.Length > 0)
                    Directory.CreateDirectory(dir);
            }
            _readContext.Database.EnsureCreated();
            _readContext.ApplySchemaUpgrades();

            if (_readContext.GetSchemaVersion() < TcgCsvDbContext.TcgCsvSchemaVersion)
            {
                _logger.LogWarning("{Game} database predates current schema; wiping for migration", Game);
                WipeForMigration();
            }
        }
        _logger.LogInformation("{Game} database ready at {DbPath}", Game, dbPath);
    }

    private void WipeForMigration()
    {
        try
        {
            using var ctx = _dbContextFactory.CreateDbContext();
            ctx.Database.ExecuteSqlRaw("DELETE FROM Cards");
            ctx.Database.ExecuteSqlRaw("DELETE FROM HashCorrections");
        }
        catch (SqliteException ex) when (ex.Message.Contains("readonly"))
        {
            _logger.LogWarning(ex, "{Game} database is read-only; skipping migration wipe", Game);
        }

        var artDir = Path.Combine(_dataDirectory, $"{GameKey}-art");
        if (Directory.Exists(artDir))
        {
            try { Directory.Delete(artDir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Failed to delete {Game} art directory during migration wipe", Game);
            }
        }

        var oldContext = _readContext;
        _readContext = _dbContextFactory.CreateDbContext();
        _hashCache = null; _edgeHashCache = null; _hashSetLookup = null; _correctionsCache = null; _fuzzyCache = null; OnCatalogReloaded();
        oldContext.Dispose();
    }

    public MatchDiagnostics? LastMatchDiagnostics { get; private set; }

    private HttpClient CreateClient()
    {
        var client = _httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OmniCard/1.0");
        return client;
    }

    // === Download ===
    public async Task DownloadBulkDataAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        LastSetCodeChanges = [];
        _logger.LogInformation("Starting {Game} card data download from TCGCSV", Game);
        var sw = Stopwatch.StartNew();
        var client = CreateClient();

        progress?.Report($"Fetching {Game} set list...");
        var groupList = new List<(TcgCsvGroup Group, int CategoryId, string Lang)>();
        foreach (var lang in _catalogLanguages.Prepend(CardLanguages.English).Distinct())
        {
            if (!LanguageCategories.TryGetValue(lang, out var categoryId)) continue;
            var groups = await client.GetFromJsonAsync<TcgCsvGroupsResponse>(
                $"{TcgCsvBaseUrl}/tcgplayer/{categoryId}/groups", TcgCsvJsonOptions, ct);
            groupList.AddRange((groups?.Results ?? []).Select(g => (g, categoryId, lang)));
        }
        _logger.LogInformation("Discovered {Count} {Game} groups", groupList.Count, Game);

        // Abbreviations used by more than one group of the same category (only consulted when the game
        // opts in to keeping such groups apart).
        var sharedAbbreviations = DisambiguateSharedSetCodes
            ? groupList.Where(g => !string.IsNullOrWhiteSpace(g.Group.Abbreviation))
                .GroupBy(g => (g.CategoryId, Abbreviation: g.Group.Abbreviation!.Trim().ToUpperInvariant()))
                .Where(g => g.Select(x => x.Group.GroupId).Distinct().Count() > 1)
                .Select(g => g.Key)
                .ToHashSet()
            : [];

        var allCards = new List<TcgCsvCard>();
        var cardsLock = new object();
        var done = 0;

        await Parallel.ForEachAsync(groupList, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
            async (entry, token) =>
            {
                var (group, categoryId, lang) = entry;
                try
                {
                    var products = await client.GetFromJsonAsync<TcgCsvProductsResponse>(
                        $"{TcgCsvBaseUrl}/tcgplayer/{categoryId}/{group.GroupId}/products", TcgCsvJsonOptions, token);
                    var setCode = SetCodeFor(group, sharedAbbreviations.Contains(
                        (categoryId, (group.Abbreviation ?? "").Trim().ToUpperInvariant())));
                    var setName = group.Name;
                    if (lang != CardLanguages.English)
                    {
                        setCode = $"{LanguageSetPrefix(lang)}-{setCode}";
                        setName = $"{setName} ({LanguageSetPrefix(lang)})";
                    }
                    var rows = PrepareGroupRows((products?.Results ?? []).Select(p => MapProduct(p, setCode, setName, lang)).ToList()).ToList();
                    lock (cardsLock) allCards.AddRange(rows);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Failed to fetch {Game} group {GroupId}; skipping", Game, group.GroupId);
                }
                finally
                {
                    var d = Interlocked.Increment(ref done);
                    progress?.Report($"Fetched {d}/{groupList.Count} sets...");
                }
            });

        var deduped = allCards.GroupBy(c => c.ProductId).Select(g => g.Last()).ToList();
        progress?.Report($"Fetched {deduped.Count} cards, importing...");

        await using var importContext = _dbContextFactory.CreateDbContext();
        importContext.Database.EnsureCreated();

        // Set codes: keep the source's (UpstreamSetCode) and use the corrected one (overrides + the
        // game's automatic fix). Sets whose code changes are reported so owned cards follow.
        var storedCodes = SetCodeResolver.StoredCodes(
            (await importContext.Cards.AsNoTracking().Select(c => new { c.GroupId, c.SetCode }).ToListAsync(ct))
                .Select(r => (r.GroupId, r.SetCode)));
        foreach (var c in deduped) c.UpstreamSetCode = c.SetCode;
        var codeRows = deduped.Select(ToSetCodeRow).ToList();
        var resolvedCodes = ResolveSetCodes(codeRows, _setCodeOverrides);
        var codeByGroup = resolvedCodes.ToDictionary(r => r.GroupId, r => r.SetCode);
        foreach (var c in deduped)
            if (codeByGroup.TryGetValue(c.GroupId, out var code)) c.SetCode = code;
        var setCodeChanges = SetCodeResolver.Changes(storedCodes, resolvedCodes, codeRows);

        var existingIds = (await importContext.Cards.Select(c => c.ProductId).ToListAsync(ct)).ToHashSet();
        var inserted = 0; var updated = 0;

        foreach (var batch in deduped.Chunk(500))
        {
            var newCards = new List<TcgCsvCard>();
            var existingCardIds = batch.Where(c => existingIds.Contains(c.ProductId)).Select(c => c.ProductId).ToList();
            foreach (var c in batch) if (!existingIds.Contains(c.ProductId)) newCards.Add(c);

            if (existingCardIds.Count > 0)
            {
                var tracked = await importContext.Cards.Where(c => existingCardIds.Contains(c.ProductId))
                    .ToDictionaryAsync(c => c.ProductId, ct);
                foreach (var c in batch)
                {
                    if (tracked.TryGetValue(c.ProductId, out var existing))
                    {
                        // Refresh catalog fields; preserve computed hashes/paths and prices.
                        existing.Game = c.Game;
                        existing.Lang = c.Lang;
                        existing.Name = c.Name;
                        existing.CleanName = c.CleanName;
                        existing.GroupId = c.GroupId;
                        existing.SetCode = c.SetCode;
                        existing.UpstreamSetCode = c.UpstreamSetCode;
                        existing.SetName = c.SetName;
                        existing.CollectorNumber = c.CollectorNumber;
                        existing.Rarity = c.Rarity;
                        existing.CardType = c.CardType;
                        existing.ImageUrl = c.ImageUrl;
                        existing.Url = c.Url;
                        existing.ExtendedDataJson = c.ExtendedDataJson;
                        existing.FoilProductId = c.FoilProductId;
                    }
                }
                await importContext.SaveChangesAsync(ct);
                importContext.ChangeTracker.Clear();
                updated += existingCardIds.Count;
            }

            if (newCards.Count > 0)
            {
                importContext.Cards.AddRange(newCards);
                await importContext.SaveChangesAsync(ct);
                importContext.ChangeTracker.Clear();
                foreach (var c in newCards) existingIds.Add(c.ProductId);
                inserted += newCards.Count;
            }
            progress?.Report($"Processed {inserted + updated} cards ({inserted} new, {updated} updated)...");
        }

        // Languages un-ticked since the last download: drop their rows (never English, and never after a
        // download that fetched nothing).
        if (deduped.Count > 0)
        {
            var keep = deduped.Select(c => c.ProductId).ToHashSet();
            var stale = (await importContext.Cards.Where(c => c.Lang != CardLanguages.English)
                    .Select(c => c.ProductId).ToListAsync(ct))
                .Where(id => !keep.Contains(id)).ToList();
            foreach (var chunk in stale.Chunk(500))
                await importContext.Cards.Where(c => chunk.Contains(c.ProductId)).ExecuteDeleteAsync(ct);
            if (stale.Count > 0)
                _logger.LogInformation("Pruned {Count} {Game} rows in languages no longer selected", stale.Count, Game);
        }

        if (deduped.Count > 0) importContext.MarkMigrationComplete();

        await RecodeCorrectionsAsync(importContext, setCodeChanges, ct);
        LastSetCodeChanges = setCodeChanges;
        foreach (var change in setCodeChanges)
            _logger.LogInformation("{Game} set {SetName} (group {GroupId}) code {Old} -> {New}",
                Game, change.SetName, change.GroupId, change.OldCode, change.NewCode);

        var oldContext = _readContext;
        _readContext = _dbContextFactory.CreateDbContext();
        _hashCache = null; _edgeHashCache = null; _hashSetLookup = null; _fuzzyCache = null; OnCatalogReloaded();
        oldContext.Dispose();

        sw.Stop();
        _logger.LogInformation("{Game} download complete: {Ins} new, {Upd} updated in {Sec:F1}s", Game, inserted, updated, sw.Elapsed.TotalSeconds);
        progress?.Report($"Download complete — {inserted} new, {updated} updated.");

        if (inserted > 0) await ComputeImageHashesAsync(forceAll: false, progress, ct);
    }

    // === ISetCodeAware ===

    private IReadOnlyList<SetCodeOverride> _setCodeOverrides = [];

    public IReadOnlyList<SetCodeOverride> SetCodeOverrides
    {
        get => _setCodeOverrides;
        set => _setCodeOverrides = (value ?? []).Where(o => o.Game == Game).ToList();
    }

    public IReadOnlyList<SetCodeChange> LastSetCodeChanges { get; private set; } = [];

    public IReadOnlyList<CatalogSetCodeInfo> GetSetCodes(IReadOnlyList<SetCodeOverride> overrides)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        var rows = LoadSetCodeRows(ctx);
        return ResolveSetCodes(rows.Select(r => r.Row), overrides.Where(o => o.Game == Game).ToList())
            .OrderBy(i => i.SetName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<SetCodeChange>> ApplySetCodesAsync(CancellationToken ct = default)
    {
        await using var ctx = _dbContextFactory.CreateDbContext();
        var rows = LoadSetCodeRows(ctx);
        if (rows.Count == 0) return [];

        // Rows stored before corrections existed carry only SetCode, which was the source's code then.
        await ctx.Cards.Where(c => c.UpstreamSetCode == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UpstreamSetCode, c => c.SetCode), ct);

        var codeRows = rows.Select(r => r.Row).ToList();
        var resolved = ResolveSetCodes(codeRows, _setCodeOverrides);
        var changes = SetCodeResolver.Changes(
            SetCodeResolver.StoredCodes(rows.Select(r => (r.Row.GroupId, r.StoredCode))), resolved, codeRows);
        foreach (var change in changes)
        {
            var groupId = change.GroupId;
            var code = change.NewCode;
            await ctx.Cards.Where(c => c.GroupId == groupId && c.SetCode != code)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.SetCode, code), ct);
            _logger.LogInformation("{Game} set {SetName} (group {GroupId}) code {Old} -> {New}",
                Game, change.SetName, change.GroupId, change.OldCode, change.NewCode);
        }
        await RecodeCorrectionsAsync(ctx, changes, ct);

        if (changes.Count > 0)
        {
            var oldContext = _readContext;
            _readContext = _dbContextFactory.CreateDbContext();
            _hashCache = null; _edgeHashCache = null; _hashSetLookup = null; _correctionsCache = null; _fuzzyCache = null; OnCatalogReloaded();
            oldContext.Dispose();
        }
        return changes;
    }

    private IReadOnlyList<CatalogSetCodeInfo> ResolveSetCodes(IEnumerable<SetCodeRow> rows, IReadOnlyList<SetCodeOverride> overrides) =>
        SetCodeResolver.Resolve(rows, overrides, (upstream, setName, numbers) => AutomaticSetCode(upstream, setName, numbers));

    private static SetCodeRow ToSetCodeRow(TcgCsvCard c) =>
        new(c.ProductId, c.GroupId, c.Lang, c.SetName, c.UpstreamSetCode ?? c.SetCode, c.CollectorNumber);

    private static List<(SetCodeRow Row, string StoredCode)> LoadSetCodeRows(TContext ctx) =>
        ctx.Cards.AsNoTracking()
            .Select(c => new { c.ProductId, c.GroupId, c.Lang, c.SetName, c.SetCode, c.UpstreamSetCode, c.CollectorNumber })
            .AsEnumerable()
            .Select(c => (new SetCodeRow(c.ProductId, c.GroupId, c.Lang, c.SetName, c.UpstreamSetCode ?? c.SetCode, c.CollectorNumber),
                c.SetCode))
            .ToList();

    /// <summary>Learned scan corrections remember the set code of the card they point at; keep it current.</summary>
    private static async Task RecodeCorrectionsAsync(TContext ctx, IReadOnlyList<SetCodeChange> changes, CancellationToken ct)
    {
        foreach (var change in changes)
        {
            var ids = change.Cards.Select(c => c.GameCardId).ToList();
            var code = change.NewCode;
            foreach (var chunk in ids.Chunk(500))
                await ctx.HashCorrections.Where(h => chunk.Contains(h.CorrectCardId) && h.SetCode != null && h.SetCode != code)
                    .ExecuteUpdateAsync(s => s.SetProperty(h => h.SetCode, code), ct);
        }
    }

    protected TcgCsvCard MapProduct(TcgCsvProduct p, string setCode, string setName, string lang = CardLanguages.English)
    {
        var card = new TcgCsvCard
        {
            ProductId = p.ProductId,
            Game = Game,
            Lang = lang,
            Name = p.Name,
            CleanName = p.CleanName,
            GroupId = p.GroupId,
            SetCode = setCode,
            SetName = setName,
            ImageUrl = p.ImageUrl,
            Url = p.Url,
            ExtendedDataJson = JsonSerializer.Serialize(p.ExtendedData, TcgCsvJsonOptions),
        };
        MapExtendedData(p, card);
        return card;
    }

    public void Dispose() => _readContext.Dispose();

    // Methods added in Tasks 5-8:
    public async Task UpdatePricesAsync(IProgress<PriceUpdateProgress>? progress = null, CancellationToken ct = default)
    {
        await using (var ctx = _dbContextFactory.CreateDbContext())
        {
            if (!await ctx.Cards.AnyAsync(ct))
            {
                _logger.LogInformation("Skipping {Game} price refresh: card database is empty", Game);
                return;
            }
        }

        _logger.LogInformation("Starting {Game} price refresh via TCGCSV", Game);
        var client = CreateClient();
        List<string> catalogLanguages;
        await using (var ctx = _dbContextFactory.CreateDbContext())
            catalogLanguages = await ctx.Cards.Select(c => c.Lang).Distinct().ToListAsync(ct);
        var categories = catalogLanguages.Prepend(CardLanguages.English)
            .Where(LanguageCategories.ContainsKey).Select(l => LanguageCategories[l]).Distinct().ToList();
        var priceMap = new Dictionary<int, SubtypePrices>();
        foreach (var categoryId in categories)
            foreach (var (pid, prices) in await FetchTcgCsvPriceMapAsync(client, categoryId, progress, ct))
                priceMap[pid] = prices;

        await using var context = _dbContextFactory.CreateDbContext();
        context.Database.EnsureCreated();
        var now = DateTime.UtcNow;
        var updated = 0;

        var targetIds = (await context.Cards.Select(c => c.ProductId).ToListAsync(ct))
            .Where(priceMap.ContainsKey).ToList();

        foreach (var batch in targetIds.Chunk(500))
        {
            var tracked = await context.Cards.Where(c => batch.Contains(c.ProductId))
                .ToDictionaryAsync(c => c.ProductId, ct);
            foreach (var pid in batch)
            {
                if (tracked.TryGetValue(pid, out var existing) && priceMap.TryGetValue(pid, out var prices))
                {
                    existing.MarketPrice = prices.Normal;
                    existing.FoilMarketPrice = prices.Foil;
                    existing.LowPrice = prices.NormalLow;
                    existing.FoilLowPrice = prices.FoilLow;
                    // A foil sold as its own product (FoilProductId): its price is this printing's foil price.
                    if (existing.FoilProductId is int foilId && priceMap.TryGetValue(foilId, out var foil))
                    {
                        existing.FoilMarketPrice = foil.Foil ?? foil.Normal;
                        existing.FoilLowPrice = foil.FoilLow ?? foil.NormalLow;
                    }
                    existing.PriceUpdatedAt = now;
                    updated++;
                }
            }
            await context.SaveChangesAsync(ct);
            context.ChangeTracker.Clear();
        }

        _logger.LogInformation("{Game} price refresh complete: {Updated} cards updated", Game, updated);
        progress?.Report(new PriceUpdateProgress(Game, null, 0, 0, $"{Game} prices updated ({updated} cards)"));
    }

    private async Task<Dictionary<int, SubtypePrices>> FetchTcgCsvPriceMapAsync(
        HttpClient client, int categoryId, IProgress<PriceUpdateProgress>? progress, CancellationToken ct)
    {
        var groups = await client.GetFromJsonAsync<TcgCsvGroupsResponse>(
            $"{TcgCsvBaseUrl}/tcgplayer/{categoryId}/groups", TcgCsvJsonOptions, ct);
        var groupList = groups?.Results ?? [];
        var rowsByProduct = new Dictionary<int, List<TcgCsvPrice>>();
        var done = 0;

        foreach (var group in groupList)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var prices = await client.GetFromJsonAsync<TcgCsvPricesResponse>(
                    $"{TcgCsvBaseUrl}/tcgplayer/{categoryId}/{group.GroupId}/prices", TcgCsvJsonOptions, ct);
                foreach (var row in prices?.Results ?? [])
                {
                    if (!rowsByProduct.TryGetValue(row.ProductId, out var list))
                        rowsByProduct[row.ProductId] = list = [];
                    list.Add(row);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to fetch {Game} prices for group {GroupId}; skipping", Game, group.GroupId);
            }
            done++;
            progress?.Report(new PriceUpdateProgress(Game, null, done, groupList.Count, $"{Game} prices: {done}/{groupList.Count} groups"));
        }

        var map = new Dictionary<int, SubtypePrices>(rowsByProduct.Count);
        foreach (var (pid, rows) in rowsByProduct)
        {
            var (normal, foil) = MapSubtypePrices(rows);
            // Lows follow the very same per-game subtype choice: run the mapping over the rows with each
            // row's low standing in for its market price.
            var (normalLow, foilLow) = MapSubtypePrices(rows
                .Select(r => new TcgCsvPrice { ProductId = r.ProductId, SubTypeName = r.SubTypeName, MarketPrice = r.LowPrice })
                .ToList());
            map[pid] = new SubtypePrices(normal, foil, normalLow, foilLow);
        }
        return map;
    }

    private readonly record struct SubtypePrices(decimal? Normal, decimal? Foil, decimal? NormalLow, decimal? FoilLow);
    public async Task ComputeImageHashesAsync(bool forceAll = false, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        _logger.LogInformation("Starting {Game} image hash computation (forceAll: {ForceAll})", Game, forceAll);
        var sw = Stopwatch.StartNew();

        await using var context = _dbContextFactory.CreateDbContext();
        var query = context.Cards.Where(c => c.ImageUrl != null);
        if (!forceAll) query = query.Where(c => c.ImageHash == null || c.EdgeHash == null);
        var cards = await query.Select(c => new { c.ProductId, c.ImageUrl }).ToListAsync(ct);
        progress?.Report($"Computing hashes for {cards.Count} cards...");

        var client = CreateClient();
        using var throttle = new SemaphoreSlim(8);
        var completed = 0; var failed = 0;
        var results = new List<(int Id, ulong Hash, ulong EdgeHash)>();
        var saveLock = new object();

        await Parallel.ForEachAsync(cards, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct },
            async (card, token) =>
            {
                var url = UpgradeImageUrl(card.ImageUrl);
                if (url is null) { Interlocked.Increment(ref failed); return; }
                try
                {
                    await throttle.WaitAsync(token);
                    try
                    {
                        var artFullPath = GetLocalArtFullPath(card.ProductId);
                        byte[] imageBytes;
                        if (File.Exists(artFullPath))
                        {
                            imageBytes = await File.ReadAllBytesAsync(artFullPath, token);
                        }
                        else
                        {
                            using var response = await client.GetAsync(url, token);
                            response.EnsureSuccessStatusCode();
                            imageBytes = await response.Content.ReadAsByteArrayAsync(token);
                            Directory.CreateDirectory(Path.GetDirectoryName(artFullPath)!);
                            await File.WriteAllBytesAsync(artFullPath, imageBytes, token);
                        }

                        using var buffer = new MemoryStream(ArtForHashing(imageBytes));
                        var hash = _hashService.ComputeHash(buffer);
                        buffer.Position = 0;
                        var edgeHash = _hashService.ComputeEdgeHash(buffer);
                        lock (saveLock) results.Add((card.ProductId, hash, edgeHash));
                    }
                    finally { throttle.Release(); await Task.Delay(50, token); }
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Failed to compute hash for {Game} card {Id}", Game, card.ProductId);
                    Interlocked.Increment(ref failed);
                }

                var d = Interlocked.Increment(ref completed);
                if (d % 100 == 0) progress?.Report($"Hashed {d}/{cards.Count} cards ({failed} failed)...");

                List<(int, ulong, ulong)>? toSave = null;
                lock (saveLock) { if (results.Count >= 200) { toSave = [.. results]; results.Clear(); } }
                if (toSave is not null) await SaveHashBatchAsync(toSave, ct);
            });

        if (results.Count > 0) await SaveHashBatchAsync(results, ct);
        if (HasBackImages) await ComputeBackImageHashesAsync(client, forceAll, progress, ct);

        var oldContext = _readContext;
        _readContext = _dbContextFactory.CreateDbContext();
        _hashCache = null; _edgeHashCache = null; _hashSetLookup = null; _fuzzyCache = null; OnCatalogReloaded();
        oldContext.Dispose();

        sw.Stop();
        _logger.LogInformation("{Game} hash computation complete: {Hashed} hashed, {Failed} failed in {Sec:F1}s", Game, completed - failed, failed, sw.Elapsed.TotalSeconds);
        progress?.Report($"Done — hashed {completed - failed} cards ({failed} failed).");
    }

    /// <summary>The catalog image as it should be hashed, given the downloaded bytes (kept as they are on disk). A
    /// game whose source stores some cards in another orientation than a scanner feeds them turns them here, so the
    /// hash compares with scans (Sorcery's landscape Site images). Default: as downloaded.</summary>
    protected virtual byte[] ArtForHashing(byte[] imageBytes) => imageBytes;

    /// <summary>True when some of the game's printings have a second face worth matching (see
    /// <see cref="BackImageUrl"/>); enables the back-image pass of <see cref="ComputeImageHashesAsync"/>.</summary>
    protected virtual bool HasBackImages => false;

    /// <summary>The URL of a printing's other face (TCGplayer's second product image), or null when the
    /// printing has none worth matching. Only consulted when <see cref="HasBackImages"/>.</summary>
    protected virtual string? BackImageUrl(int productId, string? imageUrl, string cardType) => null;

    /// <summary>Hashes the second face of the printings <see cref="BackImageUrl"/> names (all of them with
    /// <paramref name="forceAll"/>, else those not hashed yet) into <see cref="TcgCsvCard.BackImageHash"/>. The
    /// image is kept beside the front art as <c>{id}_back.png</c>.</summary>
    private async Task ComputeBackImageHashesAsync(HttpClient client, bool forceAll, IProgress<string>? progress, CancellationToken ct)
    {
        List<(int Id, string Url)> backs;
        await using (var context = _dbContextFactory.CreateDbContext())
        {
            var query = context.Cards.Where(c => c.ImageUrl != null);
            if (!forceAll) query = query.Where(c => c.BackImageHash == null);
            backs = (await query.Select(c => new { c.ProductId, c.ImageUrl, c.CardType }).ToListAsync(ct))
                .Select(c => (c.ProductId, Url: BackImageUrl(c.ProductId, c.ImageUrl, c.CardType)))
                .Where(c => c.Url is not null)
                .Select(c => (c.ProductId, c.Url!))
                .ToList();
        }
        if (backs.Count == 0) return;
        progress?.Report($"Computing hashes for {backs.Count} card backs...");

        var hashed = new List<(int Id, ulong Hash)>();
        var failed = 0;
        await Parallel.ForEachAsync(backs, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct },
            async (back, token) =>
            {
                try
                {
                    var path = Path.Combine(_dataDirectory, $"{GameKey}-art", $"{back.Id}_back.png");
                    byte[] bytes;
                    if (File.Exists(path)) bytes = await File.ReadAllBytesAsync(path, token);
                    else
                    {
                        using var response = await client.GetAsync(back.Url, token);
                        response.EnsureSuccessStatusCode();
                        bytes = await response.Content.ReadAsByteArrayAsync(token);
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        await File.WriteAllBytesAsync(path, bytes, token);
                    }
                    var hash = _hashService.ComputeHash(new MemoryStream(bytes));
                    lock (hashed) hashed.Add((back.Id, hash));
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Failed to compute back hash for {Game} card {Id}", Game, back.Id);
                    Interlocked.Increment(ref failed);
                }
            });

        await using (var context = _dbContextFactory.CreateDbContext())
            foreach (var (id, hash) in hashed)
                await context.Cards.Where(c => c.ProductId == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.BackImageHash, hash), ct);
        _logger.LogInformation("{Game} back hashes: {Hashed} hashed, {Failed} failed", Game, hashed.Count, failed);
    }

    private async Task SaveHashBatchAsync(List<(int Id, ulong Hash, ulong EdgeHash)> batch, CancellationToken ct)
    {
        await using var context = _dbContextFactory.CreateDbContext();
        foreach (var (id, hash, edgeHash) in batch)
        {
            var rel = GetLocalArtRelativePath(id);
            await context.Cards.Where(c => c.ProductId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.ImageHash, hash)
                    .SetProperty(c => c.EdgeHash, edgeHash)
                    .SetProperty(c => c.LocalImagePath, rel), ct);
        }
    }

    protected string GetLocalArtRelativePath(int id) => $"{GameKey}-art/{id}.png";
    protected string GetLocalArtFullPath(int id) => Path.Combine(_dataDirectory, $"{GameKey}-art", $"{id}.png");
    protected string? ResolveLocalArtPath(string? relativePath)
    {
        if (relativePath is null) return null;
        var full = Path.Combine(_dataDirectory, relativePath);
        return File.Exists(full) ? full : null;
    }

    private TcgCsvCard? LookupById(int id) => _readContext.Cards.AsNoTracking().FirstOrDefault(c => c.ProductId == id);

    internal static string NormalizeNumber(string s) => s.Trim().ToUpperInvariant();

    private void EnsureFuzzyCache()
    {
        if (_fuzzyCache is not null) return;
        _fuzzyCache = _readContext.Cards.AsNoTracking()
            .Where(c => c.CollectorNumber != "")
            .Select(c => new { c.ProductId, c.ImageHash, c.CollectorNumber, c.SetCode })
            .AsEnumerable()
            .Select(c => (c.ProductId, c.ImageHash, c.CollectorNumber,
                CollectorNumberFuzzyMatcher.Canonicalize(c.CollectorNumber), c.SetCode))
            .ToList();
    }

    /// <summary>
    /// Resolves an OCR'd collector-number token to a catalog card, tolerant of holofoil OCR
    /// confusions. Conservative: an exact canonical match anywhere is trusted; a distance-1 match is
    /// trusted only when it's also a pHash candidate (so a mis-read can't pick an unrelated card);
    /// as a last resort the set prefix narrows reprints. Returns null when nothing is confident,
    /// letting the caller fall back to pure pHash matching.
    /// </summary>
    private CardMatch? FuzzyOcrMatch(string ocrToken, ulong imageHash, IReadOnlySet<string>? setFilter, int maxDistance)
    {
        var canonOcr = CollectorNumberFuzzyMatcher.Canonicalize(ocrToken);
        if (canonOcr.Length < 4) return null;

        EnsureFuzzyCache();
        IEnumerable<(int Id, ulong? Hash, string Code, string CanonCode, string SetCode)> pool = _fuzzyCache!;
        if (setFilter is not null) pool = pool.Where(e => setFilter.Contains(e.SetCode));
        var poolList = pool.ToList();

        // (a) Exact canonical match anywhere in the catalog → trust; disambiguate any duplicates by pHash.
        var exact = poolList.Where(e => e.CanonCode == canonOcr).ToList();
        if (exact.Count > 0)
        {
            var pick = PickByHash(exact, imageHash);
            var card = LookupById(pick.Id);
            if (card is not null)
            {
                LastMatchDiagnostics!.DecisionPhase = "OcrFuzzyExact";
                return ToMatch(card, 100);
            }
        }

        // pHash-narrowed candidates (the reprints of this art). Conservative gating below requires
        // the fuzzy pick to also be a pHash match, so a mis-read can't select an unrelated card.
        var phashCandidates = poolList
            .Where(e => e.Hash is not null)
            .Select(e => (e, dist: PerceptualHashService.HammingDistance(imageHash, e.Hash!.Value)))
            .Where(t => t.dist <= maxDistance)
            .OrderBy(t => t.dist)
            .Take(12)
            .ToList();

        // (b) Distance-1 within the pHash candidates.
        var d1 = phashCandidates
            .Select(t => (t.e, t.dist, cd: CollectorNumberFuzzyMatcher.RawDistance(canonOcr, t.e.CanonCode)))
            .Where(t => t.cd <= 1)
            .OrderBy(t => t.cd).ThenBy(t => t.dist)
            .ToList();
        if (d1.Count > 0)
        {
            var card = LookupById(d1[0].e.Id);
            if (card is not null)
            {
                LastMatchDiagnostics!.DecisionPhase = "OcrFuzzyDist1";
                return ToMatch(card, 100);
            }
        }

        // (c) Set-prefix narrowing: the number may be unreadable but the set prefix isn't. Prefer the
        // pHash candidate whose printed prefix matches, so reprints still resolve to the right set.
        var ocrPrefix = CollectorNumberFuzzyMatcher.CanonPrefix(ocrToken);
        if (ocrPrefix.Length >= 3)
        {
            var byPrefix = phashCandidates
                .Where(t => CollectorNumberFuzzyMatcher.RawDistance(ocrPrefix, CollectorNumberFuzzyMatcher.CanonPrefix(t.e.Code)) <= 1)
                .OrderBy(t => t.dist)
                .ToList();
            if (byPrefix.Count > 0)
            {
                var card = LookupById(byPrefix[0].e.Id);
                if (card is not null)
                {
                    LastMatchDiagnostics!.DecisionPhase = "OcrSetPrefix";
                    return ToMatch(card, 90);
                }
            }
        }

        return null;
    }

    private static (int Id, ulong? Hash, string Code, string CanonCode, string SetCode) PickByHash(
        List<(int Id, ulong? Hash, string Code, string CanonCode, string SetCode)> items, ulong imageHash)
    {
        var hashed = items.Where(i => i.Hash is not null).ToList();
        return hashed.Count > 0
            ? hashed.OrderBy(i => PerceptualHashService.HammingDistance(imageHash, i.Hash!.Value)).First()
            : items[0];
    }

    /// <summary>Every catalog image hash (front faces, plus second faces when <see cref="HasBackImages"/>) with its
    /// row id, and the row's set code — the index the image-hash phases search. Built on first use; dropped
    /// whenever the catalog is reloaded.</summary>
    protected IReadOnlyList<(int Id, ulong Hash)> HashIndex
    {
        get { EnsureHashCache(); return _hashCache!; }
    }

    /// <summary>The set code of a row in <see cref="HashIndex"/>.</summary>
    protected string? HashIndexSetCode(int id)
    {
        EnsureHashCache();
        return _hashSetLookup!.GetValueOrDefault(id);
    }

    /// <summary>Every catalog edge hash (the colour-robust hash foil scans match on) with its row id.</summary>
    protected IReadOnlyList<(int Id, ulong EdgeHash, string SetCode)> EdgeHashIndex =>
        _edgeHashCache ??= _readContext.Cards.Where(c => c.EdgeHash != null)
            .Select(c => new { c.ProductId, Edge = c.EdgeHash!.Value, c.SetCode })
            .AsNoTracking().AsEnumerable().Select(c => (c.ProductId, c.Edge, c.SetCode)).ToList();

    /// <summary>The learned corrections (a scan's hash → the card it really was), as the image-hash phases use them.</summary>
    protected IReadOnlyList<(ulong ScanHash, string CorrectCardId)> CorrectionIndex
    {
        get { EnsureCorrectionsCache(); return _correctionsCache!; }
    }

    /// <summary>How many bits closer a learned correction's scan hash counts than its raw distance — a scan
    /// like one the user corrected before is trusted over the catalog art.</summary>
    protected const int CorrectionBonusBits = CorrectionTrustBonus;

    /// <summary>A catalog row by id on the shared read context.</summary>
    protected TcgCsvCard? CardById(int id) => LookupById(id);

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_hashCache), nameof(_hashSetLookup))]
    private void EnsureHashCache()
    {
        if (_hashCache is not null && _hashSetLookup is not null) return;
        var entries = _readContext.Cards.Where(c => c.ImageHash != null)
            .Select(c => new { c.ProductId, Hash = c.ImageHash!.Value, c.SetCode })
            .AsNoTracking().AsEnumerable().ToList();
        var hashes = entries.Select(c => (c.ProductId, c.Hash)).ToList();
        var sets = entries.ToDictionary(c => c.ProductId, c => c.SetCode);
        // A printing's other face (a leader's unit side) matches as that printing too.
        if (HasBackImages)
            foreach (var back in _readContext.Cards.Where(c => c.BackImageHash != null)
                         .Select(c => new { c.ProductId, Hash = c.BackImageHash!.Value, c.SetCode })
                         .AsNoTracking().AsEnumerable())
            {
                hashes.Add((back.ProductId, back.Hash));
                sets.TryAdd(back.ProductId, back.SetCode);
            }
        _hashSetLookup = sets;
        _hashCache = hashes;
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_correctionsCache))]
    private void EnsureCorrectionsCache()
    {
        if (_correctionsCache is not null) return;
        using var ctx = _dbContextFactory.CreateDbContext();
        _correctionsCache = ctx.HashCorrections.AsNoTracking()
            .Select(h => new { h.ScanHash, h.CorrectCardId }).AsEnumerable()
            .Select(h => (h.ScanHash, h.CorrectCardId)).ToList();
    }

    public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null,
        IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
    {
        LastMatchDiagnostics = new MatchDiagnostics { SetFilterActive = setFilter is not null };

        // Phase 0 (by name): a game that prints no number is named by its title; the image picks the printing.
        if (ocrResult is { NameReads.Count: > 0 }
            && MatchByName(ocrResult, imageHash, setFilter, maxDistance, scanEdgeHash) is { } byName)
            return byName;

        // Phase 0: OCR collector-number lookup. Number is ground truth from extendedData.
        if (ocrResult?.CollectorNumber is not null && ocrResult.CollectorNumberConfidence >= 0.5)
        {
            if (UseFuzzyOcrMatch)
            {
                var fuzzy = FuzzyOcrMatch(ocrResult.CollectorNumber, imageHash, setFilter, maxDistance);
                if (fuzzy is not null) return fuzzy;
                // No confident fuzzy resolution — fall through to hash matching below.
            }
            else if (FindOcrNumberCandidates(ocrResult) is { } custom)
            {
                var candidates = custom;
                if (setFilter is not null) candidates = candidates.Where(c => setFilter.Contains(c.SetCode)).ToList();
                if (candidates.Count > 0) candidates = NarrowOcrCandidates(candidates, ocrResult, imageHash, maxDistance);
                if (candidates.Count > 0)
                {
                    var hashed = candidates.Where(c => c.ImageHash != null).ToList();
                    var best = candidates.Count > 1 && hashed.Count > 0
                        ? hashed.OrderBy(c => PerceptualHashService.HammingDistance(imageHash, c.ImageHash!.Value)).First()
                        : candidates[0];
                    LastMatchDiagnostics.DecisionPhase = "OcrCollectorNumber";
                    return ToMatch(best, 100);
                }
            }
            else
            {
                var num = NormalizeNumber(ocrResult.CollectorNumber);
                IQueryable<TcgCsvCard> query = _readContext.Cards.AsNoTracking();
                if (SplitReprintNumbers)
                {
                    // Some catalog Numbers join several printings of a card with '/' (FFTCG reprints,
                    // e.g. "Re-103C/11-072R"). A scan prints just one of them, so match the token
                    // against any '/'-delimited part. The boundary LIKEs (start/end/middle) avoid the
                    // substring false-match a bare Contains would cause (e.g. "11-072R" in "111-072R").
                    // SQLite LIKE is case-insensitive for ASCII, so no upper() needed on the column.
                    query = query.Where(c => c.CollectorNumber.ToUpper() == num
                        || EF.Functions.Like(c.CollectorNumber, num + "/%")
                        || EF.Functions.Like(c.CollectorNumber, "%/" + num)
                        || EF.Functions.Like(c.CollectorNumber, "%/" + num + "/%"));
                }
                else
                {
                    query = query.Where(c => c.CollectorNumber.ToUpper() == num);
                }
                var candidates = query.ToList();
                if (setFilter is not null) candidates = candidates.Where(c => setFilter.Contains(c.SetCode)).ToList();
                if (candidates.Count > 0) candidates = NarrowOcrCandidates(candidates, ocrResult, imageHash, maxDistance);

                if (candidates.Count == 1)
                {
                    LastMatchDiagnostics.DecisionPhase = "OcrCollectorNumber";
                    return ToMatch(candidates[0], 100);
                }
                if (candidates.Count > 1)
                {
                    var hashed = candidates.Where(c => c.ImageHash != null).ToList();
                    var best = hashed.Count > 0
                        ? hashed.OrderBy(c => PerceptualHashService.HammingDistance(imageHash, c.ImageHash!.Value)).First()
                        : candidates[0];
                    LastMatchDiagnostics.DecisionPhase = "OcrCollectorNumber";
                    return ToMatch(best, 100);
                }
            }
        }

        // Foil path: color-robust edge hash.
        if (scanEdgeHash is ulong scanEdge)
        {
            int bestEdgeId = -1; int bestEdgeDist = int.MaxValue;
            foreach (var (id, edge, setCode) in EdgeHashIndex)
            {
                if (setFilter is not null && !setFilter.Contains(setCode)) continue;
                var dist = PerceptualHashService.HammingDistance(scanEdge, edge);
                if (dist < bestEdgeDist) { bestEdgeDist = dist; bestEdgeId = id; }
            }
            if (bestEdgeId >= 0 && bestEdgeDist <= maxDistance)
            {
                LastMatchDiagnostics.DecisionPhase = "EdgeHashFoil";
                LastMatchDiagnostics.PHashDistance = bestEdgeDist;
                var conf = Math.Max(0, 1.0 - (double)bestEdgeDist / maxDistance) * 100;
                var card = LookupById(bestEdgeId);
                return card is null ? null : ToMatch(card, conf);
            }
            LastMatchDiagnostics.DecisionPhase = "NoMatch";
            return null;
        }

        EnsureHashCache();
        EnsureCorrectionsCache();

        // Phase 1: exact correction.
        var exact = _correctionsCache.FirstOrDefault(c => c.ScanHash == imageHash);
        if (exact.CorrectCardId is not null && int.TryParse(exact.CorrectCardId, out var exactId))
        {
            var corrected = LookupById(exactId);
            if (corrected is not null && (setFilter is null || setFilter.Contains(corrected.SetCode)))
            {
                LastMatchDiagnostics.DecisionPhase = "ExactCorrection";
                return ToMatch(corrected, 100);
            }
        }

        if (_hashCache.Count == 0) { LastMatchDiagnostics.DecisionPhase = "NoMatch"; return null; }

        // Phase 2: nearest pHash + fuzzy corrections.
        int bestId = -1; int bestDist = int.MaxValue;
        foreach (var (id, hash) in _hashCache)
        {
            if (setFilter is not null && !setFilter.Contains(_hashSetLookup![id])) continue;
            var dist = PerceptualHashService.HammingDistance(imageHash, hash);
            if (dist < bestDist) { bestDist = dist; bestId = id; }
        }

        int? bestCorrId = null; int bestCorrAdjusted = int.MaxValue;
        foreach (var (scanHash, correctCardId) in _correctionsCache)
        {
            if (!int.TryParse(correctCardId, out var cid)) continue;
            if (setFilter is not null)
            {
                var corrSet = _hashSetLookup!.GetValueOrDefault(cid);
                if (corrSet is null || !setFilter.Contains(corrSet)) continue;
            }
            var dist = PerceptualHashService.HammingDistance(imageHash, scanHash);
            if (dist <= maxDistance)
            {
                var adjusted = Math.Max(0, dist - CorrectionTrustBonus);
                if (adjusted < bestCorrAdjusted) { bestCorrAdjusted = adjusted; bestCorrId = cid; }
            }
        }

        if (bestCorrId is int corrId && bestCorrAdjusted <= bestDist)
        {
            var conf = Math.Max(0, 1.0 - (double)bestCorrAdjusted / maxDistance) * 100;
            var corrected = LookupById(corrId);
            if (corrected is not null)
            {
                LastMatchDiagnostics.DecisionPhase = "PHashConfident";
                LastMatchDiagnostics.PHashDistance = bestCorrAdjusted;
                return ToMatch(corrected, conf);
            }
        }

        if (bestDist > maxDistance) { LastMatchDiagnostics.DecisionPhase = "NoMatch"; return null; }

        var bestCard = bestId >= 0 ? LookupById(bestId) : null;
        if (bestCard is null) { LastMatchDiagnostics.DecisionPhase = "NoMatch"; return null; }
        LastMatchDiagnostics.DecisionPhase = "PHashConfident";
        LastMatchDiagnostics.PHashDistance = bestDist;
        var confidence = Math.Max(0, 1.0 - (double)bestDist / maxDistance) * 100;
        return ToMatch(bestCard, confidence);
    }

    public IReadOnlyList<SetInfo> GetAvailableSets()
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking()
            .Select(c => new { c.SetCode, c.SetName }).Distinct()
            .AsEnumerable()
            .Select(s => new SetInfo(s.SetCode, s.SetName)).InNaturalOrder();
    }

    public Task<List<SetCompletionSummary>> GetSetCompletionAsync(IEnumerable<CollectionCard> ownedCards, IProgress<string>? progress = null)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        // Without printed numbers every printing is its own checklist entry (ChecklistByPrinting).
        var byPrinting = ChecklistByPrinting;
        var setTotals = ctx.Cards.AsNoTracking()
            .Select(c => new { c.SetCode, c.SetName, c.CollectorNumber, c.ProductId })
            .AsEnumerable()
            .Select(c => new { c.SetCode, c.SetName, Key = byPrinting ? c.ProductId.ToString() : c.CollectorNumber })
            .Distinct()
            .GroupBy(c => new { c.SetCode, c.SetName })
            .Select(g => new { g.Key.SetCode, g.Key.SetName, Total = g.Count() })
            .ToDictionary(s => s.SetCode, s => (s.SetName, s.Total));

        var ownedPerSet = ownedCards.GroupBy(c => c.SetCode)
            .ToDictionary(g => g.Key, g => (
                Distinct: g.Select(c => ChecklistByPrinting ? c.GameCardId : c.Number).Distinct().Count(),
                Physical: g.Count()));

        var results = new List<SetCompletionSummary>();
        foreach (var (setCode, (setName, total)) in setTotals)
        {
            ownedPerSet.TryGetValue(setCode, out var owned);
            results.Add(new SetCompletionSummary
            {
                SetCode = setCode,
                SetName = setName,
                OwnedCount = owned.Distinct,
                OwnedPhysicalCount = owned.Physical,
                TotalCount = total,
                Game = Game,
            });
        }
        return Task.FromResult(results);
    }

    public List<MissingCard> GetMissingCards(string setCode, IEnumerable<string> ownedCollectorNumbers)
    {
        var ownedSet = ownedCollectorNumbers.ToHashSet();
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking()
            .Where(c => c.SetCode == setCode).AsEnumerable()
            .Where(c => !ownedSet.Contains(c.CollectorNumber))
            .GroupBy(c => ChecklistByPrinting ? c.ProductId.ToString() : c.CollectorNumber)
            .Select(g => g.First())
            .Select(c => new MissingCard
            {
                Name = c.Name,
                CollectorNumber = c.CollectorNumber,
                SetCode = c.SetCode,
                Rarity = c.Rarity,
                ImageUri = c.ImageUrl,
                TypeLine = c.CardType,
            })
            .OrderBy(m => m.CollectorNumber).ToList();
    }

    public List<SetCatalogCard> GetSetCards(string setCode)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        var rows = ctx.Cards.AsNoTracking()
            .Where(c => c.SetCode == setCode).AsEnumerable()
            .GroupBy(c => ChecklistByPrinting ? c.ProductId.ToString() : c.CollectorNumber)
            .Select(g => g.First());
        // Number-less printings are listed by name (the checklist's number order then keeps it: every number is blank).
        if (ChecklistByPrinting) rows = rows.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase);
        return rows
            .Select(c => new SetCatalogCard
            {
                GameCardId = c.ProductId.ToString(),
                Name = c.Name,
                CollectorNumber = c.CollectorNumber,
                SetCode = c.SetCode,
                SetName = c.SetName,
                Rarity = c.Rarity,
                ImageUri = c.ImageUrl,
                LocalImagePath = c.LocalImagePath,
                NormalPrice = c.MarketPrice,
                FoilPrice = c.FoilMarketPrice,
                HasFoil = c.FoilMarketPrice.HasValue,
            })
            .OrderBy(c => c.CollectorNumber, CollectorNumberComparer.Instance)
            .ToList();
    }

    public List<CardMatch> SearchCards(string query, int maxResults = 20)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];

        var schema = SearchSchema;
        var node = ScryfallQueryParser.ParseFilter(query, schema);
        if (node is null) return [];

        // Per-call context: DbContext is not thread-safe; the shared _readContext throws under
        // concurrent searches (fast typing fans out overlapping /api/scan/search requests).
        using var ctx = _dbContextFactory.CreateDbContext();
        IQueryable<TcgCsvCard> cards = ctx.Cards.AsNoTracking();

        // Core-only queries (name/set/cn/type/rarity) translate fully to SQL. Queries that touch a
        // game-specific field must fall back to an in-memory pass over the blob — pre-filtered by the
        // top-level AND core conjuncts (a safe subset), then the full tree evaluated as the authority.
        if (!ReferencesGameSpecificField(node, schema))
        {
            var full = CatalogSearchExpressionBuilder.Build(node, schema, CoreFieldMap);
            if (full is not null) cards = cards.Where(full);
            return cards.OrderBy(c => c.Name).Take(maxResults).AsEnumerable().Select(c => ToMatch(c)).ToList();
        }

        var preFilter = CatalogSearchExpressionBuilder.Build(CorePreFilter(node), schema, CoreFieldMap);
        if (preFilter is not null) cards = cards.Where(preFilter);

        // Loaded before the rows stream: a second query can't run while their reader is open.
        var listEntries = ListEntriesFor(node, schema);
        return cards.AsEnumerable()
            .Where(c => MatchesInMemory(c, node, schema, listEntries))
            .OrderBy(c => c.Name)
            .Take(maxResults)
            .Select(c => ToMatch(c))
            .ToList();
    }

    // Core-column field map for the SQL pre-filter (game-specific fields are absent, so a query that
    // references them contributes nothing here and falls to the in-memory pass). Per instance: rarity
    // orders by this game's ladder.
    private CatalogFieldMap<TcgCsvCard>? _coreFieldMap;
    private CatalogFieldMap<TcgCsvCard> CoreFieldMap => _coreFieldMap ??= BuildCoreFieldMap(Game);

    /// <summary>Fields that describe an owned copy, not a printing: no meaning in the catalog, so they match
    /// every card (as <see cref="MatchesInMemory"/> treats them).</summary>
    private static readonly string[] OwnershipFields = ["is", "foil", "tag", "condition", "location", "site", "lane", "price", "date", "grader", "grade", "cert"];

    private static CatalogFieldMap<TcgCsvCard> BuildCoreFieldMap(CardGame game)
    {
        var map = new CatalogFieldMap<TcgCsvCard>
        {
            NamePredicate = (p, op, v) => CatalogSearchExpressionBuilder.StringPredicate(p, nameof(TcgCsvCard.Name), op, v),
        };
        map.Field("name", (p, op, v) => CatalogSearchExpressionBuilder.StringPredicate(p, nameof(TcgCsvCard.Name), op, v))
            .Field("set", (p, op, v) => System.Linq.Expressions.Expression.OrElse(
                CatalogSearchExpressionBuilder.StringPredicate(p, nameof(TcgCsvCard.SetCode), op, v),
                CatalogSearchExpressionBuilder.StringPredicate(p, nameof(TcgCsvCard.SetName), op, v)))
            .Field("cn", (p, op, v) => CatalogSearchExpressionBuilder.StringPredicate(p, nameof(TcgCsvCard.CollectorNumber), op, v))
            .Field("type", (p, op, v) => CatalogSearchExpressionBuilder.StringPredicate(p, nameof(TcgCsvCard.CardType), op, v))
            .Field("rarity", (p, op, v) => CatalogSearchExpressionBuilder.RarityPredicate(p, nameof(TcgCsvCard.Rarity), game, op, v))
            .Field("lang", (p, op, v) => CatalogSearchExpressionBuilder.StringPredicate(p, nameof(TcgCsvCard.Lang), op,
                CardLanguages.Normalize(v) ?? v));
        foreach (var field in OwnershipFields)
            map.Field(field, (_, _, _) => System.Linq.Expressions.Expression.Constant(true));
        return map;
    }

    /// <summary>The subset of <paramref name="node"/> safe to push to SQL: top-level, non-negated,
    /// core-column conjuncts. Returns null when nothing is safely pushable (e.g. an OR at the top).</summary>
    private FilterNode? CorePreFilter(FilterNode node)
    {
        var conjuncts = new List<FilterNode>();
        void Collect(FilterNode n)
        {
            switch (n)
            {
                case FieldFilter f when !f.Negated && !SearchSchema.IsGameSpecific(f.Field)
                        && f.Field is "name" or "set" or "cn" or "type" or "rarity" or "lang":
                    conjuncts.Add(f);
                    break;
                case AndFilter a:
                    foreach (var c in a.Children) Collect(c);
                    break;
            }
        }
        Collect(node);
        return conjuncts.Count switch { 0 => null, 1 => conjuncts[0], _ => new AndFilter(conjuncts) };
    }

    private static bool ReferencesGameSpecificField(FilterNode node, SearchSchema schema) => node switch
    {
        FieldFilter f => schema.IsGameSpecific(f.Field),
        AndFilter a => a.Children.Any(c => ReferencesGameSpecificField(c, schema)),
        OrFilter o => o.Children.Any(c => ReferencesGameSpecificField(c, schema)),
        NotFilter n => ReferencesGameSpecificField(n.Inner, schema),
        _ => false,
    };

    private bool MatchesInMemory(TcgCsvCard c, FilterNode node, SearchSchema schema,
        IReadOnlyDictionary<string, IReadOnlySet<string>> listEntries)
    {
        Dictionary<string, string>? blob = null;
        Dictionary<string, string> Blob() => blob ??= ExtendedDataParser.ParseToLookup(c.ExtendedDataJson);
        return Eval(node);

        bool Eval(FilterNode n) => n switch
        {
            AndFilter a => a.Children.All(Eval),
            OrFilter o => o.Children.Any(Eval),
            NotFilter not => !Eval(not.Inner),
            FieldFilter f => EvalField(f),
            _ => true,
        };

        bool EvalField(FieldFilter f)
        {
            var value = schema.ResolveValue(f.Field, f.Value);
            bool result;
            if (schema.IsGameSpecific(f.Field) && schema.Find(f.Field) is { } def)
            {
                result = Blob().TryGetValue(def.SourceKey ?? f.Field, out var v) && GameFieldMatches(def, listEntries.GetValueOrDefault(def.Canonical), v, f.Op, value);
            }
            else
            {
                // Mirrors CoreFieldMap (the SQL form of the same query), field for field.
                result = f.Field switch
                {
                    "name" => FieldOperatorEvaluator.Matches(c.Name, f.Op, value),
                    "set" => FieldOperatorEvaluator.Matches(c.SetCode, f.Op, value) || FieldOperatorEvaluator.Matches(c.SetName, f.Op, value),
                    "cn" => FieldOperatorEvaluator.Matches(c.CollectorNumber, f.Op, value),
                    "type" => FieldOperatorEvaluator.Matches(c.CardType, f.Op, value),
                    "rarity" => RarityScale.Matches(Game, c.Rarity, f.Op, value),
                    "lang" => FieldOperatorEvaluator.Matches(c.Lang, f.Op, CardLanguages.Normalize(value) ?? value),
                    // Ownership-only fields (is/foil/tag/location/price/date) have no catalog meaning.
                    _ when OwnershipFields.Contains(f.Field) => true,
                    _ => FieldOperatorEvaluator.Matches(c.Name, f.Op, value),
                };
            }
            return f.Negated ? !result : result;
        }
    }

    /// <summary>One game-specific field against a card's extendedData value (<paramref name="value"/> already
    /// alias-resolved): multi-value fields by entry (<paramref name="entries"/> = <see cref="ListEntries"/>),
    /// number fields numerically, the rest as text.</summary>
    private static bool GameFieldMatches(SearchFieldDefinition def, IReadOnlySet<string>? entries, string? cardValue,
        ComparisonOp op, string value) =>
        def.ListSeparator is { } separator
            ? FieldOperatorEvaluator.MatchesList(cardValue, separator, op, value, entries ?? new HashSet<string>())
            : FieldOperatorEvaluator.Matches(cardValue, op, value, numeric: def.EffectiveValueKind == SearchValueKind.Number);

    /// <summary><see cref="ListEntries"/> of every multi-value field <paramref name="node"/> uses, by canonical name.</summary>
    private Dictionary<string, IReadOnlySet<string>> ListEntriesFor(FilterNode node, SearchSchema schema)
    {
        var result = new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase);
        void Visit(FilterNode n)
        {
            switch (n)
            {
                case FieldFilter f when schema.IsGameSpecific(f.Field)
                        && schema.Find(f.Field) is { ListSeparator: { } separator } def && !result.ContainsKey(def.Canonical):
                    result[def.Canonical] = ListEntries(def, separator);
                    break;
                case AndFilter a: foreach (var c in a.Children) Visit(c); break;
                case OrFilter o: foreach (var c in o.Children) Visit(c); break;
                case NotFilter x: Visit(x.Inner); break;
            }
        }
        Visit(node);
        return result;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime At, IReadOnlySet<string> Entries)> _listEntries =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every entry a multi-value field holds across the catalog (e.g. FFTCG's elements), so <c>:</c> can
    /// tell a whole entry ("Light") from part of one ("Lightning"). The field's value shorthands count too.
    /// Cached for half an hour, like the query builder's suggestions (the catalog changes only on a refresh).</summary>
    private IReadOnlySet<string> ListEntries(SearchFieldDefinition def, char separator)
    {
        var key = def.SourceKey ?? def.Canonical;
        if (_listEntries.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < TimeSpan.FromMinutes(30))
            return hit.Entries;

        using var ctx = _dbContextFactory.CreateDbContext();
        var entries = ctx.Cards.AsNoTracking()
            .Select(c => c.ExtendedDataJson)
            .AsEnumerable()
            .Select(json => ExtendedDataParser.ParseToLookup(json).GetValueOrDefault(key))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .SelectMany(v => FieldOperatorEvaluator.SplitEntries(v!, separator))
            .Concat(def.ValueAliases.Values)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _listEntries[key] = (DateTime.UtcNow, entries);
        return entries;
    }

    private readonly SearchValueCache _searchValues = new();

    /// <summary>The values a game-specific field takes across the catalog's extendedData (query-builder suggestions).</summary>
    public IReadOnlyList<string> SearchFieldValues(string canonicalField)
    {
        var def = SearchSchema.Find(canonicalField);
        if (!CatalogFieldValues.Suggestable(def)) return [];
        var key = def!.SourceKey ?? def.Canonical;
        return _searchValues.Get(key, () =>
        {
            using var ctx = _dbContextFactory.CreateDbContext();
            return CatalogFieldValues.Distinct(ctx.Cards.AsNoTracking()
                .Select(c => c.ExtendedDataJson)
                .AsEnumerable()
                .Select(json => ExtendedDataParser.ParseToLookup(json).GetValueOrDefault(key)));
        });
    }

    public IReadOnlySet<string>? ResolveFieldCardIds(string field, ComparisonOp op, string value)
    {
        if (!SearchSchema.IsGameSpecific(field) || SearchSchema.Find(field) is not { } def) return null;
        var resolved = SearchSchema.ResolveValue(field, value);
        var key = def.SourceKey ?? field;
        var entries = def.ListSeparator is { } separator ? ListEntries(def, separator) : null; // before the rows stream

        var ids = new HashSet<string>();
        using var ctx = _dbContextFactory.CreateDbContext();
        // Project only the id + blob (avoids loading images/hashes); parse each in memory.
        foreach (var row in ctx.Cards.AsNoTracking()
                     .Select(c => new { c.ProductId, c.ExtendedDataJson }))
        {
            var dict = ExtendedDataParser.ParseToLookup(row.ExtendedDataJson);
            if (dict.TryGetValue(key, out var v) && GameFieldMatches(def, entries, v, op, resolved))
                ids.Add(row.ProductId.ToString());
        }
        return ids;
    }

    public List<CardMatch> GetPrintings(string cardName)
    {
        if (string.IsNullOrWhiteSpace(cardName)) return [];
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking()
            .Where(c => c.Name == cardName)
            .OrderBy(c => c.SetName).ThenBy(c => c.CollectorNumber)
            .AsEnumerable().Select(c => ToMatch(c)).ToList();
    }

    public decimal? GetCurrentPrice(string gameCardId, bool isFoil)
    {
        if (!int.TryParse(gameCardId, out var id)) return null;
        using var ctx = _dbContextFactory.CreateDbContext();
        var row = ctx.Cards.AsNoTracking().Where(c => c.ProductId == id)
            .Select(c => new { c.MarketPrice, c.FoilMarketPrice }).FirstOrDefault();
        if (row is null) return null;
        return isFoil ? row.FoilMarketPrice ?? row.MarketPrice : row.MarketPrice ?? row.FoilMarketPrice;
    }

    public Dictionary<string, decimal> GetCurrentPrices(IEnumerable<string> gameCardIds, bool isFoil)
    {
        var ids = gameCardIds.Select(s => int.TryParse(s, out var i) ? i : (int?)null).OfType<int>().Distinct().ToList();
        if (ids.Count == 0) return [];
        var result = new Dictionary<string, decimal>(ids.Count);
        using var ctx = _dbContextFactory.CreateDbContext();
        foreach (var chunk in ids.Chunk(500))
        {
            var rows = ctx.Cards.AsNoTracking().Where(c => chunk.Contains(c.ProductId))
                .Select(c => new { c.ProductId, c.MarketPrice, c.FoilMarketPrice }).ToList();
            foreach (var row in rows)
            {
                var price = isFoil ? row.FoilMarketPrice ?? row.MarketPrice : row.MarketPrice ?? row.FoilMarketPrice;
                if (price.HasValue) result[row.ProductId.ToString()] = price.Value;
            }
        }
        return result;
    }

    public Dictionary<string, decimal> GetLowPrices(IEnumerable<string> gameCardIds, bool isFoil)
    {
        var ids = gameCardIds.Select(s => int.TryParse(s, out var i) ? i : (int?)null).OfType<int>().Distinct().ToList();
        if (ids.Count == 0) return [];
        var result = new Dictionary<string, decimal>(ids.Count);
        using var ctx = _dbContextFactory.CreateDbContext();
        foreach (var chunk in ids.Chunk(500))
        {
            var rows = ctx.Cards.AsNoTracking().Where(c => chunk.Contains(c.ProductId))
                .Select(c => new { c.ProductId, c.LowPrice, c.FoilLowPrice }).ToList();
            foreach (var row in rows)
            {
                var price = isFoil ? row.FoilLowPrice ?? row.LowPrice : row.LowPrice ?? row.FoilLowPrice;
                if (price.HasValue) result[row.ProductId.ToString()] = price.Value;
            }
        }
        return result;
    }

    public void RecordCorrection(ulong scanHash, string correctCardId, ulong? artScanHash = null)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        // Provider-agnostic upsert — the old INSERT OR REPLACE was SQLite-only and threw on the web
        // app's SQL Server catalogs, which is why corrections stopped persisting once matching moved
        // server-side.
        HashCorrectionUpsert.Upsert(ctx, scanHash, correctCardId, artScanHash);
        _correctionsCache = null;
    }

    public object? FindCardById(string gameCardId)
    {
        if (!int.TryParse(gameCardId, out var id)) return null;
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking().FirstOrDefault(c => c.ProductId == id);
    }

    internal CardMatch ToMatch(TcgCsvCard c, double? confidence = null) => new()
    {
        Name = c.Name,
        SetCode = c.SetCode,
        SetName = c.SetName,
        CollectorNumber = c.CollectorNumber,
        Rarity = c.Rarity,
        ImageUri = c.ImageUrl,
        GameSpecificId = c.ProductId.ToString(),
        Language = c.Lang,
        LocalImagePath = ResolveLocalArtPath(c.LocalImagePath),
        Confidence = confidence,
        Source = c
    };
}
