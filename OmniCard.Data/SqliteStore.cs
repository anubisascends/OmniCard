using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data;

/// <summary>
/// How OmniCard Personal keeps its databases: SQLite files under <c>{dataDir}/db</c> — the store
/// (<see cref="StoreFileName"/>, schema by the EF migrations in <see cref="MigrationsAssembly"/>) and one
/// file per game catalog (EnsureCreated, like the SQL Server catalogs).
/// </summary>
public static class SqliteStore
{
    /// <summary>Assembly holding the SQLite migrations of <see cref="OmniCardDbContext"/>. Every model
    /// change needs a migration here as well as in OmniCard.Web/Migrations (SQL Server).</summary>
    public const string MigrationsAssembly = "OmniCard.Migrations.Sqlite";

    public const string FolderName = "db";
    public const string StoreFileName = "omnicard.db";

    public static string StorePath(string dataDirectory) =>
        Path.Combine(dataDirectory, FolderName, StoreFileName);

    /// <summary>File of a game catalog, e.g. <c>catalog-scryfall.db</c> (suffix as in
    /// <see cref="Catalogs.CatalogDatabases"/>).</summary>
    public static string CatalogPath(string dataDirectory, string suffix) =>
        Path.Combine(dataDirectory, FolderName, $"catalog-{suffix.ToLowerInvariant()}.db");

    /// <summary>Connection string for a database file. Waits up to 30 s for a lock held by another
    /// writer (the background matcher, a catalog refresh) instead of failing at once.</summary>
    public static string ConnectionString(string path) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        DefaultTimeout = 30,
        Pooling = true,
    }.ToString();

    /// <summary>Configures the store context on SQLite, with its migrations. (The contexts add the
    /// <see cref="SqliteParity"/> interceptors themselves.)</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly(MigrationsAssembly));

    /// <summary>Configures a catalog context on SQLite (no migrations: EnsureCreated + additive
    /// upgrades, see <see cref="Catalogs.CatalogSchema"/>).</summary>
    public static void ConfigureCatalog(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlite(connectionString);

    /// <summary>Creates the folder of a database file and switches the file to write-ahead logging, so
    /// readers aren't blocked by the one writer (a persistent setting of the file). Idempotent.</summary>
    public static void Prepare(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
            Directory.CreateDirectory(folder);
        using var connection = new SqliteConnection(ConnectionString(path));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL;";
        command.ExecuteNonQuery();
    }
}
