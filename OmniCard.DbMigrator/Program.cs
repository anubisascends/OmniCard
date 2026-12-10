using System.Collections;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Data;
using OmniCard.DbMigrator;
using OmniCard.Data.Catalogs;
using OmniCard.Data.Transfer;

// Two jobs:
//
//   import-package <file.omnicard> --data "<server data dir>" [--connection "<sqlserver-connstring>"] [--user <name>]
//     Imports a transfer file from OmniCard Personal into an OmniCard Server that has no collection yet
//     (the same import as Settings ▸ Import from OmniCard Personal, for files too big to upload or a server
//     without a browser). Start OmniCard Server once first so its database exists. Pictures and settings go
//     under --data; whatever the Personal owner had becomes --user's (default: the built-in Admin).
//
//   [import-legacy] "<dataDir>" ["<sqlserver-connstring>"]
//     One-time copier: SQLite inventory.db (the retired desktop app's store) -> SQL Server. Preserves
//     primary-key ids via SET IDENTITY_INSERT and disables FK checking during the load. Idempotent: it
//     clears the target tables first, so it can be re-run.

const string DefaultConnection = "Server=localhost;Database=OmniCard;Trusted_Connection=True;TrustServerCertificate=True;";
if (args.Length > 0 && args[0] == "import-package")
    return ImportPackage(args[1..]);
if (args.Length > 0 && args[0] == "import-legacy")
    args = args[1..];

var dataDir = args.Length > 0 ? args[0] : @"X:\TCG Card Scanner";
var targetConn = args.Length > 1 ? args[1] : DefaultConnection;
var sqlitePath = Path.Combine(dataDir, "inventory.db");

if (!File.Exists(sqlitePath))
{
    Console.Error.WriteLine($"Source not found: {sqlitePath}");
    return 1;
}

// Bring the source SQLite schema up to the current model (same patch the desktop/web startup runs),
// so EF can read every mapped column.
UnifiedMigrationService.EnsureUnifiedSchema(dataDir, NullLogger.Instance);

var srcOptions = new DbContextOptionsBuilder<OmniCardDbContext>()
    .UseSqlite($"Data Source={sqlitePath};Mode=ReadOnly").Options;
var dstOptions = new DbContextOptionsBuilder<OmniCardDbContext>()
    .UseSqlServer(targetConn).Options;

using var src = new OmniCardDbContext(srcOptions);
using var dst = new MigrationTargetContext(dstOptions);
dst.ChangeTracker.AutoDetectChangesEnabled = false;

var entityTypes = dst.Model.GetEntityTypes()
    .Where(e => e.BaseType == null && e.FindPrimaryKey() != null && e.GetTableName() != null)
    .Select(e => e.ClrType)
    .Distinct()
    .ToList();
var tables = entityTypes
    .Select(t => dst.Model.FindEntityType(t)!.GetTableName()!)
    .Distinct()
    .ToList();

Console.WriteLine($"Copying {sqlitePath}");
Console.WriteLine($"     -> {targetConn}");

// Clear + unlock the target so the copy is a clean, re-runnable load.
foreach (var table in tables)
    dst.Database.ExecuteSqlRaw($"ALTER TABLE [{table}] NOCHECK CONSTRAINT ALL");
foreach (var table in tables)
    dst.Database.ExecuteSqlRaw($"DELETE FROM [{table}]");

var total = 0;
foreach (var clr in entityTypes)
{
    var et = dst.Model.FindEntityType(clr)!;
    var table = et.GetTableName()!;
    var key = et.FindPrimaryKey();
    var identity = key is { Properties.Count: 1 }
                   && (key.Properties[0].ClrType == typeof(int) || key.Properties[0].ClrType == typeof(long));

    var rows = ReadAll(src, clr);
    if (rows.Count == 0)
    {
        Console.WriteLine($"  {table}: 0");
        continue;
    }

    using var tx = dst.Database.BeginTransaction();
    if (identity) dst.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [{table}] ON");
    dst.AddRange(rows);
    dst.SaveChanges();
    if (identity) dst.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [{table}] OFF");
    tx.Commit();
    dst.ChangeTracker.Clear();

    total += rows.Count;
    Console.WriteLine($"  {table}: {rows.Count}");
}

