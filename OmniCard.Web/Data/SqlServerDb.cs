using Microsoft.EntityFrameworkCore;
using OmniCard.Data;

namespace OmniCard.Web.Data;

/// <summary>
/// The SQL Server side of <see cref="StoreDb"/> (OmniCard Server): the store (<see cref="OmniCardDbContext"/>,
/// migrations in the OmniCard.Web assembly) and one database per game catalog. OmniCard Personal uses
/// SQLite instead (<see cref="OmniCard.Data.SqliteStore"/>); go through <see cref="StoreDb"/> rather than
/// calling this directly.
/// </summary>
public static class SqlServerDb
{
    /// <summary>Local-dev default when no connection string is configured — the SQL Server Express /
    /// default instance with a Windows-auth trusted connection.</summary>
    public const string DefaultConnectionString =
        "Server=localhost;Database=OmniCard;Trusted_Connection=True;TrustServerCertificate=True;";

    public const string MigrationsAssembly = "OmniCard.Web";

    /// <summary>Resolves the connection string from configuration (<c>ConnectionStrings:OmniCard</c>),
    /// falling back to <see cref="DefaultConnectionString"/> for local development.</summary>
    public static string ConnectionString(IConfiguration config) =>
        config.GetConnectionString("OmniCard") ?? DefaultConnectionString;

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(MigrationsAssembly));

    /// <summary>Setting that renames every catalog database <c>&lt;prefix&gt;_&lt;suffix&gt;</c> instead of
    /// <c>OmniCard_&lt;suffix&gt;</c>, so a second instance on the same SQL Server (the Playwright suite's
    /// throwaway server) never touches the real catalogs.</summary>
    public const string CatalogPrefixKey = "CatalogDatabasePrefix";

    public const string DefaultCatalogPrefix = "OmniCard";

    /// <summary>Connection string for a per-game catalog database (one SQL Server DB per game, e.g.
    /// <c>OmniCard_Scryfall</c>). An explicit <c>ConnectionStrings:OmniCard_&lt;suffix&gt;</c> wins;
    /// otherwise the base <see cref="ConnectionString"/> is reused with the database name swapped
    /// (<see cref="CatalogPrefixKey"/>, default <c>OmniCard</c>).</summary>
    public static string CatalogConnectionString(IConfiguration config, string suffix)
    {
        var explicitConn = config.GetConnectionString($"OmniCard_{suffix}");
        if (!string.IsNullOrWhiteSpace(explicitConn))
            return explicitConn;

        var prefix = config[CatalogPrefixKey];
        return new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(ConnectionString(config))
        {
            InitialCatalog = $"{(string.IsNullOrWhiteSpace(prefix) ? DefaultCatalogPrefix : prefix.Trim())}_{suffix}",
        }.ConnectionString;
    }

    /// <summary>Configures a catalog context on SQL Server. Catalog DBs are disposable reference caches
    /// (refresh wipes + reloads), so they use <c>EnsureCreated</c> at startup rather than migrations.</summary>
    public static void ConfigureCatalog(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(connectionString);
}
