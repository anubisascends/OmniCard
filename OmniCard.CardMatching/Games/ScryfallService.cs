using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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

public sealed class ScryfallService : IScryfallService, ICardGameService, ILowPriceSource, IGameFieldResolver, IDisposable, ICatalogLanguageAware, IListReprintResolver
{
    // MTG exposes the full Scryfall vocabulary (see MtgSearchSchema). The catalog search
    // (SearchCards) understands every field; owned-collection search resolves the catalog-only fields
    // (everything not stored on the owned Product) to card ids via ResolveFieldCardIds below.
    public SearchSchema SearchSchema => MtgSearchSchema.Public;

    // Every catalog-only field, plus the catalog's is: flags (is:commander, is:reprint, …). lang is
    // excluded: on owned cards it means the copy's language, which the collection query handles itself.
    private static readonly HashSet<string> CollectionResolvableFields = MtgSearchSchema.GameFields
        .Select(f => f.Canonical).Where(f => f != "lang").Append(MtgSearchSchema.IdentityField.Canonical).Append("is")
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public IReadOnlySet<string>? ResolveFieldCardIds(string field, ComparisonOp op, string value)
    {
        if (!CollectionResolvableFields.Contains(field))
            return null;

        // Whole-catalog form: narrow in SQL where the sound prefilter can, then decide exactly in memory.
        // Collection search uses the candidate-restricted overload instead (far cheaper for fields the
        // prefilter can't narrow, which would otherwise stream the entire catalog).
        var node = new FieldFilter(field, op, value, Negated: false);
        var prefilter = ScryfallCardFilter.BuildSqlPrefilter(node);
        using var ctx = _dbContextFactory.CreateDbContext();
        IQueryable<Card> cards = ctx.Cards.AsNoTracking();
        if (prefilter is not null) cards = cards.Where(prefilter);
        return cards.AsEnumerable()
            .Where(c => ScryfallCardFilter.Matches(c, node))
            .Select(c => c.Id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlySet<string>? ResolveFieldCardIds(string field, ComparisonOp op, string value, IReadOnlyCollection<string> candidateIds)
    {
        if (!CollectionResolvableFields.Contains(field))
            return null;

        // Keep the caller's spelling of each id so the returned set matches the owned GameCardIds verbatim.
        var byGuid = new Dictionary<Guid, List<string>>();
        foreach (var id in candidateIds)
            if (Guid.TryParse(id, out var g))
                (byGuid.TryGetValue(g, out var list) ? list : byGuid[g] = []).Add(id);

        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (byGuid.Count == 0) return result;

        var node = new FieldFilter(field, op, value, Negated: false);
        using var ctx = _dbContextFactory.CreateDbContext();
        foreach (var chunk in byGuid.Keys.Chunk(2000))
        {
            foreach (var card in ctx.Cards.AsNoTracking().Where(c => chunk.Contains(c.Id)).AsEnumerable())
                if (ScryfallCardFilter.Matches(card, node))
                    result.UnionWith(byGuid[card.Id]);
        }
        return result;
    }

    private static readonly JsonSerializerOptions ScryfallJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IDbContextFactory<ScryfallDbContext> _dbContextFactory;
    private readonly IPerceptualHashService _hashService;
    private readonly SetSymbolCache _symbolCache;
    private readonly ILogger<ScryfallService> _logger;
    // Languages from the legacy "Scryfall:Languages" config (default ["en"]); unioned with the saved
    // Settings ▸ Catalog data selection (CatalogLanguages), so either source can add a language.
    private readonly HashSet<string> _configLanguages;
    private IReadOnlyCollection<string> _catalogLanguages = [CardLanguages.English];
    private readonly string _dataDirectory;
    private ScryfallDbContext _readContext;

    public ScryfallService(IHttpClientFactory httpClientFactory, IDbContextFactory<ScryfallDbContext> dbContextFactory, IPerceptualHashService hashService, SetSymbolCache symbolCache, IOptions<ScryfallSettings> scryfallSettings, ILogger<ScryfallService> logger, IDataPathService dataPathService)
    {
        _httpClientFactory = httpClientFactory;
        _dbContextFactory = dbContextFactory;
        _hashService = hashService;
        _symbolCache = symbolCache;
        _logger = logger;
        _dataDirectory = dataPathService.DataDirectory;
        _configLanguages = scryfallSettings.Value.Languages.Select(l => l.ToLowerInvariant()).ToHashSet();

        _logger.LogInformation("Initializing Scryfall service");
        _readContext = _dbContextFactory.CreateDbContext();
        var dbPath = _readContext.Database.GetConnectionString();
        // SQLite (desktop): create the file's directory, EnsureCreated, and run the hand-rolled
        // ALTER-TABLE migrations. On SQL Server (web) the schema is owned by EF migrations applied at
        // startup, so none of the file-path/SQLite bootstrapping applies.
        if (_readContext.Database.IsSqlite())
        {
            if (dbPath is not null)
            {
                var dataSource = OmniCard.Data.SqliteParity.DataSourceOf(dbPath);
                var dir = Path.GetDirectoryName(dataSource);
                if (dir is not null && dir.Length > 0)
                    Directory.CreateDirectory(dir);
                _readContext.Database.EnsureCreated();
                ScryfallDbContext.RunScryfallMigrations(dataSource);
            }
        }
        _logger.LogInformation("Scryfall database ready at {DbPath}", dbPath);
    }

    public CardGame Game => CardGame.Mtg;

    // === ICatalogLanguageAware ===

    public IReadOnlyList<string> DownloadableLanguages => CardLanguages.DownloadableFor(CardGame.Mtg);

    public IReadOnlyCollection<string> CatalogLanguages
    {
        get => _catalogLanguages;
        set => _catalogLanguages = CardLanguages.SanitizeCatalogSelection(CardGame.Mtg, value);
    }

    private IReadOnlyCollection<string> _discoveredLanguages = [];

    /// <summary>Languages the last bulk/price run found on Scryfall that <see cref="CardLanguages"/>
    /// doesn't list yet (see <see cref="FindUnlistedLanguagesAsync"/>).</summary>
    public IReadOnlyCollection<string> DiscoveredLanguages => _discoveredLanguages;

    /// <summary>The languages a bulk download keeps: the saved selection plus any configured ones.</summary>
    private HashSet<string> EffectiveLanguages()
    {
        var langs = new HashSet<string>(_configLanguages, StringComparer.OrdinalIgnoreCase);
        langs.UnionWith(_catalogLanguages);
        langs.Add(CardLanguages.English);
        return langs;
    }

    public string? GetCardLanguage(string gameCardId)
    {
        if (!Guid.TryParse(gameCardId, out var id)) return null;
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking().Where(c => c.Id == id).Select(c => c.Lang).FirstOrDefault();
    }

    public IReadOnlyDictionary<string, string> GetCardLanguages(IEnumerable<string> gameCardIds)
    {
        var ids = gameCardIds.Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<string, string>();
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking().Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, c.Lang }).AsEnumerable()
            .ToDictionary(c => c.Id.ToString(), c => c.Lang);
    }