// Re-check the FK constraints now that all rows are present.
foreach (var table in tables)
    dst.Database.ExecuteSqlRaw($"ALTER TABLE [{table}] WITH CHECK CHECK CONSTRAINT ALL");

Console.WriteLine($"Done. {total} rows copied across {tables.Count} tables.");

// --- Per-game catalog DBs: SQLite files -> one SQL Server DB per game (OmniCard_<Game>) ---
Console.WriteLine();
Console.WriteLine("Copying per-game catalog databases...");
var catalogTotal = 0;
catalogTotal += CopyCatalog<ScryfallDbContext>(Path.Combine(dataDir, "scryfall.db"), CatalogConn(targetConn, "Scryfall"));
catalogTotal += CopyCatalog<OptcgDbContext>(Path.Combine(dataDir, "optcg.db"), CatalogConn(targetConn, "Optcg"));
catalogTotal += CopyCatalog<RiftboundDbContext>(Path.Combine(dataDir, "riftbound.db"), CatalogConn(targetConn, "Riftbound"));
catalogTotal += CopyCatalog<PokemonDbContext>(Path.Combine(dataDir, "pokemon.db"), CatalogConn(targetConn, "Pokemon"));
catalogTotal += CopyCatalog<YugiohDbContext>(Path.Combine(dataDir, "yugioh.db"), CatalogConn(targetConn, "Yugioh"));
catalogTotal += CopyCatalog<FinalFantasyDbContext>(Path.Combine(dataDir, "fftcg.db"), CatalogConn(targetConn, "FinalFantasy"));
Console.WriteLine($"Catalog copy done. {catalogTotal} rows across all games.");
return 0;

