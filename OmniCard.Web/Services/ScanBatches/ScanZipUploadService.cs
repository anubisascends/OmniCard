using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Settings;
using OmniCard.Web.Api.Controllers;

namespace OmniCard.Web.Services.ScanBatches;

/// <summary>Where a zip upload is: still arriving, being unpacked, finished, or failed.</summary>
public enum ScanZipUploadState { Receiving, Unpacking, Done, Failed }

/// <summary>
/// Scan ▸ Upload zip: a zip of scan images (scanned somewhere else) becomes background scan batches, one
/// per top-level folder, exactly as if it had been dropped in a watched folder.
///
/// <para>The zip arrives in pieces of <see cref="ChunkSize"/> bytes (<see cref="Start"/> →
/// <see cref="AppendAsync"/> per piece → <see cref="Finish"/>), because a Cloudflare Tunnel refuses any
/// request over 100 MB and IIS any over ~28.6 MB. Each piece says where it starts; one that starts at
/// or before what's already there overwrites from that point, so a piece whose answer was lost is
/// simply sent again, and an upload cut off part-way carries on from what the server has
/// (<see cref="Get"/>). Each upload lives in <c>{data}/scan-uploads/{id}/</c> (<c>upload.json</c> +
/// <c>upload.zip</c>).</para>
///
/// <para>Once all of it is there the zip is unpacked in the background, straight from the zip into
/// batch storage (no second copy on disk): a single folder wrapping everything is looked through; each
/// top-level folder becomes a batch named "name / folder", loose files one named after the zip. Entries
/// are read by their own names only — never written to a path taken from the zip — and anything that
/// isn't an image (or is over <see cref="CardScanController.MaxFileSize"/>) is skipped and reported.
/// Exact copies of images already in a batch are set aside as duplicates, as for a watched folder. A
/// batch is released (Matching, unclaimed) as soon as its images are in, so matching starts on the first
/// folder while the rest unpack. A restart mid-unpack carries on: batches already released are kept,
/// the half-made one is thrown away and redone (<see cref="ResumeInterrupted"/>).</para>
/// </summary>
public sealed class ScanZipUploadService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ScanBatchStorage storage,
    IDataPathService dataPaths,
    TimeProvider clock,
    ILogger<ScanZipUploadService> logger)
{
    public const string FolderName = "scan-uploads";

    /// <summary>The largest zip accepted: 4 GiB.</summary>
    public const long MaxZipBytes = 4L * 1024 * 1024 * 1024;

    /// <summary>Bytes per piece: under IIS's default request limit (30,000,000) and Cloudflare's 100 MB.</summary>
    public const int ChunkSize = 16 * 1024 * 1024;

    /// <summary>The most a zip may unpack to (sum of its images' sizes): a zip bomb is turned away.</summary>
    public const long MaxUnpackedBytes = 16L * 1024 * 1024 * 1024;

    /// <summary>Free space kept on the data drive beyond what an upload needs.</summary>
    public const long DiskHeadroomBytes = 1L * 1024 * 1024 * 1024;

    /// <summary>How long an upload may go without a new piece before it's thrown away; also how long a
    /// finished one's result is kept for the dialog.</summary>
    public static readonly TimeSpan AbandonedAfter = TimeSpan.FromDays(1);

    private const int MaxSkippedListed = 20;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task> _unpacking = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>For tests: free bytes on the data drive (null = ask the drive).</summary>
    internal Func<long>? FreeSpaceOverride { get; set; }

    public string Root => Path.Combine(dataPaths.DataDirectory, FolderName);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // --- the upload's record (upload.json) ---

    /// <summary>One upload's settings and progress, kept beside its zip.</summary>
    internal sealed class Upload
    {
        public string Id { get; set; } = "";
        public int UserId { get; set; }
        public string UserName { get; set; } = "";
        public CardGame Game { get; set; }
        public string Name { get; set; } = "";
        public string FileName { get; set; } = "";
        public long Size { get; set; }
        public bool IsFoil { get; set; }
        public string? Condition { get; set; }
        public string? Language { get; set; }
        public List<string> SetCodes { get; set; } = [];
        public int? DefaultContainerId { get; set; }
        public string? ScannerProfileId { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }
        public ScanZipUploadState State { get; set; }
        public string? Error { get; set; }
        /// <summary>The batches made so far, by folder key ("" = loose files), and whether each is done.</summary>
        public List<UnpackedGroup> Groups { get; set; } = [];
        public int Skipped { get; set; }
        public List<string> SkippedFiles { get; set; } = [];
    }

    internal sealed class UnpackedGroup
    {
        public string Key { get; set; } = "";
        public int BatchId { get; set; }
        public bool Done { get; set; }
        /// <summary>Images taken in, duplicates included.</summary>
        public int Images { get; set; }
        public int Duplicates { get; set; }
    }

    private string UploadDirectory(string id) => Path.Combine(Root, id);
    private string ZipPath(string id) => Path.Combine(UploadDirectory(id), "upload.zip");
    private string RecordPath(string id) => Path.Combine(UploadDirectory(id), "upload.json");

    private static bool IsValidId(string id) => Guid.TryParseExact(id, "N", out _);

    private Upload? Load(string id)
    {
        if (!IsValidId(id)) return null;
        var path = RecordPath(id);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<Upload>(File.ReadAllText(path), Json);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            logger.LogWarning(ex, "Couldn't read zip upload {Id}", id);
            return null;
        }
    }

    private void Save(Upload upload)
    {
        upload.UpdatedUtc = Now;
        var path = RecordPath(upload.Id);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(upload, Json));
        File.Move(temp, path, overwrite: true);
    }

    private long Received(string id)
    {
        var zip = new FileInfo(ZipPath(id));
        return zip.Exists ? zip.Length : 0;
    }

    private ScanZipUploadDto ToDto(Upload u) => new()
    {
        Id = u.Id,
        Game = u.Game.ToString(),
        Name = u.Name,
        FileName = u.FileName,
        Size = u.Size,
        Received = u.State == ScanZipUploadState.Receiving ? Received(u.Id) : u.Size,
        ChunkSize = ChunkSize,
        State = u.State.ToString(),
        Error = u.Error,
        CreatedUtc = DateTime.SpecifyKind(u.CreatedUtc, DateTimeKind.Utc),
        Batches = u.Groups.Count,
        Images = u.Groups.Sum(g => g.Images),
        Duplicates = u.Groups.Sum(g => g.Duplicates),
        Skipped = u.Skipped,
        SkippedFiles = u.SkippedFiles,
    };

    private Upload RequireOwn(string id, int userId)
    {
        var upload = Load(id) ?? throw new ScanBatchException(ScanBatchErrorKind.NotFound, "Upload not found.");
        if (upload.UserId != userId)
            throw new ScanBatchException(ScanBatchErrorKind.Forbidden, "Only the person uploading this zip can do that.");
        return upload;
    }

    private SemaphoreSlim LockFor(string id) => _locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));

    // --- the upload ---

    /// <summary>The batch name for a zip: the given name, else the zip's name without its extension.</summary>
    internal static string BatchName(string? name, string fileName)
    {
        if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
        var stem = Path.GetFileNameWithoutExtension((fileName ?? "").Replace('\\', '/').Split('/')[^1]).Trim();
        return stem.Length > 0 ? stem : "Zip upload";
    }

    /// <summary>Open an upload. Refuses a zip over <see cref="MaxZipBytes"/> or one the data drive hasn't
    /// room for (the zip plus its images, plus <see cref="DiskHeadroomBytes"/>).</summary>
    public ScanZipUploadDto Start(CardGame game, ScanZipUploadStartRequest request, int userId, string userName)
    {
        if (request.Size <= 0)
            throw new ScanBatchException(ScanBatchErrorKind.BadRequest, "The zip is empty.");
        if (request.Size > MaxZipBytes)
            throw new ScanBatchException(ScanBatchErrorKind.BadRequest,
                $"The zip is {FormatBytes(request.Size)}; the most that can be uploaded is {FormatBytes(MaxZipBytes)}. Split it into smaller zips.");
        if (!Path.GetExtension(request.FileName ?? "").Equals(".zip", StringComparison.OrdinalIgnoreCase))
            throw new ScanBatchException(ScanBatchErrorKind.BadRequest, "Only .zip files can be uploaded.");

        Directory.CreateDirectory(Root);
        // The zip, then its images unpacked beside it (they barely compress), with room to spare.
        var needed = request.Size * 2 + DiskHeadroomBytes;
        var free = FreeBytes();
        if (free < needed)
            throw new ScanBatchException(ScanBatchErrorKind.Conflict,
                $"The server is short of disk space: the upload needs about {FormatBytes(needed)} free and {FormatBytes(free)} is.");

        var setCodes = (request.SetCodes ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var now = Now;
        var upload = new Upload
        {
            Id = Guid.NewGuid().ToString("N"),
            UserId = userId,
            UserName = userName,
            Game = game,
            Name = Truncate(BatchName(request.Name, request.FileName ?? ""), 150),
            FileName = Truncate(Path.GetFileName((request.FileName ?? "").Replace('\\', '/')), 260),
            Size = request.Size,
            IsFoil = request.IsFoil,
            Condition = string.IsNullOrWhiteSpace(request.Condition) ? null : request.Condition.Trim(),
            Language = CardLanguages.Normalize(request.Language),
            SetCodes = setCodes,
            DefaultContainerId = request.DefaultContainerId is > 0 ? request.DefaultContainerId : null,
            ScannerProfileId = string.IsNullOrWhiteSpace(request.ScannerProfileId) ? null : Truncate(request.ScannerProfileId.Trim(), 64),
            CreatedUtc = now,
            State = ScanZipUploadState.Receiving,
        };
        Directory.CreateDirectory(UploadDirectory(upload.Id));
        File.Create(ZipPath(upload.Id)).Dispose();
        Save(upload);
        logger.LogInformation("{User} started uploading {File} ({Size}) as {Game} scan batches", userName, upload.FileName,
            FormatBytes(upload.Size), game);
        return ToDto(upload);
    }

    private long FreeBytes()
    {
        if (FreeSpaceOverride is { } free) return free();
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Root))!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return long.MaxValue; // can't tell (a network share): let the write fail instead
        }
    }

    /// <summary>The caller's uploads that haven't finished arriving (to resume) or were finished recently
    /// (to show what came of them), newest first.</summary>
    public IReadOnlyList<ScanZipUploadDto> List(int userId)
    {
        if (!Directory.Exists(Root)) return [];
        return Directory.EnumerateDirectories(Root)
            .Select(d => Load(Path.GetFileName(d)))
            .Where(u => u is not null && u.UserId == userId)
            .Select(u => ToDto(u!))
            .OrderByDescending(u => u.CreatedUtc)
            .ToList();
    }

    public ScanZipUploadDto Get(string id, int userId) => ToDto(RequireOwn(id, userId));

    /// <summary>Write one piece starting at <paramref name="offset"/>. A piece that starts at or before
    /// the end of what's there overwrites from that point (a resend); one past the end is refused with the
    /// size the server has, so the browser can carry on from there. Returns the bytes now held.</summary>
    public async Task<long> AppendAsync(string id, int userId, long offset, Stream body, CancellationToken ct)
    {
        var gate = LockFor(id);
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(30), ct))
            throw new ScanBatchException(ScanBatchErrorKind.Conflict, "Another piece of this upload is still being written.");
        try
        {
            var upload = RequireOwn(id, userId);
            if (upload.State != ScanZipUploadState.Receiving)
                throw new ScanBatchException(ScanBatchErrorKind.Conflict, "This upload has already been completed.");
            var path = ZipPath(id);
            await using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1 << 16,
                FileOptions.Asynchronous);
            if (offset < 0 || offset > file.Length)
                throw new ScanZipOffsetException(file.Length);
            file.SetLength(offset);
            file.Position = offset;

            var limit = Math.Min(ChunkSize, upload.Size - offset);
            var buffer = new byte[1 << 16];
            long written = 0;
            int read;
            while ((read = await body.ReadAsync(buffer, ct)) > 0)
            {
                if (written + read > limit)
                    throw new ScanBatchException(ScanBatchErrorKind.BadRequest,
                        written + read + offset > upload.Size ? "More was sent than the zip's size." : "The piece is too large.");
                // The first bytes must be a zip's: refuse anything else before gigabytes of it arrive.
                if (offset == 0 && written == 0 && read >= 4 && !LooksLikeZip(buffer.AsSpan(0, read)))
                    throw new ScanBatchException(ScanBatchErrorKind.BadRequest, "That file isn't a zip.");
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
                written += read;
            }
            await file.FlushAsync(ct);
            Save(upload); // its time is what the purge of abandoned uploads reads
            return file.Length;
        }
        finally
        {
            gate.Release();
        }
    }

    private static bool LooksLikeZip(ReadOnlySpan<byte> head) =>
        head[0] == (byte)'P' && head[1] == (byte)'K' && head[2] is 3 or 5 or 7 && head[3] is 4 or 6 or 8;

    /// <summary>All of it is there: check it's a readable zip and start unpacking it in the background.</summary>
    public ScanZipUploadDto Finish(string id, int userId)
    {
        var gate = LockFor(id);
        gate.Wait();
        try
        {
            var upload = RequireOwn(id, userId);
            if (upload.State != ScanZipUploadState.Receiving)
                return ToDto(upload); // finishing twice is harmless
            var received = Received(id);
            if (received != upload.Size)
                throw new ScanZipOffsetException(received);
            upload.State = ScanZipUploadState.Unpacking;
            Save(upload);
            logger.LogInformation("{File} arrived ({Size}); unpacking it into {Game} scan batches", upload.FileName,
                FormatBytes(upload.Size), upload.Game);
            StartUnpacking(upload.Id);
            return ToDto(upload);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Throw an upload away: one still arriving, or the record of a finished one. An upload being
    /// unpacked can't be cancelled (its batches can be discarded once they're listed).</summary>
    public void Cancel(string id, int userId)
    {
        var gate = LockFor(id);
        gate.Wait();
        try
        {
            var upload = Load(id);
            if (upload is null) return;
            if (upload.UserId != userId)
                throw new ScanBatchException(ScanBatchErrorKind.Forbidden, "Only the person uploading this zip can cancel it.");
            if (upload.State == ScanZipUploadState.Unpacking)
                throw new ScanBatchException(ScanBatchErrorKind.Conflict, "The zip is being unpacked; discard its batches instead.");
            DeleteUpload(id);
            logger.LogInformation("Cancelled zip upload {File}", upload.FileName);
        }
        finally
        {
            gate.Release();
        }
    }

    private void DeleteUpload(string id)
    {
        try
        {
            var dir = UploadDirectory(id);
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Couldn't delete zip upload {Id}; the next purge will retry", id);
        }
        _locks.TryRemove(id, out _);
    }

    // --- background work ---

    /// <summary>Carry on with uploads a restart cut off mid-unpack. Called once at startup.</summary>
    public void ResumeInterrupted()
    {
        if (!Directory.Exists(Root)) return;
        foreach (var dir in Directory.EnumerateDirectories(Root))
        {
            if (Load(Path.GetFileName(dir)) is { State: ScanZipUploadState.Unpacking } upload)
            {
                logger.LogInformation("Resuming the unpacking of {File}", upload.FileName);
                StartUnpacking(upload.Id);
            }
        }
    }

    /// <summary>Delete uploads that stopped arriving, and finished ones' records, after
    /// <see cref="AbandonedAfter"/>. Returns how many were deleted.</summary>
    public int PurgeExpired()
    {
        if (!Directory.Exists(Root)) return 0;
        var cutoff = Now - AbandonedAfter;
        var purged = 0;
        foreach (var dir in Directory.EnumerateDirectories(Root))
        {
            var id = Path.GetFileName(dir);
            if (_unpacking.ContainsKey(id)) continue;
            var upload = Load(id);
            var last = upload?.UpdatedUtc ?? Directory.GetLastWriteTimeUtc(dir);
            if (upload is { State: ScanZipUploadState.Unpacking } || last >= cutoff)
                continue;
            DeleteUpload(id);
            purged++;
        }
        if (purged > 0)
            logger.LogInformation("Purged {Count} old zip upload(s)", purged);
        return purged;
    }

    private void StartUnpacking(string id)
    {
        _unpacking.GetOrAdd(id, key => Task.Run(() =>
        {
            try
            {
                Unpack(key);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unpacking zip upload {Id} failed", key);
                Fail(key, "The zip couldn't be unpacked: " + ex.Message);
            }
            finally
            {
                _unpacking.TryRemove(key, out _);
            }
        }));
    }

    /// <summary>For tests: wait for any background unpacking to finish.</summary>
    internal Task WhenIdleAsync() => Task.WhenAll(_unpacking.Values);

    private void Fail(string id, string error)
    {
        if (Load(id) is not { } upload) return;
        // Batches already released stay; a half-made one goes.
        using (var ctx = dbFactory.CreateDbContext())
            foreach (var g in upload.Groups.Where(g => !g.Done))
                DeleteBatch(ctx, g.BatchId);
        upload.Groups.RemoveAll(g => !g.Done);
        upload.State = ScanZipUploadState.Failed;
        upload.Error = Truncate(error, 1000);
        Save(upload);
        TryDelete(ZipPath(id));
    }

    /// <summary>An image entry of the zip and the batch it goes to.</summary>
    internal readonly record struct ZipImage(ZipArchiveEntry Entry, string Path, string GroupKey);

    /// <summary>Sort the zip's entries: images by batch (its top-level folder, after looking through a
    /// single folder that wraps everything; "" = loose files), and the files skipped. Folders and files
    /// named <c>_*</c> or <c>.*</c> (macOS <c>__MACOSX</c>, <c>._</c> forks), <c>Thumbs.db</c> and
    /// <c>desktop.ini</c> are passed over silently, as a watched folder does.</summary>
    internal static (List<ZipImage> Images, List<string> Skipped) Classify(IEnumerable<ZipArchiveEntry> entries)
    {
        var images = new List<(ZipArchiveEntry Entry, string[] Segments)>();
        var skipped = new List<string>();
        foreach (var entry in entries)
        {
            var path = entry.FullName.Replace('\\', '/').Trim('/');
            if (path.Length == 0 || entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                continue; // a folder entry
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Any(s => s is "." or ".."))
            {
                skipped.Add(path);
                continue;
            }
            if (segments[..^1].Any(s => s[0] is '_' or '.'))
                continue;
            var name = segments[^1];
            if (name[0] is '.' || name.StartsWith("~$", StringComparison.Ordinal)
                || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)
                || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!CardScanController.IsAcceptedImage(contentType: null, name))
            {
                skipped.Add(path);
                continue;
            }
            images.Add((entry, segments));
        }

        // A zip made by zipping a folder holds that one folder: look through it (and any like it inside).
        var depth = 0;
        while (images.Count > 0 && images.All(i => i.Segments.Length > depth + 1)
               && images.Select(i => i.Segments[depth]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
            depth++;

        var result = images
            .Select(i => new ZipImage(i.Entry, string.Join('/', i.Segments),
                i.Segments.Length > depth + 1 ? i.Segments[depth] : ""))
            .OrderBy(i => i.GroupKey.Length == 0 ? 0 : 1)
            .ThenBy(i => i.GroupKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return (result, skipped);
    }

    private void Unpack(string id)
    {
        var upload = Load(id);
        if (upload is not { State: ScanZipUploadState.Unpacking }) return;

        // A restart part-way: the batch being filled is thrown away and redone; released ones are kept.
        using (var ctx = dbFactory.CreateDbContext())
            foreach (var g in upload.Groups.Where(g => !g.Done))
                DeleteBatch(ctx, g.BatchId);
        upload.Groups.RemoveAll(g => !g.Done);

        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(ZipPath(id));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            Fail(id, "That file isn't a readable zip: " + ex.Message);
            return;
        }

        using (zip)
        {
            var (images, skipped) = Classify(zip.Entries);
            var tooLarge = images.Where(i => i.Entry.Length > CardScanController.MaxFileSize).ToList();
            images = images.Except(tooLarge).ToList();
            skipped.AddRange(tooLarge.Select(i => i.Path + " (over 30 MB)"));
            upload.Skipped = skipped.Count;
            upload.SkippedFiles = skipped.Take(MaxSkippedListed).ToList();

            var unpacked = images.Sum(i => i.Entry.Length);
            if (unpacked > MaxUnpackedBytes)
            {
                Fail(id, $"The zip would unpack to {FormatBytes(unpacked)}; the most allowed is {FormatBytes(MaxUnpackedBytes)}.");
                return;
            }
            if (images.Count == 0)
            {
                Fail(id, skipped.Count > 0
                    ? "The zip holds no JPEG, PNG or TIFF images."
                    : "The zip is empty.");
                return;
            }
            var free = FreeBytes();
            if (free < unpacked + DiskHeadroomBytes)
            {
                Fail(id, $"The server is short of disk space: the images need {FormatBytes(unpacked)} and {FormatBytes(free)} is free.");
                return;
            }

            var done = upload.Groups.Where(g => g.Done).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var group in images.GroupBy(i => i.GroupKey, StringComparer.OrdinalIgnoreCase))
            {
                if (done.Contains(group.Key)) continue;
                UnpackGroup(upload, group.Key, group.ToList());
            }
        }

        upload.State = ScanZipUploadState.Done;
        upload.Error = null;
        Save(upload);
        TryDelete(ZipPath(id));
        logger.LogInformation(
            "Unpacked {File} into {Batches} {Game} scan batch(es): {Images} image(s), {Duplicates} duplicate(s) set aside, {Skipped} file(s) skipped",
            upload.FileName, upload.Groups.Count, upload.Game, upload.Groups.Sum(g => g.Images),
            upload.Groups.Sum(g => g.Duplicates), upload.Skipped);
    }

    private void UnpackGroup(Upload upload, string key, List<ZipImage> images)
    {
        using var ctx = dbFactory.CreateDbContext();
        var now = Now;
        var batch = new ScanBatch
        {
            Game = upload.Game,
            FolderKey = "",
            Name = ScanFolderIngestor.UniqueName(ctx, upload.Game, key.Length == 0 ? upload.Name : $"{upload.Name} / {key}"),
            // Hidden while it fills (as a Scan-page save is); an abandoned one is purged like one.
            Status = ScanBatchStatus.Uploading,
            CreatedUtc = now,
            LastFileUtc = now,
            IsFoil = upload.IsFoil,
            Condition = upload.Condition,
            Language = upload.Language,
            SetCodes = upload.SetCodes.Count == 0 ? null : string.Join(',', upload.SetCodes),
            DefaultContainerId = upload.DefaultContainerId,
            ScannerProfileId = upload.ScannerProfileId,
        };
        ctx.ScanBatches.Add(batch);
        ctx.SaveChanges();
        var group = new UnpackedGroup { Key = key, BatchId = batch.Id };
        upload.Groups.Add(group);
        Save(upload);
        Directory.CreateDirectory(storage.BatchDirectory(batch.Id));

        int open = 0, duplicates = 0, sequence = 0;
        foreach (var image in images)
        {
            ctx.ChangeTracker.Clear();
            var bytes = ReadEntry(image.Entry);
            if (bytes is null)
            {
                upload.Skipped++;
                if (upload.SkippedFiles.Count < MaxSkippedListed)
                    upload.SkippedFiles.Add(image.Path + " (unreadable)");
                continue;
            }
            sequence++;
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var originalName = Truncate(Path.GetFileName(image.Path), 260);
            if (ScanFolderIngestor.FindOriginal(ctx, upload.Game, hash) is { } original)
            {
                ctx.ScanBatchItems.Add(new ScanBatchItem
                {
                    ScanBatchId = batch.Id,
                    Sequence = sequence,
                    OriginalFileName = originalName,
                    StoredFileName = "",
                    ContentHash = hash,
                    DuplicateOfItemId = original.Id,
                    Status = ScanBatchItemStatus.Pending,
                    State = ScanBatchItemState.Duplicate,
                });
                ctx.SaveChanges();
                duplicates++;
                continue;
            }

            var item = new ScanBatchItem
            {
                ScanBatchId = batch.Id,
                Sequence = sequence,
                OriginalFileName = originalName,
                StoredFileName = "pending",
                ContentHash = hash,
                Status = ScanBatchItemStatus.Pending,
                State = ScanBatchItemState.Open,
                Condition = string.IsNullOrWhiteSpace(batch.Condition) ? "NM" : batch.Condition,
                Language = batch.Language,
                IsFoil = batch.IsFoil,
            };
            ctx.ScanBatchItems.Add(item);
            ctx.SaveChanges();
            item.StoredFileName = item.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                  + Path.GetExtension(image.Path).ToLowerInvariant();
            File.WriteAllBytes(storage.ItemPath(batch.Id, item.StoredFileName), bytes);
            ctx.SaveChanges();
            open++;
        }

        // Released: matched by the background matcher and listed for anyone to review (unclaimed).
        var status = open > 0 ? ScanBatchStatus.Matching : duplicates > 0 ? ScanBatchStatus.Discarded : (ScanBatchStatus?)null;
        if (status is null)
        {
            DeleteBatch(ctx, batch.Id);
            upload.Groups.Remove(group);
        }
        else
        {
            var closed = status == ScanBatchStatus.Discarded ? Now : (DateTime?)null;
            var released = Now;
            ctx.ScanBatches.Where(b => b.Id == batch.Id)
                .ExecuteUpdate(u => u
                    .SetProperty(b => b.Status, status.Value)
                    .SetProperty(b => b.LastFileUtc, released)
                    .SetProperty(b => b.ClosedUtc, closed));
            group.Done = true;
        }
        group.Images = open + duplicates;
        group.Duplicates = duplicates;
        Save(upload);
        logger.LogInformation("Unpacked {Game} scan batch {Batch} from {File}: {Count} image(s), {Duplicates} duplicate(s)",
            upload.Game, batch.Name, upload.FileName, open, duplicates);
    }

    /// <summary>An entry's bytes, read no further than the image size limit (a header can lie about the
    /// size); null when it can't be read or turns out too large.</summary>
    private byte[]? ReadEntry(ZipArchiveEntry entry)
    {
        try
        {
            using var stream = entry.Open();
            using var ms = new MemoryStream((int)Math.Min(entry.Length, CardScanController.MaxFileSize));
            var buffer = new byte[1 << 16];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (ms.Length + read > CardScanController.MaxFileSize)
                    return null;
                ms.Write(buffer, 0, read);
            }
            return ms.Length == 0 ? null : ms.ToArray();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException)
        {
            logger.LogWarning(ex, "Couldn't read {Entry} from a zip upload", entry.FullName);
            return null;
        }
    }

    private void DeleteBatch(OmniCardDbContext ctx, int batchId)
    {
        ctx.ScanBatchItems.Where(i => i.ScanBatchId == batchId).ExecuteDelete();
        ctx.ScanBatches.Where(b => b.Id == batchId).ExecuteDelete();
        storage.DeleteBatchDirectory(batchId);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static string FormatBytes(long bytes) => bytes >= 1L << 30
        ? $"{bytes / (double)(1L << 30):0.##} GB"
        : $"{bytes / (double)(1L << 20):0.#} MB";

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>A piece that doesn't follow on from what the server holds; <see cref="Received"/> is where
/// the browser should carry on.</summary>
public sealed class ScanZipOffsetException(long received)
    : Exception($"The server has {received} bytes of this upload; carry on from there.")
{
    public long Received { get; } = received;
}
