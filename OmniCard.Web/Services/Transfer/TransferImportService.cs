using System.Text.Json;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Data.Transfer;
using OmniCard.Web.Data;

namespace OmniCard.Web.Services.Transfer;

/// <summary>Something the caller asked for that can't be done (the message is for them) and its HTTP status.</summary>
public sealed class TransferImportException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>A piece that doesn't follow on from what the server has; <see cref="Received"/> is where to carry on.</summary>
public sealed class TransferOffsetException(long received)
    : Exception($"The server has {received} bytes of this file; carry on from there.")
{
    public long Received { get; } = received;
}

/// <summary>
/// OmniCard Server's Settings ▸ Import from OmniCard Personal. The transfer file arrives in pieces of
/// <see cref="ChunkSize"/> (IIS and Cloudflare limit a request's size; a piece whose answer was lost is sent
/// again, an upload cut off part-way carries on), into <c>{dataDir}/transfer-uploads/{id}/</c>. Once it is all
/// there it is imported in the background (<see cref="TransferImporter"/>) as the admin who sent it, the
/// file is deleted, and the report is kept with the upload's record. Only a server with no collection yet
/// takes one; one import runs at a time.
/// </summary>
public sealed class TransferImportService(
    StoreDb storeDb,
    string dataDirectory,
    PermissionService permissions,
    SiteAccessService siteAccess,
    TimeProvider clock,
    ILogger<TransferImportService> logger)
{
    public const string FolderName = "transfer-uploads";
    public const long MaxBytes = 32L * 1024 * 1024 * 1024;
    public const int ChunkSize = 16 * 1024 * 1024;
    public const long DiskHeadroomBytes = 1L * 1024 * 1024 * 1024;

    /// <summary>An upload that hasn't had a piece for this long is thrown away.</summary>
    public static readonly TimeSpan AbandonedAfter = TimeSpan.FromDays(1);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _progressLock = new();
    private readonly Dictionary<string, TransferProgressDto> _progress = new(StringComparer.Ordinal);
    private Task? _importing;

    /// <summary>For tests: free bytes on the data drive (null = ask the drive).</summary>
    internal Func<long>? FreeSpaceOverride { get; set; }

    public string Root => Path.Combine(dataDirectory, FolderName);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    internal sealed class Upload
    {
        public string Id { get; set; } = "";
        public int UserId { get; set; }
        public string FileName { get; set; } = "";
        public long Size { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }
        public string State { get; set; } = "Receiving";
        public string? Error { get; set; }
        public TransferImportReportDto? Report { get; set; }
    }

    private string Directory_(string id) => Path.Combine(Root, id);
    private string PackagePath(string id) => Path.Combine(Directory_(id), "package" + TransferPackage.Extension);
    private string RecordPath(string id) => Path.Combine(Directory_(id), "upload.json");

    private static bool IsValidId(string id) => Guid.TryParseExact(id, "N", out _);

    private Upload? Load(string id)
    {
        if (!IsValidId(id) || !File.Exists(RecordPath(id)))
            return null;
        try
        {
            return JsonSerializer.Deserialize<Upload>(File.ReadAllText(RecordPath(id)), Json);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            logger.LogWarning(ex, "Couldn't read transfer upload {Id}", id);
            return null;
        }
    }

    private void Save(Upload upload)
    {
        upload.UpdatedUtc = Now;
        var path = RecordPath(upload.Id);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(upload, Json));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private IEnumerable<Upload> All() =>
        Directory.Exists(Root)
            ? Directory.EnumerateDirectories(Root).Select(d => Load(Path.GetFileName(d))).OfType<Upload>()
            : [];

    private long Received(string id)
    {
        var file = new FileInfo(PackagePath(id));
        return file.Exists ? file.Length : 0;
    }

    private TransferImportDto ToDto(Upload u)
    {
        TransferProgressDto? progress;
        lock (_progressLock)
            _progress.TryGetValue(u.Id, out progress);
        return new TransferImportDto(u.Id, u.FileName, u.Size, u.State == "Receiving" ? Received(u.Id) : u.Size, u.State,
            u.State == "Importing" ? progress : null, u.Error, DateTime.SpecifyKind(u.CreatedUtc, DateTimeKind.Utc), u.Report);
    }

    /// <summary>What's in the way of an import (empty = none).</summary>
    public IReadOnlyList<string> Blocking()
    {
        using var db = new OmniCardDbContext(storeDb.StoreOptions());
        return TransferImporter.FindBlockingData(db);
    }

    public TransferImportStatusDto Status()
    {
        Tidy();
        var latest = All().OrderByDescending(u => u.CreatedUtc).FirstOrDefault();
        var blocking = Blocking();
        return new TransferImportStatusDto(blocking.Count == 0, blocking, MaxBytes, ChunkSize, latest is null ? null : ToDto(latest));
    }

    public TransferImportDto Get(string id) =>
        ToDto(Load(id) ?? throw new TransferImportException(StatusCodes.Status404NotFound, "Import not found."));

    /// <summary>Opens an upload. Refuses one over <see cref="MaxBytes"/>, one the data drive hasn't room for
    /// (the file, its unpacked database and pictures, and <see cref="DiskHeadroomBytes"/>), and any while
    /// the server already has a collection or another import is under way.</summary>
    public TransferImportDto Start(TransferImportStartRequest request, int userId)
    {
        if (request.Size <= 0)
            throw new TransferImportException(StatusCodes.Status400BadRequest, "The file is empty.");
        if (request.Size > MaxBytes)
            throw new TransferImportException(StatusCodes.Status400BadRequest,
                $"The file is {FormatBytes(request.Size)}; the most that can be uploaded is {FormatBytes(MaxBytes)}. " +
                "Use the DbMigrator's import-package command on the server instead.");
        if (!Path.GetExtension(request.FileName ?? "").Equals(TransferPackage.Extension, StringComparison.OrdinalIgnoreCase))
            throw new TransferImportException(StatusCodes.Status400BadRequest,
                $"Choose the {TransferPackage.Extension} transfer file OmniCard Personal made.");
        var blocking = Blocking();
        if (blocking.Count > 0)
            throw new TransferImportException(StatusCodes.Status409Conflict,
                "This server already has a collection: " + string.Join(", ", blocking) + ".");
        if (All().Any(u => u.State == "Importing"))
            throw new TransferImportException(StatusCodes.Status409Conflict, "An import is already under way.");

        Directory.CreateDirectory(Root);
        var needed = request.Size * 2 + DiskHeadroomBytes;
        var free = FreeBytes();
        if (free < needed)
            throw new TransferImportException(StatusCodes.Status409Conflict,
                $"The server is short of disk space: the import needs about {FormatBytes(needed)} free and {FormatBytes(free)} is.");

        // One upload at a time: earlier ones that aren't importing go.
        foreach (var old in All().Where(u => u.State != "Importing"))
            Remove(old.Id);

        var upload = new Upload
        {
            Id = Guid.NewGuid().ToString("N"),
            UserId = userId,
            FileName = Path.GetFileName((request.FileName ?? "").Replace('\\', '/')),
            Size = request.Size,
            CreatedUtc = Now,
        };
        Directory.CreateDirectory(Directory_(upload.Id));
        File.Create(PackagePath(upload.Id)).Dispose();
        Save(upload);
        logger.LogInformation("Transfer file {File} ({Size}) upload started by user {User}", upload.FileName, FormatBytes(upload.Size), userId);
        return ToDto(upload);
    }

    /// <summary>Writes one piece starting at <paramref name="offset"/> (a resend overwrites from there; one
    /// past the end is refused with the size the server has). Returns the bytes now held.</summary>
    public async Task<long> AppendAsync(string id, long offset, Stream body, CancellationToken ct)
    {
        if (!await _gate.WaitAsync(TimeSpan.FromSeconds(30), ct))
            throw new TransferImportException(StatusCodes.Status409Conflict, "Another piece is still being written.");
        try
        {
            var upload = Load(id) ?? throw new TransferImportException(StatusCodes.Status404NotFound, "Import not found.");
            if (upload.State != "Receiving")
                throw new TransferImportException(StatusCodes.Status409Conflict, "This file has already been received.");
            await using var file = new FileStream(PackagePath(id), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                1 << 16, FileOptions.Asynchronous);
            if (offset < 0 || offset > file.Length)
                throw new TransferOffsetException(file.Length);
            file.SetLength(offset);
            file.Position = offset;
            var limit = Math.Min(ChunkSize, upload.Size - offset);
            var buffer = new byte[1 << 16];
            long written = 0;
            int read;
            while ((read = await body.ReadAsync(buffer, ct)) > 0)
            {
                if (written + read > limit)
                    throw new TransferImportException(StatusCodes.Status400BadRequest,
                        written + read + offset > upload.Size ? "More was sent than the file's size." : "The piece is too large.");
                if (offset == 0 && written == 0 && read >= 2 && (buffer[0] != (byte)'P' || buffer[1] != (byte)'K'))
                    throw new TransferImportException(StatusCodes.Status400BadRequest, "That isn't an OmniCard transfer file.");
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
                written += read;
            }
            await file.FlushAsync(ct);
            Save(upload);
            return file.Length;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>All of it is there: checks it and starts the import in the background.</summary>
    public TransferImportDto Finish(string id)
    {
        _gate.Wait();
        try
        {
            var upload = Load(id) ?? throw new TransferImportException(StatusCodes.Status404NotFound, "Import not found.");
            if (upload.State != "Receiving")
                return ToDto(upload);
            var received = Received(id);
            if (received != upload.Size)
                throw new TransferOffsetException(received);
            if (_importing is { IsCompleted: false })
                throw new TransferImportException(StatusCodes.Status409Conflict, "An import is already under way.");
            try
            {
                using var check = TransferPackageReader.Open(PackagePath(id));
            }
            catch (TransferException ex)
            {
                upload.State = "Failed";
                upload.Error = ex.Message;
                Save(upload);
                File.Delete(PackagePath(id));
                return ToDto(upload);
            }
            upload.State = "Importing";
            Save(upload);
            lock (_progressLock)
                _progress[id] = new TransferProgressDto("checking", 0);
            _importing = Task.Run(() => Import(upload));
            return ToDto(upload);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Waits for the import under way, if any (tests).</summary>
    internal Task WaitAsync() => _importing ?? Task.CompletedTask;

    private void Import(Upload upload)
    {
        try
        {
            var report = TransferImporter.Import(new TransferImportOptions
            {
                PackagePath = PackagePath(upload.Id),
                DataDirectory = dataDirectory,
                WorkDirectory = Path.Combine(Directory_(upload.Id), "work"),
                TargetStore = storeDb.StoreOptions(),
                ConfigureCatalog = (builder, catalog) => storeDb.ConfigureCatalog(builder, catalog.Suffix),
                ImportingUserId = upload.UserId,
                Progress = p =>
                {
                    lock (_progressLock)
                        _progress[upload.Id] = new TransferProgressDto(p.Step, p.Fraction);
                },
            });
            upload.State = "Done";
            upload.Report = ToDto(report);
            logger.LogWarning("Imported transfer file {File} from {Machine} ({Version}): {Rows} rows, {Files} pictures",
                upload.FileName, report.MachineName, report.AppVersion, report.Tables.Sum(t => t.Copied), report.FilesCopied);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Importing transfer file {File} failed", upload.FileName);
            upload.State = "Failed";
            upload.Error = ex is TransferException ? ex.Message : $"The import failed and nothing was imported: {ex.Message}";
        }
        finally
        {
            permissions.InvalidateAll();
            siteAccess.InvalidateAll();
            try
            {
                File.Delete(PackagePath(upload.Id));
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Couldn't delete transfer file {Id}", upload.Id);
            }
            Save(upload);
            lock (_progressLock)
                _progress.Remove(upload.Id);
        }
    }

    /// <summary>Throws away an upload that isn't being imported.</summary>
    public bool Cancel(string id)
    {
        var upload = Load(id);
        if (upload is null)
            return false;
        if (upload.State == "Importing")
            throw new TransferImportException(StatusCodes.Status409Conflict, "The import is under way and can't be stopped.");
        Remove(id);
        return true;
    }

    private void Remove(string id)
    {
        try
        {
            Directory.Delete(Directory_(id), recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    /// <summary>Throws away abandoned uploads, and marks an import that was under way when OmniCard stopped
    /// as failed (the database copy is one transaction, so it either happened or didn't).</summary>
    private void Tidy()
    {
        foreach (var upload in All())
        {
            if (upload.State == "Receiving" && Now - upload.UpdatedUtc > AbandonedAfter)
                Remove(upload.Id);
            else if (upload.State == "Importing" && _importing is null or { IsCompleted: true })
            {
                upload.State = "Failed";
                upload.Error = Blocking().Count == 0
                    ? "OmniCard stopped during the import, so nothing was imported. Try again."
                    : "OmniCard stopped while finishing the import: the collection was imported, but match corrections or settings may be missing.";
                Save(upload);
                if (File.Exists(PackagePath(upload.Id)))
                    File.Delete(PackagePath(upload.Id));
            }
        }
    }

    private long FreeBytes()
    {
        if (FreeSpaceOverride is { } free)
            return free();
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Root))!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return long.MaxValue;
        }
    }

    internal static TransferImportReportDto ToDto(TransferImportReport r) => new(
        r.AppVersion, r.MachineName, DateTime.SpecifyKind(r.CreatedUtc, DateTimeKind.Utc),
        r.Tables.Select(t => new TransferTableResultDto(t.Table, t.Expected, t.Copied, t.Skipped)).ToList(),
        r.FilesCopied, r.FilesKept, r.SettingsWritten, r.SettingsKept, r.Corrections, r.Games, r.Warnings);

    private static string FormatBytes(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.#} GB" : $"{bytes / (double)(1L << 20):0.#} MB";
}
