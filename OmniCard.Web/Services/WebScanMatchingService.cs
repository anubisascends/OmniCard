using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.CardMatching.Games;
using OmniCard.Imaging;

namespace OmniCard.Web.Services;

/// <summary>
/// Server-side card-image matching for the web app. This is the port of the desktop
/// <c>CardService.AddFromStream</c> pipeline (pHash + MTG art hash + foil edge hash + per-game OCR
/// refinement + 180° rotation retry) with the desktop coupling (ScannedCards, temp files,
/// diagnostics, background task hand-off) stripped out — the OCR stages run inline here.
///
/// Matching stays single-game — the caller picks the game (the desktop's "never fall back across
/// games" rule). All catalog reads go through the already-registered read-only game services.
/// </summary>
public sealed class WebScanMatchingService : IScanMatcher
{
    // The concrete service (not IPerceptualHashService) for its Bitmap overloads: a scan is decoded
    // once and every hash is taken from that bitmap, instead of re-decoding the upload per hash and
    // PNG round-tripping each crop (which was ~75% of per-card matching time).
    private readonly PerceptualHashService _hashService;
    private readonly IOcrMatchingService _ocrService;
    private readonly Dictionary<CardGame, ICardGameService> _gameServices;
    private readonly ILogger<WebScanMatchingService> _logger;
    // The catalog art the Final Fantasy foil check compares a scan with (null: no check).
    private readonly CardImageCacheService? _cardImages;
    private readonly object _symbolLock = new();
    private bool _symbolsLoaded;

    // The per-game ICardGameService instances are singletons that each share ONE read-only DbContext
    // (their `_readContext`), which EF Core forbids using concurrently. The SPA uploads a whole scan
    // batch at once, so without this gate concurrent requests race that shared context into
    // "a second operation was started on this context instance" 500s. Serialize just the catalog
    // match — it's fast (in-memory hash caches + a few small queries); the expensive OCR stays
    // parallel, so batch throughput is barely affected.
    private readonly SemaphoreSlim _matchGate = new(1, 1);

    // The user's "Sets (art fallback)" selection is a HARD filter on the candidate pool — a scan that
    // doesn't resolve inside those sets gets no match. The one exception: OCR that reads the card's
    // printed identity (set code + collector number) at or above this confidence is trusted as ground
    // truth and is allowed to resolve to a printing OUTSIDE the chosen sets. Below it, the set filter
    // still binds, so an uncertain read can't drag in a wrong-set match.
    private const double OcrSetOverrideConfidence = 0.95;

    // A parsed Cyberpunk number read: as trusted as the other games' structured reads (below the set override).
    private const double CyberpunkReadConfidence = 0.9;

    // A parsed Lorcana collector line ("54/204 • EN • 1"), likewise.
    private const double LorcanaReadConfidence = 0.9;
    // The Digimon reader's numbers carry no confidence of their own: the catalog lookup and the art check decide.
    private const double DigimonReadConfidence = 0.9;

    /// <summary>The OCR input for a Digimon or Gundam card's voted number reads, or null when nothing was read.</summary>
    private static OcrMatchResult? DigimonOcr(IReadOnlyList<string> numbers) =>
        numbers.Count == 0 ? null : new OcrMatchResult
        {
            CollectorNumber = numbers[0],
            CollectorNumberConfidence = DigimonReadConfidence,
            CollectorTexts = numbers,
        };

    // A parsed Star Wars: Unlimited code line ("TWI • EN 080/257"), likewise.
    private const double StarWarsUnlimitedReadConfidence = 0.9;

    // Games whose matched printing sets the copy's finish when the printing is only made in foil (step 8b).
    private static readonly HashSet<CardGame> FoilOnlyPrintingGames = [CardGame.StarWarsUnlimited];

    // A parsed Pokémon code line ("POR EN 009/088"), likewise.
    private const double PokemonReadConfidence = 0.9;

    // MatchDiagnostics.DecisionPhase a game service reports when its collector-number read decided the match.
    private const string OcrCollectorNumberPhase = "OcrCollectorNumber";

    /// <summary>The effective set constraint for an OCR lookup: the user's chosen sets normally, but
    /// unconstrained (null) once the OCR read is confident enough (<see cref="OcrSetOverrideConfidence"/>)
    /// to override the "Sets (art fallback)" filter.</summary>
    private static IReadOnlySet<string>? EffectiveFilter(IReadOnlySet<string>? setFilter, double ocrConfidence)
        => ocrConfidence >= OcrSetOverrideConfidence ? null : setFilter;

    public WebScanMatchingService(
        PerceptualHashService hashService,
        IOcrMatchingService ocrService,
        IEnumerable<ICardGameService> gameServices,
        ILogger<WebScanMatchingService> logger,
        CardImageCacheService? cardImages = null)
    {
        _hashService = hashService;
        _ocrService = ocrService;
        _gameServices = gameServices.ToDictionary(s => s.Game);
        _logger = logger;
        _cardImages = cardImages;
    }