static int ImportPackage(string[] args)
{
    string? package = null, data = null, user = null;
    var connection = DefaultConnection;
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--data" when i + 1 < args.Length: data = args[++i]; break;
            case "--connection" when i + 1 < args.Length: connection = args[++i]; break;
            case "--user" when i + 1 < args.Length: user = args[++i]; break;
            default:
                if (args[i].StartsWith("--", StringComparison.Ordinal) || package is not null)
                {
                    Console.Error.WriteLine($"Unexpected argument: {args[i]}");
                    return 2;
                }
                package = args[i];
                break;
        }
    }
    if (package is null || data is null)
    {
        Console.Error.WriteLine("Usage: OmniCard.DbMigrator import-package <file.omnicard> --data \"<server data dir>\" [--connection \"<sqlserver>\"] [--user <name>]");
        return 2;
    }
    if (!File.Exists(package))
    {
        Console.Error.WriteLine($"Transfer file not found: {package}");
        return 1;
    }

    var store = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlServer(connection).Options;
    int userId;
    using (var db = new OmniCardDbContext(store))
    {
        if (!db.Database.CanConnect() || !db.Database.GetAppliedMigrations().Any())
        {
            Console.Error.WriteLine("The server's database isn't there yet. Start OmniCard Server once so it creates it, then run this again.");
            return 1;
        }
        var found = user is null
            ? db.Users.Where(u => u.IsSystem).OrderBy(u => u.Id).Select(u => (int?)u.Id).FirstOrDefault()
            : db.Users.Where(u => u.Username == user).Select(u => (int?)u.Id).FirstOrDefault();
        if (found is not { } id)
        {
            Console.Error.WriteLine(user is null ? "The server has no built-in Admin account yet. Start OmniCard Server once first." : $"No user named {user} on the server.");
            return 1;
        }
        userId = id;
    }

    var lastStep = "";
    try
    {
        var report = TransferImporter.Import(new TransferImportOptions
        {
            PackagePath = package,
            DataDirectory = Path.GetFullPath(data),
            WorkDirectory = Path.Combine(Path.GetTempPath(), $"omnicard-import-{Guid.NewGuid():N}"),
            TargetStore = store,
            ConfigureCatalog = (builder, catalog) => builder.UseSqlServer(CatalogConn(connection, catalog.Suffix)),
            ImportingUserId = userId,
            Progress = p =>
            {
                if (p.Step != lastStep)
                    Console.WriteLine($"  {p.Step}...");
                lastStep = p.Step;
            },
        });
        Console.WriteLine($"Imported the collection from {report.MachineName} (OmniCard {report.AppVersion}, made {report.CreatedUtc:u}).");
        foreach (var table in report.Tables.Where(t => t.Copied > 0 || t.Expected > 0))
            Console.WriteLine($"  {table.Table}: {(table.Skipped ? "kept the server's" : $"{table.Copied} of {table.Expected}")}");
        Console.WriteLine($"  Pictures: {report.FilesCopied} copied, {report.FilesKept} already there.");
        if (report.SettingsWritten.Count > 0) Console.WriteLine($"  Settings written: {string.Join(", ", report.SettingsWritten)}");
        if (report.SettingsKept.Count > 0) Console.WriteLine($"  Settings the server already had (kept): {string.Join(", ", report.SettingsKept)}");
        foreach (var (game, count) in report.Corrections) Console.WriteLine($"  Match corrections, {game}: {count}");
        foreach (var warning in report.Warnings) Console.WriteLine($"  Note: {warning}");
        if (report.Games.Count > 0)
            Console.WriteLine($"Next: download the card data for {string.Join(", ", report.Games)} (Settings ▸ Catalog data), and connect eBay again if you used it.");
        return 0;
    }
    catch (TransferException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

// Base OmniCard connection string with the database name swapped to the per-game catalog DB.
static string CatalogConn(string baseConn, string suffix) =>
    new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(baseConn) { InitialCatalog = $"OmniCard_{suffix}" }.ConnectionString;

static void ApplyCatalogSchemaUpgrades(DbContext ctx) => CatalogDatabases.ApplySchemaUpgrades(ctx);

// Generic SQLite->SQL Server copy for a catalog context. EnsureCreated builds the target DB + schema
// (catalogs are disposable caches, no migrations); the copy preserves keys, using IDENTITY_INSERT only
// for store-generated (identity) keys and inserting explicit values for ValueGeneratedNever keys.
static int CopyCatalog<TContext>(string sqlitePath, string targetConn) where TContext : DbContext
{
    if (!File.Exists(sqlitePath))
    {
        Console.WriteLine($"  (skip, no source file: {Path.GetFileName(sqlitePath)})");
        return 0;
    }

    // Older SQLite catalogs predate columns added since (e.g. Lang); add them first so the entity read
    // below doesn't select a missing column. Same idempotent ALTERs the services run at startup.
    using (var upgrade = (TContext)Activator.CreateInstance(typeof(TContext),
               new DbContextOptionsBuilder<TContext>().UseSqlite($"Data Source={sqlitePath}").Options)!)
        ApplyCatalogSchemaUpgrades(upgrade);

    var srcOpts = new DbContextOptionsBuilder<TContext>().UseSqlite($"Data Source={sqlitePath};Mode=ReadOnly").Options;
    var dstOpts = new DbContextOptionsBuilder<TContext>().UseSqlServer(targetConn).Options;
    using var src = (TContext)Activator.CreateInstance(typeof(TContext), srcOpts)!;
    using var dst = (TContext)Activator.CreateInstance(typeof(TContext), dstOpts)!;
    // No-tracking source reads so streaming a large catalog doesn't accumulate tracked entities.
    src.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
    dst.ChangeTracker.AutoDetectChangesEnabled = false;
    dst.Database.EnsureCreated();
    // EnsureCreated is a no-op on an existing target DB, so bring its schema up to date too.
    ApplyCatalogSchemaUpgrades(dst);

    var entityTypes = dst.Model.GetEntityTypes()
        // Exclude owned types (ImageUris/Prices/Preview): they're stored as JSON inside the owning
        // Card row and are copied with it — they can't be Set<>'d or queried on their own.
        .Where(e => e.BaseType == null && !e.IsOwned() && e.FindPrimaryKey() != null && e.GetTableName() != null)
        .Select(e => e.ClrType).Distinct().ToList();
    var tables = entityTypes.Select(t => dst.Model.FindEntityType(t)!.GetTableName()!).Distinct().ToList();

    Console.WriteLine($"  {Path.GetFileName(sqlitePath)} -> {new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(targetConn).InitialCatalog}");
    foreach (var table in tables) dst.Database.ExecuteSqlRaw($"ALTER TABLE [{table}] NOCHECK CONSTRAINT ALL");
    foreach (var table in tables) dst.Database.ExecuteSqlRaw($"DELETE FROM [{table}]");

    var total = 0;
    const int BatchSize = 2000;
    foreach (var clr in entityTypes)
    {
        var et = dst.Model.FindEntityType(clr)!;
        var table = et.GetTableName()!;
        var key = et.FindPrimaryKey();
        var identity = key is { Properties.Count: 1 }
                       && key.Properties[0].ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAdd
                       && (key.Properties[0].ClrType == typeof(int) || key.Properties[0].ClrType == typeof(long));

        // Stream the source rows and insert in bounded batches so a large catalog (Scryfall has
        // 100k+ cards with big JSON blobs) doesn't materialize entirely in memory. One transaction
        // per batch, clearing the change tracker each time to keep tracked-entity count flat.
        var count = 0;
        var batch = new List<object>(BatchSize);
        void Flush()
        {
            if (batch.Count == 0) return;
            using var tx = dst.Database.BeginTransaction();
            if (identity) dst.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [{table}] ON");
            dst.AddRange(batch);
            dst.SaveChanges();
            if (identity) dst.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [{table}] OFF");
            tx.Commit();
            dst.ChangeTracker.Clear();
            count += batch.Count;
            batch.Clear();
        }

        foreach (var row in StreamAll(src, clr))
        {
            batch.Add(row);
            if (batch.Count >= BatchSize)
                Flush();
        }
        Flush();

        total += count;
        Console.WriteLine($"    {table}: {count}");
    }

    foreach (var table in tables) dst.Database.ExecuteSqlRaw($"ALTER TABLE [{table}] WITH CHECK CHECK CONSTRAINT ALL");
    return total;
}

// Streams rows from a DbSet without buffering them all into a list (paired with no-tracking on the
// source context) so a large catalog can be copied in bounded memory.
static IEnumerable<object> StreamAll(DbContext ctx, Type clr)
{
    var setMethod = typeof(DbContext).GetMethods()
        .Single(m => m.Name == nameof(DbContext.Set)
                     && m.IsGenericMethodDefinition
                     && m.GetParameters().Length == 0)
        .MakeGenericMethod(clr);
    var query = (IQueryable)setMethod.Invoke(ctx, null)!;
    foreach (var o in query)
        yield return o;
}

static List<object> ReadAll(DbContext ctx, Type clr)
{
    var setMethod = typeof(DbContext).GetMethods()
        .Single(m => m.Name == nameof(DbContext.Set)
                     && m.IsGenericMethodDefinition
                     && m.GetParameters().Length == 0)
        .MakeGenericMethod(clr);
    var query = (IQueryable)setMethod.Invoke(ctx, null)!;
    var list = new List<object>();
    foreach (var o in (IEnumerable)query)
        list.Add(o);
    return list;
}