    /// <summary>The (set, collector number) printing in <paramref name="language"/>. Scryfall gives every
    /// language its own card object sharing the English set + number. A non-English row whose scan is a
    /// placeholder/missing borrows the English art so the collection doesn't show a blank.</summary>
    public CardMatch? FindLanguageVariant(string gameCardId, string language)
    {
        if (!Guid.TryParse(gameCardId, out var id)) return null;
        using var ctx = _dbContextFactory.CreateDbContext();
        var source = ctx.Cards.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.SetCode, c.CollectorNumber }).FirstOrDefault();
        if (source is null) return null;

        var siblings = ctx.Cards.AsNoTracking()
            .Where(c => c.SetCode == source.SetCode && c.CollectorNumber == source.CollectorNumber
                        && (c.Lang == language || c.Lang == CardLanguages.English))
            .ToList();
        var variant = siblings.FirstOrDefault(c => c.Lang == language);
        if (variant is null) return null;

        var imageUri = variant.ImageUris?.Normal ?? variant.ImageUris?.Small;
        if (HasNoRealImage(variant))
        {
            var english = siblings.FirstOrDefault(c => c.Lang == CardLanguages.English);
            imageUri = english?.ImageUris?.Normal ?? english?.ImageUris?.Small ?? imageUri;
        }
        return new CardMatch
        {
            Name = variant.Name,
            SetCode = variant.SetCode,
            SetName = variant.SetName,
            CollectorNumber = variant.CollectorNumber,
            Rarity = variant.Rarity,
            ImageUri = imageUri,
            GameSpecificId = variant.Id.ToString(),
            Language = variant.Lang,
            LocalImagePath = variant.LocalImagePath,
            Source = variant,
        };
    }

    // Scryfall marks non-English cards it has no scan of as "placeholder"/"missing" — their image_uris
    // are a generic stand-in, useless for display or hashing.
    private static bool HasNoRealImage(Card c) => c.ImageStatus is "placeholder" or "missing";

    public IQueryable<Card> Cards => _readContext.Cards.AsNoTracking();

    private MatchDiagnostics? _lastMatchDiagnostics;
    public MatchDiagnostics? LastMatchDiagnostics => _lastMatchDiagnostics;

    private List<(Guid Id, ulong Hash)>? _hashCache;
    private List<(Guid Id, ulong ArtHash)>? _artHashCache;
    private Dictionary<Guid, string>? _hashSetLookup;
    private Dictionary<Guid, int>? _hashCollectorNumberLookup;
    private HashSet<string>? _knownSetCodes;

    // Sets that should be deprioritized in matching — reprints/promos that share art with canonical sets
    private static readonly HashSet<string> DeprioritizedSets = new(StringComparer.OrdinalIgnoreCase)
    {
        "plst",  // The List
        "plist", // The List (alternate code)
        "ainr",  // Innistrad Remastered Art Series
        "sis",   // Shadows of the Past Art Series
        "afc",   // Forgotten Realms Art Series
        "amh1",  // Modern Horizons Art Series
        "amh2",  // Modern Horizons 2 Art Series
        "amh3",  // Modern Horizons 3 Art Series
        "aone",  // One Piece Art Series
        "prm",   // Magic Online Promos
        "sld",   // Secret Lair Drop
    };
    private List<(ulong ScanHash, string CorrectCardId, ulong? ArtScanHash, string? CardName, string? SetCode)>? _correctionsCache;
    private Dictionary<string, ulong>? _symbolHashCache;
    private const int CorrectionTrustBonus = 5;

    /// <summary>Art crop regions for MTG cards (percentage of card dimensions).</summary>
    internal static readonly (double X, double Y, double W, double H)[] ArtCropRegions =
    [
        (0.07, 0.11, 0.86, 0.44), // Modern frame (post-2003)
        (0.00, 0.00, 1.00, 0.55), // Borderless / full art
        (0.10, 0.10, 0.80, 0.42), // Retro (pre-8th edition)
    ];

    public CardMatch? FindClosestMatch(ulong imageHash, ulong[]? artHashes = null, OcrMatchResult? ocrResult = null, IReadOnlySet<string>? setFilter = null, IReadOnlySet<string>? preferredSets = null, int maxDistance = 14, ulong? scanEdgeHash = null)
    {
        _logger.LogDebug("Finding closest match for pHash {Hash:X16} (set filter: {SetFilter}, max distance: {MaxDistance})", imageHash, setFilter is not null ? string.Join(",", setFilter) : "none", maxDistance);

        // Phase 0: OCR ground-truth lookup. For MTG the (set code, collector number) pair uniquely
        // identifies a printing, so a confident OCR read of both is authoritative and used ahead of —
        // and in preference to — perceptual-hash matching (see CardService's MTG scan branch). Only
        // when the pair doesn't resolve to a catalog card do we fall through to pHash below.
        if (ocrResult?.SetCode is not null && ocrResult.CollectorNumber is not null
            && ocrResult.CollectorNumberConfidence >= 0.5)
        {
            var reads = new List<(string SetCode, string CollectorNumber)> { (ocrResult.SetCode, ocrResult.CollectorNumber) };
            reads.AddRange(ocrResult.AlternateSetNumbers.Select(r => (r.SetCode, r.CollectorNumber)));
            var groundTruth = LookupBySetAndNumber(reads, imageHash, setFilter, ocrResult.Language);
            if (groundTruth is not null)
            {
                _logger.LogInformation("MTG matched by OCR set+collector: {Set} #{Number} → \"{Name}\"",
                    ocrResult.SetCode, ocrResult.CollectorNumber, groundTruth.Name);
                _lastMatchDiagnostics = new MatchDiagnostics
                {
                    SetFilterActive = setFilter is not null,
                    ActiveSets = setFilter?.ToList(),
                    PreferredSets = preferredSets?.ToList(),
                    DecisionPhase = "OcrSetCollector",
                };
                return groundTruth;
            }
            _logger.LogDebug("MTG OCR set+collector {Set} #{Number} did not resolve to a catalog card — falling back to pHash",
                ocrResult.SetCode, ocrResult.CollectorNumber);
        }

        // Load caches
        if (_hashCache is null)
        {
            _logger.LogInformation("Building in-memory hash cache from database");
            var entries = _readContext.Cards
                .Where(c => c.ImageHash != null)
                .Select(c => new { c.Id, Hash = c.ImageHash!.Value, c.SetCode, c.CollectorNumber })
                .AsNoTracking()
                .AsEnumerable()
                .ToList();
            _hashCache = entries.Select(c => (c.Id, c.Hash)).ToList();
            _hashSetLookup = entries.ToDictionary(c => c.Id, c => c.SetCode);
            _hashCollectorNumberLookup = entries.ToDictionary(c => c.Id, c => ParseCollectorNumber(c.CollectorNumber));
            _logger.LogInformation("Hash cache loaded with {Count} entries", _hashCache.Count);
        }

        if (_correctionsCache is null)
        {
            _logger.LogInformation("Building corrections cache from database");
            using var ctx = _dbContextFactory.CreateDbContext();
            _correctionsCache = ctx.HashCorrections
                .AsNoTracking()
                .Select(h => new { h.ScanHash, h.CorrectCardId, h.ArtScanHash, h.CardName, h.SetCode })
                .AsEnumerable()
                .Select(h => (h.ScanHash, h.CorrectCardId, h.ArtScanHash, h.CardName, h.SetCode))
                .ToList();
            _logger.LogInformation("Corrections cache loaded with {Count} entries", _correctionsCache.Count);
        }

        if (_artHashCache is null)
        {
            _logger.LogInformation("Building in-memory art hash cache from database");
            _artHashCache = _readContext.Cards
                .Where(c => c.ArtHash != null)
                .Select(c => new { c.Id, ArtHash = c.ArtHash!.Value })
                .AsNoTracking()
                .AsEnumerable()
                .Select(c => (c.Id, c.ArtHash))
                .ToList();
            _logger.LogInformation("Art hash cache loaded with {Count} entries", _artHashCache.Count);
        }

        // Capture local references so concurrent cache invalidation (e.g. RecordCorrection
        // on the UI thread nulling _correctionsCache) can't cause NullReferenceException
        // while this method runs on the scanner thread.
        var hashCache = _hashCache;
        var hashSetLookup = _hashSetLookup;
        var hashCollectorNumberLookup = _hashCollectorNumberLookup;
        var correctionsCache = _correctionsCache;
        var artHashCache = _artHashCache;

        var diagnostics = new MatchDiagnostics
        {
            SetFilterActive = setFilter is not null,
            ActiveSets = setFilter?.ToList(),
            PreferredSets = preferredSets?.ToList(),
        };

        // Phase 1: Exact correction lookup (specific scan hash → known card)
        var exactCorrection = correctionsCache.FirstOrDefault(c => c.ScanHash == imageHash);
        if (exactCorrection.CorrectCardId is not null && exactCorrection != default)
        {
            // Respect set filter even for exact corrections — look up the card to get its
            // actual SetCode so corrections with null SetCode metadata can't bypass the filter
            var correctedCard = LookupCard(Guid.Parse(exactCorrection.CorrectCardId), confidence: 100);
            if (correctedCard is not null)
            {
                if (setFilter is null || setFilter.Contains(correctedCard.SetCode))
                {
                    _logger.LogDebug("Exact correction found for hash {Hash:X16} → {CardId}", imageHash, exactCorrection.CorrectCardId);
                    diagnostics.DecisionPhase = "ExactCorrection";
                    diagnostics.PHashDistance = 0;
                    diagnostics.TieZoneCandidates = [new TieZoneCandidate
                    {
                        CardId = correctedCard.GameSpecificId,
                        Name = correctedCard.Name,
                        SetCode = correctedCard.SetCode,
                        CollectorNumber = correctedCard.CollectorNumber,
                        PHashDistance = 0,
                        FinalScore = 0,
                        Selected = true,
                    }];
                    _lastMatchDiagnostics = diagnostics;
                    return correctedCard;
                }
                _logger.LogDebug("Exact correction for hash {Hash:X16} → {CardId} rejected by set filter (set {Set})", imageHash, exactCorrection.CorrectCardId, correctedCard.SetCode);
            }
        }

        // Phase 2: pHash matching (optionally filtered by set from symbol detection)
        if (hashCache.Count == 0)
        {
            _logger.LogWarning("Hash cache is empty, no cards to match against");
            _lastMatchDiagnostics = diagnostics;
            return null;
        }

        const int TieZone = 2;
        int bestPHashDistance = int.MaxValue;
        int originalBestPHashDistance = int.MaxValue;

        foreach (var (id, hash) in hashCache)
        {
            if (setFilter is not null && !setFilter.Contains(hashSetLookup![id]))
                continue;

            var distance = PerceptualHashService.HammingDistance(imageHash, hash);
            if (distance < bestPHashDistance)
                bestPHashDistance = distance;
        }

        originalBestPHashDistance = bestPHashDistance;

        if (bestPHashDistance == int.MaxValue)
        {
            _logger.LogDebug("No cards matched the set filter");
            _lastMatchDiagnostics = diagnostics;
            return null;
        }

        var pHashCandidates = new List<(Guid Id, int Distance)>();
        foreach (var (id, hash) in hashCache)
        {
            if (setFilter is not null && !setFilter.Contains(hashSetLookup![id]))
                continue;

            var distance = PerceptualHashService.HammingDistance(imageHash, hash);
            if (distance <= bestPHashDistance + TieZone)
                pHashCandidates.Add((id, distance));
        }

        // Build diagnostic tie zone snapshot (before bonuses/penalties modify distances)
        var diagnosticCandidateIds = pHashCandidates.Select(c => c.Id).ToHashSet();

        // Soft-weight preferred sets: apply a distance bonus to candidates from detected symbol sets.
        // This breaks ties among reprints with identical art without eliminating non-preferred sets.
        // Bonus of 5 ensures symbol detection can overcome small pHash differences between printings.
        const int PreferredSetBonus = 5;
        if (preferredSets is { Count: > 0 } && hashSetLookup is not null)
        {
            for (int i = 0; i < pHashCandidates.Count; i++)
            {
                var (id, dist) = pHashCandidates[i];
                if (hashSetLookup.TryGetValue(id, out var setCode) && preferredSets.Contains(setCode))
                    pHashCandidates[i] = (id, Math.Max(0, dist - PreferredSetBonus));
            }

            // Recalculate best distance after bonus
            bestPHashDistance = pHashCandidates.Min(c => c.Distance);
        }

        // Penalize deprioritized sets (plst, art series, promos) — makes canonical printings win ties
        const int DeprioritizedSetPenalty = 4;
        if (hashSetLookup is not null)
        {
            for (int i = 0; i < pHashCandidates.Count; i++)
            {
                var (id, dist) = pHashCandidates[i];
                if (hashSetLookup.TryGetValue(id, out var setCode) && DeprioritizedSets.Contains(setCode))
                    pHashCandidates[i] = (id, dist + DeprioritizedSetPenalty);
            }
        }

        // Cap tie zone to top 10 candidates by distance
        if (pHashCandidates.Count > 10)
        {
            pHashCandidates = pHashCandidates
                .OrderBy(c => c.Distance)
                .Take(10)
                .ToList();
        }

        // Art hash disambiguation among tie-zone candidates
        Guid bestPHashId;
        if (artHashes is not null && artHashCache.Count > 0 && pHashCandidates.Count > 1)
        {
            var artLookup = new Dictionary<Guid, ulong>();
            foreach (var (id, artHash) in artHashCache)
                artLookup.TryAdd(id, artHash);

            int bestCombined = int.MaxValue;
            bestPHashId = pHashCandidates.OrderBy(c => c.Distance).First().Id;

            foreach (var (candidateId, pDist) in pHashCandidates)
            {
                if (!artLookup.TryGetValue(candidateId, out var refArtHash))
                    continue;

                int bestArtDist = int.MaxValue;
                foreach (var scanArtHash in artHashes)
                {
                    if (scanArtHash == 0) continue;
                    var artDist = PerceptualHashService.HammingDistance(scanArtHash, refArtHash);
                    if (artDist < bestArtDist) bestArtDist = artDist;
                }

                var combined = pDist + bestArtDist;
                var candidateCollectorNum = hashCollectorNumberLookup?.GetValueOrDefault(candidateId, int.MaxValue) ?? int.MaxValue;
                var currentBestCollectorNum = hashCollectorNumberLookup?.GetValueOrDefault(bestPHashId, int.MaxValue) ?? int.MaxValue;

                // Prefer lower combined score; tiebreak by lower collector number
                if (combined < bestCombined || (combined == bestCombined && candidateCollectorNum < currentBestCollectorNum))
                {
                    bestCombined = combined;
                    bestPHashId = candidateId;
                    bestPHashDistance = pDist;
                }
            }

            if (originalBestPHashDistance > maxDistance)
            {
                // Art-only fallback — only when NO pHash candidate was within maxDistance
                Guid bestArtOnlyId = default;
                int bestArtOnlyDist = int.MaxValue;
                foreach (var (id, refArtHash) in artHashCache)
                {
                    if (setFilter is not null && (!hashSetLookup!.TryGetValue(id, out var sc) || !setFilter.Contains(sc)))
                        continue;
                    foreach (var scanArtHash in artHashes)
                    {
                        if (scanArtHash == 0) continue;
                        var artDist = PerceptualHashService.HammingDistance(scanArtHash, refArtHash);
                        if (artDist < bestArtOnlyDist) { bestArtOnlyDist = artDist; bestArtOnlyId = id; }
                    }
                }
                if (bestArtOnlyDist <= maxDistance)
                {
                    bestPHashId = bestArtOnlyId;
                    bestPHashDistance = bestArtOnlyDist;
                }
            }
        }
        else
        {
            // Tiebreak by collector number — lower numbers (regular printings) preferred over higher (extended art, showcase)
            bestPHashId = pHashCandidates
                .OrderBy(c => c.Distance)
                .ThenBy(c => hashCollectorNumberLookup?.GetValueOrDefault(c.Id, int.MaxValue) ?? int.MaxValue)
                .First().Id;
        }

        // Capture tie zone diagnostics with final adjusted distances
        foreach (var (id, dist) in pHashCandidates)
        {
            if (!diagnosticCandidateIds.Contains(id)) continue;
            var cardInfo = _readContext.Cards.AsNoTracking()
                .Where(c => c.Id == id)
                .Select(c => new { c.Name, c.SetCode, c.CollectorNumber })
                .FirstOrDefault();
            if (cardInfo is null) continue;

            // Compute art hash distance for this candidate if available
            int? artDist = null;
            if (artHashes is not null && artHashCache.Count > 0)
            {
                var artLookup2 = artHashCache.FirstOrDefault(a => a.Id == id);
                if (artLookup2 != default)
                {
                    artDist = artHashes.Where(h => h != 0)
                        .Select(h => PerceptualHashService.HammingDistance(h, artLookup2.ArtHash))
                        .DefaultIfEmpty(int.MaxValue)
                        .Min();
                    if (artDist == int.MaxValue) artDist = null;
                }
            }

            var originalHash = hashCache.First(h => h.Id == id).Hash;
            var rawPHash = PerceptualHashService.HammingDistance(imageHash, originalHash);
            diagnostics.TieZoneCandidates.Add(new TieZoneCandidate
            {
                CardId = id.ToString(),
                Name = cardInfo.Name,
                SetCode = cardInfo.SetCode,
                CollectorNumber = cardInfo.CollectorNumber,
                PHashDistance = rawPHash,
                ArtHashDistance = artDist,
                SetBonus = dist - rawPHash,
                FinalScore = dist,
                Selected = id == bestPHashId,
            });
        }

        // Phase 2b: Fuzzy correction matching — nearby confirmed hashes boost confidence
        // If the user previously confirmed a match for a similar scan hash,
        // that correction's card gets a trust bonus that can outweigh the pHash winner.
        const int CorrectionTrustBonus = 5;
        foreach (var (corrScanHash, corrCardId, corrArtHash, _, corrSetCode) in correctionsCache)
        {
            // Respect set filter — never match a correction outside the selected set(s).
            // If correction has no SetCode metadata, resolve it from hashSetLookup;
            // if it can't be resolved, skip it when a filter is active.
            if (setFilter is not null)
            {
                var resolvedSetCode = corrSetCode
                    ?? (Guid.TryParse(corrCardId, out var corrGuid) && hashSetLookup!.TryGetValue(corrGuid, out var looked) ? looked : null);
                if (resolvedSetCode is null || !setFilter.Contains(resolvedSetCode))
                    continue;
            }

            var corrDist = PerceptualHashService.HammingDistance(imageHash, corrScanHash);
            if (corrDist == 0 || corrDist > maxDistance) continue; // exact already handled; too far = skip

            var adjustedDist = Math.Max(0, corrDist - CorrectionTrustBonus);

            // Also factor in art hash if both the correction and scan have one
            if (artHashes is not null && corrArtHash is > 0)
            {
                var bestArtDist = artHashes
                    .Where(h => h != 0)
                    .Select(h => PerceptualHashService.HammingDistance(h, corrArtHash.Value))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                if (bestArtDist <= maxDistance)
                    adjustedDist = Math.Max(0, adjustedDist - (maxDistance - bestArtDist) / 2);
            }

            if (adjustedDist < bestPHashDistance)
            {
                var corrId = Guid.Parse(corrCardId);
                _logger.LogDebug("Fuzzy correction wins: hash distance {Raw} adjusted to {Adjusted} (pHash best was {PHashBest}) → {CardId}",
                    corrDist, adjustedDist, bestPHashDistance, corrCardId);
                bestPHashId = corrId;
                bestPHashDistance = adjustedDist;
            }
        }

        // Phase 3: Confident hash — if distance is low, return immediately
        const int ConfidentHashThreshold = 8;
        if (bestPHashDistance <= ConfidentHashThreshold)
        {
            var pHashConf = Math.Max(0, (1.0 - (double)bestPHashDistance / maxDistance)) * 100;
            double confidence = pHashConf;
            if (artHashes is not null && artHashCache.Count > 0)
            {
                var winnerArt = artHashCache.FirstOrDefault(a => a.Id == bestPHashId);
                if (winnerArt != default)
                {
                    var bestArtDist = artHashes.Where(h => h != 0)
                        .Select(h => PerceptualHashService.HammingDistance(h, winnerArt.ArtHash))
                        .DefaultIfEmpty(int.MaxValue)
                        .Min();
                    if (bestArtDist < int.MaxValue)
                    {
                        var artConf = Math.Max(0, (1.0 - (double)bestArtDist / 20.0)) * 100;
                        confidence = 0.5 * pHashConf + 0.5 * artConf;
                    }
                }
            }
            _logger.LogDebug("Confident hash match at distance {Distance} (confidence {Confidence:F0}%)", bestPHashDistance, confidence);
            var confidentCard = LookupCard(bestPHashId, confidence);
            if (confidentCard is not null && confidence >= 50)
            {
                diagnostics.DecisionPhase = "PHashConfident";
                diagnostics.PHashDistance = bestPHashDistance;
                _lastMatchDiagnostics = diagnostics;
                return confidentCard;
            }
        }

        // Capture OCR diagnostics regardless of whether OCR phase runs
        if (ocrResult is not null)
        {
            diagnostics.OcrRecognizedName = ocrResult.RecognizedName;
            diagnostics.OcrNameConfidence = ocrResult.NameConfidence;
            if (ocrResult.CandidateSetCodes is { Count: > 0 })
            {
                diagnostics.OcrDetectedSets = ocrResult.CandidateSetCodes
                    .Select(s => new OcrSetDetection { SetCode = s, Confidence = ocrResult.SymbolConfidence })
                    .ToList();
            }
        }

        // Phase 4: OCR-assisted scoring (only when pHash isn't confident)
        if (ocrResult?.RecognizedName is not null && ocrResult.NameConfidence > 0.3)
        {
            const double PHashWeight = 0.50;
            const double NameWeight = 0.50;
            const double MinThreshold = 0.3;

            var candidates = new List<(Guid Id, double Score)>();

            // pHash winner as a candidate
            if (bestPHashDistance <= maxDistance * 2)
            {
                var pScore = 1.0 - ((double)bestPHashDistance / (maxDistance * 2));
                var nScore = StringSimilarity(ocrResult.RecognizedName, LookupCardName(bestPHashId));
                candidates.Add((bestPHashId, PHashWeight * pScore + NameWeight * nScore));
            }

            // OCR name matches as candidates
            var ocrName = ocrResult.RecognizedName;
            using var ocrCtx = _dbContextFactory.CreateDbContext();
            var nameMatches = ocrCtx.Cards
                .AsNoTracking()
                .Where(c => EF.Functions.Like(c.Name, $"%{ocrName}%"))
                .Where(c => c.ImageHash != null)
                .Select(c => new { c.Id, c.Name, c.SetCode })
                .Take(10)
                .ToList();

            foreach (var nm in nameMatches)
            {
                if (candidates.Any(c => c.Id == nm.Id)) continue;
                if (setFilter is not null && !setFilter.Contains(nm.SetCode)) continue;

                var nmHash = hashCache.FirstOrDefault(h => h.Id == nm.Id).Hash;
                var nmDist = nmHash != 0 ? PerceptualHashService.HammingDistance(imageHash, nmHash) : 64;
                var pScore = Math.Max(0, 1.0 - ((double)nmDist / (maxDistance * 2)));
                var nScore = StringSimilarity(ocrResult.RecognizedName, nm.Name);
                candidates.Add((nm.Id, PHashWeight * pScore + NameWeight * nScore));
            }

            if (candidates.Count > 0)
            {
                var best = candidates.OrderByDescending(c => c.Score).First();
                if (best.Score >= MinThreshold)
                {
                    bestPHashId = best.Id;
                    _logger.LogDebug("OCR scoring winner: {Id} (score {Score:F2})", best.Id, best.Score);
                    diagnostics.DecisionPhase = "OcrAssisted";
                }
            }
        }

        // Final: return the best match if within max distance
        if (bestPHashDistance > maxDistance)
        {
            _logger.LogDebug("Best distance {Distance} exceeds max {MaxDistance}", bestPHashDistance, maxDistance);
            _lastMatchDiagnostics = diagnostics;
            return null;
        }

        // Safety net: never return a card outside the selected set filter.
        // Also reject if the card can't be found in hashSetLookup — unknown set means not in filter.
        if (setFilter is not null)
        {
            if (!hashSetLookup!.TryGetValue(bestPHashId, out var finalSetCode) || !setFilter.Contains(finalSetCode))
            {
                _logger.LogDebug("Best match {CardId} is in set {Set} which is outside the set filter; rejecting", bestPHashId, finalSetCode ?? "(unknown)");
                _lastMatchDiagnostics = diagnostics;
                return null;
            }
        }

        var card = _readContext.Cards.AsNoTracking().FirstOrDefault(c => c.Id == bestPHashId);
        _logger.LogDebug("Best match: {CardName}", card?.Name);
        if (card is null)
        {
            _lastMatchDiagnostics = diagnostics;
            return null;
        }

        // Blended confidence: pHash + art hash when available
        var winnerHash = hashCache.FirstOrDefault(h => h.Id == bestPHashId).Hash;
        var winnerDistance = winnerHash != 0 ? PerceptualHashService.HammingDistance(imageHash, winnerHash) : maxDistance;
        var pHashConfidence = Math.Max(0, (1.0 - (double)winnerDistance / maxDistance)) * 100;

        double matchConfidence = pHashConfidence;
        if (artHashes is not null && artHashCache.Count > 0)
        {
            var winnerArtHash = artHashCache.FirstOrDefault(a => a.Id == bestPHashId);
            if (winnerArtHash != default)
            {
                var bestArtDist = artHashes.Where(h => h != 0)
                    .Select(h => PerceptualHashService.HammingDistance(h, winnerArtHash.ArtHash))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();
                if (bestArtDist < int.MaxValue)
                {
                    diagnostics.ArtHashDistance = bestArtDist;
                    var artConfidence = Math.Max(0, (1.0 - (double)bestArtDist / 20.0)) * 100;
                    matchConfidence = 0.5 * pHashConfidence + 0.5 * artConfidence;
                }
            }
        }

        if (diagnostics.DecisionPhase == "NoMatch")
            diagnostics.DecisionPhase = bestPHashDistance <= maxDistance ? "PHashConfident" : "ArtHashFallback";
        diagnostics.PHashDistance = winnerDistance;
        // Mark the selected candidate
        foreach (var tc in diagnostics.TieZoneCandidates)
            tc.Selected = tc.CardId == bestPHashId.ToString();
        _lastMatchDiagnostics = diagnostics;

        return new CardMatch
        {
            Name = card.Name,
            SetCode = card.SetCode,
            SetName = card.SetName,
            CollectorNumber = card.CollectorNumber,
            Rarity = card.Rarity,
            ImageUri = card.ImageUris?.Normal ?? card.ImageUris?.Small,
            GameSpecificId = card.Id.ToString(),
            Language = card.Lang,
            LocalImagePath = card.LocalImagePath,
            Confidence = matchConfidence,
            Source = card
        };
    }

    /// <summary>
    /// Parses the numeric prefix of a collector number (e.g., "13" from "13", "341" from "341a").
    /// Non-numeric collector numbers (e.g., "T1") return int.MaxValue so they sort last.
    /// </summary>
    private static int ParseCollectorNumber(string collectorNumber)
    {
        var span = collectorNumber.AsSpan();
        int i = 0;
        while (i < span.Length && char.IsDigit(span[i])) i++;
        return i > 0 && int.TryParse(span[..i], out var num) ? num : int.MaxValue;
    }

    // ── Old-frame printing resolution ──────────────────────────────────────────────────────────────────
    // Title OCR at/above this similarity identifies the card on its own; between the floor and this it
    // must also look like the scan (see TitleImageSupportMaxDistance).
    internal const double TitleTrustedSimilarity = 0.85;
    internal const double TitleMinSimilarity = 0.70;
    internal const int TitleImageSupportMaxDistance = 14;

    private OldFrame.CardNameIndex? _nameIndex;
    private static readonly string[] NonScannableLayouts =
        ["token", "double_faced_token", "emblem", "art_series", "planar", "scheme", "vanguard"];

    /// <summary>Whether the user has confirmed a card for exactly this scan hash (Phase 1 of
    /// <see cref="FindClosestMatch"/>). Such a match is ground truth and must not be second-guessed.</summary>
    public bool HasExactCorrection(ulong scanHash) => _correctionsCache?.Any(c => c.ScanHash == scanHash) == true;

    // ── The List (plst) ────────────────────────────────────────────────────────────────────────────────
    // A List card reprints the original card (art, frame, set code and number) plus a glyph. Measured on a
    // real 156-card batch (fi-8170): among plst rows the nearest art crop was the right card for 75 of the
    // 77 cards whose collector line named them, even with no margin over the next card (the whole-card
    // pHash settles ties), while the whole-card pHash alone ranked the right card as low as 23rd — List
    // frames look alike, the art is what differs. The two art misses were dark art, which the collector
    // line names instead. A read is checked against the image because a misread digit names another List
    // card: right reads sat within 18 bits by art or 14 by pHash; the glyph-garbled misreads were 20–30
    // bits away by pHash.
    internal const int ListReadMaxDistance = 16;
    internal const int ListArtMaxDistance = 14;

    private List<(Guid Id, string Name, string CollectorNumber, ulong Hash, ulong? ArtHash)>? _listReprintCache;

    private List<(Guid Id, string Name, string CollectorNumber, ulong Hash, ulong? ArtHash)> ListReprintRows() =>
        _listReprintCache ??= _readContext.Cards.AsNoTracking()
            .Where(c => c.SetCode == "plst" && c.ImageHash != null)
            .Select(c => new { c.Id, c.Name, c.CollectorNumber, c.ImageHash, c.ArtHash })
            .AsEnumerable()
            .Select(c => (c.Id, c.Name, c.CollectorNumber, c.ImageHash!.Value, c.ArtHash))
            .ToList();

    private static Func<ulong?, int> ArtDistanceTo(ulong[]? artHashes)
    {
        var scanArt = artHashes?.Where(h => h != 0).ToArray() ?? [];
        return art => art is null || scanArt.Length == 0 ? int.MaxValue
            : scanArt.Min(h => PerceptualHashService.HammingDistance(h, art.Value));
    }

    /// <summary>
    /// Identifies a The List (plst) reprint — the scan showed the List glyph. plst rows are keyed by the
    /// original printing ("{SET}-{number}"), which the card prints, so an OCR read whose plst row looks like
    /// the scan wins; otherwise the plst row whose art is nearest the scan's, when it is near enough. This
    /// deliberately skips <see cref="FindClosestMatch"/>: there a learned correction for another List card
    /// with a similar frame beats the right card, and the plst set penalty skews every distance. Only a
    /// correction of this exact scan counts. Null when nothing in plst is a clear match — the caller then
    /// identifies the original printing and maps it with <see cref="FindListVersionOf"/>.
    /// </summary>
    public CardMatch? FindListReprint(ulong imageHash, ulong[]? artHashes, IReadOnlyList<MtgPrintedIdentity> reads,
        IReadOnlyCollection<ulong>? otherImageHashes = null)
    {
        var rows = ListReprintRows();
        if (rows.Count == 0) return null;

        var exact = _correctionsCache?.FirstOrDefault(c => c.ScanHash == imageHash);
        if (exact?.CorrectCardId is { } correctedId && Guid.TryParse(correctedId, out var correctedGuid)
            && rows.Any(r => r.Id == correctedGuid))
            return ListMatch(correctedGuid, "ExactCorrection", 100);

        var artDistance = ArtDistanceTo(artHashes);
        // The scan's other framings (edge trims) too: the right printing can sit nearer one of them.
        var scanHashes = (otherImageHashes ?? []).Append(imageHash).Distinct().ToArray();
        int PHashDistance(ulong hash) => scanHashes.Min(h => PerceptualHashService.HammingDistance(h, hash));
        foreach (var read in reads)
        {
            var key = $"{read.SetCode.Trim().ToUpperInvariant()}-{NormalizeCollectorNumber(read.CollectorNumber)}";
            var hit = rows.Where(r => string.Equals(r.CollectorNumber, key, StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => artDistance(r.ArtHash)).FirstOrDefault();
            if (hit.Id == Guid.Empty) continue;
            var (art, pHash) = (artDistance(hit.ArtHash), PHashDistance(hit.Hash));
            if (art <= ListReadMaxDistance || pHash <= ListReadMaxDistance)
            {
                _logger.LogInformation("The List: read {Key} → \"{Name}\" (art {Art}, pHash {PHash})", key, hit.Name, art, pHash);
                return ListMatch(hit.Id, "OcrSetCollector", 100);
            }
            _logger.LogInformation("The List: read {Key} names \"{Name}\", which doesn't look like the scan (art {Art}, pHash {PHash}) — ignoring the read",
                key, hit.Name, art, pHash);
        }

        if (artHashes is null) return null;
        var best = rows
            .Select(r => (Row: r, Art: artDistance(r.ArtHash), PHash: PerceptualHashService.HammingDistance(imageHash, r.Hash)))
            .OrderBy(r => r.Art).ThenBy(r => r.PHash)
            .First();
        if (best.Art > ListArtMaxDistance)
        {
            _logger.LogInformation("The List: no plst art near the scan (nearest \"{Name}\" {Key} at {Art})",
                best.Row.Name, best.Row.CollectorNumber, best.Art);
            return null;
        }
        _logger.LogInformation("The List: art match \"{Name}\" {Key} (art {Art}, pHash {PHash})",
            best.Row.Name, best.Row.CollectorNumber, best.Art, best.PHash);
        return ListMatch(best.Row.Id, "ListArt", Math.Max(0, 1.0 - best.Art / 20.0) * 100);
    }

    /// <summary>
    /// The plst printing of an original printing the scan was identified as (by title, collector line, …)
    /// when <see cref="FindListReprint"/> couldn't tell from the image: the row keyed by its set + number,
    /// else the same card taken from another printing, nearest in art. Null when plst doesn't have it.
    /// </summary>
    public CardMatch? FindListVersionOf(CardMatch original, ulong[]? artHashes)
    {
        if (string.Equals(original.SetCode, "plst", StringComparison.OrdinalIgnoreCase)) return original;
        var rows = ListReprintRows();
        var key = $"{original.SetCode.ToUpperInvariant()}-{NormalizeCollectorNumber(original.CollectorNumber)}";
        var artDistance = ArtDistanceTo(artHashes);
        var hit = rows.Where(r => string.Equals(r.CollectorNumber, key, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } byKey
            ? byKey
            : rows.Where(r => string.Equals(r.Name, original.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (hit.Count == 0) return null;
        var row = hit.OrderBy(r => artDistance(r.ArtHash)).First();
        _logger.LogInformation("The List: {Set} #{Number} \"{Name}\" → plst {Key}", original.SetCode, original.CollectorNumber, original.Name, row.CollectorNumber);
        return ListMatch(row.Id, "ListOfOriginal", original.Confidence ?? 0);
    }

    private CardMatch? ListMatch(Guid id, string phase, double confidence)
    {
        _lastMatchDiagnostics = new MatchDiagnostics { ActiveSets = ["plst"], SetFilterActive = true, DecisionPhase = phase };
        return LookupCard(id, confidence);
    }

    /// <summary>Result of <see cref="ResolveOldFramePrinting"/>: the chosen printing, or a request to re-run
    /// with the scan's text box read because the remaining candidates differ only in flavor text.</summary>
    public sealed record OldFrameResolution(CardMatch? Match, bool NeedsTextBox);

    /// <summary>
    /// Identifies an old-frame (1993/1997 frame) card and picks its printing from physical evidence, for
    /// scans with no readable set code + collector number. The card is identified by its title (fuzzy-matched
    /// against every catalog name), falling back to <paramref name="current"/> (the pHash match) when the
    /// title can't be read; the printing is then chosen among that card's same-art printings by
    /// <see cref="OldFrame.OldFramePrintingResolver"/>. Returns null when the card isn't old-frame (modern
    /// frames are left to the pHash/OCR pipeline) or nothing could be identified.
    /// </summary>
    /// <param name="mayRequestTextBox">False when the caller has already tried (and failed) to read the text
    /// box: rank without flavor text instead of asking again.</param>
    public OldFrameResolution? ResolveOldFramePrinting(
        ulong imageHash, ulong[]? artHashes, MtgPrintEvidence evidence, string? textBox,
        IReadOnlySet<string>? setFilter, CardMatch? current, bool mayRequestTextBox = true)
    {
        // Only names a scanned card can carry — tokens, emblems, art-series and oversized Planechase/Archenemy/
        // Vanguard cards would otherwise be fuzzy-match targets for a garbled title ("Gargoyle" the token).
        var index = _nameIndex ??= new OldFrame.CardNameIndex(
            _readContext.Cards.AsNoTracking()
                .Where(c => !NonScannableLayouts.Contains(c.Layout))
                .Select(c => c.Name).Distinct().ToList());

        var title = index.BestMatch(evidence.TitleReads);
        List<OldFrame.PrintingCandidate>? printings = null;
        string? anchor = null;
        double nameSimilarity = 0;

        if (title is { } t && t.Similarity >= TitleMinSimilarity)
        {
            var titled = LoadPrintings(t.Name, imageHash, artHashes, setFilter);
            // A middling title read must be backed by the image, so a garbled title can't drag the match to
            // some unrelated card whose name happens to be close.
            if (titled.Count > 0 && (t.Similarity >= TitleTrustedSimilarity
                || titled.Min(p => Math.Min(p.PHashDistance, p.ArtDistance ?? int.MaxValue)) <= TitleImageSupportMaxDistance))
            {
                (anchor, nameSimilarity, printings) = (t.Name, t.Similarity, titled);
            }
        }
        if (printings is null && current is not null)
        {
            // Untitled: trust the pHash match's identity and only re-pick among its printings.
            printings = LoadPrintings(current.Name, imageHash, artHashes, setFilter);
            anchor = current.Name;
            nameSimilarity = title is { } t2 && string.Equals(t2.Name, current.Name, StringComparison.OrdinalIgnoreCase) ? t2.Similarity : 0.5;
        }
        if (printings is not { Count: > 0 })
        {
            _logger.LogDebug("Old-frame resolution: no card identified (title '{Title}' sim {Sim:F2}, pHash match '{Current}')",
                title?.Name, title?.Similarity ?? 0, current?.Name);
            return null;
        }

        // Modern frames print their set + collector and resolve upstream; don't second-guess them here. pHash
        // barely sees the frame (a 9th Edition reprint of the same art can hash closer than the 7th Edition
        // original), so this asks whether the same-art group has an old-frame printing at all, not whether
        // the single closest one is; the resolver's evidence then separates the frames.
        int bestVisual = printings.Min(p => p.Visual);
        if (!printings.Any(p => p.Visual <= bestVisual + OldFrame.OldFramePrintingResolver.SameArtVisualMargin && p.Card.Frame is "1993" or "1997"))
        {
            _logger.LogDebug("Old-frame resolution: \"{Name}\" has no old-frame printing matching the scan — left to the modern pipeline", anchor);
            return null;
        }

        var ranked = OldFrame.OldFramePrintingResolver.Rank(printings, evidence, textBox, current?.GameSpecificId, DeprioritizedSets);
        if (textBox is null && mayRequestTextBox && OldFrame.OldFramePrintingResolver.NeedsTextBox(ranked))
            return new OldFrameResolution(null, NeedsTextBox: true);

        if (_logger.IsEnabled(LogLevel.Debug))
            foreach (var r in ranked)
                _logger.LogDebug("  old-frame candidate {Set} #{Num}: score {Score:F1} (pHash {P}, art {A}) {Reasons}",
                    r.Candidate.Card.SetCode, r.Candidate.Card.CollectorNumber, r.Score, r.Candidate.PHashDistance, r.Candidate.ArtDistance, r.Reasons);

        var winner = ranked[0];
        var card = winner.Candidate.Card;
        // Name certainty and image agreement, equally weighted. Title-identified cards whose image also
        // matches report ~90–100; an untitled re-pick of the pHash match stays modest.
        var imageConf = Math.Max(0, 1.0 - winner.Candidate.PHashDistance / 20.0);
        var confidence = 100 * (0.5 * nameSimilarity + 0.5 * imageConf);
        _logger.LogInformation(
            "MTG old-frame match: \"{Name}\" {Set} #{Num} (title '{Title}' sim {Sim:F2}, border {Border}, score {Score:F1}: {Reasons})",
            card.Name, card.SetCode, card.CollectorNumber, title?.Name, title?.Similarity ?? 0, evidence.BorderColor ?? "?", winner.Score, winner.Reasons);
        _lastMatchDiagnostics = new MatchDiagnostics
        {
            SetFilterActive = setFilter is not null,
            ActiveSets = setFilter?.ToList(),
            DecisionPhase = "OldFramePrinting",
            PHashDistance = winner.Candidate.PHashDistance,
            ArtHashDistance = winner.Candidate.ArtDistance,
            OcrRecognizedName = anchor,
            OcrNameConfidence = nameSimilarity,
        };

        var match = new CardMatch
        {
            Name = card.Name,
            SetCode = card.SetCode,
            SetName = card.SetName,
            CollectorNumber = card.CollectorNumber,
            Rarity = card.Rarity,
            ImageUri = card.ImageUris?.Normal ?? card.ImageUris?.Small,
            GameSpecificId = card.Id.ToString(),
            Language = card.Lang,
            LocalImagePath = card.LocalImagePath,
            Confidence = confidence,
            Source = card,
        };
        return new OldFrameResolution(match, NeedsTextBox: false);
    }

    // Collector-line identification (ResolveByCollectorLine): the chosen printing's pHash must be within
    // this many bits of the scan, and its art must beat the next different-art candidate by
    // CollectorLineMinVisualAdvantage combined bits. On foreign 2008–2014 prints the right printing sat at
    // ≤ 14 pHash bits while the other cards sharing its (number, total, year) sat at 25+.
    internal const int CollectorLineMaxDistance = 18;
    internal const int CollectorLineMinVisualAdvantage = 10;

    /// <summary>
    /// Identifies an MTG card from its printed bottom line alone — "™ &amp; © 2011 Wizards of the Coast LLC
    /// 18/249" — for 1998–2014 frames, which print a collector number and total but no set code. The
    /// (number, total, copyright year) triple narrows the catalog to a handful of printings across all sets,
    /// and the scan's image picks among them. Unlike <see cref="ResolveOldFramePrinting"/> it needs no title,
    /// so it identifies non-English prints (whose title OCR can't read) that otherwise fall to a pHash guess
    /// — often an unrelated English card. Null unless the line was read and one printing clearly wins.
    /// </summary>
    public CardMatch? ResolveByCollectorLine(ulong imageHash, ulong[]? artHashes, MtgPrintEvidence evidence, IReadOnlySet<string>? setFilter)
    {
        if (OldFrame.OldFramePrintingResolver.ParseCollectorLine(evidence.BottomLineReads) is not { } line)
            return null;
        var number = line.Number.ToString(CultureInfo.InvariantCulture);
        var total = line.Total.ToString(CultureInfo.InvariantCulture);

        using var ctx = _dbContextFactory.CreateDbContext();
        // The printed total names the set's size, so the set must run to at least that number.
        var setsReachingTotal = ctx.Cards.AsNoTracking()
            .Where(c => c.CollectorNumber == total && !c.Digital)
            .Select(c => c.SetCode).Distinct().ToList();
        var cards = ctx.Cards.AsNoTracking()
            .Where(c => c.CollectorNumber == number && !c.Digital && c.ImageHash != null
                && setsReachingTotal.Contains(c.SetCode) && !NonScannableLayouts.Contains(c.Layout))
            .ToList();
        if (setFilter is not null)
            cards = cards.Where(c => setFilter.Contains(c.SetCode)).ToList();
        // The © year is the release year (give or take a year-end release); a range ("1993-2011") offers both.
        if (line.Years.Count > 0)
            cards = cards.Where(c => c.ReleasedAt.Length >= 4 && int.TryParse(c.ReleasedAt[..4], out var y)
                && line.Years.Any(read => Math.Abs(read - y) <= 1)).ToList();

        var candidates = cards.Select(c =>
        {
            int? art = null;
            if (artHashes is not null && c.ArtHash is ulong refArt)
            {
                var d = artHashes.Where(h => h != 0).Select(h => PerceptualHashService.HammingDistance(h, refArt)).DefaultIfEmpty(int.MaxValue).Min();
                art = d == int.MaxValue ? null : d;
            }
            return new OldFrame.PrintingCandidate(c, PerceptualHashService.HammingDistance(imageHash, c.ImageHash!.Value), art);
        }).OrderBy(p => p.Visual).ToList();
        if (candidates.Count == 0)
        {
            _logger.LogDebug("Collector-line resolution: no printing is #{Number}/{Total} (years {Years})",
                number, total, string.Join("/", line.Years));
            return null;
        }

        // Language rows and same-art reprints all compete on the image; the runner-up that must be beaten is
        // the closest *different art*.
        var best = candidates[0];
        var runnerUp = candidates.Skip(1).FirstOrDefault(p => p.Card.IllustrationId is null || p.Card.IllustrationId != best.Card.IllustrationId);
        if (best.PHashDistance > CollectorLineMaxDistance
            || (runnerUp is not null && runnerUp.Visual - best.Visual < CollectorLineMinVisualAdvantage))
        {
            _logger.LogDebug("Collector-line resolution #{Number}/{Total}: no clear printing (best {Set} #{Num} \"{Name}\" pHash {P} visual {V}; next {Next} visual {NextV})",
                number, total, best.Card.SetCode, best.Card.CollectorNumber, best.Card.Name, best.PHashDistance, best.Visual,
                runnerUp?.Card.Name, runnerUp?.Visual);
            return null;
        }

        // These frames print no language marker, and the image can't tell one CJK print from another (a
        // Chinese copy hashes as close to the Japanese row as a Japanese one), so return the English row like
        // the set-code path does; the session's language choice then remaps it (ResolveLanguageAsync).
        var card = cards.FirstOrDefault(c => c.SetCode == best.Card.SetCode && c.CollectorNumber == best.Card.CollectorNumber
            && c.Lang == CardLanguages.English) ?? best.Card;
        _logger.LogInformation("MTG matched by collector line #{Number}/{Total} (© {Years}): \"{Name}\" {Set} #{Num} [{Lang}] (pHash {P}, art {A}; next {Next} visual {NextV})",
            number, total, string.Join("/", line.Years), card.Name, card.SetCode, card.CollectorNumber, card.Lang,
            best.PHashDistance, best.ArtDistance, runnerUp?.Card.Name ?? "none", runnerUp?.Visual);
        _lastMatchDiagnostics = new MatchDiagnostics
        {
            SetFilterActive = setFilter is not null,
            ActiveSets = setFilter?.ToList(),
            DecisionPhase = "CollectorLine",
            PHashDistance = best.PHashDistance,
            ArtHashDistance = best.ArtDistance,
        };
        return new CardMatch
        {
            Name = card.Name,
            SetCode = card.SetCode,
            SetName = card.SetName,
            CollectorNumber = card.CollectorNumber,
            Rarity = card.Rarity,
            ImageUri = card.ImageUris?.Normal ?? card.ImageUris?.Small,
            GameSpecificId = card.Id.ToString(),
            Language = card.Lang,
            LocalImagePath = card.LocalImagePath,
            // The printed line pins the printing; the image confirms it.
            Confidence = 100 * (0.5 + 0.5 * Math.Max(0, 1.0 - best.PHashDistance / 20.0)),
            Source = card,
        };
    }

    // Paper printings of one card name, with their image distances to the scan.
    private List<OldFrame.PrintingCandidate> LoadPrintings(string name, ulong imageHash, ulong[]? artHashes, IReadOnlySet<string>? setFilter)
    {
        var cards = _readContext.Cards.AsNoTracking()
            .Where(c => c.Name == name && !c.Digital && c.ImageHash != null)
            .ToList();
        if (setFilter is not null)
            cards = cards.Where(c => setFilter.Contains(c.SetCode)).ToList();
        return cards.Select(c =>
        {
            int? art = null;
            if (artHashes is not null && c.ArtHash is ulong refArt)
            {
                var d = artHashes.Where(h => h != 0).Select(h => PerceptualHashService.HammingDistance(h, refArt)).DefaultIfEmpty(int.MaxValue).Min();
                art = d == int.MaxValue ? null : d;
            }
            return new OldFrame.PrintingCandidate(c, PerceptualHashService.HammingDistance(imageHash, c.ImageHash!.Value), art);
        }).ToList();
    }

    internal static double StringSimilarity(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            return 0;

        a = a.ToLowerInvariant().Trim();
        b = b.ToLowerInvariant().Trim();

        if (a == b) return 1.0;

        // Levenshtein distance
        var len1 = a.Length;
        var len2 = b.Length;
        var matrix = new int[len1 + 1, len2 + 1];

        for (var i = 0; i <= len1; i++) matrix[i, 0] = i;
        for (var j = 0; j <= len2; j++) matrix[0, j] = j;

        for (var i = 1; i <= len1; i++)
        {
            for (var j = 1; j <= len2; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                matrix[i, j] = Math.Min(
                    Math.Min(matrix[i - 1, j] + 1, matrix[i, j - 1] + 1),
                    matrix[i - 1, j - 1] + cost);
            }
        }

        var distance = matrix[len1, len2];
        var maxLen = Math.Max(len1, len2);
        return maxLen == 0 ? 1.0 : 1.0 - ((double)distance / maxLen);
    }

    public IReadOnlyList<SetInfo> GetAvailableSets()
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards
            .AsNoTracking()
            .Select(c => new { c.SetCode, c.SetName })
            .Distinct()
            .AsEnumerable()
            .Select(s => new SetInfo(s.SetCode, s.SetName))
            .InNaturalOrder();
    }

    public Task<List<SetCompletionSummary>> GetSetCompletionAsync(IEnumerable<CollectionCard> ownedCards, IProgress<string>? progress = null)
    {
        _logger.LogInformation("Calculating set completion for MTG");

        // Total cards per set (distinct collector numbers). Grouped by SetCode alone — Scryfall's
        // bulk data occasionally has the same SetCode under slightly different SetName strings
        // (e.g. localized/promo variants), which would otherwise collide as duplicate dictionary keys.
        using var ctx = _dbContextFactory.CreateDbContext();
        var setTotals = ctx.Cards
            .AsNoTracking()
            .GroupBy(c => c.SetCode)
            .Select(g => new
            {
                SetCode = g.Key,
                SetName = g.Select(c => c.SetName).First(),
                Total = g.Select(c => c.CollectorNumber).Distinct().Count(),
            })
            .ToDictionary(s => s.SetCode, s => (s.SetName, s.Total));

        // Owned cards per set: distinct collector numbers (completion) and physical copies (incl. duplicates)
        var ownedPerSet = ownedCards
            .GroupBy(c => c.SetCode)
            .ToDictionary(g => g.Key, g => (Distinct: g.Select(c => c.Number).Distinct().Count(), Physical: g.Count()));

        var results = new List<SetCompletionSummary>();
        var processed = 0;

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
                Game = CardGame.Mtg,
            });

            processed++;
            if (processed % 50 == 0)
                progress?.Report($"Calculating set completion... {processed}/{setTotals.Count} sets");
        }

        _logger.LogInformation("Set completion calculated: {Count} sets", results.Count);
        return Task.FromResult(results);
    }

    public List<MissingCard> GetMissingCards(string setCode, IEnumerable<string> ownedCollectorNumbers)
    {
        var ownedSet = ownedCollectorNumbers.ToHashSet();

        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards
            .AsNoTracking()
            .Where(c => c.SetCode == setCode)
            .AsEnumerable()
            .Where(c => !ownedSet.Contains(c.CollectorNumber))
            .GroupBy(c => c.CollectorNumber).Select(g => g.OrderBy(c => c.Lang == CardLanguages.English ? 0 : 1).First())
            .Select(c => new MissingCard
            {
                Name = c.Name,
                CollectorNumber = c.CollectorNumber,
                SetCode = c.SetCode,
                Rarity = c.Rarity,
                ImageUri = c.ImageUris?.Normal ?? c.ImageUris?.Small,
                LocalImagePath = c.LocalImagePath,
                TypeLine = c.TypeLine,
                ManaCost = c.ManaCost,
                OracleText = c.OracleText,
                Power = c.Power,
                Toughness = c.Toughness,
                Artist = c.Artist,
            })
            .OrderBy(m => m.CollectorNumber)
            .ToList();
    }

    public List<SetCatalogCard> GetSetCards(string setCode)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking()
            .Where(c => c.SetCode == setCode).AsEnumerable()
            .GroupBy(c => c.CollectorNumber).Select(g => g.OrderBy(c => c.Lang == CardLanguages.English ? 0 : 1).First())
            .Select(c => new SetCatalogCard
            {
                GameCardId = c.Id.ToString(),
                Name = c.Name,
                CollectorNumber = c.CollectorNumber,
                SetCode = c.SetCode,
                SetName = c.SetName,
                Rarity = c.Rarity,
                ImageUri = c.ImageUris?.Normal ?? c.ImageUris?.Small,
                LocalImagePath = c.LocalImagePath,
                NormalPrice = ParseUsd(c.Prices?.Usd),
                FoilPrice = ParseUsd(c.Prices?.UsdFoil) ?? ParseUsd(c.Prices?.UsdEtched),
                HasFoil = c.Prices?.UsdFoil is not null || c.Prices?.UsdEtched is not null,
            })
            .OrderBy(c => c.CollectorNumber, CollectorNumberComparer.Instance)
            .ToList();
    }

    private static decimal? ParseUsd(string? value)
        => decimal.TryParse(value, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    private string? LookupCardName(Guid cardId)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking().Where(c => c.Id == cardId).Select(c => c.Name).FirstOrDefault();
    }

    // Direct (set code, collector number) lookup — the MTG ground-truth path from OCR. Set codes are
    // matched case-insensitively (the catalog stores them lower-case); the collector number is compared
    // with leading zeros stripped on both sides so an OCR'd "0066" matches a stored "66". In the rare
    // case more than one row shares the pair, the closest pHash wins.
    // How much closer (in pHash bits) an alternate OCR read's printing must be to the scan than the top
    // read's printing before it displaces it. The top read has the most OCR passes behind it, so an
    // alternate needs the image clearly on its side — a misread digit lands on an unrelated card whose art
    // is ~20+ bits away, while noise between near-identical candidates stays well under this margin.
    internal const int AlternateReadMinHashAdvantage = 6;

    // Resolves OCR (set code, collector number) reads to a catalog printing. `reads` is best-first; the
    // first is the top-voted read and the rest are alternates the OCR passes disagreed on. Each is looked
    // up; when more than one resolves, the scan's pHash settles it (see AlternateReadMinHashAdvantage).
    private CardMatch? LookupBySetAndNumber(IReadOnlyList<(string SetCode, string CollectorNumber)> reads, ulong imageHash, IReadOnlySet<string>? setFilter, string? language = null)
    {
        // Best printing per read, in read order.
        var resolved = new List<Card>();
        foreach (var (setCode, collectorNumber) in reads)
        {
            var card = LookupBySetAndNumber(setCode, collectorNumber, imageHash, setFilter, language);
            if (card is not null && resolved.All(c => c.Id != card.Id))
                resolved.Add(card);
        }
        if (resolved.Count == 0) return null;

        int Distance(Card c) => c.ImageHash is null ? int.MaxValue : PerceptualHashService.HammingDistance(imageHash, c.ImageHash.Value);
        var best = resolved[0];
        foreach (var alternate in resolved.Skip(1))
        {
            if (Distance(alternate) <= Distance(best) - AlternateReadMinHashAdvantage)
            {
                _logger.LogInformation(
                    "MTG OCR reads disagreed: preferring {AltSet} #{AltNum} \"{AltName}\" (pHash {AltDist}) over top read {Set} #{Num} \"{Name}\" (pHash {Dist})",
                    alternate.SetCode, alternate.CollectorNumber, alternate.Name, Distance(alternate),
                    best.SetCode, best.CollectorNumber, best.Name, Distance(best));
                best = alternate;
            }
        }
        return ToGroundTruthMatch(best);
    }

    private Card? LookupBySetAndNumber(string setCode, string collectorNumber, ulong imageHash, IReadOnlySet<string>? setFilter, string? language = null)
    {
        var setUpper = setCode.Trim().ToUpperInvariant();
        var num = NormalizeCollectorNumber(collectorNumber);
        if (setUpper.Length == 0 || num.Length == 0) return null;

        var candidates = _readContext.Cards.AsNoTracking()
            .Where(c => c.SetCode.ToUpper() == setUpper)
            .AsEnumerable()
            .Where(c => NormalizeCollectorNumber(c.CollectorNumber) == num)
            .ToList();

        // Honour an active set filter against the card's real set code (filter holds catalog casing).
        if (setFilter is not null)
            candidates = candidates.Where(c => setFilter.Contains(c.SetCode)).ToList();

        if (candidates.Count == 0) return null;

        // With several languages downloaded, one (set, number) has a row per language sharing the same
        // art — pHash can't separate them. Take the printed language when OCR read it, else English.
        var inLanguage = candidates.Where(c => c.Lang == (language ?? CardLanguages.English)).ToList();
        if (inLanguage.Count > 0)
            candidates = inLanguage;

        return candidates.Count == 1
            ? candidates[0]
            : (candidates.Where(c => c.ImageHash != null)
                  .OrderBy(c => PerceptualHashService.HammingDistance(imageHash, c.ImageHash!.Value))
                  .FirstOrDefault() ?? candidates[0]);
    }

    // OCR set-code correction (see CorrectOcrSetCodes). A corrected set is no longer read off the card, so
    // the image has to vouch for it: its printing must sit within a cap of pHash bits of the scan and beat
    // every other neighbouring set's printing by AlternateReadMinHashAdvantage. A confusable-glyph swap
    // ("TOM" → TDM, "SO1" → SOI) is strong evidence on its own, so it gets the looser cap (right printings
    // measured 2–14 bits); a dropped/extra character guesses at a glyph, so it gets the tight one (right
    // printings 2–8; "TPR" read as "WR" → WAR landed an unrelated card at 14).
    internal const int SetCorrectionMaxDistance = 20;
    internal const int SetCorrectionMaxDistanceLengthEdit = 12;

    // Characters the collector-line OCR swaps for one another (the narrow serif "I" beside the "•" reads
    // as "1"; "O" as "0"; …). A set-code substitution is only considered within one of these groups.
    private static readonly string[] OcrConfusableGroups = ["1IL", "0OQD", "5S", "8B", "2Z", "6G", "7T", "4A"];

    /// <summary>
    /// Repairs OCR'd set codes that aren't real sets. The collector line's narrow glyphs get misread
    /// ("SOI" → "SO1") or swallowed by the bullet ("SOI • JP" → "SO"), and an unknown code can never
    /// resolve, which drops the scan to pHash — and for a foreign-language print that lands on an
    /// English reprint of the same art. For each read whose set isn't in the catalog, the known sets one
    /// OCR edit away (a confusable substitution, or a dropped/extra character) are tried with the read's
    /// collector number, and the one whose printing the scan's image matches clearly best replaces the
    /// read's set. Reads with a real set code, or with no clear winner, are returned unchanged.
    /// </summary>
    public IReadOnlyList<MtgPrintedIdentity> CorrectOcrSetCodes(IReadOnlyList<MtgPrintedIdentity> reads, ulong imageHash)
    {
        if (reads.Count == 0) return reads;
        using var ctx = _dbContextFactory.CreateDbContext();
        var known = _knownSetCodes ??= ctx.Cards.AsNoTracking().Select(c => c.SetCode).Distinct()
            .AsEnumerable().ToHashSet(StringComparer.OrdinalIgnoreCase);

        var corrected = new List<MtgPrintedIdentity>(reads.Count);
        foreach (var read in reads)
        {
            var neighbours = known.Contains(read.SetCode) ? []
                : known.Where(code => IsOcrNeighbour(read.SetCode.ToUpperInvariant(), code.ToUpperInvariant())).ToList();
            if (neighbours.Count == 0)
            {
                corrected.Add(read);
                continue;
            }

            var num = NormalizeCollectorNumber(read.CollectorNumber);
            var bySet = ctx.Cards.AsNoTracking()
                .Where(c => neighbours.Contains(c.SetCode) && c.ImageHash != null)
                .Select(c => new { c.SetCode, c.CollectorNumber, c.Name, c.ImageHash })
                .AsEnumerable()
                .Where(c => NormalizeCollectorNumber(c.CollectorNumber) == num)
                .GroupBy(c => c.SetCode, StringComparer.OrdinalIgnoreCase)
                .Select(g => (Set: g.Key, Name: g.First().Name,
                    Distance: g.Min(c => PerceptualHashService.HammingDistance(imageHash, c.ImageHash!.Value))))
                .OrderBy(s => s.Distance)
                .ToList();

            var best = bySet.FirstOrDefault();
            var runnerUp = bySet.Count > 1 ? bySet[1].Distance : int.MaxValue;
            var cap = best.Set?.Length == read.SetCode.Length ? SetCorrectionMaxDistance : SetCorrectionMaxDistanceLengthEdit;
            if (best.Set is not null && best.Distance <= cap
                && runnerUp - best.Distance >= AlternateReadMinHashAdvantage)
            {
                _logger.LogInformation("MTG OCR set code {Read} #{Number} corrected to {Set} (\"{Name}\", pHash {Distance}; next {RunnerUp})",
                    read.SetCode, read.CollectorNumber, best.Set, best.Name, best.Distance, runnerUp == int.MaxValue ? "none" : runnerUp);
                corrected.Add(read with { SetCode = best.Set.ToUpperInvariant() });
            }
            else
            {
                _logger.LogDebug("MTG OCR set code {Read} #{Number} is not a known set and no neighbour set matched the image ({Candidates})",
                    read.SetCode, read.CollectorNumber, string.Join(", ", bySet.Select(s => $"{s.Set}:{s.Distance}")));
                corrected.Add(read);
            }
        }

        // Two reads can now name the same printing; keep the first (best-ranked) of each.
        return corrected
            .GroupBy(r => (Set: r.SetCode.ToUpperInvariant(), Num: NormalizeCollectorNumber(r.CollectorNumber)))
            .Select(g => g.First() with { Votes = g.Sum(r => r.Votes) })
            .ToList();
    }

    // True when `code` is one OCR edit from `read`: a single confusable substitution, or one character
    // dropped from / added to the read. Both upper-case.
    internal static bool IsOcrNeighbour(string read, string code)
    {
        if (read == code) return false;
        if (read.Length == code.Length)
        {
            var diffs = Enumerable.Range(0, read.Length).Where(i => read[i] != code[i]).ToList();
            return diffs.Count == 1
                && OcrConfusableGroups.Any(g => g.Contains(read[diffs[0]]) && g.Contains(code[diffs[0]]));
        }
        var (shorter, longer) = read.Length < code.Length ? (read, code) : (code, read);
        if (longer.Length - shorter.Length != 1) return false;
        for (int i = 0; i < longer.Length; i++)
            if (longer.Remove(i, 1) == shorter) return true;
        return false;
    }

    private static CardMatch ToGroundTruthMatch(Card best)
    {
        return new CardMatch
        {
            Name = best.Name,
            SetCode = best.SetCode,
            SetName = best.SetName,
            CollectorNumber = best.CollectorNumber,
            Rarity = best.Rarity,
            ImageUri = best.ImageUris?.Normal ?? best.ImageUris?.Small,
            GameSpecificId = best.Id.ToString(),
            Language = best.Lang,
            LocalImagePath = best.LocalImagePath,
            Confidence = 100,
            Source = best,
        };
    }

    // Collector-number normalization for equality: trim, upper-case, strip leading zeros ("0066" → "66").
    // A number that is all zeros collapses to "0".
    private static string NormalizeCollectorNumber(string? cn)
    {
        var t = (cn ?? "").Trim().ToUpperInvariant().TrimStart('0');
        return t.Length == 0 && !string.IsNullOrEmpty(cn?.Trim()) ? "0" : t;
    }

    private CardMatch? LookupCard(Guid cardId, double? confidence = null)
    {
        var card = _readContext.Cards.AsNoTracking().FirstOrDefault(c => c.Id == cardId);
        if (card is null) return null;

        return new CardMatch
        {
            Name = card.Name,
            SetCode = card.SetCode,
            SetName = card.SetName,
            CollectorNumber = card.CollectorNumber,
            Rarity = card.Rarity,
            ImageUri = card.ImageUris?.Normal ?? card.ImageUris?.Small,
            GameSpecificId = card.Id.ToString(),
            Language = card.Lang,
            LocalImagePath = card.LocalImagePath,
            Confidence = confidence,
            Source = card
        };
    }

    public void RecordCorrection(ulong scanHash, string correctCardId, ulong? artScanHash = null)
    {
        _logger.LogInformation("Recording correction: hash {Hash:X16} (art: {ArtHash:X16}) → card {CardId}", scanHash, artScanHash, correctCardId);
        using var ctx = _dbContextFactory.CreateDbContext();

        // Look up identifying fields so the correction survives data refreshes
        var card = ctx.Cards.AsNoTracking()
            .Where(c => c.Id == Guid.Parse(correctCardId))
            .Select(c => new { c.Name, c.SetCode, c.CollectorNumber })
            .FirstOrDefault();

        // Provider-agnostic upsert — the old INSERT OR REPLACE was SQLite-only (and needed hand-built
        // NULL literals to dodge EF's DBNull mapping); it threw on the web app's SQL Server catalog, so
        // MTG corrections stopped persisting once matching moved server-side. The identifying columns
        // (name/set/number) let the correction survive a catalog refresh (card ids change).
        OmniCard.Data.Catalogs.HashCorrectionUpsert.Upsert(ctx, scanHash, correctCardId, artScanHash, row =>
        {
            row.CardName = card?.Name;
            row.SetCode = card?.SetCode;
            row.CollectorNumber = card?.CollectorNumber;
        });

        // Invalidate cache
        _correctionsCache = null;
    }

    private void RelinkOrphanedCorrections()
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        var corrections = ctx.HashCorrections.ToList();
        if (corrections.Count == 0) return;

        var relinked = 0;
        var removed = 0;

        foreach (var correction in corrections)
        {
            // Check if the current card ID still exists
            var exists = ctx.Cards.Any(c => c.Id == Guid.Parse(correction.CorrectCardId));
            if (exists) continue;

            // Try to re-link using identifying fields
            if (correction.CardName is not null && correction.SetCode is not null && correction.CollectorNumber is not null)
            {
                var newCard = ctx.Cards
                    .AsNoTracking()
                    .Where(c => c.Name == correction.CardName
                             && c.SetCode == correction.SetCode
                             && c.CollectorNumber == correction.CollectorNumber)
                    .Select(c => new { c.Id })
                    .FirstOrDefault();

                if (newCard is not null)
                {
                    correction.CorrectCardId = newCard.Id.ToString();
                    relinked++;
                    _logger.LogInformation("Re-linked correction #{Id}: {Name} [{Set} #{Num}] → {NewId}",
                        correction.Id, correction.CardName, correction.SetCode, correction.CollectorNumber, newCard.Id);
                    continue;
                }
            }

            // Can't re-link — remove the orphaned correction
            ctx.HashCorrections.Remove(correction);
            removed++;
            _logger.LogWarning("Removed orphaned correction #{Id} (card {CardId}, name: {Name})",
                correction.Id, correction.CorrectCardId, correction.CardName ?? "(unknown)");
        }

        if (relinked > 0 || removed > 0)
        {
            ctx.SaveChanges();
            _correctionsCache = null;
            _logger.LogInformation("Correction maintenance: {Relinked} re-linked, {Removed} removed", relinked, removed);
        }
    }

    /// <summary>
    /// Searches the Scryfall catalog using the full
    /// <see href="https://scryfall.com/docs/syntax">Scryfall search syntax</see>: colours (<c>c:</c>)
    /// and identity (<c>id:</c>), types (<c>t:</c>), oracle text (<c>o:</c>), mana value (<c>cmc>=7</c>),
    /// power/toughness/loyalty (<c>pow>=5</c>), mana cost (<c>m:</c>), keywords (<c>kw:</c>), rarity
    /// (<c>r>=rare</c>), sets (<c>s:</c>, <c>st:</c>), artist/flavor/watermark, borders/frames,
    /// prices (<c>usd&lt;1</c>), format legality (<c>f:modern</c>, <c>banned:</c>), <c>is:</c>/<c>has:</c>
    /// flags, dates (<c>year>=2020</c>), plus boolean logic — <c>-</c> negation, <c>or</c>, parentheses,
    /// <c>!</c> exact name — and result directives (<c>order:</c>, <c>direction:</c>, <c>unique:</c>).
    /// See <see cref="MtgSearchSchema"/> for the full field list.
    ///
    /// Query evaluation runs a sound SQL prefilter (safe column predicates) to narrow the catalog, then
    /// an exact in-memory pass (<see cref="ScryfallCardFilter"/>) that implements the full semantics for
    /// list/JSON/numeric-text fields SQL can't compare portably.
    /// </summary>
    public List<CardMatch> SearchCards(string query, int maxResults = 20)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        _logger.LogDebug("Searching cards with query: {Query} (max: {MaxResults})", query, maxResults);
        var parsed = ScryfallQueryParser.ParseFilter(query, MtgSearchSchema.Catalog);
        var (filter, directives) = ScryfallCardFilter.ExtractDirectives(parsed);

        // Per-call context: this runs on request threads and DbContext is not thread-safe, so the
        // shared _readContext would throw under concurrent searches (fast typing → overlapping requests).
        using var ctx = _dbContextFactory.CreateDbContext();
        IQueryable<Card> cards = ctx.Cards.AsNoTracking();
        var prefilter = filter is null ? null : ScryfallCardFilter.BuildSqlPrefilter(filter);
        if (prefilter is not null)
            cards = cards.Where(prefilter);

        // Stream in name order (indexed) so simple queries short-circuit without buffering the catalog.
        IEnumerable<Card> stream = cards.OrderBy(c => c.Name).AsEnumerable();
        if (filter is not null)
            stream = stream.Where(c => ScryfallCardFilter.Matches(c, filter));
        stream = ScryfallCardFilter.ApplyUnique(stream, directives.Unique);
        if (directives.Order is not null || directives.Descending)
            stream = ScryfallCardFilter.ApplyOrder(stream, directives);

        var results = stream.Take(maxResults).ToList();
        _logger.LogDebug("Search returned {Count} results for query: {Query}", results.Count, query);
        return results.Select(c => new CardMatch
        {
            Name = c.Name,
            SetCode = c.SetCode,
            SetName = c.SetName,
            CollectorNumber = c.CollectorNumber,
            Rarity = c.Rarity,
            ImageUri = c.ImageUris?.Normal ?? c.ImageUris?.Small,
            GameSpecificId = c.Id.ToString(),
            Language = c.Lang,
            LocalImagePath = c.LocalImagePath,
            Source = c
        }).ToList();
    }

    public List<CardMatch> GetPrintings(string cardName)
    {
        if (string.IsNullOrWhiteSpace(cardName))
            return [];

        using var ctx = _dbContextFactory.CreateDbContext();
        var results = ctx.Cards
            .AsNoTracking()
            .Where(c => c.Name == cardName)
            .OrderBy(c => c.SetName)
            .ThenBy(c => c.CollectorNumber)
            .ToList();

        return results.Select(c => new CardMatch
        {
            Name = c.Name,
            SetCode = c.SetCode,
            SetName = c.SetName,
            CollectorNumber = c.CollectorNumber,
            Rarity = c.Rarity,
            ImageUri = c.ImageUris?.Normal ?? c.ImageUris?.Small,
            GameSpecificId = c.Id.ToString(),
            Language = c.Lang,
            LocalImagePath = c.LocalImagePath,
            Source = c
        }).ToList();
    }

    public Task DownloadBulkDataAsync(IProgress<string>? progress = null, CancellationToken ct = default)
        => RunBulkImportAsync(pricesOnly: false, progress, ct);

    private async Task RunBulkImportAsync(bool pricesOnly, IProgress<string>? progress, CancellationToken ct)
    {
        _logger.LogInformation("Starting Scryfall bulk data download");
        var sw = Stopwatch.StartNew();

        var client = _httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OmniCard/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        // 1. Get the bulk data download URI. default_cards holds English (plus cards printed in only one
        //    language); every other language's printings are only in the much larger all_cards file, so
        //    a full download switches to it when a non-English language is selected. Prices come from
        //    default_cards regardless — non-English printings carry no prices of their own.
        var languages = EffectiveLanguages();
        var bulkType = !pricesOnly && languages.Any(l => l != CardLanguages.English) ? "all_cards" : "default_cards";
        progress?.Report("Fetching bulk data info...");
        _logger.LogDebug("Fetching {BulkType} bulk data metadata from Scryfall API (languages: {Languages})",
            bulkType, string.Join(",", languages));
        using var bulkDataResponse = await client.GetAsync(
            $"https://api.scryfall.com/bulk-data/{bulkType}", ct);
        bulkDataResponse.EnsureSuccessStatusCode();
        var bulkData = await bulkDataResponse.Content.ReadFromJsonAsync<BulkDataInfo>(ScryfallJsonOptions, ct)
            ?? throw new InvalidOperationException("Failed to fetch bulk data info from Scryfall.");
        _logger.LogInformation("Bulk data download URI obtained: {Uri}", bulkData.JsonlDownloadUri);

        // 2. Stream the card data (gzip-compressed JSON-Lines: one Card object per line)
        progress?.Report(bulkType == "all_cards"
            ? $"Downloading all-language card data ({string.Join(", ", languages.Order())})..."
            : "Downloading card data...");
        using var cardResponse = await client.GetAsync(bulkData.JsonlDownloadUri,
            HttpCompletionOption.ResponseHeadersRead, ct);
        cardResponse.EnsureSuccessStatusCode();
        using var stream = await cardResponse.Content.ReadAsStreamAsync(ct);
        using var gzipStream = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzipStream);

        // 3. Upsert into database (preserves ImageHash / HashedIllustrationId)
        await using var importContext = _dbContextFactory.CreateDbContext();
        importContext.Database.EnsureCreated();

        // Load existing IDs so we know which cards to update vs insert
        var existingIds = (await importContext.Cards
            .Select(c => c.Id)
            .ToListAsync(ct))
            .ToHashSet();

        var inserted = 0;
        var updated = 0;
        var batch = new List<Card>(1000);
        var seenIds = new HashSet<Guid>();
        // Every language in the file, selected or not — how a language Scryfall adds gets noticed.
        var sourceLanguages = new HashSet<string>(StringComparer.Ordinal);
        _discoveredLanguages = [];

        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            var card = JsonSerializer.Deserialize<Card>(line, ScryfallJsonOptions);
            if (card is null) continue;

            if (!string.IsNullOrEmpty(card.Lang))
                sourceLanguages.Add(card.Lang);

            // Filter by the selected languages
            if (!languages.Contains(card.Lang))
                continue;

            seenIds.Add(card.Id);
            FlattenFrontFace(card);
            batch.Add(card);

            if (batch.Count >= 1000)
            {
                var (ins, upd) = await UpsertBatchAsync(importContext, batch, existingIds, pricesOnly, ct);
                inserted += ins;
                updated += upd;
                batch.Clear();
                progress?.Report($"Processed {inserted + updated} cards ({inserted} new, {updated} updated)...");
            }
        }

        if (batch.Count > 0)
        {
            var (ins, upd) = await UpsertBatchAsync(importContext, batch, existingIds, pricesOnly, ct);
            inserted += ins;
            updated += upd;
        }

        // New languages: default_cards only holds a language's cards when they have no English printing,
        // so also ask Scryfall directly for any card outside the languages we know.
        sourceLanguages.UnionWith(await FindUnlistedLanguagesAsync(client, sourceLanguages, ct));
        var known = CardLanguages.ForGame(CardGame.Mtg);
        _discoveredLanguages = sourceLanguages.Where(l => CardLanguages.IsValidCode(l) && !known.Contains(l)).Order().ToList();
        if (_discoveredLanguages.Count > 0)
            _logger.LogInformation("Scryfall serves card languages not in the built-in list: {Languages}",
                string.Join(", ", _discoveredLanguages));

        // Un-ticked languages: drop non-English rows this full download no longer delivered (English rows
        // are never pruned — existing behaviour keeps them even if Scryfall retires one).
        if (!pricesOnly)
        {
            var pruned = await PruneUnseenNonEnglishAsync(importContext, seenIds, ct);
            if (pruned > 0)
            {
                _logger.LogInformation("Pruned {Count} non-English MTG printings no longer selected", pruned);
                progress?.Report($"Removed {pruned} printings in languages no longer selected...");
            }
        }

        // Swap read context to pick up new data and invalidate hash cache
        if (!pricesOnly)
        {
            var oldContext = _readContext;
            _readContext = _dbContextFactory.CreateDbContext();
            _hashCache = null;
            _artHashCache = null;
            _listReprintCache = null;
            _nameIndex = null;
            _hashSetLookup = null;
            _hashCollectorNumberLookup = null;
            _knownSetCodes = null;
            _symbolHashCache = null;
            oldContext.Dispose();
        }

        sw.Stop();
        _logger.LogInformation("Bulk data download complete: {Inserted} new, {Updated} updated in {ElapsedSec:F1}s", inserted, updated, sw.Elapsed.TotalSeconds);
        progress?.Report($"Download complete — {inserted} new, {updated} updated.");

        // Re-link orphaned corrections whose card IDs no longer exist
        if (!pricesOnly)
            RelinkOrphanedCorrections();

        // Auto-hash records needing it (incremental: new cards, plus existing cards whose
        // IllustrationId changed in this refresh). The query is a no-op when nothing needs hashing.
        if (!pricesOnly)
        {
            _logger.LogInformation("Auto-computing hashes for new/changed cards ({Count} inserted this run)", inserted);
            await ComputeImageHashesAsync(forceAll: false, progress, ct);
        }
    }

    /// <summary>
    /// Asks Scryfall for any printing in a language outside <see cref="CardLanguages.ForGame"/> and
    /// <paramref name="alsoKnown"/> (<c>-lang:en -lang:ja …</c>, all languages, every print) and returns
    /// the languages those printings are in. Usually a single request that finds nothing (404). Repeats
    /// with each found language excluded, so several new languages are all picked up. Failures are
    /// logged and swallowed — discovery never fails a catalog refresh.
    /// </summary>
    private async Task<IReadOnlyCollection<string>> FindUnlistedLanguagesAsync(HttpClient client, IReadOnlyCollection<string> alsoKnown, CancellationToken ct)
    {
        var excluded = new HashSet<string>(CardLanguages.ForGame(CardGame.Mtg).Concat(alsoKnown), StringComparer.Ordinal);
        var found = new List<string>();
        try
        {
            for (var round = 0; round < 5; round++)
            {
                var query = string.Join(' ', excluded.Where(CardLanguages.IsValidCode).Order().Select(l => $"-lang:{l}"));
                var url = "https://api.scryfall.com/cards/search?unique=prints&include_multilingual=true&q="
                    + Uri.EscapeDataString(query);
                using var response = await client.GetAsync(url, ct);
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound) break; // no such cards
                response.EnsureSuccessStatusCode();

                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var langs = doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                    ? data.EnumerateArray()
                        .Select(c => c.TryGetProperty("lang", out var l) ? l.GetString() : null)
                        .OfType<string>()
                        .Where(l => CardLanguages.IsValidCode(l) && !excluded.Contains(l))
                        .Distinct()
                        .ToList()
                    : [];
                if (langs.Count == 0) break;
                found.AddRange(langs);
                excluded.UnionWith(langs);
                await Task.Delay(100, ct); // Scryfall asks for 50–100 ms between requests
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not check Scryfall for new card languages");
        }
        return found;
    }

    private static async Task<int> PruneUnseenNonEnglishAsync(ScryfallDbContext context, HashSet<Guid> seenIds, CancellationToken ct)
    {
        var stale = (await context.Cards
                .Where(c => c.Lang != CardLanguages.English)
                .Select(c => c.Id)
                .ToListAsync(ct))
            .Where(id => !seenIds.Contains(id))
            .ToList();
        foreach (var chunk in stale.Chunk(500))
            await context.Cards.Where(c => chunk.Contains(c.Id)).ExecuteDeleteAsync(ct);
        return stale.Count;
    }

    public async Task UpdatePricesAsync(IProgress<PriceUpdateProgress>? progress = null, CancellationToken ct = default)
    {
        await using (var ctx = _dbContextFactory.CreateDbContext())
        {
            if (!await ctx.Cards.AnyAsync(ct))
            {
                _logger.LogInformation("Skipping MTG price refresh: card database is empty (run a full data download first)");
                return;
            }
        }

        // MTG prices come as one daily bulk file; refresh applies only price fields to existing
        // cards (no inserts, no hashing). Bridges the string progress into PriceUpdateProgress.
        var bridge = progress is null
            ? null
            : new Progress<string>(msg => progress.Report(new PriceUpdateProgress(CardGame.Mtg, null, 0, 0, msg)));
        await RunBulkImportAsync(pricesOnly: true, bridge, ct);
        await UpdateTcgLowPricesAsync(progress, ct);
    }

    /// <summary>TCGCSV's Magic category — the source of MTG low prices (Scryfall only carries market).</summary>
    internal const int MtgTcgCsvCategoryId = 1;

    // Scryfall has no low price, so the price refresh also reads TCGCSV's Magic prices and stores each
    // printing's TCGplayer low by its TcgplayerId. Best-effort: a TCGCSV outage keeps the old lows and
    // never fails the (already applied) market-price refresh.
    private async Task UpdateTcgLowPricesAsync(IProgress<PriceUpdateProgress>? progress, CancellationToken ct)
    {
        try
        {
            var client = _httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("OmniCard/1.0");
            var groups = await TcgCsvCatalogClient.FetchGroupsAsync(client, MtgTcgCsvCategoryId, ct);
            var rows = await TcgCsvCatalogClient.FetchPriceRowsAsync(client, MtgTcgCsvCategoryId, groups, _logger,
                (done, total) => progress?.Report(new PriceUpdateProgress(CardGame.Mtg, null, done, total,
                    $"MTG low prices: {done}/{total} groups")), ct);

            await using var context = _dbContextFactory.CreateDbContext();
            var updated = ApplyTcgLowPrices(context, rows);
            _logger.LogInformation("MTG low prices updated from TCGCSV: {Updated} cards changed", updated);
            progress?.Report(new PriceUpdateProgress(CardGame.Mtg, null, 0, 0, $"MTG low prices updated ({updated} cards)"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "MTG low-price refresh from TCGCSV failed; keeping the previous low prices");
        }
    }

    /// <summary>Writes TCGCSV low prices (product id → price rows) onto every printing whose
    /// <see cref="Card.TcgplayerId"/> they cover: the "Normal" row's low as <see cref="Card.TcgLowPrice"/>,
    /// the "Foil" row's as <see cref="Card.TcgFoilLowPrice"/>. Only changed rows are written, through
    /// key-only stubs so the (large) card rows never have to be loaded. Returns the number changed.</summary>
    internal static int ApplyTcgLowPrices(ScryfallDbContext context, IReadOnlyDictionary<int, List<TcgCsvPrice>> rows)
    {
        static decimal? Low(List<TcgCsvPrice> productRows, string subType) => productRows
            .FirstOrDefault(r => string.Equals(r.SubTypeName, subType, StringComparison.OrdinalIgnoreCase))?.LowPrice;

        var current = context.Cards.AsNoTracking()
            .Where(c => c.TcgplayerId != null)
            .Select(c => new { c.Id, c.TcgplayerId, c.TcgLowPrice, c.TcgFoilLowPrice })
            .ToList();

        var changed = 0;
        foreach (var chunk in current.Chunk(500))
        {
            foreach (var card in chunk)
            {
                if (!rows.TryGetValue(card.TcgplayerId!.Value, out var productRows)) continue;
                var low = Low(productRows, "Normal");
                var foilLow = Low(productRows, "Foil");
                if (low == card.TcgLowPrice && foilLow == card.TcgFoilLowPrice) continue;

                var stub = new Card { Id = card.Id, TcgLowPrice = card.TcgLowPrice, TcgFoilLowPrice = card.TcgFoilLowPrice };
                context.Cards.Attach(stub);
                stub.TcgLowPrice = low;
                stub.TcgFoilLowPrice = foilLow;
                changed++;
            }
            context.SaveChanges();
            context.ChangeTracker.Clear();
        }
        return changed;
    }

    public Dictionary<string, decimal> GetLowPrices(IEnumerable<string> gameCardIds, bool isFoil)
    {
        var ids = gameCardIds
            .Where(id => Guid.TryParse(id, out _))
            .Select(Guid.Parse)
            .Distinct()
            .ToList();
        if (ids.Count == 0)
            return [];

        using var ctx = _dbContextFactory.CreateDbContext();
        var result = new Dictionary<string, decimal>(ids.Count);
        foreach (var chunk in ids.Chunk(500))
        {
            var rows = ctx.Cards.AsNoTracking()
                .Where(c => chunk.Contains(c.Id))
                .Select(c => new { c.Id, c.TcgLowPrice, c.TcgFoilLowPrice })
                .ToList();
            foreach (var row in rows)
            {
                var price = isFoil ? row.TcgFoilLowPrice ?? row.TcgLowPrice : row.TcgLowPrice ?? row.TcgFoilLowPrice;
                if (price.HasValue)
                    result[row.Id.ToString()] = price.Value;
            }
        }
        return result;
    }

    private async Task<(int Inserted, int Updated)> UpsertBatchAsync(
        ScryfallDbContext context, List<Card> batch, HashSet<Guid> existingIds, bool pricesOnly, CancellationToken ct)
    {
        var newCards = new List<Card>();
        var existingCardIds = new List<Guid>();

        foreach (var card in batch)
        {
            if (existingIds.Contains(card.Id))
                existingCardIds.Add(card.Id);
            else
                newCards.Add(card);
        }

        // Update existing cards.
        // - Prices-only refresh: touch only the Prices column (cheap daily update).
        // - Full download: refresh every Scryfall-owned field so upstream data changes
        //   (name/text/image URIs/set metadata/legalities/illustration, etc.) actually land,
        //   while preserving the locally-computed columns that never come from Scryfall.
        if (existingCardIds.Count > 0)
        {
            var tracked = await context.Cards
                .Where(c => existingCardIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, ct);

            foreach (var card in batch)
            {
                if (!tracked.TryGetValue(card.Id, out var existing))
                    continue;

                if (pricesOnly)
                {
                    existing.Prices = card.Prices;
                    continue;
                }

                // Preserve locally-computed columns (absent from Scryfall's JSON).
                var imageHash = existing.ImageHash;
                var artHash = existing.ArtHash;
                var hashedIllustrationId = existing.HashedIllustrationId;
                var localImagePath = existing.LocalImagePath;
                var tcgLowPrice = existing.TcgLowPrice;
                var tcgFoilLowPrice = existing.TcgFoilLowPrice;

                // Copy all mapped scalar + JSON-converted properties in one shot,
                // so newly added Card fields refresh automatically without touching this code.
                context.Entry(existing).CurrentValues.SetValues(card);

                // Owned JSON navigations aren't covered by SetValues — assign explicitly.
                existing.ImageUris = card.ImageUris;
                existing.Prices = card.Prices;
                existing.Preview = card.Preview;

                // Restore the preserved local columns (SetValues nulled them from the incoming card).
                // Keeping HashedIllustrationId while IllustrationId may have changed lets the
                // incremental hash pass below detect art changes and recompute.
                existing.ImageHash = imageHash;
                existing.ArtHash = artHash;
                existing.HashedIllustrationId = hashedIllustrationId;
                existing.LocalImagePath = localImagePath;
                existing.TcgLowPrice = tcgLowPrice;
                existing.TcgFoilLowPrice = tcgFoilLowPrice;
            }

            await context.SaveChangesAsync(ct);
            context.ChangeTracker.Clear();
        }

        // Prices-only refresh does not insert new cards (that is the full download's job).
        if (!pricesOnly && newCards.Count > 0)
        {
            foreach (var card in newCards)
                MapAllParts(card);

            context.Cards.AddRange(newCards);
            await context.SaveChangesAsync(ct);
            context.ChangeTracker.Clear();

            foreach (var card in newCards)
                existingIds.Add(card.Id);
        }

        return (pricesOnly ? 0 : newCards.Count, existingCardIds.Count);
    }

    public async Task ComputeImageHashesAsync(bool forceAll = false, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        _logger.LogInformation("Starting image hash computation (forceAll: {ForceAll})", forceAll);
        var sw = Stopwatch.StartNew();

        await using var context = _dbContextFactory.CreateDbContext();

        // forceAll: re-download art and recompute ALL hashes
        // incremental: only cards missing a hash or with changed art
        // Non-English cards Scryfall has no real scan of are skipped: their placeholder image would hash
        // as garbage. They stay reachable via FindLanguageVariant (the English match remaps to them).
        var query = context.Cards.Where(c => c.ImageUris != null
            && (c.Lang == CardLanguages.English || (c.ImageStatus != "placeholder" && c.ImageStatus != "missing")));
        if (!forceAll)
            query = query.Where(c => c.ImageHash == null || c.ArtHash == null || c.IllustrationId != c.HashedIllustrationId);

        var cards = await query
            .Select(c => new { c.Id, c.IllustrationId, c.SetCode, c.CollectorNumber, c.Lang, c.ImageUris!.Small, c.ImageUris!.Normal })
            .ToListAsync(ct);

        _logger.LogInformation("Found {Count} cards requiring hash computation", cards.Count);

        // Group by (IllustrationId, language) — hash one representative per unique illustration per
        // language. Languages share an IllustrationId, but a Japanese card's printed text changes its
        // whole-card hash, so each language needs its own image.
        var groups = cards
            .GroupBy(c => (Illustration: c.IllustrationId ?? Guid.NewGuid(), c.Lang)) // null IllustrationId = unique group each
            .Select(g => new
            {
                IllustrationId = g.First().IllustrationId,
                Representative = g.First(),
                AllCards = g.ToList(),
            })
            .ToList();

        _logger.LogInformation("Grouped into {GroupCount} unique illustrations from {CardCount} cards", groups.Count, cards.Count);
        progress?.Report($"Computing hashes for {groups.Count} unique illustrations ({cards.Count} cards)...");

        var client = _httpClientFactory.CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OmniCard/1.0");

        // Scryfall asks for <=10 requests/second; use a semaphore to throttle
        using var throttle = new SemaphoreSlim(8);
        var completed = 0;
        var failed = 0;

        // Process in parallel batches, save to DB every 100 illustrations
        var results = new List<(Guid? IllustrationId, List<(Guid Id, string SetCode, string CollectorNumber, string Lang)> Cards, ulong Hash, ulong[] ArtHashes)>();
        var saveLock = new object();

        await Parallel.ForEachAsync(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = 8,
            CancellationToken = ct
        }, async (group, token) =>
        {
            var rep = group.Representative;
            var imageUrl = rep.Normal ?? rep.Small;
            if (imageUrl is null)
            {
                Interlocked.Increment(ref failed);
                return;
            }

            try
            {
                await throttle.WaitAsync(token);
                try
                {
                    using var response = await client.GetAsync(imageUrl, token);
                    response.EnsureSuccessStatusCode();
                    var imageBytes = await response.Content.ReadAsByteArrayAsync(token);

                    // Save art to disk for the representative
                    var artFullPath = GetLocalArtFullPath(rep.SetCode, rep.CollectorNumber, rep.Lang);
                    var artDir = Path.GetDirectoryName(artFullPath)!;
                    Directory.CreateDirectory(artDir);
                    await File.WriteAllBytesAsync(artFullPath, imageBytes, token);

                    // Compute full-card hash
                    using var buffer = new MemoryStream(imageBytes);
                    var hash = _hashService.ComputeHash(buffer);

                    // Compute art-region hash (best of all crop regions)
                    buffer.Position = 0;
                    var artHashes = _hashService.ComputeArtHash(buffer, ArtCropRegions);

                    var cardInfos = group.AllCards
                        .Select(c => (c.Id, c.SetCode, c.CollectorNumber, c.Lang))
                        .ToList();

                    lock (saveLock)
                    {
                        results.Add((group.IllustrationId, cardInfos, hash, artHashes));
                    }
                }
                finally
                {
                    throttle.Release();
                    // Brief delay to respect Scryfall rate limits
                    await Task.Delay(50, token);
                }
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Failed to process illustration for card {CardId}", rep.Id);
                Interlocked.Increment(ref failed);
            }

            var done = Interlocked.Increment(ref completed);
            if (done % 100 == 0)
                progress?.Report($"Processed {done}/{groups.Count} illustrations ({failed} failed)...");

            // Flush to DB periodically
            List<(Guid? IllustrationId, List<(Guid Id, string SetCode, string CollectorNumber, string Lang)> Cards, ulong Hash, ulong[] ArtHashes)>? toSave = null;
            lock (saveLock)
            {
                if (results.Count >= 100)
                {
                    toSave = [.. results];
                    results.Clear();
                }
            }

            if (toSave is not null)
                await SaveArtHashBatchAsync(toSave, ct);
        });

        // Save remaining
        if (results.Count > 0)
            await SaveArtHashBatchAsync(results, ct);

        // Refresh read context and invalidate hash cache
        var oldContext = _readContext;
        _readContext = _dbContextFactory.CreateDbContext();
        _hashCache = null;
        _artHashCache = null;
        _listReprintCache = null;
        _nameIndex = null;
        _hashSetLookup = null;
        _hashCollectorNumberLookup = null;
        _symbolHashCache = null;
        oldContext.Dispose();

        // Phase 2: Set symbol hash computation
        progress?.Report("Computing set symbol hashes...");
        await ComputeSymbolHashesAsync(forceAll, ct);

        sw.Stop();
        _logger.LogInformation("Hash computation complete: {Processed} illustrations, {Failed} failed in {ElapsedSec:F1}s", completed - failed, failed, sw.Elapsed.TotalSeconds);
        progress?.Report($"Done \u2014 processed {completed - failed} illustrations ({failed} failed).");
    }

    private async Task SaveArtHashBatchAsync(
        List<(Guid? IllustrationId, List<(Guid Id, string SetCode, string CollectorNumber, string Lang)> Cards, ulong Hash, ulong[] ArtHashes)> batch,
        CancellationToken ct)
    {
        await using var context = _dbContextFactory.CreateDbContext();
        foreach (var (illustrationId, cards, hash, artHashes) in batch)
        {
            // Pick the best art hash — use the first (modern frame) as default
            // since Scryfall reference images use modern framing
            ulong? bestArtHash = artHashes.Length > 0 ? artHashes[0] : null;

            var repCard = cards[0];
            var artRelativePath = GetLocalArtRelativePath(repCard.SetCode, repCard.CollectorNumber, repCard.Lang);

            foreach (var (id, _, _, _) in cards)
            {
                // All cards in the group point to the same art file (the representative's)
                await context.Cards
                    .Where(c => c.Id == id)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(c => c.ImageHash, hash)
                        .SetProperty(c => c.ArtHash, bestArtHash)
                        .SetProperty(c => c.HashedIllustrationId, illustrationId)
                        .SetProperty(c => c.LocalImagePath, artRelativePath), ct);
            }
        }
    }

    private async Task ComputeSymbolHashesAsync(bool forceAll, CancellationToken ct)
    {
        var allSetCodes = _readContext.Cards
            .AsNoTracking()
            .Select(c => c.SetCode)
            .Distinct()
            .ToList();

        // Sets that already have a hash don't need recomputing — RasterizeSymbolAsync's own
        // disk cache (and missing-symbol marker) already avoids network calls, but skipping
        // known-hashed sets entirely also avoids the wasted per-set DB write every rescan.
        var existingHashes = LoadSymbolHashCache();
        var setCodes = forceAll
            ? allSetCodes
            : [.. allSetCodes.Where(c => !existingHashes.ContainsKey(c))];

        _logger.LogInformation("Computing symbol hashes for {Count} sets ({SkippedCount} already cached)", setCodes.Count, allSetCodes.Count - setCodes.Count);

        await using var context = _dbContextFactory.CreateDbContext();
        var computed = 0;

        foreach (var setCode in setCodes)
        {
            if (ct.IsCancellationRequested) break;

            try
            {
                var png = await _symbolCache.RasterizeSymbolAsync(setCode);
                if (png is null) continue;

                using var ms = new MemoryStream(png);
                var hash = _hashService.ComputeHash(ms);

                // An EF upsert rather than SQLite's INSERT OR REPLACE, which SQL Server rejects (every
                // symbol hash used to fail there and nothing was stored).
                var row = await context.SetSymbolHashes.FindAsync([setCode], ct);
                if (row is null)
                    context.SetSymbolHashes.Add(new SetSymbolHash { SetCode = setCode, ImageHash = hash });
                else
                    row.ImageHash = hash;
                await context.SaveChangesAsync(ct);
                computed++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to compute symbol hash for {SetCode}", setCode);
            }
        }

        _symbolHashCache = null; // Invalidate cache
        _logger.LogInformation("Computed {Count} set symbol hashes", computed);
    }

    public Dictionary<string, ulong> GetSymbolHashes() => LoadSymbolHashCache();

    private Dictionary<string, ulong> LoadSymbolHashCache()
    {
        if (_symbolHashCache is null)
        {
            using var ctx = _dbContextFactory.CreateDbContext();
            _symbolHashCache = ctx.SetSymbolHashes
                .AsNoTracking()
                .ToDictionary(s => s.SetCode, s => s.ImageHash);
            _logger.LogInformation("Symbol hash cache loaded with {Count} entries", _symbolHashCache.Count);
        }
        return _symbolHashCache;
    }

    internal static void FlattenFrontFace(Card card)
    {
        if (card.CardFaces is not { Count: > 0 })
            return;

        var front = card.CardFaces[0];
        card.ManaCost ??= front.ManaCost;
        card.OracleText ??= front.OracleText;
        card.Colors ??= front.Colors;
        card.ColorIndicator ??= front.ColorIndicator;
        card.Power ??= front.Power;
        card.Toughness ??= front.Toughness;
        card.Loyalty ??= front.Loyalty;
        card.Defense ??= front.Defense;
        card.FlavorText ??= front.FlavorText;
        card.Artist ??= front.Artist;
        card.IllustrationId ??= front.IllustrationId;
        card.ImageUris ??= front.ImageUris;
        card.Watermark ??= front.Watermark;
        card.PrintedName ??= front.PrintedName;
        card.PrintedTypeLine ??= front.PrintedTypeLine;
        card.PrintedText ??= front.PrintedText;

        if (card.ArtistIds is null && front.ArtistId.HasValue)
            card.ArtistIds = [front.ArtistId.Value];

        card.CardFaces = null;
    }

    internal static void MapAllParts(Card card)
    {
        if (card.AllParts is not { Count: > 0 })
            return;

        foreach (var entry in card.AllParts)
        {
            card.RelatedCards.Add(new RelatedCard
            {
                CardId = card.Id,
                ScryfallId = entry.Id,
                Component = entry.Component,
                Name = entry.Name,
                TypeLine = entry.TypeLine,
                Uri = entry.Uri
            });
        }

        card.AllParts = null;
    }

    public decimal? GetCurrentPrice(string gameCardId, bool isFoil)
    {
        if (!Guid.TryParse(gameCardId, out var id))
            return null;

        return GetCurrentPrices([gameCardId], isFoil).TryGetValue(gameCardId, out var price) ? price : null;
    }

    public Dictionary<string, decimal> GetCurrentPrices(IEnumerable<string> gameCardIds, bool isFoil)
    {
        var ids = gameCardIds
            .Where(id => Guid.TryParse(id, out _))
            .Select(Guid.Parse)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
            return [];

        using var ctx = _dbContextFactory.CreateDbContext();
        var result = new Dictionary<string, decimal>(ids.Count);

        // Chunk to stay within SQLite parameter limits
        foreach (var chunk in ids.Chunk(500))
        {
            var rows = ctx.Cards.AsNoTracking()
                .Where(c => chunk.Contains(c.Id))
                .Select(c => new { c.Id, c.Prices, c.Lang, c.SetCode, c.CollectorNumber })
                .ToList();

            // Non-English printings have no TCGplayer listing of their own (their prices are null), so
            // they're valued at their English sibling's price — the closest proxy available.
            var unpricedForeign = new List<(Guid Id, string SetCode, string CollectorNumber)>();
            foreach (var row in rows)
            {
                if (TryPrice(row.Prices, isFoil) is { } price)
                    result[row.Id.ToString()] = price;
                else if (row.Lang != CardLanguages.English)
                    unpricedForeign.Add((row.Id, row.SetCode, row.CollectorNumber));
            }

            if (unpricedForeign.Count > 0)
            {
                var sets = unpricedForeign.Select(r => r.SetCode).Distinct().ToList();
                var english = ctx.Cards.AsNoTracking()
                    .Where(c => c.Lang == CardLanguages.English && sets.Contains(c.SetCode))
                    .Select(c => new { c.SetCode, c.CollectorNumber, c.Prices })
                    .AsEnumerable()
                    .GroupBy(c => (c.SetCode, c.CollectorNumber))
                    .ToDictionary(g => g.Key, g => g.First().Prices);
                foreach (var (foreignId, setCode, number) in unpricedForeign)
                {
                    if (english.TryGetValue((setCode, number), out var prices) && TryPrice(prices, isFoil) is { } price)
                        result[foreignId.ToString()] = price;
                }
            }
        }

        return result;
    }

    private static decimal? TryPrice(Prices? prices, bool isFoil)
    {
        var priceStr = isFoil ? prices?.UsdFoil : prices?.Usd;
        return decimal.TryParse(priceStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var price) ? price : null;
    }

    public object? FindCardById(string gameCardId)
    {
        if (!Guid.TryParse(gameCardId, out var guid))
            return null;
        using var ctx = _dbContextFactory.CreateDbContext();
        return ctx.Cards.AsNoTracking().FirstOrDefault(c => c.Id == guid);
    }

    public void Dispose() => _readContext.Dispose();

    // English keeps its original path; other languages get a ".{lang}" suffix so a Japanese printing's
    // art doesn't overwrite the English file for the same (set, collector number).
    private static string ArtFileName(string collectorNumber, string? lang) =>
        string.IsNullOrEmpty(lang) || lang == CardLanguages.English ? $"{collectorNumber}.jpg" : $"{collectorNumber}.{lang}.jpg";

    private static string GetLocalArtRelativePath(string setCode, string collectorNumber, string? lang = null)
    {
        return $"art/{setCode}/{ArtFileName(collectorNumber, lang)}";
    }

    private string GetLocalArtFullPath(string setCode, string collectorNumber, string? lang = null)
    {
        return Path.Combine(_dataDirectory, "art", setCode, ArtFileName(collectorNumber, lang));
    }

    private class BulkDataInfo
    {
        // Scryfall's bulk-data API serves a gzip-compressed JSON-Lines file (one Card object
        // per line) at this URI — the older "download_uri" plain-JSON-array field is gone.
        public string JsonlDownloadUri { get; set; } = "";
    }
}