    // How long the Final Fantasy foil check waits for catalog art that isn't cached yet.
    private static readonly TimeSpan FoilArtTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Match a single uploaded card image against <paramref name="game"/>'s catalog.</summary>
    /// <param name="setCodes">Optional set(s) to constrain matching to — the user tells us which set(s)
    /// they're scanning, which bounds the pHash/artwork fallback (and every other match path) to their
    /// union. Empty/null ⇒ no set constraint.</param>
    /// <param name="language">The scan session's card language (CardLanguages code), or null for auto.
    /// A language printed on the card (MTG "• JP", Yu-Gi-Oh! "-DE") always wins; otherwise this is the
    /// copy's language, and the match is remapped to that language's printing when the catalog has it.</param>
    /// <param name="photo">The image is a webcam / phone photo rather than a scanner's: checks that need the
    /// scanner's lighting (the Final Fantasy foil check) are skipped.</param>
    public async Task<ScanMatchDto> MatchAsync(byte[] imageBytes, CardGame game, bool isFoil, IReadOnlyCollection<string>? setCodes = null, string? language = null, CancellationToken ct = default, bool photo = false)
    {
        if (!_gameServices.TryGetValue(game, out var gameService))
            return new ScanMatchDto { Matched = false, Game = game.ToString(), Error = $"Game {game} is not available" };

        EnsureSymbolHashes();

        // 0. Modern MTG prints its finish beside the set code (★ foil, • non-foil). A read beats the
        //    scan's foil setting, so the foil edge hash and the price below follow the card in hand.
        bool? foilDetected = game == CardGame.Mtg ? await _ocrService.DetectMtgFoilMarkerAsync(imageBytes) : null;
        isFoil = foilDetected ?? isFoil;

        // User-chosen set filter (hard constraint on the candidate pool, all match paths).
        var chosenSets = setCodes?.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray() ?? [];
        IReadOnlySet<string>? setFilter = chosenSets.Length == 0
            ? null
            : new HashSet<string>(chosenSets, StringComparer.OrdinalIgnoreCase);

        // 1. Candidate pHashes: the full image plus a couple of small centre crops. Flatbed/phone
        //    scans include a mat/border around the card that the catalog art (full-bleed) doesn't, which
        //    scales the card down within the frame and inflates the whole-image pHash distance — enough
        //    to push the correct printing past maxDistance so a similar-looking wrong card wins.
        //    Measured on a real 294-scan Yu-Gi-Oh! batch: a ~2% edge trim dropped distance-to-correct
        //    from ~12 (right at the cliff) to ~3. Trying the trims and keeping the best match fixes this
        //    without hurting borderless sources — the 0% variant stays a candidate and wins there.
        //    Steps 1-3 all hash the same decoded bitmap (decode once, crop in memory).
        List<(double Frac, ulong Hash)> hashCandidates;
        ulong[]? artHashes;
        ulong? edgeHash;
        using (var decoded = OmniCard.Imaging.ImageOps.Decode(imageBytes))
        {
            hashCandidates = ComputeHashCandidates(decoded);

            // 2. Art-region hashes (MTG only — its art crop is stable enough to disambiguate reprints).
            //    Computed from the full image (the art crop regions are relative to the whole card).
            artHashes = game == CardGame.Mtg
                ? _hashService.ComputeArtHash(decoded, ScryfallService.ArtCropRegions)
                : null;

            // 3. Foil edge hash — a holographic color shift corrupts the luminance pHash, so foils of the
            //    color-shifting games get a color-robust edge hash for matching to fall back on.
            edgeHash = isFoil && IsEdgeHashGame(game)
                ? _hashService.ComputeEdgeHash(decoded)
                : null;
        }
        ulong hash = hashCandidates[0].Hash; // starts at the full-image hash; set to the winning candidate below

        // 4. MTG set-symbol detection — a soft set preference to break ties among reprints.
        IReadOnlySet<string>? detectedSets = null;
        if (game == CardGame.Mtg)
        {
            var (symbolSets, symbolConf) = _ocrService.DetectSetSymbol(imageBytes);
            if (symbolConf >= 0.5 && symbolSets.Count > 0)
                detectedSets = new HashSet<string>(symbolSets, StringComparer.OrdinalIgnoreCase);
        }

        // 5. Initial pHash/art/edge match: run each hash candidate and keep the highest-confidence
        //    (nearest) match. The winning candidate's hash is then used for OCR tie-breaking below, so
        //    the whole pipeline benefits from the border-corrected framing.
        var match = await FindMatchAsync(() =>
        {
            CardMatch? best = null;
            foreach (var (frac, h) in hashCandidates)
            {
                // art/edge hashes only make sense for the untrimmed image.
                var m = gameService.FindClosestMatch(h, frac == 0 ? artHashes : null, null, setFilter,
                    detectedSets, scanEdgeHash: frac == 0 ? edgeHash : null);
                if (m is not null && (best is null || (m.Confidence ?? 0) > (best.Confidence ?? 0)))
                {
                    best = m;
                    hash = h;
                }
            }
            return best;
        });

        // 5b. The List (plst) reprints print the MTG Planeswalker glyph in the bottom-left. They carry
        //     the *original* set's code + collector, so without this they match (and price as) the pricier
        //     original. Detect it once here; RefineWithOcrAsync remaps the lookup to the plst printing.
        bool isListReprint = false;
        if (game == CardGame.Mtg)
            (isListReprint, _) = await _ocrService.DetectMtgListSymbolAsync(imageBytes);

        // 6. OCR refinement — for MTG the printed (set, collector) is ground truth and overrides even
        //    a confident pHash guess; the other games use the collector number to pin the printing.
        var languageEvidence = new LanguageEvidence();
        match = await RefineWithOcrAsync(imageBytes, game, gameService, hash, artHashes, edgeHash, detectedSets, setFilter, match, isListReprint, languageEvidence,
            hashCandidates.Select(c => c.Hash).ToList());

        // 7. If still nothing, retry rotated 180° (cards are often fed upside down).
        if (match is null)
            (match, hash) = await RetryRotatedAsync(imageBytes, game, gameService, isFoil, setFilter, hash, languageEvidence);

        // 7b. A List card the image couldn't place within plst (no clean read, no near art — old frames,
        //     dark art) was identified as its original printing above; the List copy of that printing is
        //     the card.
        if (isListReprint && match is not null && gameService is IListReprintResolver listService)
            match = await RunGatedAsync(() => listService.FindListVersionOf(match, artHashes)) ?? match;

        // 8. Language: printed marker > session choice > the matched row's own language. Remaps the match
        //    to the same printing in that language when the catalog holds it (downloaded languages).
        (match, var copyLanguage) = await ResolveLanguageAsync(gameService, match, languageEvidence.Detected, CardLanguages.Normalize(language));

        // 8b. A printing made only in foil makes the copy a foil, whatever the scan's setting (Star Wars: Unlimited
        //     sells a set's foils as their own "(Foil)" products, which print their own number). Other games'
        //     TCGCSV prices aren't trusted for this: a missing normal price there is often a data gap.
        var foilFromPrinting = false;
        if (foilDetected is null && match is not null && FoilOnlyPrintingGames.Contains(game)
            && PrintingFinish.Of(match.Source).Foil == true)
        {
            foilDetected = isFoil = foilFromPrinting = true;
        }

        // 8c. Final Fantasy TCG Premium foils scan darker than their catalog art and sparkle where it is flat
        //     (FinalFantasyFoilDetector). A clear verdict replaces the scan's foil setting; an unclear one keeps it.
        //     A photo's brightness depends on the room, so captures keep their setting.
        if (foilDetected is null && match is not null && game == CardGame.FinalFantasy && !photo)
        {
            foilDetected = await DetectFinalFantasyFoilAsync(imageBytes, game, match, ct);
            isFoil = foilDetected ?? isFoil;
        }

        _logger.LogInformation(
            match is null ? "Scan produced no match for {Game} (pHash {Hash:X16})"
                          : "Scan matched \"{Name}\" ({Set} #{Num}) for {Game}",
            match?.Name, match?.SetCode, match?.CollectorNumber, game, hash);

        var dto = ToDto(match, game, hash) with
        {
            Language = copyLanguage,
            LanguageDetected = match is not null && languageEvidence.Detected is not null,
            FoilDetected = foilDetected,
            FoilFromPrinting = foilFromPrinting,
            // A detected foil of a game with one finish (FFTCG: Premium) takes that finish.
            FoilType = foilDetected == true && !foilFromPrinting ? FoilTypes.BasicFoilType(game) : null,
        };
        // Attach the current market price so the client can render the value-tier badge. The lookup
        // hits the game service's shared read context, so it goes through the same gate as matching.
        if (match is not null)
            dto = dto with { MarketPrice = await LookupPriceAsync(gameService, match, isFoil), MarketPriceFoil = isFoil };

        // Yu-Gi-Oh! edition (1st Edition / Limited / Unlimited) is printed on the card, not in the
        // catalog, so read it from the scan. Informational at review time. Pure OCR — no shared context,
        // so it needs no gate. Only for a matched Yu-Gi-Oh! card (skip the cost otherwise).
        if (match is not null && game == CardGame.YuGiOh)
        {
            var (edition, edConf) = await _ocrService.DetectYugiohEditionAsync(imageBytes);
            if (edition is not null && edConf >= 0.5)
                dto = dto with { Edition = edition };
        }

        // The List (plst) flag. When the remap resolved, the match's set code is "plst" and pricing/identity
        // are already correct; when it couldn't (glyph seen but no plst printing found), the match is the
        // original-set printing — surface that so the reviewer can sanity-check the (higher) price.
        if (isListReprint)
            dto = dto with
            {
                IsListReprint = true,
                ListReprintUnresolved = !string.Equals(match?.SetCode, "plst", StringComparison.OrdinalIgnoreCase),
            };
        return dto;
    }

    /// <summary>Run one catalog match under the shared-context gate (see <see cref="_matchGate"/>).</summary>
    private Task<CardMatch?> FindMatchAsync(Func<CardMatch?> find) => RunGatedAsync(find);

