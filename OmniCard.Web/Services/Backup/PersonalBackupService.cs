using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Matching;
using OmniCard.Web.Data;

namespace OmniCard.Web.Services.Backup;

/// <summary>One backup file in <c>{dataDir}/backups</c>.</summary>
public sealed record BackupInfo(string Name, DateTime CreatedUtc, long SizeBytes, BackupKind Kind);

public enum BackupKind
{
    /// <summary>Asked for (Settings ▸ Backup, the tray menu).</summary>
    Manual,
    /// <summary>The daily one (<see cref="PersonalBackupHostedService"/>); the newest
    /// <see cref="PersonalBackupService.AutomaticToKeep"/> are kept.</summary>
    Daily,
    /// <summary>Taken just before a new version updates the database, or before a restore.</summary>
    Safety,
}

/// <summary>
/// OmniCard Personal's backups: one zip per backup in <c>{dataDir}/backups</c> holding
/// <list type="bullet">
/// <item><c>db/omnicard.db</c> — a consistent snapshot of the store (<c>VACUUM INTO</c>, safe while the
/// app runs);</item>
/// <item><c>corrections/&lt;game&gt;.json</c> — each game's match corrections, the only user data inside
/// the catalog files (the catalogs themselves are downloaded again);</item>
/// <item><c>settings/</c> — the settings files of the data directory and <c>branding/</c>;</item>
/// <item><c>manifest.json</c>.</item>
/// </list>
/// Scan images and cached card art are not included. A restore happens at start-up, before anything opens
/// the database (<see cref="RestoreIfRequested"/>): the store and settings are replaced, corrections are
/// merged into the catalogs once they exist (<see cref="ApplyRestoredCorrections"/>), and an older
/// backup's database is then brought up to date by the normal migrations.
/// </summary>
public sealed partial class PersonalBackupService(StoreDb storeDb, string dataDirectory, TimeProvider clock, ILogger logger)
{
    public const string FolderName = "backups";
    public const int FormatVersion = 1;
    public const int AutomaticToKeep = 14;

    /// <summary>Exit code with which the app stops itself to restore a backup; the Personal launcher
    /// starts it again.</summary>
    public const int RestartExitCode = 75;

    private const string PendingRestoreFile = "restore-pending.json";
    private const string PendingCorrectionsFolder = ".restored-corrections";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Folder => Path.Combine(dataDirectory, FolderName);

    [GeneratedRegex(@"^omnicard-(\d{8}-\d{6})-(manual|daily|safety)\.zip$")]
    private static partial Regex NamePattern();

