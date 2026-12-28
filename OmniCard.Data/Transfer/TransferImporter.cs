using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;

namespace OmniCard.Data.Transfer;

/// <summary>What an import needs: the file, where the server keeps its data, and its databases.</summary>
public sealed class TransferImportOptions
{
    public required string PackagePath { get; init; }

    /// <summary>The server's data directory (pictures and settings files go here).</summary>
    public required string DataDirectory { get; init; }

    /// <summary>A scratch folder for the unpacked database (removed afterwards).</summary>
    public required string WorkDirectory { get; init; }

    /// <summary>The server's store, already migrated to this version.</summary>
    public required DbContextOptions<OmniCardDbContext> TargetStore { get; init; }

    /// <summary>Sets up a game catalog's context on the server's provider.</summary>
    public required Action<DbContextOptionsBuilder, CatalogDatabase> ConfigureCatalog { get; init; }

    /// <summary>The server user who becomes the owner of the Personal owner's preferences, views and so on.</summary>
    public required int ImportingUserId { get; init; }

    public Action<TransferProgress>? Progress { get; init; }
}

/// <summary>One table of the import: rows the file said it had and rows copied.</summary>
public sealed record TransferTableResult(string Table, long Expected, long Copied, bool Skipped);

/// <summary>What an import did.</summary>
public sealed record TransferImportReport(
    string AppVersion,
    string MachineName,
    DateTime CreatedUtc,
    IReadOnlyList<TransferTableResult> Tables,
    int FilesCopied,
    int FilesKept,
    IReadOnlyList<string> SettingsWritten,
    IReadOnlyList<string> SettingsKept,
    IReadOnlyDictionary<string, int> Corrections,
    IReadOnlyList<string> Games,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Moves a transfer file (<see cref="TransferPackage"/>) from OmniCard Personal into an OmniCard Server
/// that has no collection yet (<see cref="FindBlockingData"/>), keeping every id:
/// <list type="number">
/// <item>checks the file, unpacks its database and brings it up to this version with the SQLite
/// migrations (refusing one from a newer OmniCard);</item>
/// <item>copies the pictures under the server's data directory (files already there are kept);</item>
/// <item>copies every table in one transaction: the server's seed rows (default site, built-in deck
/// types, seeded departments and location types, one-time repair markers) are replaced by the file's; users and roles stay the server's, and
/// everything the Personal owner had becomes <see cref="TransferImportOptions.ImportingUserId"/>'s
/// (<see cref="TransferColumns.UserIds"/>); stored paths are moved to the server's data folder;</item>
/// <item>merges the match corrections into each game's catalog;</item>
/// <item>writes the carried settings files the server doesn't have yet.</item>
/// </list>
/// Used by the server's Settings ▸ Import from OmniCard Personal and by <c>OmniCard.DbMigrator import-package</c>.
/// </summary>
public static class TransferImporter
{
    /// <summary>Tables whose rows a fresh server already has and the file's replace.</summary>
    private static readonly Type[] ReplacedSeeds = [typeof(Site), typeof(DeckType), typeof(Department), typeof(LocationTypeDefinition), typeof(MigrationState)];

    /// <summary>Tables never copied: the server keeps its own users and roles; Personal has no site grants.</summary>
    private static readonly Type[] NotCopied = [typeof(User), typeof(Role), typeof(SiteAccessGrant)];

    /// <summary>
    /// What stops an import into <paramref name="target"/>: every table with rows other than users, roles,
    /// user preferences and the seed rows of a fresh server (the default site, built-in deck types, repair
    /// markers). Empty = the import may go ahead. Each item is "Table (rows)".
    /// </summary>
    public static IReadOnlyList<string> FindBlockingData(OmniCardDbContext target)
    {
        var blocking = new List<string>();
        foreach (var entity in StoreCopier.Tables(target))
        {
            var type = entity.ClrType;
            int count;
            if (type == typeof(User) || type == typeof(Role) || type == typeof(UserPreference) || type == typeof(MigrationState))
                continue;
            if (type == typeof(Site))
                count = target.Sites.Count(s => s.Id != Site.DefaultSiteId);
            else if (type == typeof(DeckType))
                count = target.DeckTypes.Count(d => d.BuiltInKey == null);
            else if (type == typeof(Department))
                count = target.Departments.Count(d => d.SystemKey == null);
            else if (type == typeof(LocationTypeDefinition))
                count = target.LocationTypeDefinitions.Count(d => d.SystemKey == null);
            else
                count = StoreCopier.Count(target, type);
            if (count > 0)
                blocking.Add($"{entity.GetTableName()} ({count})");
        }
        return blocking;
    }

    public static TransferImportReport Import(TransferImportOptions options, CancellationToken ct = default)
    {
        var progress = options.Progress;
        progress?.Invoke(new TransferProgress("checking", 0));
        Directory.CreateDirectory(options.WorkDirectory);
        var storeCopy = Path.Combine(options.WorkDirectory, SqliteStore.StoreFileName);
        var warnings = new List<string>();
        try
        {
            using var package = TransferPackageReader.Open(options.PackagePath);
            var manifest = package.Manifest;

            using (var target = new OmniCardDbContext(options.TargetStore))
            {
                var blocking = FindBlockingData(target);
                if (blocking.Count > 0)
                    throw new TransferException(
                        "This server already has a collection, so the transfer file can't be imported into it. " +
                        "Import into a new, empty OmniCard Server. Found: " + string.Join(", ", blocking) + ".");
                if (!target.Users.Any(u => u.Id == options.ImportingUserId))
                    throw new TransferException("The user doing the import doesn't exist on this server.");
            }

            // The database, brought up to this version.
            package.ExtractStore(storeCopy);
            var sourceOptions = new DbContextOptionsBuilder<OmniCardDbContext>();
            SqliteStore.Configure(sourceOptions, SqliteSnapshot.Unpooled(storeCopy));
            using var source = new OmniCardDbContext(sourceOptions.Options);
            var known = source.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
            var unknown = source.Database.GetAppliedMigrations().Where(m => !known.Contains(m)).ToList();
            if (unknown.Count > 0)
                throw new TransferException(
                    $"This transfer file was made by a newer OmniCard ({manifest.AppVersion}). Update OmniCard Server first.");
            source.Database.Migrate();
            source.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            var uncopyable = StoreCopier.UncopyableProperties(source).ToList();
            if (uncopyable.Count > 0)
                throw new InvalidOperationException("The store has shadow properties the transfer can't carry: " + string.Join(", ", uncopyable));

            // Pictures first: if the database copy fails, retrying finds them already there.
            var files = package.Files.ToList();
            var totalBytes = Math.Max(1, files.Sum(f => f.Size));
            long doneBytes = 0;
            int filesCopied = 0, filesKept = 0;
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                if (package.CopyFile(file, options.DataDirectory))
                    filesCopied++;
                else
                    filesKept++;
                doneBytes += file.Size;
                progress?.Invoke(new TransferProgress("files", (double)doneBytes / totalBytes));
            }
            if (filesKept > 0)
                warnings.Add($"{filesKept} picture(s) were already on the server and were kept as they were.");

            var tables = CopyStore(source, options, manifest, progress, ct);

            progress?.Invoke(new TransferProgress("corrections", 0));
            var corrections = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var catalog in CatalogDatabases.All)
            {
                var rows = package.ReadCorrections(catalog.Suffix);
                if (rows.Count == 0)
                    continue;
                try
                {
                    MergeCorrections(catalog, rows, options.ConfigureCatalog);
                    corrections[catalog.Game.ToString()] = rows.Count;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    warnings.Add($"The {catalog.Game} match corrections couldn't be added: {ex.Message}");
                }
            }

            progress?.Invoke(new TransferProgress("settings", 0));
            var written = new List<string>();
            var kept = new List<string>();
            foreach (var name in package.SettingsFiles)
            {
                if (DataDirectoryFiles.RuleFor(name) != TransferRule.Carry)
                    continue;
                var path = Path.Combine(options.DataDirectory, name);
                if (File.Exists(path))
                {
                    kept.Add(name);
                    continue;
                }
                Directory.CreateDirectory(options.DataDirectory);
                File.WriteAllBytes(path, package.ReadSettings(name));
                written.Add(name);
            }

            var games = source.Products.Select(p => p.Game).Distinct().AsEnumerable()
                .Select(g => g.ToString()).OrderBy(g => g, StringComparer.Ordinal).ToList();
            progress?.Invoke(new TransferProgress("done", 1));
            return new TransferImportReport(manifest.AppVersion, manifest.MachineName, manifest.CreatedUtc, tables,
                filesCopied, filesKept, written, kept, corrections, games, warnings);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(options.WorkDirectory))
                    Directory.Delete(options.WorkDirectory, recursive: true);
            }
            catch (IOException)
            {
                // best effort
            }
        }
    }

    private static List<TransferTableResult> CopyStore(OmniCardDbContext source, TransferImportOptions options,
        TransferManifest manifest, Action<TransferProgress>? progress, CancellationToken ct)
    {
        using var target = new TransferTargetContext(options.TargetStore);
        target.ChangeTracker.AutoDetectChangesEnabled = false;
        target.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));

        // Which target tables generate their own ids, from the store's own model (the target context
        // has switched that off to keep the source ids).
        using var model = new OmniCardDbContext(options.TargetStore);
        var identities = StoreCopier.Tables(model).Where(StoreCopier.IsIdentity).Select(e => e.ClrType).ToHashSet();

        var userId = options.ImportingUserId;
        var userColumns = TransferColumns.UserIds.ToLookup(c => c.Entity);
        var pathColumns = TransferColumns.Paths.ToLookup(c => c.Entity);
        void Transform(object row)
        {
            var type = row.GetType();
            foreach (var column in userColumns[type])
                if (column.Info.GetValue(row) is not null)
                    column.Info.SetValue(row, userId);
            foreach (var column in pathColumns[type])
                column.Info.SetValue(row, TransferColumns.MovePath(column.Info.GetValue(row) as string,
                    manifest.SourceDataDirectory, options.DataDirectory));
        }

        var entities = StoreCopier.Tables(source);
        var totalRows = Math.Max(1, entities.Where(e => !NotCopied.Contains(e.ClrType)).Sum(e => (long)StoreCopier.Count(source, e.ClrType)));
        long doneRows = 0;
        var results = new List<TransferTableResult>();

        target.Database.OpenConnection();
        try
        {
            // SQLite takes the pragma only outside a transaction; on SQL Server it goes inside, so a failure
            // undoes it along with the rows.
            if (!target.Database.IsSqlServer())
                StoreCopier.DisableConstraints(target);
            using var transaction = target.Database.BeginTransaction();
            if (target.Database.IsSqlServer())
                StoreCopier.DisableConstraints(target);

            foreach (var type in ReplacedSeeds)
                StoreCopier.Execute(target, $"DELETE FROM {StoreCopier.Quote(target.Model.FindEntityType(type)!)}");
            // The importing user's preferences give way to the owner's where both have one.
            var keys = source.UserPreferences.Select(p => p.Key).ToList();
            if (keys.Count > 0)
                target.UserPreferences.Where(p => p.UserId == userId && keys.Contains(p.Key)).ExecuteDelete();

            foreach (var entity in entities)
            {
                var table = entity.GetTableName()!;
                var expected = manifest.Tables.TryGetValue(table, out var n) ? n : StoreCopier.Count(source, entity.ClrType);
                if (NotCopied.Contains(entity.ClrType))
                {
                    results.Add(new TransferTableResult(table, expected, 0, Skipped: true));
                    continue;
                }
                progress?.Invoke(new TransferProgress("database", (double)doneRows / totalRows));
                var copied = StoreCopier.CopyTable(source, target, entity, identities.Contains(entity.ClrType), Transform,
                    batch =>
                    {
                        doneRows += batch;
                        progress?.Invoke(new TransferProgress("database", (double)doneRows / totalRows));
                    }, ct);
                results.Add(new TransferTableResult(table, expected, copied, Skipped: false));
            }

            StoreCopier.CheckConstraints(target);
            transaction.Commit();
        }
        finally
        {
            StoreCopier.EnableConstraints(target);
            target.Database.CloseConnection();
        }
        return results;
    }

    /// <summary>Adds the carried corrections to a game's catalog; the file's win where both have one for
    /// the same scan.</summary>
    private static void MergeCorrections(CatalogDatabase catalog, List<HashCorrection> rows,
        Action<DbContextOptionsBuilder, CatalogDatabase> configure)
    {
        using var ctx = CatalogDatabases.CreateContext(catalog, b => configure(b, catalog));
        ctx.Database.EnsureCreated();
        CatalogDatabases.ApplySchemaUpgrades(ctx);
        var set = ctx.Set<HashCorrection>();
        // Hashes compare in memory (ulong equality doesn't translate the same on both providers).
        var existing = set.AsNoTracking().Select(h => new { h.Id, h.ScanHash }).AsEnumerable()
            .GroupBy(h => h.ScanHash).ToDictionary(g => g.Key, g => g.Select(h => h.Id).ToList());
        foreach (var row in rows)
        {
            if (existing.TryGetValue(row.ScanHash, out var ids))
                foreach (var id in ids)
                    set.Remove(set.Find(id)!);
            row.Id = 0;
            set.Add(row);
        }
        ctx.SaveChanges();
    }
}
