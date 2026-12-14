using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Data.Catalogs;

namespace OmniCard.Web.Data;

/// <summary>
/// Where the store and the game catalogs live for the running edition: SQL Server for OmniCard Server
/// (<see cref="SqlServerDb"/>), SQLite files under the data directory for OmniCard Personal
/// (<see cref="SqliteStore"/>). Everything that builds a context or a connection string goes through
/// here rather than naming a provider.
/// </summary>
public sealed class StoreDb(AppEdition edition, IConfiguration configuration, string dataDirectory)
{
    public AppEdition Edition => edition;

    public bool IsSqlite => edition.IsPersonal;

    /// <summary>Connection string of the store (collection, inventory, sales).</summary>
    public string StoreConnectionString => IsSqlite
        ? SqliteStore.ConnectionString(SqliteStore.StorePath(dataDirectory))
        : SqlServerDb.ConnectionString(configuration);

    /// <summary>Connection string of one game's catalog (suffix as in <see cref="CatalogDatabases"/>).</summary>
    public string CatalogConnectionString(string suffix) => IsSqlite
        ? SqliteStore.ConnectionString(SqliteStore.CatalogPath(dataDirectory, suffix))
        : SqlServerDb.CatalogConnectionString(configuration, suffix);

    public void ConfigureStore(DbContextOptionsBuilder options)
    {
        if (IsSqlite)
            SqliteStore.Configure(options, StoreConnectionString);
        else
            SqlServerDb.Configure(options, StoreConnectionString);
    }

    public void ConfigureCatalog(DbContextOptionsBuilder options, string suffix)
    {
        if (IsSqlite)
            SqliteStore.ConfigureCatalog(options, CatalogConnectionString(suffix));
        else
            SqlServerDb.ConfigureCatalog(options, CatalogConnectionString(suffix));
    }

    public void ConfigureCatalog<TContext>(DbContextOptionsBuilder options) where TContext : DbContext =>
        ConfigureCatalog(options, CatalogDatabases.For<TContext>().Suffix);

    public DbContextOptions<OmniCardDbContext> StoreOptions()
    {
        var builder = new DbContextOptionsBuilder<OmniCardDbContext>();
        ConfigureStore(builder);
        return builder.Options;
    }

    /// <summary>SQLite only: creates the database folder and switches every file to write-ahead logging
    /// before anything opens them. No-op on SQL Server.</summary>
    public void PrepareFiles()
    {
        if (!IsSqlite)
            return;
        SqliteStore.Prepare(SqliteStore.StorePath(dataDirectory));
        foreach (var catalog in CatalogDatabases.All)
            SqliteStore.Prepare(SqliteStore.CatalogPath(dataDirectory, catalog.Suffix));
        SqliteStore.Prepare(SqliteStore.CatalogPath(dataDirectory, SealedCatalogDbContext.Suffix));
    }
}
