using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using OmniCard.Data;
using OmniCard.Data.Catalogs;
using OmniCard.Web.Data;

namespace OmniCard.Tests.Web;

public class StoreDbTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    [Theory]
    [InlineData(null, Edition.Server)]
    [InlineData("server", Edition.Server)]
    [InlineData("Personal", Edition.Personal)]
    [InlineData(" personal ", Edition.Personal)]
    public void Edition_ComesFromSettings_ServerWhenUnset(string? value, Edition expected)
    {
        var config = value is null ? Config() : Config(("Edition", value));
        Assert.Equal(expected, AppEdition.From(config).Edition);
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("2")]
    public void Edition_Unknown_IsAnError(string value) =>
        Assert.Throws<InvalidOperationException>(() => AppEdition.From(Config(("Edition", value))));

    [Fact]
    public void Personal_KeepsItsOwnLocalAppDataFolder()
    {
        Assert.EndsWith("OmniCard Personal", new AppEdition(Edition.Personal).LocalAppDataFolder);
        Assert.EndsWith("OmniCard", new AppEdition(Edition.Server).LocalAppDataFolder);
    }

    [Fact]
    public void Personal_UsesSqliteFilesInTheDataDirectory()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "omnicard-personal");
        var db = new StoreDb(new AppEdition(Edition.Personal), Config(), dataDir);

        Assert.True(db.IsSqlite);
        Assert.Equal(Path.Combine(dataDir, "db", "omnicard.db"), SqliteParity.DataSourceOf(db.StoreConnectionString));
        Assert.Equal(Path.Combine(dataDir, "db", "catalog-scryfall.db"), SqliteParity.DataSourceOf(db.CatalogConnectionString("Scryfall")));

        using var ctx = new OmniCardDbContext(db.StoreOptions());
        Assert.True(ctx.Database.IsSqlite());
    }

    [Fact]
    public void Server_UsesSqlServer_WithOneDatabasePerCatalog()
    {
        var db = new StoreDb(new AppEdition(Edition.Server),
            Config(("ConnectionStrings:OmniCard", "Server=db1;Database=OmniCard;Trusted_Connection=True;")), "unused");

        Assert.False(db.IsSqlite);
        Assert.Contains("Initial Catalog=OmniCard_Lorcana", db.CatalogConnectionString("Lorcana"));
        using var ctx = new OmniCardDbContext(db.StoreOptions());
        Assert.True(ctx.Database.IsSqlServer());
    }

    [Fact]
    public void Server_CatalogDatabasePrefix_RenamesEveryCatalog_ButNotAnExplicitOne()
    {
        var db = new StoreDb(new AppEdition(Edition.Server), Config(
            ("ConnectionStrings:OmniCard", "Server=db1;Database=OmniCardE2E_1;Trusted_Connection=True;"),
            ("CatalogDatabasePrefix", "OmniCardE2E_1"),
            ("ConnectionStrings:OmniCard_Pokemon", "Server=db2;Database=Pokes;Trusted_Connection=True;")), "unused");

        Assert.Contains("Initial Catalog=OmniCardE2E_1_Lorcana", db.CatalogConnectionString("Lorcana"));
        Assert.Contains("Database=Pokes", db.CatalogConnectionString("Pokemon"));
    }

    [Fact]
    public void PrepareFiles_CreatesEveryDatabaseFileInWalMode()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), $"omnicard-prepare-{Guid.NewGuid():N}");
        try
        {
            new StoreDb(new AppEdition(Edition.Personal), Config(), dataDir).PrepareFiles();

            Assert.True(File.Exists(SqliteStore.StorePath(dataDir)));
            foreach (var catalog in CatalogDatabases.All)
                Assert.True(File.Exists(SqliteStore.CatalogPath(dataDir, catalog.Suffix)), catalog.Suffix);

            using var connection = new Microsoft.Data.Sqlite.SqliteConnection(SqliteStore.ConnectionString(SqliteStore.StorePath(dataDir)));
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode;";
            Assert.Equal("wal", cmd.ExecuteScalar());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public void CatalogDatabases_ListEveryGameOnce()
    {
        Assert.Equal(CatalogDatabases.All.Count, CatalogDatabases.All.Select(c => c.Game).Distinct().Count());
        Assert.Equal(CatalogDatabases.All.Count, CatalogDatabases.All.Select(c => c.Suffix).Distinct().Count());
        Assert.Equal("Scryfall", CatalogDatabases.For<ScryfallDbContext>().Suffix);
    }
}
