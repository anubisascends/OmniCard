using OmniCard.Collection.Inventory;
using OmniCard.Collection.Pricing;
using OmniCard.Collection.Sets;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services;

/// <summary>
/// Runs the per-game catalog refresh operations (download bulk data / update prices / compute image
/// hashes) server-side as background jobs, so the web app no longer depends on the desktop to keep
/// the SQLite catalog caches current. One job runs at a time (these are heavy, and they write the
/// catalog DBs): a manual start is refused while another job runs, while a scheduled one
/// (<see cref="RunAndWaitAsync"/>, used by <see cref="CatalogScheduleHostedService"/>) waits its turn.
/// Progress is captured for the SPA to poll. State lives in memory only — a refresh is re-triggerable,
/// so losing status on restart is harmless.
/// </summary>
public sealed class CatalogRefreshService
{
    public static readonly IReadOnlySet<string> Operations =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "prices", "bulk", "hashes", "images", "setcodes", "sealed" };

    private readonly Dictionary<CardGame, ICardGameService> _games;
    private readonly CardImageCacheService _imageCache;
    private readonly ICatalogLanguageSettingsService? _languages;
    private readonly ISetCodeOverrideService? _setCodeOverrides;
    private readonly SetCodeChangeService? _setCodeChanges;
    private readonly ISealedCatalogService? _sealed;
    private readonly SealedCatalogLinkService? _sealedLinks;
    private readonly PriceHistoryService? _priceHistory;
    private readonly ILogger<CatalogRefreshService> _logger;
    private readonly object _lock = new();
    // Held by the running job (released when it completes).
    private readonly SemaphoreSlim _gate = new(1, 1);
    private JobState? _running;
    private readonly LinkedList<JobState> _recent = new(); // most-recent-first, capped

    public CatalogRefreshService(
        IEnumerable<ICardGameService> games,
        CardImageCacheService imageCache,
        ILogger<CatalogRefreshService> logger,
        ICatalogLanguageSettingsService? languages = null,
        ISetCodeOverrideService? setCodeOverrides = null,
        SetCodeChangeService? setCodeChanges = null,
        ISealedCatalogService? sealedCatalog = null,
        SealedCatalogLinkService? sealedLinks = null,
        PriceHistoryService? priceHistory = null)
    {
        _games = games.ToDictionary(g => g.Game);
        _imageCache = imageCache;
        _logger = logger;
        _languages = languages;
        _setCodeOverrides = setCodeOverrides;
        _setCodeChanges = setCodeChanges;
        _sealed = sealedCatalog;
        _sealedLinks = sealedLinks;
        _priceHistory = priceHistory;
    }

    /// <summary>Immutable snapshot of a refresh job for the API.</summary>
    public sealed record JobSnapshot(
        string Game, string Operation, string State, string Message, string StartedAt, string? FinishedAt,
        bool Scheduled = false);

    public sealed record StatusSnapshot(JobSnapshot? Running, IReadOnlyList<JobSnapshot> Recent);

    public bool TryStart(CardGame game, string operation, out string? error)
    {
        if (!TryResolve(game, operation, out var service, out error))
            return false;

        if (!_gate.Wait(0))
        {
            lock (_lock)
                error = _running is { } r
                    ? $"A catalog refresh is already running ({r.Game} {r.Operation})"
                    : "A catalog refresh is already running";
            return false;
        }

        var job = Begin(game, operation, scheduled: false);
        // Fire-and-forget: the job owns its lifecycle and records completion into state.
        _ = Task.Run(() => RunAsync(service, job, CancellationToken.None));
        error = null;
        return true;
    }

    /// <summary>Runs one job to completion, first waiting for any running job to finish. Returns the
    /// finished job (state succeeded/failed); throws <see cref="ArgumentException"/> for an unknown
    /// operation or unavailable game.</summary>
    public async Task<JobSnapshot> RunAndWaitAsync(CardGame game, string operation, bool scheduled, CancellationToken ct)
    {
        if (!TryResolve(game, operation, out var service, out var error))
            throw new ArgumentException(error);

        await _gate.WaitAsync(ct);
        var job = Begin(game, operation, scheduled);
        await RunAsync(service, job, ct);
        lock (_lock)
            return job.ToSnapshot();
    }

    private bool TryResolve(CardGame game, string operation, out ICardGameService service, out string? error)
    {
        service = null!;
        if (!Operations.Contains(operation))
        {
            error = $"Unknown operation '{operation}' (expected prices, bulk, hashes, images, setcodes or sealed)";
            return false;
        }
        if (!_games.TryGetValue(game, out service!))
        {
            error = $"Game {game} is not available";
            return false;
        }
        if (operation.Equals("setcodes", StringComparison.OrdinalIgnoreCase) && service is not ISetCodeAware)
        {
            error = $"{game} set codes can't be corrected";
            return false;
        }
        if (operation.Equals("sealed", StringComparison.OrdinalIgnoreCase) && _sealed?.Supports(game) != true)
        {
            error = $"{game} has no sealed product catalog";
            return false;
        }
        error = null;
        return true;
    }

    /// <summary>Applies the saved set-code overrides to <paramref name="game"/>'s catalog now, or after the
    /// running job when one is busy (used when an override is saved or removed).</summary>
    public void QueueSetCodes(CardGame game)
    {
        if (TryStart(game, "setcodes", out var error)) return;
        if (error is null || !error.Contains("already running")) return;
        _ = Task.Run(async () =>
        {
            try { await RunAndWaitAsync(game, "setcodes", scheduled: false, CancellationToken.None); }
            catch (Exception ex) { _logger.LogError(ex, "Queued {Game} set code pass failed", game); }
        });
    }

    /// <summary>At startup: applies the set-code corrections (overrides + automatic fixes) to every game
    /// that has them, so a new correction takes effect without waiting for the next download. Only a
    /// pass that changed something shows in the job list.</summary>
    public async Task ApplySetCodesForAllAsync(CancellationToken ct)
    {
        foreach (var (game, service) in _games)
        {
            if (service is not ISetCodeAware) continue;
            await _gate.WaitAsync(ct);
            var job = new JobState
            {
                Game = game, Operation = "setcodes", State = "running", Message = "Starting…",
                StartedAt = DateTime.UtcNow, Scheduled = true,
            };
            try
            {
                var summary = await ApplySetCodesAsync(service, game, isBulk: false, ct);
                if (summary is null) { _gate.Release(); continue; }
                lock (_lock) _running = job;
                Complete(job, "succeeded", summary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Startup set code pass failed for {Game}", game);
                lock (_lock) _running = job;
                Complete(job, "failed", ex.Message);
            }
        }
    }

    /// <summary>Hands a game's set-code changes (from a download, or a set-code pass when
    /// <paramref name="isBulk"/> is false) to the collection. Returns a summary, or null when nothing
    /// changed.</summary>
    private async Task<string?> ApplySetCodesAsync(ICardGameService service, CardGame game, bool isBulk, CancellationToken ct)
    {
        if (service is not ISetCodeAware aware) return null;
        if (!isBulk && _setCodeOverrides is not null)
            aware.SetCodeOverrides = _setCodeOverrides.Get(game);
        var changes = isBulk ? aware.LastSetCodeChanges : await aware.ApplySetCodesAsync(ct);
        if (changes.Count == 0) return null;
        var report = _setCodeChanges?.Apply(game, changes) ?? SetCodeFixupReport.Empty;
        return "Set codes: " + string.Join("; ", changes.Select(c => $"{c.SetName} {c.OldCode} → {c.NewCode}"))
            + $" — {report.Describe()}.";
    }

    // Caller holds the gate.
    private JobState Begin(CardGame game, string operation, bool scheduled)
    {
        var job = new JobState
        {
            Game = game,
            Operation = operation.ToLowerInvariant(),
            State = "running",
            Message = "Starting…",
            StartedAt = DateTime.UtcNow,
            Scheduled = scheduled,
        };
        lock (_lock)
            _running = job;
        return job;
    }

    public StatusSnapshot Status()
    {
        lock (_lock)
        {
            return new StatusSnapshot(_running?.ToSnapshot(), _recent.Select(j => j.ToSnapshot()).ToList());
        }
    }

    private async Task RunAsync(ICardGameService service, JobState job, CancellationToken ct)
    {
        void SetMessage(string message)
        {
            // Progress<T> reports asynchronously, so a late callback can arrive after the job has
            // completed — don't let it clobber the terminal "succeeded"/"failed" message.
            lock (_lock)
            {
                if (job.State == "running")
                    job.Message = message;
            }
        }

        try
        {
            // Apply the saved language selection so a bulk download fetches (and prunes) exactly it.
            if (_languages is not null && service is ICatalogLanguageAware languageAware)
                languageAware.CatalogLanguages = _languages.GetLanguages(job.Game);
            // And the saved set-code overrides, which a download and a set-code pass apply.
            if (_setCodeOverrides is not null && service is ISetCodeAware setCodeAware)
                setCodeAware.SetCodeOverrides = _setCodeOverrides.Get(job.Game);

            _logger.LogInformation("Catalog refresh started: {Game} {Operation}", job.Game, job.Operation);
            string? setCodeSummary = null;
            string? resultMessage = null;
            switch (job.Operation)
            {
                case "prices":
                    await service.UpdatePricesAsync(new Progress<PriceUpdateProgress>(p => SetMessage(p.Message)), ct);
                    RecordPriceHistory(() => _priceHistory?.Record(job.Game), job.Game);
                    break;
                case "bulk":
                    await service.DownloadBulkDataAsync(new Progress<string>(SetMessage), ct);
                    setCodeSummary = await ApplySetCodesAsync(service, job.Game, isBulk: true, ct);
                    RecordPriceHistory(() => _priceHistory?.Record(job.Game), job.Game); // a download brings prices too
                    break;
                case "setcodes":
                    setCodeSummary = await ApplySetCodesAsync(service, job.Game, isBulk: false, ct)
                        ?? "Set codes are up to date.";
                    break;
                case "hashes":
                    await service.ComputeImageHashesAsync(forceAll: false, progress: new Progress<string>(SetMessage), ct: ct);
                    break;
                case "images":
                    await DownloadImagesAsync(service, job.Game, SetMessage, ct);
                    break;
                case "sealed":
                    var count = await _sealed!.RefreshAsync(job.Game, new Progress<string>(SetMessage), ct);
                    var repriced = _sealedLinks?.ApplyCatalogPrices(job.Game) ?? 0;
                    RecordPriceHistory(() => _priceHistory?.RecordSealed(job.Game), job.Game);
                    resultMessage = $"Sealed products updated ({count} products, {repriced} of yours repriced)";
                    break;
            }
            // A language the source serves that the built-in list doesn't know yet: remember it so it
            // can be downloaded, tagged and searched from now on (and after a restart).
            if (_languages is not null && service is ICatalogLanguageAware aware && aware.DiscoveredLanguages.Count > 0)
            {
                var added = _languages.AddDiscoveredLanguages(job.Game, aware.DiscoveredLanguages);
                if (added.Count > 0)
                    _logger.LogInformation("New {Game} card languages found in the catalog source: {Languages}",
                        job.Game, string.Join(", ", added));
            }
            // Keep the job's last progress line (e.g. "prices updated (N cards)") as its result.
            string message;
            lock (_lock)
                message = resultMessage ?? (job.Message is "Starting…" or "" ? "Completed" : job.Message);
            if (setCodeSummary is not null)
                message = job.Operation == "setcodes" ? setCodeSummary : $"{message} {setCodeSummary}";
            Complete(job, "succeeded", message);
            _logger.LogInformation("Catalog refresh finished: {Game} {Operation}", job.Game, job.Operation);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Catalog refresh failed: {Game} {Operation}", job.Game, job.Operation);
            Complete(job, "failed", ex.Message);
        }
    }

    /// <summary>Downloads every printing's artwork for a game into the server image cache
    /// (skip-if-present), walking the catalog set-by-set so progress is meaningful.</summary>
    private async Task DownloadImagesAsync(ICardGameService service, CardGame game, Action<string> setMessage, CancellationToken ct)
    {
        var sets = service.GetAvailableSets();
        int setNo = 0, downloaded = 0, total = 0;
        foreach (var set in sets)
        {
            ct.ThrowIfCancellationRequested();
            setNo++;
            setMessage($"Set {setNo}/{sets.Count} ({set.SetCode}) — {downloaded} images cached");
            List<SetCatalogCard> cards;
            try { cards = service.GetSetCards(set.SetCode); }
            catch { continue; }

            foreach (var card in cards)
            {
                total++;
                if (await _imageCache.EnsureCachedAsync(game, card.GameCardId, card.ImageUri))
                    downloaded++;
            }
        }
        setMessage($"Cached {downloaded}/{total} images across {sets.Count} sets");
    }

    private void Complete(JobState job, string state, string message)
    {
        lock (_lock)
        {
            job.State = state;
            job.Message = message;
            job.FinishedAt = DateTime.UtcNow;
            _recent.AddFirst(job);
            while (_recent.Count > 10)
                _recent.RemoveLast();
            if (ReferenceEquals(_running, job))
                _running = null;
        }
        _gate.Release();
    }

    /// <summary>Writes the price history of what the store holds after a job brought new prices. A failure is
    /// logged, never fails the job (the catalog itself is already updated).</summary>
    private void RecordPriceHistory(Func<int?> record, CardGame game)
    {
        try
        {
            var written = record();
            if (written > 0)
                _logger.LogInformation("Price history: {Count} {Game} prices recorded", written, game);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't record {Game} price history", game);
        }
    }

    private sealed class JobState
    {
        public CardGame Game;
        public string Operation = "";
        public string State = "";
        public string Message = "";
        public DateTime StartedAt;
        public DateTime? FinishedAt;
        public bool Scheduled;

        public JobSnapshot ToSnapshot() => new(
            Game.ToString(), Operation, State, Message,
            StartedAt.ToString("o"), FinishedAt?.ToString("o"), Scheduled);
    }
}
