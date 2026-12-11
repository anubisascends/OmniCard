using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Scanning;

namespace OmniCard.Web.Services.ScanBatches;

/// <summary>
/// Builds a scan batch's diagnostics file: one zip with every scan of the batch, the image the matcher
/// actually read (after scanner-profile normalization), the catalog art of the matched and the corrected
/// card, the stored match and the reviewer's correction per card, the batch's match settings and scanner
/// profiles, and optionally a fresh match of each image with the matcher's own log lines
/// (<see cref="MatchTraceCapture"/>). Meant to be sent to whoever is improving the matching, so a bad
/// batch can be replayed and looked at outside this install. The zip is written in the background under
/// <c>{data}/scan-diagnostics/</c> (the Scan page polls for progress) and kept for a day.
/// </summary>
public sealed class ScanBatchDiagnosticsService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ScanBatchStorage storage,
    string diagnosticsRoot,
    IScanMatcher matcher,
    TimeProvider clock,
    ILogger<ScanBatchDiagnosticsService> logger,
    IScanNormalizer? normalizer = null,
    IScannerCalibrationSettingsService? scannerSettings = null,
    CardImageCacheService? cardImages = null,
    string edition = "Server")
{
    public const string FolderName = "scan-diagnostics";

    /// <summary>Format of the zip's layout, for whoever reads it (bumped when files move or change meaning).</summary>
    public const int FormatVersion = 1;

    /// <summary>How long a finished file stays downloadable.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(1);

    private static readonly JsonSerializerOptions Json = new(ScanBatchStorage.Json) { WriteIndented = true };

    private readonly ConcurrentDictionary<string, Job> _jobs = new(StringComparer.Ordinal);

    private sealed class Job
    {
        public required string Id { get; init; }
        public required int BatchId { get; init; }
        public required int UserId { get; init; }
        public required string FileName { get; init; }
        public required string Path { get; init; }
        public required DateTime CreatedUtc { get; init; }
        public required ScanBatchDiagnosticsRequest Request { get; init; }
        public volatile string Status = Running;
        public int Done;
        public int Total;
        public string? Error;
        public long? SizeBytes;
    }

    public const string Running = "Running";
    public const string Done = "Done";
    public const string Failed = "Failed";

    /// <summary>Start preparing the file for <paramref name="batchId"/>. A file of the same batch the caller
    /// is already preparing is returned instead of starting a second one.</summary>
    public ScanBatchDiagnosticsJobDto Start(int batchId, int userId, ScanBatchDiagnosticsRequest request)
    {
        PurgeExpired();
        if (_jobs.Values.FirstOrDefault(j => j.BatchId == batchId && j.UserId == userId && j.Status == Running) is { } running)
            return ToDto(running);

        ScanBatch batch;
        using (var ctx = dbFactory.CreateDbContext())
            batch = ctx.ScanBatches.AsNoTracking().FirstOrDefault(b => b.Id == batchId)
                    ?? throw new ScanBatchException(ScanBatchErrorKind.NotFound, "Scan batch not found.");
        if (batch.Status == ScanBatchStatus.Uploading)
            throw new ScanBatchException(ScanBatchErrorKind.Conflict, "This batch is still being saved.");

        Directory.CreateDirectory(diagnosticsRoot);
        var now = clock.GetUtcNow().UtcDateTime;
        var id = Guid.NewGuid().ToString("N");
        var fileName = $"omnicard-scan-diagnostics-{batch.Id}-{SafeName(batch.Name, 40)}-{now:yyyyMMdd-HHmm}.zip";
        var job = new Job
        {
            Id = id,
            BatchId = batchId,
            UserId = userId,
            FileName = fileName,
            Path = Path.Combine(diagnosticsRoot, id + ".zip"),
            CreatedUtc = now,
            Request = request,
        };
        _jobs[id] = job;
        _ = Task.Run(() => RunAsync(job));
        return ToDto(job);
    }

    /// <summary>The caller's job (any job for an admin), or null.</summary>
    public ScanBatchDiagnosticsJobDto? Get(string jobId, int userId, bool isAdmin) =>
        Find(jobId, userId, isAdmin) is { } job ? ToDto(job) : null;

    /// <summary>The finished file to download, or null when there's none (unknown, someone else's, not done).</summary>
    public (string Path, string FileName)? File(string jobId, int userId, bool isAdmin) =>
        Find(jobId, userId, isAdmin) is { Status: Done } job && System.IO.File.Exists(job.Path)
            ? (job.Path, job.FileName)
            : null;

    /// <summary>Build the file and wait for it (tests; the API runs it in the background).</summary>
    internal async Task<ScanBatchDiagnosticsJobDto> RunNowAsync(int batchId, int userId, ScanBatchDiagnosticsRequest request)
    {
        var started = Start(batchId, userId, request);
        while (_jobs.TryGetValue(started.Id, out var job) && job.Status == Running)
            await Task.Delay(20);
        return Get(started.Id, userId, isAdmin: true)!;
    }

    internal string? PathOf(string jobId) => _jobs.TryGetValue(jobId, out var job) ? job.Path : null;

    private Job? Find(string jobId, int userId, bool isAdmin) =>
        _jobs.TryGetValue(jobId, out var job) && (isAdmin || job.UserId == userId) ? job : null;

    private static ScanBatchDiagnosticsJobDto ToDto(Job job) => new()
    {
        Id = job.Id,
        BatchId = job.BatchId,
        Status = job.Status,
        Done = Volatile.Read(ref job.Done),
        Total = Volatile.Read(ref job.Total),
        FileName = job.FileName,
        SizeBytes = job.SizeBytes,
        Error = job.Error,
    };

    /// <summary>Forget jobs older than <see cref="KeepFor"/> and delete their files (and any file left by a
    /// restart, which the in-memory list no longer knows).</summary>
    private void PurgeExpired()
    {
        var cutoff = clock.GetUtcNow().UtcDateTime - KeepFor;
        foreach (var job in _jobs.Values.Where(j => j.CreatedUtc < cutoff && j.Status != Running).ToList())
        {
            _jobs.TryRemove(job.Id, out _);
            TryDelete(job.Path);
        }
        if (!Directory.Exists(diagnosticsRoot))
            return;
        var known = _jobs.Values.Select(j => j.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(diagnosticsRoot))
            if (!known.Contains(file) && System.IO.File.GetLastWriteTimeUtc(file) < cutoff)
                TryDelete(file);
    }

    private static void TryDelete(string path)
    {
        try { System.IO.File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private async Task RunAsync(Job job)
    {
        try
        {
            await WriteAsync(job);
            job.SizeBytes = new FileInfo(job.Path).Length;
            job.Status = Done;
            logger.LogInformation("Wrote scan diagnostics for batch {Batch}: {File} ({Size:N0} bytes)",
                job.BatchId, job.FileName, job.SizeBytes);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Writing scan diagnostics for batch {Batch} failed", job.BatchId);
            job.Error = ex.Message;
            job.Status = Failed;
            TryDelete(job.Path);
        }
    }

    // --- the file ---

    private async Task WriteAsync(Job job)
    {
        ScanBatch batch;
        List<ScanBatchItem> items;
        await using (var ctx = await dbFactory.CreateDbContextAsync())
        {
            batch = await ctx.ScanBatches.AsNoTracking().FirstAsync(b => b.Id == job.BatchId);
            items = await ctx.ScanBatchItems.AsNoTracking()
                .Where(i => i.ScanBatchId == job.BatchId)
                .OrderBy(i => i.Sequence).ThenBy(i => i.Id)
                .ToListAsync();
        }

        var entries = items.Select(i => new Entry(i, Deserialize<ScanMatchDto>(i.MatchJson), Deserialize<ScanSearchResultDto>(i.OverrideJson)))
            .ToList();
        foreach (var e in entries)
        {
            e.Outcome = OutcomeOf(e.Item, e.Match, e.Correction);
            e.Changes = ChangesOf(batch, e.Item, e.Match, e.Correction);
        }
        var included = job.Request.ProblemsOnly ? entries.Where(e => IsProblem(e.Outcome, e.Changes)).ToList() : entries;
        Volatile.Write(ref job.Total, included.Count);

        await using var file = new FileStream(job.Path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: false);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        var catalog = new Dictionary<string, string?>(StringComparer.Ordinal);
        var records = new List<ItemRecord>(included.Count);
        var traceStats = new TraceStats();

        foreach (var e in included)
        {
            records.Add(await WriteItemAsync(zip, job, batch, e, catalog, traceStats));
            Interlocked.Increment(ref job.Done);
        }

        WriteJson(zip, "items.json", records);
        WriteText(zip, "items.csv", ItemsCsv(records));
        WriteJson(zip, "manifest.json", Manifest(job, batch, entries, included.Count, traceStats));
        WriteText(zip, "report.html", ReportHtml(batch, records, job.Request.IncludeTrace));
        WriteText(zip, "README.md", Readme(batch, job.Request));
    }

    private sealed class Entry(ScanBatchItem item, ScanMatchDto? match, ScanSearchResultDto? correction)
    {
        public ScanBatchItem Item { get; } = item;
        public ScanMatchDto? Match { get; } = match;
        public ScanSearchResultDto? Correction { get; } = correction;
        public string Outcome { get; set; } = "";
        public IReadOnlyList<string> Changes { get; set; } = [];
    }

    private sealed class TraceStats
    {
        public int Run;
        public int Failed;
        public int AgreesWithFinal;
        public int AgreesWithStored;
        public int ReviewedRun;
        public int ReviewedAgreesWithFinal;
    }

    private async Task<ItemRecord> WriteItemAsync(ZipArchive zip, Job job, ScanBatch batch, Entry e,
        Dictionary<string, string?> catalog, TraceStats stats)
    {
        var item = e.Item;
        var prefix = $"{item.Sequence:0000}-{item.Id}";
        string? scanEntry = null, previewEntry = null, normalizedEntry = null;
        NormalizationRecord? normalization = null;
        TraceRecord? trace = null;

        byte[]? bytes = null;
        var scanPath = string.IsNullOrEmpty(item.StoredFileName) ? null : storage.ItemPath(batch.Id, item.StoredFileName);
        if (scanPath is not null && System.IO.File.Exists(scanPath))
        {
            bytes = await System.IO.File.ReadAllBytesAsync(scanPath);
            scanEntry = $"scans/{prefix}{Path.GetExtension(item.StoredFileName).ToLowerInvariant()}";
            WriteBytes(zip, scanEntry, bytes);
        }
        if (!string.IsNullOrEmpty(item.PreviewFileName) && System.IO.File.Exists(storage.ItemPath(batch.Id, item.PreviewFileName)))
        {
            previewEntry = $"scans/{prefix}.preview.jpg";
            WriteBytes(zip, previewEntry, await System.IO.File.ReadAllBytesAsync(storage.ItemPath(batch.Id, item.PreviewFileName)));
        }

        var profileId = item.ScannerProfileId ?? batch.ScannerProfileId;
        if (bytes is not null)
        {
            // What the matcher reads: the scan brought into the reference layout for its scanner. With a trace
            // this runs inside the capture so the normalizer's own log line lands in it too.
            using var scope = job.Request.IncludeTrace ? MatchTraceCapture.Begin() : default(MatchTraceCapture.Scope?);
            var watch = Stopwatch.StartNew();
            ScannerReading? reading = null;
            try
            {
                reading = normalizer?.Normalize(bytes, batch.Game, profileId, batch.DefaultContainerId);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Normalizing {File} for diagnostics failed", item.OriginalFileName);
            }
            if (reading is not null)
            {
                normalization = new NormalizationRecord(reading.Applied, reading.Scan.Reason, reading.Scan.DpiX, reading.Scan.DpiY,
                    reading.ToDto());
                if (reading.Applied)
                {
                    normalizedEntry = $"normalized/{prefix}{ImageExtension(reading.Image)}";
                    WriteBytes(zip, normalizedEntry, reading.Image);
                }
            }

            if (job.Request.IncludeTrace && item.State != ScanBatchItemState.Duplicate)
                trace = await TraceAsync(zip, batch, e, prefix, reading?.Image ?? bytes, reading, scope!.Value.Capture, watch, stats);
        }

        var matchedImage = e.Match is { Matched: true, GameCardId: { Length: > 0 } mid }
            ? await CatalogImageAsync(zip, batch.Game, mid, e.Match.ImageUri, catalog)
            : null;
        var correctedImage = e.Correction is { } c && !SameCard(c.GameCardId, e.Match?.GameCardId)
            ? await CatalogImageAsync(zip, batch.Game, c.GameCardId, c.ImageUri, catalog)
            : null;
        if (trace?.Match is { Matched: true, GameCardId: { Length: > 0 } tid } fresh
            && !SameCard(tid, e.Match?.GameCardId) && !SameCard(tid, e.Correction?.GameCardId))
            trace = trace with { ImageEntry = await CatalogImageAsync(zip, batch.Game, tid, fresh.ImageUri, catalog) };

        return new ItemRecord
        {
            Sequence = item.Sequence,
            ItemId = item.Id,
            OriginalFileName = item.OriginalFileName,
            ContentHash = item.ContentHash,
            DuplicateOfItemId = item.DuplicateOfItemId,
            ScannerProfileId = item.ScannerProfileId,
            Status = item.Status.ToString(),
            State = item.State.ToString(),
            Outcome = e.Outcome,
            Changes = e.Changes,
            Error = item.Error,
            Images = new ImagesRecord(scanEntry, previewEntry, normalizedEntry, matchedImage, correctedImage),
            Normalization = normalization,
            Match = e.Match,
            Correction = e.Correction,
            Final = FinalOf(e.Match, e.Correction),
            Copy = new CopyRecord(item.Include, item.Verified, item.Condition, item.Language, item.IsFoil, item.FoilType, item.Quantity),
            Trace = trace,
        };
    }

    private async Task<TraceRecord> TraceAsync(ZipArchive zip, ScanBatch batch, Entry e, string prefix, byte[] image,
        ScannerReading? reading, MatchTraceCapture capture, Stopwatch watch, TraceStats stats)
    {
        ScanMatchDto? fresh = null;
        string? error = null;
        try
        {
            fresh = await matcher.MatchAsync(image, batch.Game, e.Item.IsFoil, batch.SetCodeList, batch.Language);
            fresh = fresh with { Scanner = reading?.ToDto(), ScanPreviewDataUri = null };
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        watch.Stop();

        var lines = capture.Lines;
        var log = new StringBuilder();
        foreach (var line in lines)
            log.AppendLine(line);
        if (capture.Truncated)
            log.AppendLine($"… cut off after {MatchTraceCapture.MaxLines} lines");
        var logEntry = $"trace/{prefix}.log";
        WriteText(zip, logEntry, log.ToString());

        var finalId = FinalOf(e.Match, e.Correction)?.GameCardId;
        var freshId = fresh is { Matched: true } ? fresh.GameCardId : null;
        var agreesFinal = SameCard(freshId, finalId);
        var agreesStored = SameCard(freshId, e.Match is { Matched: true } ? e.Match.GameCardId : null);
        stats.Run++;
        if (error is not null) stats.Failed++;
        if (agreesFinal) stats.AgreesWithFinal++;
        if (agreesStored) stats.AgreesWithStored++;
        if (IsReviewed(e.Item, e.Correction))
        {
            stats.ReviewedRun++;
            if (agreesFinal) stats.ReviewedAgreesWithFinal++;
        }
        return new TraceRecord(fresh, error, (long)watch.Elapsed.TotalMilliseconds, agreesStored, agreesFinal, logEntry, lines.Count, null);
    }

    private async Task<string?> CatalogImageAsync(ZipArchive zip, CardGame game, string cardId, string? imageUri,
        Dictionary<string, string?> written)
    {
        if (written.TryGetValue(cardId, out var known))
            return known;
        string? entry = null;
        try
        {
            if (cardImages is not null && await LocalCatalogFileAsync(game, cardId, imageUri) is { } path)
            {
                entry = $"catalog/{SafeName(cardId, 80)}{Path.GetExtension(path).ToLowerInvariant()}";
                WriteBytes(zip, entry, await System.IO.File.ReadAllBytesAsync(path));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "Couldn't add catalog art of {CardId} to scan diagnostics", cardId);
            entry = null;
        }
        written[cardId] = entry;
        return entry;
    }

    /// <summary>The card's art in the server's image cache, downloading it there first when needed.</summary>
    private async Task<string?> LocalCatalogFileAsync(CardGame game, string cardId, string? imageUri)
    {
        if (string.IsNullOrWhiteSpace(imageUri))
            return null;
        if (imageUri.StartsWith(CardImageCacheService.RequestPath + "/", StringComparison.OrdinalIgnoreCase))
        {
            var rel = imageUri[(CardImageCacheService.RequestPath.Length + 1)..].Split('?')[0];
            var local = Path.GetFullPath(Path.Combine(cardImages!.Root, rel));
            return local.StartsWith(Path.GetFullPath(cardImages.Root), StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(local)
                ? local
                : null;
        }
        if (!imageUri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        return await cardImages!.EnsureCachedAsync(game, cardId, imageUri, timeout.Token)
            ? Path.Combine(cardImages.Root, cardImages.RelativePath(game, cardId, imageUri))
            : null;
    }

    // --- classification ---

    /// <summary>What happened to a card, in one word: <c>duplicate</c>, <c>removed</c>, <c>error</c>,
    /// <c>pending</c>, <c>unmatched</c> (no match, nobody named the card), <c>identified</c> (no match, the
    /// reviewer named the card), <c>corrected</c> (the reviewer picked another card than the match),
    /// <c>confirmed</c> (reviewed or committed as matched) or <c>unreviewed</c>.</summary>
    internal static string OutcomeOf(ScanBatchItem item, ScanMatchDto? match, ScanSearchResultDto? correction)
    {
        if (item.State == ScanBatchItemState.Duplicate) return "duplicate";
        if (item.State == ScanBatchItemState.Removed) return "removed";
        if (item.Status == ScanBatchItemStatus.Error) return "error";
        if (item.Status == ScanBatchItemStatus.Pending) return "pending";
        var matchedId = match is { Matched: true } ? match.GameCardId : null;
        if (correction is not null && !SameCard(correction.GameCardId, matchedId))
            return string.IsNullOrEmpty(matchedId) ? "identified" : "corrected";
        if (string.IsNullOrEmpty(matchedId)) return "unmatched";
        return IsReviewed(item, correction) ? "confirmed" : "unreviewed";
    }

    private static bool IsReviewed(ScanBatchItem item, ScanSearchResultDto? correction) =>
        item.Verified || correction is not null || item.State == ScanBatchItemState.Committed;

    /// <summary>Properties of the copy the reviewer set differently from what the match said.</summary>
    internal static IReadOnlyList<string> ChangesOf(ScanBatch batch, ScanBatchItem item, ScanMatchDto? match, ScanSearchResultDto? correction)
    {
        var changes = new List<string>();
        if (match is not { Matched: true } || item.Status != ScanBatchItemStatus.Matched)
            return changes;
        var matchLanguage = CardLanguages.Normalize(match.Language) ?? CardLanguages.English;
        var copyLanguage = CardLanguages.Normalize(item.Language) ?? CardLanguages.English;
        if (correction is null && !string.Equals(matchLanguage, copyLanguage, StringComparison.OrdinalIgnoreCase))
            changes.Add($"language: {matchLanguage} → {copyLanguage}");
        var matchFoil = match.FoilDetected ?? batch.IsFoil;
        if (correction?.Foil is null && matchFoil != item.IsFoil)
            changes.Add($"foil: {(matchFoil ? "foil" : "non-foil")} → {(item.IsFoil ? "foil" : "non-foil")}");
        return changes;
    }

    internal static bool IsProblem(string outcome, IReadOnlyList<string> changes) =>
        outcome is "corrected" or "identified" or "unmatched" or "error" or "removed" || changes.Count > 0;

    private static bool SameCard(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static CardRecord? FinalOf(ScanMatchDto? match, ScanSearchResultDto? correction) =>
        correction is not null
            ? new CardRecord("correction", correction.GameCardId, correction.Name, correction.SetCode, correction.CollectorNumber, correction.Language)
            : match is { Matched: true, GameCardId: { Length: > 0 } id }
                ? new CardRecord("match", id, match.Name, match.SetCode, match.CollectorNumber, match.Language)
                : null;

    // --- records written to items.json ---

    private sealed record ItemRecord
    {
        public int Sequence { get; init; }
        public int ItemId { get; init; }
        public string OriginalFileName { get; init; } = "";
        public string? ContentHash { get; init; }
        public int? DuplicateOfItemId { get; init; }
        public string? ScannerProfileId { get; init; }
        public string Status { get; init; } = "";
        public string State { get; init; } = "";
        public string Outcome { get; init; } = "";
        public IReadOnlyList<string> Changes { get; init; } = [];
        public string? Error { get; init; }
        public ImagesRecord Images { get; init; } = new(null, null, null, null, null);
        public NormalizationRecord? Normalization { get; init; }
        public ScanMatchDto? Match { get; init; }
        public ScanSearchResultDto? Correction { get; init; }
        public CardRecord? Final { get; init; }
        public CopyRecord Copy { get; init; } = new(false, false, "NM", null, false, null, 1);
        public TraceRecord? Trace { get; init; }
    }

    private sealed record ImagesRecord(string? Scan, string? Preview, string? Normalized, string? Matched, string? Corrected);

    private sealed record NormalizationRecord(bool Applied, string Reason, double? DpiX, double? DpiY, ScanScannerDto? Scanner);

    private sealed record CardRecord(string Source, string GameCardId, string? Name, string? SetCode, string? CollectorNumber, string? Language);

    private sealed record CopyRecord(bool Include, bool Verified, string Condition, string? Language, bool IsFoil, string? FoilType, int Quantity);

    private sealed record TraceRecord(ScanMatchDto? Match, string? Error, long ElapsedMs, bool AgreesWithStoredMatch,
        bool AgreesWithFinal, string Log, int LogLines, string? ImageEntry);

    // --- the other files ---

    private object Manifest(Job job, ScanBatch batch, List<Entry> all, int included, TraceStats stats)
    {
        var profileIds = new[] { batch.ScannerProfileId }
            .Concat(all.Select(e => e.Item.ScannerProfileId))
            .Concat(all.Select(e => e.Match?.Scanner?.ProfileId))
            .Concat(all.Select(e => e.Match?.Scanner?.SuggestedProfileId))
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new
        {
            format = FormatVersion,
            createdUtc = clock.GetUtcNow().UtcDateTime,
            app = new
            {
                version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
                edition,
                os = RuntimeInformation.OSDescription,
                runtime = RuntimeInformation.FrameworkDescription,
                processors = Environment.ProcessorCount,
            },
            options = job.Request,
            batch = new
            {
                batch.Id,
                batch.Name,
                Game = batch.Game.ToString(),
                Status = batch.Status.ToString(),
                Source = string.IsNullOrEmpty(batch.FolderKey) ? "upload" : "watched-folder",
                batch.FolderKey,
                batch.CreatedUtc,
                batch.LastFileUtc,
                batch.ReadyUtc,
                batch.ClosedUtc,
                settings = new
                {
                    batch.IsFoil,
                    batch.Condition,
                    batch.Language,
                    SetCodes = batch.SetCodeList,
                    batch.DefaultContainerId,
                    batch.ScannerProfileId,
                },
            },
            counts = new
            {
                items = all.Count,
                inFile = included,
                outcomes = all.GroupBy(e => e.Outcome).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
                withChanges = all.Count(e => e.Changes.Count > 0),
            },
            trace = job.Request.IncludeTrace
                ? new
                {
                    stats.Run,
                    stats.Failed,
                    stats.AgreesWithStored,
                    stats.AgreesWithFinal,
                    reviewed = stats.ReviewedRun,
                    reviewedAgreesWithFinal = stats.ReviewedAgreesWithFinal,
                }
                : null,
            scannerProfiles = profileIds.Select(id => (object?)scannerSettings?.Find(id) ?? new { Id = id, missing = true }).ToList(),
        };
    }

    private static string ItemsCsv(List<ItemRecord> records)
    {
        var sb = new StringBuilder();
        sb.AppendLine("sequence,itemId,file,outcome,changes,matchedId,matchedName,matchedSet,matchedNumber,confidence,finalId,finalName,finalSet,finalNumber,language,foil,traceId,traceAgreesWithFinal,error");
        foreach (var r in records)
        {
            var m = r.Match is { Matched: true } ? r.Match : null;
            var fresh = r.Trace?.Match is { Matched: true } t ? t.GameCardId : null;
            string[] cells =
            [
                r.Sequence.ToString(CultureInfo.InvariantCulture), r.ItemId.ToString(CultureInfo.InvariantCulture),
                r.OriginalFileName, r.Outcome, string.Join("; ", r.Changes),
                m?.GameCardId ?? "", m?.Name ?? "", m?.SetCode ?? "", m?.CollectorNumber ?? "",
                m?.Confidence?.ToString("0.###", CultureInfo.InvariantCulture) ?? "",
                r.Final?.GameCardId ?? "", r.Final?.Name ?? "", r.Final?.SetCode ?? "", r.Final?.CollectorNumber ?? "",
                r.Copy.Language ?? "", r.Copy.IsFoil ? "foil" : "",
                fresh ?? "", r.Trace is null ? "" : r.Trace.AgreesWithFinal ? "yes" : "no", r.Error ?? "",
            ];
            sb.AppendLine(string.Join(',', cells.Select(Csv)));
        }
        return sb.ToString();
    }

    private static string Csv(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;

    private static string ReportHtml(ScanBatch batch, List<ItemRecord> records, bool trace)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        static string Img(string? entry) => entry is null ? "<span class=none>—</span>" : $"<img loading=lazy src=\"{H(entry)}\">";
        static string Card(string? name, string? set, string? number, string? id) => name is null
            ? ""
            : $"<div class=card>{H(name)}<br><small>{H(set?.ToUpperInvariant())} #{H(number)}<br>{H(id)}</small></div>";

        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html><head><meta charset=utf-8><title>")
            .Append(H($"Scan diagnostics – {batch.Name}"))
            .Append("</title><style>body{font:14px system-ui,sans-serif;margin:16px}table{border-collapse:collapse}td,th{border:1px solid #ccc;padding:6px;vertical-align:top;text-align:left}img{width:200px;display:block}small{color:#555}.o-corrected,.o-identified,.o-error,.o-unmatched,.o-removed{background:#fff1f0}.o-confirmed{background:#f0fff4}.card{margin-top:4px}.none{color:#999}</style></head><body>")
            .Append("<h1>").Append(H(batch.Name)).Append("</h1><p>")
            .Append(H($"{batch.Game} · batch {batch.Id} · {records.Count} card(s) in this file. Details per card are in items.json."))
            .Append("</p><table><tr><th>#</th><th>Outcome</th><th>Scan</th><th>Read as</th><th>Matched</th><th>Corrected to</th>");
        if (trace) sb.Append("<th>Matched again now</th>");
        sb.Append("</tr>");
        foreach (var r in records)
        {
            var m = r.Match is { Matched: true } ? r.Match : null;
            sb.Append("<tr class=\"o-").Append(H(r.Outcome)).Append("\"><td>").Append(r.Sequence).Append("<br><small>")
                .Append(H(r.OriginalFileName)).Append("</small></td><td>").Append(H(r.Outcome));
            foreach (var c in r.Changes) sb.Append("<br><small>").Append(H(c)).Append("</small>");
            if (r.Error is not null) sb.Append("<br><small>").Append(H(r.Error)).Append("</small>");
            sb.Append("</td><td>").Append(Img(r.Images.Preview ?? (IsBrowserImage(r.Images.Scan) ? r.Images.Scan : null)))
                .Append("</td><td>").Append(Img(IsBrowserImage(r.Images.Normalized) ? r.Images.Normalized : null))
                .Append("</td><td>").Append(Img(r.Images.Matched))
                .Append(Card(m?.Name, m?.SetCode, m?.CollectorNumber, m?.GameCardId));
            if (m?.Confidence is { } conf) sb.Append("<small>confidence ").Append(conf.ToString("0.###", CultureInfo.InvariantCulture)).Append("</small>");
            sb.Append("</td><td>");
            if (r.Correction is { } c2 && r.Final?.Source == "correction" && r.Outcome is "corrected" or "identified")
                sb.Append(Img(r.Images.Corrected)).Append(Card(c2.Name, c2.SetCode, c2.CollectorNumber, c2.GameCardId));
            sb.Append("</td>");
            if (trace)
            {
                sb.Append("<td>");
                if (r.Trace is { } t)
                {
                    var tm = t.Match is { Matched: true } ? t.Match : null;
                    sb.Append(t.AgreesWithFinal ? "✔ agrees" : "✘ differs");
                    if (!t.AgreesWithFinal && tm is not null)
                        sb.Append(Img(t.ImageEntry ?? (SameCard(tm.GameCardId, m?.GameCardId) ? r.Images.Matched : null)))
                            .Append(Card(tm.Name, tm.SetCode, tm.CollectorNumber, tm.GameCardId));
                    sb.Append("<br><a href=\"").Append(H(t.Log)).Append("\">log</a>");
                }
                sb.Append("</td>");
            }
            sb.Append("</tr>");
        }
        sb.Append("</table></body></html>");
        return sb.ToString();
    }

    private static bool IsBrowserImage(string? entry) =>
        entry is not null && Path.GetExtension(entry).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png";

    private static string Readme(ScanBatch batch, ScanBatchDiagnosticsRequest request) => $"""
        # OmniCard scan diagnostics — {batch.Name}

        Batch {batch.Id}, {batch.Game}. Written by OmniCard's Scan page ▸ Diagnostics so the matching can be
        looked at outside this install. {(request.ProblemsOnly
            ? "Only the cards that were corrected, edited, unmatched, failed or removed are included."
            : "Every card of the batch is included.")}

        ## Files

        - `manifest.json` — app version/edition/OS, the batch's match settings (foil, language, sets, scanner
          profile) as they were when it was created, the scanner profiles involved, and outcome counts.
        - `items.json` — one record per card, in scan order:
          - `outcome`: confirmed, corrected (reviewer picked another card), identified (no match, reviewer named
            it), unmatched, unreviewed, error, pending, removed, duplicate.
          - `changes`: copy properties the reviewer set differently from the match (language, foil).
          - `match`: the stored match (ScanMatchDto) — what the matcher said when the batch was matched.
          - `correction`: the reviewer's pick (ScanSearchResultDto), when there is one. `final` = the identity
            that was (or would be) committed.
          - `normalization`: how the scan was brought into the reference layout for its scanner profile.
          - `images`: paths inside this zip (see below).
          - `trace` (only when "{nameof(request.IncludeTrace)}" was on): a fresh match of the same image with the
            current code — its result, timing, whether it agrees with the stored match and with the final
            identity, and its log under `trace/`.
        - `items.csv` — the same, flattened for a quick look.
        - `report.html` — open in a browser: scan, normalized image, matched and corrected art side by side.
        - `scans/` — the stored scans exactly as matched (`NNNN-itemId.ext`; `.preview.jpg` beside TIFFs).
        - `normalized/` — the image the matcher actually read, when normalization changed it.
        - `catalog/` — catalog art of the matched, corrected and freshly matched cards, by card id.
        - `trace/` — per-card matcher log (debug level), when a trace was requested.

        ## Notes

        - A committed batch has already taught OmniCard its corrections (scan hash → card), so a fresh trace
          of such a batch can be decided by that learned correction rather than by the image.
        - Prices, notes and tags of the copies are left out.
        """;

    // --- zip helpers ---

    private static void WriteBytes(ZipArchive zip, string name, byte[] bytes)
    {
        var level = Path.GetExtension(name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp"
            ? CompressionLevel.NoCompression
            : CompressionLevel.Fastest;
        var entry = zip.CreateEntry(name, level);
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    private static void WriteText(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(new UTF8Encoding(false).GetBytes(text));
    }

    private static void WriteJson<T>(ZipArchive zip, string name, T value)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        JsonSerializer.Serialize(stream, value, Json);
    }

    private static string ImageExtension(byte[] bytes) => bytes switch
    {
        [0xFF, 0xD8, ..] => ".jpg",
        [0x89, 0x50, 0x4E, 0x47, ..] => ".png",
        [0x49, 0x49, ..] or [0x4D, 0x4D, ..] => ".tif",
        _ => ".bin",
    };

    private static T? Deserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<T>(json, ScanBatchStorage.Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>A name safe for a file or zip entry: letters, digits, '-', '_' and '.', at most <paramref name="max"/> long.</summary>
    internal static string SafeName(string value, int max)
    {
        var sb = new StringBuilder(Math.Min(value.Length, max));
        foreach (var ch in value)
        {
            if (sb.Length >= max) break;
            sb.Append(char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.' ? ch : '_');
        }
        var name = sb.ToString().Trim('.', '_');
        return name.Length == 0 ? "batch" : name;
    }
}