    /// <summary>Current market price of the matched printing (finish-aware), or null if unavailable.
    /// Serialized behind <see cref="_matchGate"/> because it reads the game service's shared context.</summary>
    /// <summary>The Final Fantasy foil verdict for a matched scan (see <see cref="FinalFantasyFoilDetector"/>), or
    /// null when it can't tell or the card's catalog art isn't available.</summary>
    private async Task<bool?> DetectFinalFantasyFoilAsync(byte[] imageBytes, CardGame game, CardMatch match, CancellationToken ct)
    {
        if (_cardImages is null || string.IsNullOrEmpty(match.GameSpecificId))
            return null;
        try
        {
            var artPath = await _cardImages.LocalFileAsync(game, match.GameSpecificId, match.ImageUri, FoilArtTimeout, ct);
            if (artPath is null)
                return null;
            var artBytes = await File.ReadAllBytesAsync(artPath, ct);
            using var scan = ImageOps.Decode(imageBytes);
            using var art = ImageOps.Decode(artBytes);
            var evidence = FinalFantasyFoilDetector.Measure(scan, art);
            var verdict = FinalFantasyFoilDetector.Decide(evidence);
            _logger.LogDebug("FFTCG foil check {Card}: brightness {Brightness:F1}, sparkle {Sparkle:F2}, score {Score:F2} → {Verdict}",
                match.CollectorNumber, evidence.Brightness, evidence.Sparkle, evidence.Score, verdict?.ToString() ?? "unsure");
            return verdict;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "FFTCG foil check skipped for {Card}", match.CollectorNumber);
            return null;
        }
    }

    /// <summary>Market prices of <paramref name="cardIds"/> in one finish from <paramref name="game"/>'s catalog,
    /// by card id (cards without a price are left out). Read under the shared-context gate.</summary>
    public async Task<IReadOnlyDictionary<string, decimal>> GetPricesAsync(CardGame game, IReadOnlyCollection<string> cardIds, bool foil)
    {
        if (cardIds.Count == 0 || !_gameServices.TryGetValue(game, out var gameService))
            return new Dictionary<string, decimal>();
        await _matchGate.WaitAsync();
        try
        {
            return gameService.GetCurrentPrices([.. cardIds], foil);
        }
        finally { _matchGate.Release(); }
    }

    private async Task<decimal?> LookupPriceAsync(ICardGameService gameService, CardMatch match, bool isFoil)
    {
        if (string.IsNullOrEmpty(match.GameSpecificId)) return null;
        await _matchGate.WaitAsync();
        try
        {
            var prices = gameService.GetCurrentPrices([match.GameSpecificId], isFoil);
            return prices.TryGetValue(match.GameSpecificId, out var price) ? price : null;
        }
        catch
        {
            return null; // catalog DB missing/locked — badge just won't show a value tier
        }
        finally { _matchGate.Release(); }
    }

    /// <summary>The card language read off the print during OCR refinement, if any (see
    /// <see cref="ResolveLanguageAsync"/>). A holder so the many OCR return paths needn't thread it.</summary>
    private sealed class LanguageEvidence
    {
        public string? Detected;
    }

    /// <summary>
    /// Decides the copy's language and, for catalogs that hold several languages
    /// (<see cref="ICatalogLanguageAware"/>), swaps the match to that language's printing. The copy's
    /// language is the printed marker when OCR read one, else the session's choice, else English.
    /// Language printings share their art, so an image-only match can land on a foreign row of an
    /// English card: with no explicit language (printed or chosen) a foreign match is remapped to the
    /// same printing's English row when the catalog has one. A printing with no English row (a
    /// Japanese-only alt art, a Pokémon Japan product) keeps its own language.
    /// </summary>
    private async Task<(CardMatch? Match, string? Language)> ResolveLanguageAsync(
        ICardGameService gameService, CardMatch? match, string? detected, string? sessionLanguage)
    {
        if (match is null) return (null, null);
        var explicitLanguage = detected ?? sessionLanguage;
        if (gameService is not ICatalogLanguageAware aware || string.IsNullOrEmpty(match.GameSpecificId))
            return (match, explicitLanguage ?? CardLanguages.English);

        var rowLanguage = match.Language
            ?? await RunGatedAsync(() => aware.GetCardLanguage(match.GameSpecificId))
            ?? CardLanguages.English;
        // Nothing says otherwise ⇒ the card is English.
        var target = explicitLanguage ?? CardLanguages.English;
        if (rowLanguage != target)
        {
            var variant = await RunGatedAsync(() => aware.FindLanguageVariant(match.GameSpecificId, target));
            if (variant is not null)
            {
                _logger.LogInformation("Scan remapped to the {Language} printing of \"{Name}\" ({Set} #{Num})",
                    target, match.Name, match.SetCode, match.CollectorNumber);
                return (WithConfidence(variant, match.Confidence), target);
            }
        }
        return (match, explicitLanguage ?? rowLanguage);
    }

    private static CardMatch WithConfidence(CardMatch m, double? confidence) => new()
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
        Confidence = confidence,
        Source = m.Source,
        Alternatives = m.Alternatives,
    };

    /// <summary>Game-specific clean-up of an OCR'd collector number before the catalog lookup. Yu-Gi-Oh!
    /// codes carry a region ("RA05-DE085"); the catalog only holds the English printing ("RA05-EN085"),
    /// so the region is swapped to EN and recorded as the copy's language.</summary>
    private static string? NormalizeCollectorRead(CardGame game, string? collectorNumber, LanguageEvidence evidence)
    {
        if (game != CardGame.YuGiOh || collectorNumber is null) return collectorNumber;
        var normalized = YugiohService.NormalizeRegionCode(collectorNumber, out var language);
        if (language is not null) evidence.Detected ??= language;
        return normalized;
    }

    private async Task<CardMatch?> RefineWithOcrAsync(
        byte[] imageBytes, CardGame game, ICardGameService gameService, ulong hash,
        ulong[]? artHashes, ulong? edgeHash, IReadOnlySet<string>? detectedSets,
        IReadOnlySet<string>? setFilter, CardMatch? current, bool isListReprint = false, LanguageEvidence? languageEvidence = null,
        IReadOnlyList<ulong>? allHashes = null)
    {
        languageEvidence ??= new LanguageEvidence();
        try
        {
            switch (game)
            {
                case CardGame.OnePiece:
                    {
                        // The printed number names the card. OptcgService Phase 0 snaps the raw reads to the
                        // catalog and lets the image settle disagreeing reads and the alt-art variant.
                        var texts = await _ocrService.ReadOptcgCollectorTextsAsync(imageBytes);
                        if (texts.Count == 0) return current;
                        var ocr = new OcrMatchResult { CollectorTexts = texts };
                        var (ocrMatch, fromRead) = await RunGatedAsync(() =>
                        {
                            var m = gameService.FindClosestMatch(hash, artHashes, ocr, setFilter, null, scanEdgeHash: edgeHash);
                            return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
                        });
                        // When no read resolved, FindClosestMatch fell through to the same pHash match as step 5.
                        return fromRead ? ocrMatch : current;
                    }
                case CardGame.Riftbound:
                    return await RefineRiftboundAsync(imageBytes, gameService, hash, edgeHash, setFilter, current);
                case CardGame.Pokemon:
                    {
                        // Scarlet & Violet on: the code line "[H] [POR EN] 009/088" names the printing. Older
                        // cards print a bare number (no set code), read as before.
                        if (await RefinePokemonCodeLineAsync(imageBytes, gameService, hash, edgeHash, setFilter, languageEvidence) is { } fromLine)
                            return fromLine;
                        var (cn, conf) = await _ocrService.DetectCollectorNumberAsync(imageBytes, PokemonService.OcrSpec);
                        return await ApplyCollectorOcrAsync(gameService, hash, artHashes, edgeHash, setFilter, cn, conf, current);
                    }
                case CardGame.YuGiOh or CardGame.FinalFantasy:
                    {
                        var spec = game == CardGame.YuGiOh ? YugiohService.OcrSpec : FinalFantasyService.OcrSpec;
                        var (cn, conf) = await _ocrService.DetectCollectorNumberAsync(imageBytes, spec);
                        cn = NormalizeCollectorRead(game, cn, languageEvidence);
                        return await ApplyCollectorOcrAsync(gameService, hash, artHashes, edgeHash, setFilter, cn, conf, current);
                    }
                case CardGame.Cyberpunk:
                    {
                        // Lower-left corner: the vertical product code ("MS01 - WNC [A]") and the diagonal number
                        // ("120", "β120" on Beta). The number finds the rows; the set code narrows them, since
                        // bare numbers repeat across sets (CyberpunkService.NarrowOcrCandidates).
                        var code = await _ocrService.ReadCyberpunkCodeAsync(imageBytes);
                        return await ApplyCollectorOcrAsync(gameService, hash, artHashes, edgeHash, setFilter,
                            code.CatalogNumber, code.CatalogNumber is null ? 0 : CyberpunkReadConfidence, current, code.SetCode);
                    }
                case CardGame.Lorcana:
                    return await RefineLorcanaAsync(imageBytes, gameService, hash, edgeHash, setFilter, current, languageEvidence);
                case CardGame.FleshAndBlood:
                    return await RefineFleshAndBloodAsync(imageBytes, gameService, hash, edgeHash, setFilter, current, languageEvidence);
                case CardGame.DragonBallSuper:
                    return await RefineDragonBallSuperAsync(imageBytes, gameService, hash, artHashes, edgeHash, setFilter, current);
                case CardGame.Digimon or CardGame.Gundam:
                    {
                        // The number names the card ("BT1-065" at the right end of Digimon's name bar, "GD03-083" on
                        // Gundam's top-right tab); the image picks the printing (alternate arts, parallels and promos
                        // share it). The reads come by vote and the service takes the first the catalog holds whose
                        // art looks like the scan; a read counts only when it decided.
                        var numbers = game switch
                        {
                            CardGame.Gundam => await _ocrService.ReadGundamNumbersAsync(imageBytes),
                            _ => await _ocrService.ReadDigimonNumbersAsync(imageBytes),
                        };
                        if (DigimonOcr(numbers) is not { } ocr)
                            return current;
                        var (ocrMatch, fromRead) = await RunGatedAsync(() =>
                        {
                            var m = gameService.FindClosestMatch(hash, artHashes, ocr,
                                EffectiveFilter(setFilter, DigimonReadConfidence), null, scanEdgeHash: edgeHash);
                            return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
                        });
                        return fromRead ? ocrMatch : current;
                    }
                case CardGame.UnionArena:
                    // No code-line read yet: the image decides (the printed "UE01BT/BLC-1-001" needs sample scans
                    // to tune a reader against).
                    return current;
                case CardGame.StarWarsUnlimited:
                    return await RefineStarWarsUnlimitedAsync(imageBytes, gameService, hash, edgeHash, setFilter, current, languageEvidence);
                case CardGame.Sorcery:
                    return await RefineSorceryAsync(imageBytes, gameService, allHashes ?? [hash], edgeHash, setFilter, current);
                default: // MTG
                    {
                        // Ground truth: bottom-left (set, collector) uniquely identifies a Scryfall printing.
                        // The OCR passes can disagree on a digit; the alternates ride along so the catalog
                        // lookup can let the image pick between them (ScryfallService Phase 0).
                        var (reads, conf) = await _ocrService.DetectMtgSetAndNumberCandidatesAsync(imageBytes);
                        // A misread set code ("SOI" → "SO1"/"SO") can never resolve; repair it against the
                        // catalog first, with the image choosing among the neighbouring sets.
                        if (gameService is ScryfallService scryfall && reads.Count > 0)
                            reads = await RunGatedAsync(() => scryfall.CorrectOcrSetCodes(reads, hash));
                        var ocrSet = reads.Count > 0 ? reads[0].SetCode : null;
                        var ocrNumber = reads.Count > 0 ? reads[0].CollectorNumber : null;
                        // The "• JP" marker next to the set code: the copy's printed language.
                        var ocrLanguage = conf >= 0.5 ? reads.FirstOrDefault(r => r.Language is not null)?.Language : null;
                        languageEvidence.Detected ??= ocrLanguage;

                        // The List (plst) reprint: the glyph tells us this is really a plst printing (a
                        // distinct, cheaper card) even though it prints the *original* set's code/collector.
                        // plst rows are keyed "{ORIGINALSET}-{collector}", so a read whose printing looks like
                        // the scan names it; otherwise the nearest plst art does (ScryfallService.FindListReprint
                        // — the general pHash search ranks List cards badly: their frames look alike, and a
                        // learned correction for a similar-looking List card would win). When nothing in plst
                        // is a clear match the original printing is identified below and step 7b maps it to
                        // its List copy; only a card plst doesn't hold stays the original (flagged upstream).
                        if (isListReprint && gameService is IListReprintResolver listService)
                        {
                            var listReads = conf >= 0.5 ? reads : [];
                            var plstMatch = await RunGatedAsync(() => listService.FindListReprint(hash, artHashes, listReads, allHashes));
                            if (plstMatch is not null)
                                return plstMatch;
                            _logger.LogInformation("List glyph detected but no plst match found — falling back to the original printing");
                        }

                        if (ocrSet is not null && ocrNumber is not null && conf >= 0.5)
                        {
                            var gt = new OcrMatchResult { SetCode = ocrSet, CollectorNumber = ocrNumber, CollectorNumberConfidence = conf, AlternateSetNumbers = reads.Skip(1).ToList(), Language = ocrLanguage };
                            // A very confident printed (set, collector) read overrides the set filter (see
                            // EffectiveFilter); a weaker read stays bound to the user's chosen sets.
                            var gtMatch = await FindMatchAsync(() => gameService.FindClosestMatch(hash, artHashes, gt, EffectiveFilter(setFilter, conf), detectedSets, scanEdgeHash: edgeHash));
                            // Only a printing the read actually names is ground truth. When the read doesn't
                            // resolve (e.g. an old-frame credit line misread as "BSR 2"), FindClosestMatch falls
                            // through to plain pHash — and with the set filter lifted for a confident read —
                            // so that result must not short-circuit the rest of the pipeline.
                            if (gtMatch is not null && reads.Any(r => IsSamePrinting(r, gtMatch)))
                                return gtMatch;
                        }

                        // Old frames (pre-2015) print no set code/collector, and their same-art reprints hash
                        // identically — identify by title and pick the printing from border/copyright/etc.
                        var oldFrame = await ResolveOldFrameAsync(imageBytes, gameService, hash, artHashes, setFilter, current);
                        if (oldFrame is not null)
                            return oldFrame;

                        // Fallback: name + set-symbol recognition, with pHash still primary.
                        var ocr = await _ocrService.AnalyzeCardAsync(imageBytes);
                        if (ocr?.RecognizedName is not null)
                        {
                            var preferred = detectedSets is null ? null : new HashSet<string>(detectedSets, StringComparer.OrdinalIgnoreCase);
                            if (ocr.SymbolConfidence >= 0.5 && ocr.CandidateSetCodes is { Count: > 0 })
                            {
                                preferred ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                foreach (var code in ocr.CandidateSetCodes)
                                    preferred.Add(code);
                            }
                            var ocrMatch = await FindMatchAsync(() => gameService.FindClosestMatch(hash, artHashes, ocr, setFilter, preferred, scanEdgeHash: edgeHash));
                            if (ocrMatch is not null && (current is null || ocrMatch.GameSpecificId != current.GameSpecificId))
                                return ocrMatch;
                        }
                        return current;
                    }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OCR refinement failed for {Game}", game);
            return current;
        }
    }

    /// <summary>
    /// MTG old-frame identification (see <see cref="ScryfallService.ResolveOldFramePrinting"/>): reads the
    /// title, border and bottom credit line, and — only when the surviving printings differ just in flavor
    /// text — the text box. When that doesn't identify an old-frame card, the same bottom-band read is tried
    /// as a 1998–2014 "nnn/ttt" collector line (see <see cref="ScryfallService.ResolveByCollectorLine"/>),
    /// which needs no title — so non-English prints of those frames resolve too. Null when neither applies
    /// or the user has already corrected this exact scan (their confirmed card stands).
    /// </summary>
    private async Task<CardMatch?> ResolveOldFrameAsync(
        byte[] imageBytes, ICardGameService gameService, ulong hash, ulong[]? artHashes,
        IReadOnlySet<string>? setFilter, CardMatch? current)
    {
        if (gameService is not ScryfallService scryfall || scryfall.HasExactCorrection(hash))
            return null;

        var evidence = await _ocrService.ReadMtgPrintEvidenceAsync(imageBytes);
        var resolution = await RunGatedAsync(() => scryfall.ResolveOldFramePrinting(hash, artHashes, evidence, null, setFilter, current));
        if (resolution is { NeedsTextBox: true })
        {
            // An unreadable text box just means ranking without flavor text.
            var textBox = await _ocrService.ReadMtgTextBoxAsync(imageBytes);
            resolution = await RunGatedAsync(() => scryfall.ResolveOldFramePrinting(hash, artHashes, evidence, textBox, setFilter, current, mayRequestTextBox: false));
        }
        return resolution?.Match
            ?? await RunGatedAsync(() => scryfall.ResolveByCollectorLine(hash, artHashes, evidence, setFilter));
    }

    private static bool IsSamePrinting(MtgPrintedIdentity read, CardMatch match) =>
        string.Equals(read.SetCode, match.SetCode, StringComparison.OrdinalIgnoreCase)
        && string.Equals(read.CollectorNumber.TrimStart('0'), match.CollectorNumber?.TrimStart('0'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Run any catalog read under the shared-context gate (see <see cref="_matchGate"/>).</summary>
    private async Task<T> RunGatedAsync<T>(Func<T> read)
    {
        await _matchGate.WaitAsync();
        try { return read(); }
        finally { _matchGate.Release(); }
    }

    private async Task<CardMatch?> ApplyCollectorOcrAsync(
        ICardGameService gameService, ulong hash, ulong[]? artHashes, ulong? edgeHash,
        IReadOnlySet<string>? setFilter, string? collectorNumber, double conf, CardMatch? current, string? setCode = null)
    {
        if (collectorNumber is null || conf < 0.5)
            return current;
        var ocr = new OcrMatchResult { CollectorNumber = collectorNumber, CollectorNumberConfidence = conf, SetCode = setCode };
        // A very confident collector-number read overrides the set filter (see EffectiveFilter).
        var ocrMatch = await FindMatchAsync(() => gameService.FindClosestMatch(hash, artHashes, ocr, EffectiveFilter(setFilter, conf), null, scanEdgeHash: edgeHash));
        return ocrMatch is not null && (current is null || ocrMatch.GameSpecificId != current.GameSpecificId)
            ? ocrMatch
            : current;
    }

    // Riftbound orientations to try, in order. The printed collector line ("{SET} • {n}/{total}",
    // lower-left) uniquely identifies the printing and is the source of truth, so we lead with it.
    // Portrait cards (Units/Spells/Legends) read at 0°; landscape Battlefield cards are fed sideways,
    // so we then try both 90° rotations (the collector line only lands in the lower-left crop region
    // under the correct one) and finally 180° for upside-down feeds.
    private static readonly (int Degrees, string Label)[] RiftboundOrientations =
    [
        (0, "0"),
        (90, "90cw"),
        (270, "90ccw"),
        (180, "180"),
    ];

    /// <summary>
    /// Resolve a Riftbound scan OCR-first: read the printed set code + collector number across
    /// orientations and match the exact printing. This is what recognizes and auto-rotates landscape
    /// Battlefield cards (fed sideways) without any UI — the orientation under which the collector line
    /// reads is the card's true rotation. A read counts only when it names a catalog printing (the
    /// service's OCR phase decided): a sideways or upside-down crop can read as noise, and the lookup
    /// would otherwise fall through to a plain image match at the wrong rotation. When no orientation's
    /// line resolves, the image decides: the 0° match (<paramref name="current"/>) or, if the sideways
    /// landscape art is closer, a Battlefield.
    /// </summary>
    /// <summary>Decision phase of a Sorcery match that the name read decided (SorceryService.MatchByName).</summary>
    private const string OcrNamePhase = "OcrName";

    /// <summary>
    /// Sorcery: Contested Realm prints no set code or number, so the card's name finds it and the image picks the
    /// printing (SorceryService.MatchByName: the read picks the card, the image its printing). The name is read in every place and
    /// orientation it can be (OcrMatchingService.ReadSorceryNamesAsync); the reads are weighed against the scan's
    /// hashes as fed and turned half way (a card fed upside down reads fine but hashes far from its art), and the
    /// best match the name decided wins. When the name decided nothing the image match stands.
    /// </summary>
    private async Task<CardMatch?> RefineSorceryAsync(byte[] imageBytes, ICardGameService gameService,
        IReadOnlyList<ulong> hashes, ulong? edgeHash, IReadOnlySet<string>? setFilter, CardMatch? current)
    {
        var reads = await _ocrService.ReadSorceryNamesAsync(imageBytes);
        if (reads.Count == 0) return current;
        var ocr = new OcrMatchResult { NameReads = reads };

        List<ulong> turnedHashes;
        ulong? turnedEdge = null;
        using (var decoded = OmniCard.Imaging.ImageOps.Decode(imageBytes))
        using (var turned = OmniCard.Imaging.ImageOps.Rotate(decoded, 180))
        {
            turnedHashes = ComputeHashCandidates(turned).Select(c => c.Hash).ToList();
            if (edgeHash is not null) turnedEdge = _hashService.ComputeEdgeHash(turned);
        }

        var best = await RunGatedAsync(() =>
        {
            CardMatch? top = null;
            foreach (var (candidates, edge) in new[] { (hashes, edgeHash), ((IReadOnlyList<ulong>)turnedHashes, turnedEdge) })
                foreach (var h in candidates)
                {
                    var m = gameService.FindClosestMatch(h, null, ocr, setFilter, null, scanEdgeHash: edge);
                    if (m is null || gameService.LastMatchDiagnostics?.DecisionPhase != OcrNamePhase) continue;
                    if (top is null || (m.Confidence ?? 0) > (top.Confidence ?? 0)) top = m;
                }
            return top;
        });
        if (best is null)
        {
            _logger.LogInformation("Sorcery name reads decided nothing (reads: {Reads})", string.Join(" | ", reads));
            return current;
        }
        return best;
    }

    private async Task<CardMatch?> RefineRiftboundAsync(
        byte[] imageBytes, ICardGameService gameService, ulong hash, ulong? edgeHash,
        IReadOnlySet<string>? setFilter, CardMatch? current)
    {
        foreach (var (rot, label) in RiftboundOrientations)
        {
            var atZero = rot == 0;
            var bytes = atZero ? imageBytes : RotateImage(imageBytes, rot);

            // OCR is the source of truth: feed the printed collector number to Phase 0 (exact
            // set+number lookup, confidence 100). A read that resolves wins outright, in any orientation.
            var (cn, conf) = await _ocrService.DetectRiftboundCollectorNumberAsync(bytes);
            if (cn is null || conf < 0.5) continue;

            var rotHash = atZero ? hash : _hashService.ComputeHash(new MemoryStream(bytes));
            var ocr = new OcrMatchResult { CollectorNumber = cn, CollectorNumberConfidence = conf };
            // A very confident printed collector-line read overrides the set filter (see EffectiveFilter).
            var (match, fromRead) = await RunGatedAsync(() =>
            {
                var m = gameService.FindClosestMatch(rotHash, null, ocr, EffectiveFilter(setFilter, conf), null, scanEdgeHash: atZero ? edgeHash : null);
                return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
            });
            if (!fromRead || match is null) continue;

            if (!atZero)
                _logger.LogInformation(
                    "Riftbound scan matched after {Rot} rotation (\"{Name}\" {Set} #{Num}) — landscape Battlefield card fed sideways",
                    label, match.Name, match.SetCode, match.CollectorNumber);
            return match;
        }

        return gameService is RiftboundService riftbound
            ? await RefineRiftboundLandscapeArtAsync(imageBytes, riftbound, setFilter, current)
            : current;
    }

    /// <summary>
    /// Battlefield artwork fallback, for a scan whose collector line can't be read at any rotation: the scan
    /// turned a quarter each way (a Battlefield is fed sideways) and hashed at the same border trims as the
    /// upright match (<see cref="CropFractions"/>), matched against the landscape printings only
    /// (<see cref="RiftboundService.FindClosestLandscapeMatch"/>). It replaces the 0° match when it is at
    /// least as close: a portrait card's art turned sideways is nothing like any Battlefield, while the 0°
    /// match of a sideways scan is the nearest of ~20× more portrait cards, so an equal distance there is
    /// chance.
    /// </summary>
    private async Task<CardMatch?> RefineRiftboundLandscapeArtAsync(
        byte[] imageBytes, RiftboundService riftbound, IReadOnlySet<string>? setFilter, CardMatch? current)
    {
        var orientations = new List<IReadOnlyList<ulong>>();
        using (var decoded = OmniCard.Imaging.ImageOps.Decode(imageBytes))
            foreach (var rot in (int[])[90, 270])
            {
                using var turned = OmniCard.Imaging.ImageOps.Rotate(decoded, rot);
                orientations.Add(ComputeHashCandidates(turned).Select(c => c.Hash).ToList());
            }
        var art = await FindMatchAsync(() => riftbound.FindClosestLandscapeMatch(orientations, setFilter));
        if (art is null || (current is not null && (art.Confidence ?? 0) < (current.Confidence ?? 0)))
            return current;

        _logger.LogInformation(
            "Riftbound scan matched by rotated Battlefield artwork (\"{Name}\" {Set} #{Num}, conf {Conf:F0}) — collector line unreadable",
            art.Name, art.SetCode, art.CollectorNumber, art.Confidence ?? 0);
        return art;
    }

    /// <summary>
    /// Resolve a Scarlet &amp; Violet-era Pokémon scan from its bottom-left code line ("[H] [POR EN] 009/088"): the set
    /// code and number name the printing, every other number the OCR passes read rides along so the image picks among
    /// them (<see cref="PokemonService"/>), and the language marker is the copy's language. Whole-card image hashes
    /// tell Pokémon cards apart poorly, so this is what decides a modern card. Null when the line isn't there (an
    /// older card) or names nothing in the catalog — the caller then reads the bare number as before.
    /// </summary>
    private async Task<CardMatch?> RefinePokemonCodeLineAsync(
        byte[] imageBytes, ICardGameService gameService, ulong hash, ulong? edgeHash,
        IReadOnlySet<string>? setFilter, LanguageEvidence languageEvidence)
    {
        var code = await _ocrService.ReadPokemonCodeAsync(imageBytes);
        if (code.SetCode is null) return null;
        CardMatch? match = null;
        // A lone number with no set code names a card in any of hundreds of sets: not on its own.
        if (code.CatalogNumber is not null)
        {
            var ocr = PokemonCodeOcr(code);
            (match, var fromRead) = await RunGatedAsync(() =>
            {
                var m = gameService.FindClosestMatch(hash, null, ocr, setFilter, null, scanEdgeHash: edgeHash);
                return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
            });
            if (!fromRead) match = null;
        }
        // The set code read but the number didn't name a card: the image picks within that set, which it does far
        // better than across the whole catalog. (A misread code names no set and finds nothing; a two-letter read
        // lost a letter and could name an older two-letter set.)
        if (match is null && code.SetCode.Length >= 3 && (setFilter is null || setFilter.Contains(code.SetCode)))
        {
            var inSet = new HashSet<string>([code.SetCode], StringComparer.OrdinalIgnoreCase);
            match = await RunGatedAsync(() => gameService.FindClosestMatch(hash, null, null, inSet, null, scanEdgeHash: edgeHash));
        }
        if (match is null) return null;
        if (CardLanguages.Normalize(code.Language) is { } lang) languageEvidence.Detected ??= lang;
        return match;
    }

    private static OcrMatchResult PokemonCodeOcr(PokemonPrintedCode code) => new()
    {
        CollectorNumber = code.CatalogNumber,
        CollectorNumberConfidence = PokemonReadConfidence,
        SetCode = code.SetCode,
        CollectorTexts = code.AlternateNumbers,
    };

    // Star Wars: Unlimited orientations to read the code line in: upright, then a quarter turn each way (a
    // landscape leader front or base fed sideways), then upside down.
    private static readonly int[] StarWarsUnlimitedOrientations = [0, 90, 270, 180];

    /// <summary>How sure a Flesh and Blood code-line read is: past <see cref="EffectiveFilter"/>'s bar, since the
    /// number names one printing of one pitch colour.</summary>
    private const double FleshAndBloodReadConfidence = 0.9;

    /// <summary>Art distance (bits) at which the image alone is sure of a Flesh and Blood card; a read whose art is
    /// 10 bits further than such a match is a misread.</summary>
    private const int FleshAndBloodImageSure = 8;

    /// <summary>
    /// Flesh and Blood: the bottom line's number ("CRU038", "EN | PEN210") names the printing, pitch colour
    /// included, which the image alone often can't (the red, yellow and blue cards of a name, and reprints, can
    /// share art). Every number the reads could be goes to <c>FleshAndBloodService.FindOcrNumberCandidates</c>,
    /// most voted first; the image only picks between the rows sharing a number (a Marvel twin) and catches a misread
    /// digit naming another card (there, and here when the image alone is sure of a card the read looks nothing
    /// like). A read counts only when it named a catalog row; otherwise the image match stands, moved to the pitch
    /// the scan's strip shows (<c>FleshAndBloodService.WithPitch</c>).
    /// </summary>
    private async Task<CardMatch?> RefineFleshAndBloodAsync(
        byte[] imageBytes, ICardGameService gameService, ulong hash, ulong? edgeHash,
        IReadOnlySet<string>? setFilter, CardMatch? current, LanguageEvidence languageEvidence)
    {
        var code = await _ocrService.ReadFleshAndBloodCodeAsync(imageBytes);
        // The image decides: keep its card, but in the pitch the scan's strip shows.
        async Task<CardMatch?> ImageMatch() =>
            current is not null && code.Pitch is { } pitch && gameService is FleshAndBloodService fab
                ? await RunGatedAsync(() => fab.WithPitch(current, pitch, hash)) ?? current
                : current;
        if (code.Numbers.Count == 0) return await ImageMatch();
        var ocr = new OcrMatchResult
        {
            CollectorNumber = code.Numbers[0],
            CollectorNumberConfidence = FleshAndBloodReadConfidence,
            CollectorTexts = code.Numbers,
        };
        var (match, fromRead) = await RunGatedAsync(() =>
        {
            var m = gameService.FindClosestMatch(hash, null, ocr, EffectiveFilter(setFilter, FleshAndBloodReadConfidence), null, scanEdgeHash: edgeHash);
            return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
        });
        if (!fromRead || match is null) return await ImageMatch();
        // A digit misread can name a real card the scan looks nothing like, while the image alone is sure of another.
        static int ArtDistance(CardMatch m, ulong scan) =>
            (m.Source as TcgCsvCard)?.ImageHash is { } art ? PerceptualHashService.HammingDistance(scan, art) : 64;
        if (current is not null && current.GameSpecificId != match.GameSpecificId
            && ArtDistance(current, hash) <= FleshAndBloodImageSure
            && ArtDistance(match, hash) >= ArtDistance(current, hash) + 10)
        {
            _logger.LogInformation("Flesh and Blood read {Read} looks nothing like the scan; the image's {Image} stands",
                match.CollectorNumber, current.CollectorNumber);
            return await ImageMatch();
        }
        if (CardLanguages.Normalize(code.Language) is { } lang) languageEvidence.Detected ??= lang;
        return match;
    }

    /// <summary>
    /// Resolve a Star Wars: Unlimited scan from its bottom-right code line ("TWI • EN [rarity] 080/257"): the set
    /// code and number name the printing, every other number the OCR passes read rides along so the image picks
    /// among them (<see cref="StarWarsUnlimitedService"/>), and the language marker is the copy's language. The
    /// line is looked for upright first, then turned, which also recognizes landscape cards fed sideways. A card
    /// with no line on the scanned face (a leader's unit side) or one that names nothing (a token) falls back
    /// to the image, with sideways landscape art tried too (<see cref="RefineLandscapeAsync"/>).
    /// </summary>
    private async Task<CardMatch?> RefineStarWarsUnlimitedAsync(
        byte[] imageBytes, ICardGameService gameService, ulong hash, ulong? edgeHash,
        IReadOnlySet<string>? setFilter, CardMatch? current, LanguageEvidence languageEvidence)
    {
        foreach (var rot in StarWarsUnlimitedOrientations)
        {
            var atZero = rot == 0;
            var bytes = atZero ? imageBytes : RotateImage(imageBytes, rot);
            var code = await _ocrService.ReadStarWarsUnlimitedCodeAsync(bytes);
            if (code.CatalogNumber is null) continue;

            if (CardLanguages.Normalize(code.Language) is { } lang) languageEvidence.Detected ??= lang;
            var rotHash = atZero ? hash : _hashService.ComputeHash(new MemoryStream(bytes));
            var ocr = new OcrMatchResult
            {
                CollectorNumber = code.CatalogNumber,
                CollectorNumberConfidence = StarWarsUnlimitedReadConfidence,
                SetCode = code.SetCode,
                CollectorTexts = code.AlternateNumbers,
            };
            var (match, fromRead) = await RunGatedAsync(() =>
            {
                var m = gameService.FindClosestMatch(rotHash, null, ocr, setFilter, null, scanEdgeHash: atZero ? edgeHash : null);
                return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
            });
            if (fromRead && match is not null)
            {
                if (!atZero)
                    _logger.LogInformation(
                        "Star Wars: Unlimited scan read after a {Rot}° turn (\"{Name}\" {Set} #{Num}) — card fed sideways or upside down",
                        rot, match.Name, match.SetCode, match.CollectorNumber);
                return match;
            }
            // The line was read but names nothing in the catalog (a token, a promo not listed): other
            // orientations won't read better, so the image decides.
            break;
        }
        return await RefineLandscapeAsync(imageBytes, gameService, setFilter, current,
            m => StarWarsUnlimitedService.IsLandscape(m.Source as TcgCsvCard));
    }

    /// <summary>
    /// Disney Lorcana: the bottom-left line "54/204 • EN • 1" names the printing — the number finds the rows, the set
    /// number picks the set (every 204-card set repeats the numbers) and the language marker is the copy's language.
    /// Every number the OCR passes read is looked up and the image picks (<see cref="LorcanaService"/>), comparing a
    /// Location's landscape art with the scan turned sideways. The line is read upright, turned over (a card fed
    /// upside down), then turned a quarter each way (a Location fed sideways: its line turns with the card), until a
    /// line reads; a read counts only when it decided. With no read, a weak image match is tried again turned
    /// over (portrait cards) and sideways (Locations' landscape art) — see <see cref="RefineLorcanaOrientationAsync"/>.
    /// </summary>
    private async Task<CardMatch?> RefineLorcanaAsync(
        byte[] imageBytes, ICardGameService gameService, ulong hash, ulong? edgeHash,
        IReadOnlySet<string>? setFilter, CardMatch? current, LanguageEvidence languageEvidence)
    {
        foreach (var rot in LorcanaOrientations)
        {
            var bytes = rot == 0 ? imageBytes : RotateImage(imageBytes, rot);
            var code = await _ocrService.ReadLorcanaCodeAsync(bytes);
            if (code.Number is null) continue;

            // Turned a quarter, the image is a Location the right way up: its own hash (and turned over) is the
            // landscape one. Upright or turned over, it's the scan turned either way.
            var sideways = rot is 90 or 270;
            var imageHash = rot == 0 ? hash : _hashService.ComputeHash(new MemoryStream(bytes));
            var ocr = new OcrMatchResult
            {
                CollectorNumber = code.Number,
                CollectorNumberConfidence = LorcanaReadConfidence,
                SetCode = code.SetCode,
                AlternateSetNumbers = code.Alternates
                    .Where(a => a.Number is not null && a.SetCode is not null)
                    .Select(a => new MtgPrintedIdentity(a.SetCode!, a.Number!, 0))
                    .ToList(),
                LandscapeImageHashes = sideways ? () => [imageHash, TurnedHashes(bytes, 180)[0]] : () => TurnedHashes(bytes, 90, 270),
            };
            var (match, fromRead) = await RunGatedAsync(() =>
            {
                var m = gameService.FindClosestMatch(imageHash, null, ocr,
                    EffectiveFilter(setFilter, LorcanaReadConfidence), null, scanEdgeHash: rot == 0 ? edgeHash : null);
                return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
            });
            // The line was read this way up but names nothing that looks like the scan: the card lies this way, so
            // other turns won't read better — the image decides.
            if (!fromRead || match is null) break;

            if (CardLanguages.Normalize(code.Language) is { } lang) languageEvidence.Detected ??= lang;
            if (rot != 0)
                _logger.LogInformation("Lorcana scan read after a {Rot}° turn (\"{Name}\" {Set} #{Num}) — card fed {How}",
                    rot, match.Name, match.SetCode, match.CollectorNumber, sideways ? "sideways (a Location)" : "upside down");
            return match;
        }
        return await RefineLorcanaOrientationAsync(imageBytes, gameService, setFilter, current);
    }

    // Lorcana orientations to read the collector line at, in order: upright, upside down, then a quarter each way
    // (a Location — landscape — fed sideways; its line turns with the card).
    private static readonly int[] LorcanaOrientations = [0, 180, 90, 270];

    /// <summary>
    /// Image-only fallback for a Lorcana scan whose line read nothing that decided: when the upright match is missing
    /// or weak (&lt; 50), the scan turned over is matched against portrait cards and turned a quarter each way
    /// against Locations (landscape art); the most confident of those replaces the upright match only when it is more
    /// confident. An upright match on a Location can't be right (its art is landscape) and counts as none.
    /// </summary>
    private async Task<CardMatch?> RefineLorcanaOrientationAsync(
        byte[] imageBytes, ICardGameService gameService, IReadOnlySet<string>? setFilter, CardMatch? current)
    {
        if (LorcanaService.IsLocation(current?.Source as TcgCsvCard)) current = null;
        if (current is not null && (current.Confidence ?? 0) >= 50) return current;

        CardMatch? best = null;
        int bestRot = 0;
        using (var decoded = OmniCard.Imaging.ImageOps.Decode(imageBytes))
        {
            foreach (var rot in (int[])[180, 90, 270])
            {
                using var turned = OmniCard.Imaging.ImageOps.Rotate(decoded, rot);
                var turnedHash = _hashService.ComputeHash(turned);
                var m = await FindMatchAsync(() => gameService.FindClosestMatch(turnedHash, null, null, setFilter, null, scanEdgeHash: null));
                // Turned over, the scan shows a portrait card; turned sideways, a Location.
                if (m is null || LorcanaService.IsLocation(m.Source as TcgCsvCard) != (rot != 180)) continue;
                if (best is null || (m.Confidence ?? 0) > (best.Confidence ?? 0)) { best = m; bestRot = rot; }
            }
        }
        if (best is null || (current is not null && (best.Confidence ?? 0) <= (current.Confidence ?? 0)))
            return current;

        _logger.LogInformation(
            "Lorcana scan matched by artwork turned {Rot}° (\"{Name}\" {Set} #{Num}, conf {Conf:F0}) — card fed {How}",
            bestRot, best.Name, best.SetCode, best.CollectorNumber, best.Confidence ?? 0, bestRot == 180 ? "upside down" : "sideways");
        return best;
    }

    /// <summary>The perceptual hashes of an encoded scan turned each of <paramref name="degreesClockwise"/>.</summary>
    private IReadOnlyList<ulong> TurnedHashes(byte[] imageBytes, params int[] degreesClockwise)
    {
        using var decoded = OmniCard.Imaging.ImageOps.Decode(imageBytes);
        var hashes = new List<ulong>(degreesClockwise.Length);
        foreach (var rot in degreesClockwise)
        {
            using var turned = OmniCard.Imaging.ImageOps.Rotate(decoded, rot);
            hashes.Add(_hashService.ComputeHash(turned));
        }
        return hashes;
    }

    /// <summary>
    /// Dragon Ball Super CCG: the number on the bottom-right tab names the card, the image its printing. It is read
    /// upright first, then turned: a Z-Extra is printed sideways, so it scans on its side, and any card may be fed
    /// upside down. The tab only reads the right way round, so the first turn that shows a number is the card's.
    /// </summary>
    private async Task<CardMatch?> RefineDragonBallSuperAsync(byte[] imageBytes, ICardGameService gameService, ulong hash,
        ulong[]? artHashes, ulong? edgeHash, IReadOnlySet<string>? setFilter, CardMatch? current)
    {
        foreach (var rot in (int[])[0, 270, 90, 180])
        {
            var bytes = rot == 0 ? imageBytes : RotateImage(imageBytes, rot);
            var read = await _ocrService.ReadDragonBallSuperNumberAsync(bytes);
            if (read.Numbers.Count == 0) continue;
            var ocr = new OcrMatchResult
            {
                CollectorNumber = read.Numbers[0],
                CollectorNumberConfidence = read.IsSure ? 0.99 : DigimonReadConfidence,
                CollectorTexts = read.Numbers,
            };
            var turnedHash = rot == 0 ? hash : _hashService.ComputeHash(new MemoryStream(bytes));
            var (match, fromRead) = await RunGatedAsync(() =>
            {
                var m = gameService.FindClosestMatch(turnedHash, rot == 0 ? artHashes : null, ocr,
                    EffectiveFilter(setFilter, DigimonReadConfidence), null, scanEdgeHash: rot == 0 ? edgeHash : null);
                return (m, gameService.LastMatchDiagnostics?.DecisionPhase == OcrCollectorNumberPhase);
            });
            if (fromRead) return match;
        }
        return current;
    }

    /// <summary>
    /// Image-only match of a landscape card fed sideways (a Star Wars: Unlimited Leader or Base): the scan arrives
    /// portrait-framed with the card turned 90°, so its 0° hash is nothing like the catalog's landscape art. Tries
    /// both quarter turns and keeps the most confident hit that <paramref name="isLandscape"/> accepts — a portrait
    /// card must never be matched from a rotated scan. Used only when the 0° match is missing or weak (&lt; 50), as
    /// for Riftbound Battlefields (<see cref="RefineRiftboundAsync"/>).
    /// </summary>
    private async Task<CardMatch?> RefineLandscapeAsync(
        byte[] imageBytes, ICardGameService gameService, IReadOnlySet<string>? setFilter, CardMatch? current,
        Func<CardMatch, bool> isLandscape)
    {
        if (current is not null && (current.Confidence ?? 0) >= 50) return current;

        CardMatch? best = null;
        foreach (var rot in (int[])[90, 270])
        {
            var rotHash = _hashService.ComputeHash(new MemoryStream(RotateImage(imageBytes, rot)));
            var art = await FindMatchAsync(() => gameService.FindClosestMatch(rotHash, null, null, setFilter, null, scanEdgeHash: null));
            if (art is not null && isLandscape(art) && (best is null || (art.Confidence ?? 0) > (best.Confidence ?? 0)))
                best = art;
        }
        if (best is null || (current is not null && (best.Confidence ?? 0) <= (current.Confidence ?? 0)))
            return current;

        _logger.LogInformation(
            "{Game} scan matched by rotated landscape artwork (\"{Name}\" {Set} #{Num}, conf {Conf:F0}) — card fed sideways",
            gameService.Game, best.Name, best.SetCode, best.CollectorNumber, best.Confidence ?? 0);
        return best;
    }

    /// <summary>Render a downscaled JPEG <c>data:</c> URI so the SPA can preview an uploaded scan whose
    /// own format a browser can't display in an <c>&lt;img&gt;</c> (TIFF). Returns null on failure —
    /// the caller falls back to a placeholder; matching itself is unaffected.</summary>
    public static string? RenderPreviewDataUri(byte[] imageBytes, int maxDim = 1400) =>
        RenderPreviewJpeg(imageBytes, maxDim) is { } jpeg
            ? "data:image/jpeg;base64," + Convert.ToBase64String(jpeg)
            : null;

    /// <summary>Render a downscaled JPEG of any image <see cref="OmniCard.Imaging.ImageOps"/> can decode,
    /// for previewing formats a browser can't display (TIFF). Returns null on failure.</summary>
    public static byte[]? RenderPreviewJpeg(byte[] imageBytes, int maxDim = 1400)
    {
        try
        {
            using var src = OmniCard.Imaging.ImageOps.Decode(imageBytes);
            var scale = Math.Min(1.0, (double)maxDim / Math.Max(src.Width, src.Height));
            var w = Math.Max(1, (int)Math.Round(src.Width * scale));
            var h = Math.Max(1, (int)Math.Round(src.Height * scale));
            using var dst = OmniCard.Imaging.ImageOps.Resize(src, w, h);
            return OmniCard.Imaging.ImageOps.EncodeJpeg(dst, 85);
        }
        catch
        {
            return null;
        }
    }

    // Rotate an encoded image (degrees clockwise) and re-encode as PNG. Used to try alternate scan orientations.
    private static byte[] RotateImage(byte[] imageBytes, int degreesClockwise)
    {
        using var bmp = OmniCard.Imaging.ImageOps.Decode(imageBytes);
        using var rotated = OmniCard.Imaging.ImageOps.Rotate(bmp, degreesClockwise);
        return OmniCard.Imaging.ImageOps.EncodePng(rotated);
    }

    private async Task<(CardMatch? Match, ulong Hash)> RetryRotatedAsync(
        byte[] imageBytes, CardGame game, ICardGameService gameService, bool isFoil,
        IReadOnlySet<string>? setFilter, ulong originalHash, LanguageEvidence? languageEvidence = null)
    {
        languageEvidence ??= new LanguageEvidence();
        try
        {
            var rotatedBytes = RotateImage(imageBytes, 180);
            ulong rotatedHash = _hashService.ComputeHash(new MemoryStream(rotatedBytes));

            OcrMatchResult? ocr = null;
            switch (game)
            {
                case CardGame.OnePiece:
                    {
                        var texts = await _ocrService.ReadOptcgCollectorTextsAsync(rotatedBytes);
                        if (texts.Count > 0) ocr = new OcrMatchResult { CollectorTexts = texts };
                        break;
                    }
                case CardGame.Riftbound:
                    {
                        var (cn, conf) = await _ocrService.DetectRiftboundCollectorNumberAsync(rotatedBytes);
                        if (cn is not null && conf >= 0.5) ocr = new OcrMatchResult { CollectorNumber = cn, CollectorNumberConfidence = conf };
                        break;
                    }
                case CardGame.Pokemon when (await _ocrService.ReadPokemonCodeAsync(rotatedBytes)) is { CatalogNumber: not null, SetCode: not null } pokemonCode:
                    ocr = PokemonCodeOcr(pokemonCode);
                    if (CardLanguages.Normalize(pokemonCode.Language) is { } pokemonLang) languageEvidence.Detected ??= pokemonLang;
                    break;
                case CardGame.Digimon:
                    ocr = DigimonOcr(await _ocrService.ReadDigimonNumbersAsync(rotatedBytes));
                    break;
                case CardGame.Gundam:
                    ocr = DigimonOcr(await _ocrService.ReadGundamNumbersAsync(rotatedBytes));
                    break;
                case CardGame.Pokemon or CardGame.YuGiOh or CardGame.FinalFantasy:
                    {
                        var spec = game switch
                        {
                            CardGame.Pokemon => PokemonService.OcrSpec,
                            CardGame.YuGiOh => YugiohService.OcrSpec,
                            _ => FinalFantasyService.OcrSpec,
                        };
                        var (cn, conf) = await _ocrService.DetectCollectorNumberAsync(rotatedBytes, spec);
                        cn = NormalizeCollectorRead(game, cn, languageEvidence);
                        if (cn is not null && conf >= 0.5) ocr = new OcrMatchResult { CollectorNumber = cn, CollectorNumberConfidence = conf };
                        break;
                    }
                case CardGame.Cyberpunk:
                    {
                        var code = await _ocrService.ReadCyberpunkCodeAsync(rotatedBytes);
                        if (code.CatalogNumber is not null)
                            ocr = new OcrMatchResult
                            {
                                CollectorNumber = code.CatalogNumber,
                                CollectorNumberConfidence = CyberpunkReadConfidence,
                                SetCode = code.SetCode,
                            };
                        break;
                    }
                case CardGame.StarWarsUnlimited:
                    {
                        var code = await _ocrService.ReadStarWarsUnlimitedCodeAsync(rotatedBytes);
                        if (code.CatalogNumber is not null)
                        {
                            ocr = new OcrMatchResult
                            {
                                CollectorNumber = code.CatalogNumber,
                                CollectorNumberConfidence = StarWarsUnlimitedReadConfidence,
                                SetCode = code.SetCode,
                                CollectorTexts = code.AlternateNumbers,
                            };
                            if (CardLanguages.Normalize(code.Language) is { } lang) languageEvidence.Detected ??= lang;
                        }
                        break;
                    }
                case CardGame.Lorcana:
                    {
                        var code = await _ocrService.ReadLorcanaCodeAsync(rotatedBytes);
                        if (code.Number is not null)
                        {
                            ocr = new OcrMatchResult
                            {
                                CollectorNumber = code.Number,
                                CollectorNumberConfidence = LorcanaReadConfidence,
                                SetCode = code.SetCode,
                            };
                            if (CardLanguages.Normalize(code.Language) is { } lang) languageEvidence.Detected ??= lang;
                        }
                        break;
                    }
            }

            ulong? rotatedEdge = isFoil && IsEdgeHashGame(game)
                ? _hashService.ComputeEdgeHash(new MemoryStream(rotatedBytes))
                : null;

            var match = await FindMatchAsync(() => gameService.FindClosestMatch(rotatedHash, null, ocr, setFilter, null, scanEdgeHash: rotatedEdge));
            return match is not null ? (match, rotatedHash) : (null, originalHash);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Rotated-retry match failed for {Game}", game);
            return (null, originalHash);
        }
    }

    // Centre-crop fractions (per edge) tried when hashing a scan. 0 = the untrimmed image. The small
    // trims correct for the mat/border a flatbed/phone scan puts around the card; ~2% was optimal on a
    // real batch, with 4% covering thicker borders. Keeping 0 means borderless sources never regress.
    private static readonly double[] CropFractions = [0.0, 0.02, 0.04];

    /// <summary>Perceptual hashes of the scan at each <see cref="CropFractions"/> border trim, all taken
    /// from the one decoded bitmap (each trim cropped in memory). The first entry is always the full image.</summary>
    private List<(double Frac, ulong Hash)> ComputeHashCandidates(SkiaSharp.SKBitmap src)
    {
        var result = new List<(double, ulong)>();
        foreach (var f in CropFractions)
        {
            if (f == 0)
            {
                result.Add((0, _hashService.ComputeHash(src)));
                continue;
            }
            int x = (int)(src.Width * f), y = (int)(src.Height * f);
            int w = src.Width - 2 * x, h = src.Height - 2 * y;
            if (w < 10 || h < 10) continue;
            using var crop = OmniCard.Imaging.ImageOps.Crop(src, new System.Drawing.Rectangle(x, y, w, h));
            result.Add((f, _hashService.ComputeHash(crop)));
        }
        return result;
    }

    private static bool IsEdgeHashGame(CardGame game) =>
        game is CardGame.OnePiece or CardGame.Riftbound or CardGame.Pokemon or CardGame.YuGiOh or CardGame.FinalFantasy
            or CardGame.Cyberpunk or CardGame.Lorcana or CardGame.StarWarsUnlimited or CardGame.UnionArena
            or CardGame.FleshAndBlood or CardGame.Gundam or CardGame.Sorcery or CardGame.Digimon
            or CardGame.DragonBallSuper;

    /// <summary>Lazily loads the MTG set-symbol hashes into the OCR service (needed for symbol
    /// detection). Cheap no-op after the first call.</summary>
    private void EnsureSymbolHashes()
    {
        if (_symbolsLoaded)
            return;
        lock (_symbolLock)
        {
            if (_symbolsLoaded)
                return;
            try
            {
                if (_ocrService.SymbolHashes.Count == 0 &&
                    _gameServices.TryGetValue(CardGame.Mtg, out var mtg) && mtg is ScryfallService scryfall)
                {
                    _ocrService.SymbolHashes = scryfall.GetSymbolHashes();
                    _logger.LogInformation("Loaded {Count} MTG symbol hashes into OCR service", _ocrService.SymbolHashes.Count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load MTG symbol hashes");
            }
            _symbolsLoaded = true;
        }
    }

    internal static ScanMatchDto ToDto(CardMatch? match, CardGame game, ulong hash) => new()
    {
        Matched = match is not null,
        Game = game.ToString(),
        GameCardId = match?.GameSpecificId,
        Name = match?.Name,
        SetName = match?.SetName,
        SetCode = match?.SetCode,
        CollectorNumber = match?.CollectorNumber,
        Rarity = match?.Rarity,
        ImageUri = match?.ImageUri,
        Confidence = match?.Confidence,
        Language = match?.Language,
        ScanHash = hash.ToString(),
        Alternatives = match?.Alternatives is { Count: > 0 } alternatives
            ? alternatives.Select(a =>
            {
                var (foil, foilType) = PrintingFinish.Of(a.Source);
                return new ScanSearchResultDto(a.GameSpecificId, a.Name, a.SetCode, a.SetName, a.CollectorNumber,
                    a.Rarity, a.ImageUri, a.Language, foil, foilType);
            }).ToList()
            : null,
    };
}