    /// <summary>Makes a backup now. Returns its details.</summary>
    public BackupInfo Create(BackupKind kind)
    {
        Directory.CreateDirectory(Folder);
        var now = clock.GetUtcNow().UtcDateTime;
        var name = $"omnicard-{now:yyyyMMdd-HHmmss}-{kind.ToString().ToLowerInvariant()}.zip";
        var target = Path.Combine(Folder, name);
        // Two backups within the same second (a manual one right after the daily one): keep the first.
        if (File.Exists(target))
            return Describe(target)!;

        var work = Path.Combine(Folder, $".work-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        try
        {
            using (var zip = ZipFile.Open(target + ".tmp", ZipArchiveMode.Create))
            {
                var storePath = SqliteStore.StorePath(dataDirectory);
                string? migration = null;
                if (File.Exists(storePath))
                {
                    var snapshot = Path.Combine(work, SqliteStore.StoreFileName);
                    Snapshot(storePath, snapshot);
                    zip.CreateEntryFromFile(snapshot, $"db/{SqliteStore.StoreFileName}");
                    migration = LastMigration(snapshot);
                }

                foreach (var catalog in CatalogDatabases.All)
                {
                    var corrections = ReadCorrections(catalog);
                    if (corrections.Count == 0)
                        continue;
                    var entry = zip.CreateEntry($"corrections/{catalog.Suffix.ToLowerInvariant()}.json");
                    using var stream = entry.Open();
                    JsonSerializer.Serialize(stream, corrections, Json);
                }

                foreach (var file in SettingsFiles())
                    zip.CreateEntryFromFile(file, "settings/" + Path.GetRelativePath(dataDirectory, file).Replace('\\', '/'));

                var manifest = zip.CreateEntry("manifest.json");
                using (var stream = manifest.Open())
                    JsonSerializer.Serialize(stream, new BackupManifest(FormatVersion, AppVersion(), now, kind.ToString(), migration), Json);
            }
            File.Move(target + ".tmp", target);
            logger.LogInformation("Backup {Name} written", name);
            return Describe(target)!;
        }
        finally
        {
            if (File.Exists(target + ".tmp"))
                File.Delete(target + ".tmp");
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>Takes in a backup file made elsewhere (already checked to be one) as a manual backup made
    /// now, so it can be restored like the others.</summary>
    public BackupInfo Adopt(string file)
    {
        Directory.CreateDirectory(Folder);
        var now = clock.GetUtcNow().UtcDateTime;
        string target;
        do
        {
            target = Path.Combine(Folder, $"omnicard-{now:yyyyMMdd-HHmmss}-manual.zip");
            now = now.AddSeconds(1);
        } while (File.Exists(target));
        File.Copy(file, target);
        return Describe(target)!;
    }

    /// <summary>Every backup, newest first.</summary>
    public IReadOnlyList<BackupInfo> List() =>
        Directory.Exists(Folder)
            ? Directory.EnumerateFiles(Folder, "omnicard-*.zip").Select(Describe).OfType<BackupInfo>()
                .OrderByDescending(b => b.CreatedUtc).ToList()
            : [];

    /// <summary>Full path of the backup called <paramref name="name"/>, or null when there's no such backup
    /// (anything that isn't a backup's own name, such as a path, is never resolved).</summary>
    public string? PathOf(string name)
    {
        if (!NamePattern().IsMatch(name))
            return null;
        var path = Path.Combine(Folder, name);
        return File.Exists(path) ? path : null;
    }

    public bool Delete(string name)
    {
        var path = PathOf(name);
        if (path is null)
            return false;
        File.Delete(path);
        return true;
    }

    /// <summary>Removes the oldest daily and safety backups beyond <see cref="AutomaticToKeep"/> of each;
    /// manual backups are the owner's to delete.</summary>
    public void Prune()
    {
        foreach (var kind in new[] { BackupKind.Daily, BackupKind.Safety })
            foreach (var old in List().Where(b => b.Kind == kind).Skip(AutomaticToKeep))
                File.Delete(Path.Combine(Folder, old.Name));
    }

    /// <summary>Asks for <paramref name="name"/> to be restored at the next start.</summary>
    public bool RequestRestore(string name)
    {
        if (PathOf(name) is null)
            return false;
        File.WriteAllText(Path.Combine(Folder, PendingRestoreFile), JsonSerializer.Serialize(new { name }, Json));
        return true;
    }

    /// <summary>
    /// Start-up, before anything opens the database: restores the backup given with <c>--restore &lt;zip&gt;</c>
    /// or asked for by <see cref="RequestRestore"/>. Takes a safety backup of the current data first, then
    /// replaces the store and the settings files; corrections wait in a folder for
    /// <see cref="ApplyRestoredCorrections"/>. Returns the backup restored, or null.
    /// </summary>
    public string? RestoreIfRequested(string? zipArgument)
    {
        var pending = Path.Combine(Folder, PendingRestoreFile);
        string? zipPath = zipArgument;
        if (zipPath is null && File.Exists(pending))
        {
            var name = JsonSerializer.Deserialize<PendingRestore>(File.ReadAllText(pending), Json)?.Name;
            zipPath = name is null ? null : PathOf(name);
            File.Delete(pending);
        }
        if (zipPath is null)
            return null;
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("Backup to restore not found.", zipPath);

        using var zip = ZipFile.OpenRead(zipPath);
        var manifestEntry = zip.GetEntry("manifest.json") ?? throw new InvalidDataException("Not an OmniCard backup (no manifest).");
        BackupManifest manifest;
        using (var stream = manifestEntry.Open())
            manifest = JsonSerializer.Deserialize<BackupManifest>(stream, Json) ?? throw new InvalidDataException("Unreadable backup manifest.");
        if (manifest.Format > FormatVersion)
            throw new InvalidDataException($"This backup was made by a newer OmniCard ({manifest.AppVersion}). Update OmniCard first.");

        Create(BackupKind.Safety);
        SqliteConnection.ClearAllPools();

        var storePath = SqliteStore.StorePath(dataDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(storePath)!);
        foreach (var file in new[] { storePath, storePath + "-wal", storePath + "-shm" })
            if (File.Exists(file))
                File.Delete(file);
        zip.GetEntry($"db/{SqliteStore.StoreFileName}")?.ExtractToFile(storePath);

        var corrections = Path.Combine(Folder, PendingCorrectionsFolder);
        if (Directory.Exists(corrections))
            Directory.Delete(corrections, recursive: true);
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.StartsWith("settings/", StringComparison.Ordinal) && entry.Name.Length > 0)
                ExtractSafely(entry, dataDirectory, entry.FullName["settings/".Length..]);
            else if (entry.FullName.StartsWith("corrections/", StringComparison.Ordinal) && entry.Name.Length > 0)
                ExtractSafely(entry, corrections, entry.Name);
        }
        logger.LogWarning("Restored backup {Backup} (made {Created:u} by {Version})", Path.GetFileName(zipPath), manifest.CreatedUtc, manifest.AppVersion);
        return Path.GetFileName(zipPath);
    }

    /// <summary>After the catalogs exist: merges the match corrections of a restored backup into them.</summary>
    public int ApplyRestoredCorrections()
    {
        var folder = Path.Combine(Folder, PendingCorrectionsFolder);
        if (!Directory.Exists(folder))
            return 0;
        var applied = 0;
        foreach (var catalog in CatalogDatabases.All)
        {
            var file = Path.Combine(folder, $"{catalog.Suffix.ToLowerInvariant()}.json");
            if (!File.Exists(file))
                continue;
            var rows = JsonSerializer.Deserialize<List<HashCorrection>>(File.ReadAllText(file), Json) ?? [];
            using var ctx = CreateCatalogContext(catalog);
            foreach (var row in rows)
            {
                HashCorrectionUpsert.Upsert(ctx, row.ScanHash, row.CorrectCardId, row.ArtScanHash, h =>
                {
                    h.CreatedAt = row.CreatedAt;
                    h.CardName = row.CardName;
                    h.SetCode = row.SetCode;
                    h.CollectorNumber = row.CollectorNumber;
                });
                applied++;
            }
        }
        Directory.Delete(folder, recursive: true);
        return applied;
    }

    /// <summary>The newest daily backup's time, or null.</summary>
    public DateTime? LastDaily() => List().FirstOrDefault(b => b.Kind == BackupKind.Daily)?.CreatedUtc;

    private BackupInfo? Describe(string path)
    {
        var match = NamePattern().Match(Path.GetFileName(path));
        if (!match.Success)
            return null;
        var created = DateTime.ParseExact(match.Groups[1].Value, "yyyyMMdd-HHmmss",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        var kind = Enum.Parse<BackupKind>(match.Groups[2].Value, ignoreCase: true);
        return new BackupInfo(Path.GetFileName(path), created, new FileInfo(path).Length, kind);
    }

    private static void Snapshot(string source, string target)
    {
        using var connection = new SqliteConnection(SqliteStore.ConnectionString(source));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $target";
        command.Parameters.AddWithValue("$target", target);
        command.ExecuteNonQuery();
    }

    private static string? LastMigration(string database)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC LIMIT 1";
        try
        {
            return command.ExecuteScalar() as string;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    private List<HashCorrection> ReadCorrections(CatalogDatabase catalog)
    {
        if (!File.Exists(SqliteStore.CatalogPath(dataDirectory, catalog.Suffix)))
            return [];
        try
        {
            using var ctx = CreateCatalogContext(catalog);
            return ctx.Set<HashCorrection>().AsNoTracking().ToList();
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
        {
            // A catalog file that was never set up has no corrections table yet.
            logger.LogDebug(ex, "No corrections read from {Catalog}", catalog.Suffix);
            return [];
        }
    }

    private DbContext CreateCatalogContext(CatalogDatabase catalog)
    {
        var builderType = typeof(DbContextOptionsBuilder<>).MakeGenericType(catalog.ContextType);
        var builder = (DbContextOptionsBuilder)Activator.CreateInstance(builderType)!;
        storeDb.ConfigureCatalog(builder, catalog.Suffix);
        return (DbContext)Activator.CreateInstance(catalog.ContextType, builder.Options)!;
    }

    /// <summary>The settings files backed up: the data directory's own <c>*.json</c> and the branding
    /// folder (the receipt logo).</summary>
    private IEnumerable<string> SettingsFiles()
    {
        foreach (var file in Directory.EnumerateFiles(dataDirectory, "*.json"))
            yield return file;
        var branding = Path.Combine(dataDirectory, "branding");
        if (Directory.Exists(branding))
            foreach (var file in Directory.EnumerateFiles(branding, "*", SearchOption.AllDirectories))
                yield return file;
    }

    /// <summary>Extracts <paramref name="entry"/> to <paramref name="relative"/> under <paramref name="root"/>,
    /// refusing a name that would leave the folder.</summary>
    private static void ExtractSafely(ZipArchiveEntry entry, string root, string relative)
    {
        var rootFull = Path.GetFullPath(root);
        var target = Path.GetFullPath(Path.Combine(rootFull, relative));
        if (!target.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Backup entry '{entry.FullName}' points outside its folder.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        entry.ExtractToFile(target, overwrite: true);
    }

    private static string AppVersion() =>
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    private sealed record BackupManifest(int Format, string AppVersion, DateTime CreatedUtc, string Kind, string? Migration);

    private sealed record PendingRestore(string? Name);
}
