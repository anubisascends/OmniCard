using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Storage;

namespace OmniCard.Tests.Data;

/// <summary>OmniCard Personal runs on SQLite; where the app relies on SQL Server behaviour (case-insensitive
/// text, prices sortable in SQL) <see cref="SqliteParity"/> makes SQLite match.</summary>
public class SqliteParityTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"omnicard-parity-{Guid.NewGuid():N}.db");
    private readonly DbContextOptions<OmniCardDbContext> _options;

    public SqliteParityTests()
    {
        var builder = new DbContextOptionsBuilder<OmniCardDbContext>();
        // Exactly as the app configures Personal: a file, migrations, the instr interceptor.
        SqliteStore.Configure(builder, SqliteStore.ConnectionString(_path));
        _options = builder.Options;
        using var ctx = new OmniCardDbContext(_options);
        ctx.Database.Migrate();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _path, _path + "-wal", _path + "-shm" })
            if (File.Exists(file))
                File.Delete(file);
    }

    [Fact]
    public void Contains_IgnoresCase_IncludingNonAsciiLetters()
    {
        using (var ctx = new OmniCardDbContext(_options))
        {
            ctx.Customers.AddRange(new Customer { Name = "Alice Smith" }, new Customer { Name = "ÉLODIE Durand" });
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(_options);
        var alice = "smith";
        var elodie = "élodie";
        Assert.Equal(1, read.Customers.Count(c => c.Name.Contains(alice)));
        Assert.Equal(1, read.Customers.Count(c => c.Name.Contains(elodie)));
        Assert.Equal(0, read.Customers.Count(c => c.Name.Contains("nobody")));
    }

    [Fact]
    public void EqualityStartsWithAndSort_IgnoreCase()
    {
        using (var ctx = new OmniCardDbContext(_options))
        {
            ctx.Customers.AddRange(new Customer { Name = "bravo" }, new Customer { Name = "Alpha" }, new Customer { Name = "Charlie" });
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(_options);
        var upper = "ALPHA";
        var prefix = "BR";
        Assert.Equal(1, read.Customers.Count(c => c.Name == upper));
        Assert.Equal(1, read.Customers.Count(c => c.Name.StartsWith(prefix)));
        Assert.Equal(["Alpha", "bravo", "Charlie"], read.Customers.OrderBy(c => c.Name).Select(c => c.Name).ToList());
    }

    // The unique (Name, Game, SiteId) index is only a backstop: StorageContainerService.FindNameClashes is
    // the rule. On SQLite it also can't catch a clash between two game-less locations (SQLite counts NULLs
    // as distinct in a unique index; SQL Server doesn't), which the service check covers.
    [Fact]
    public void LocationNames_AreUniqueRegardlessOfCase()
    {
        using var ctx = new OmniCardDbContext(_options);
        ctx.StorageContainers.Add(new StorageContainer { Name = "Binder A", ContainerType = ContainerType.Binder, Game = CardGame.Mtg });
        ctx.SaveChanges();
        ctx.StorageContainers.Add(new StorageContainer { Name = "BINDER a", ContainerType = ContainerType.Binder, Game = CardGame.Mtg });

        Assert.Throws<DbUpdateException>(() => ctx.SaveChanges());
    }

    [Fact]
    public void Money_SortsComparesAndSumsInSql_AndRoundTripsExactly()
    {
        using (var ctx = new OmniCardDbContext(_options))
        {
            var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Card" };
            ctx.Products.Add(product);
            ctx.Lots.AddRange(
                new InventoryLot { Product = product, UnitCost = 10.10m },
                new InventoryLot { Product = product, UnitCost = 9.99m },
                new InventoryLot { Product = product, UnitCost = 100.01m });
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(_options);
        var threshold = 10m;
        Assert.Equal([9.99m, 10.10m, 100.01m], read.Lots.OrderBy(l => l.UnitCost).Select(l => l.UnitCost!.Value).ToList());
        Assert.Equal(2, read.Lots.Count(l => l.UnitCost > threshold));
        Assert.Equal(120.10m, read.Lots.Sum(l => l.UnitCost!.Value));
    }

    // CollectionCardMapper projects `product.CollectorNumber ?? ""`; SQLite drops the column's collation on
    // COALESCE, so without CaseInsensitiveTextInterceptor `cn:b098` would miss "B098".
    [Fact]
    public void TextFallbacks_CompareAndSortIgnoringCase()
    {
        using (var ctx = new OmniCardDbContext(_options))
        {
            ctx.Products.AddRange(
                new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "One", CollectorNumber = "B098" },
                new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Two", CollectorNumber = "a1" },
                new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Three" });
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(_options);
        var lower = "b098";
        Assert.Equal(["One"], read.Products.Where(p => (p.CollectorNumber ?? "") == lower).Select(p => p.Name).ToList());
        Assert.Equal(["Three", "Two", "One"], read.Products.OrderBy(p => p.CollectorNumber ?? "").Select(p => p.Name).ToList());
    }

    [Fact]
    public void AContextOnAnOpenInMemoryConnection_GetsTheSameBehaviour()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(connection).Options;
        using (var ctx = new OmniCardDbContext(options))
        {
            ctx.Database.EnsureCreated();
            ctx.Customers.Add(new Customer { Name = "Alice Smith" });
            ctx.SaveChanges();
        }

        using var read = new OmniCardDbContext(options);
        var value = "SMITH";
        Assert.Equal(1, read.Customers.Count(c => c.Name.Contains(value)));
    }

    [Fact]
    public void CatalogColumnUpgrade_AddsAMissingColumnOnce()
    {
        var path = Path.Combine(Path.GetTempPath(), $"omnicard-catalog-{Guid.NewGuid():N}.db");
        try
        {
            var builder = new DbContextOptionsBuilder<ScryfallDbContext>();
            SqliteStore.ConfigureCatalog(builder, SqliteStore.ConnectionString(path));
            using var ctx = new ScryfallDbContext(builder.Options);
            ctx.Database.EnsureCreated();
            ctx.Database.ExecuteSqlRaw("ALTER TABLE \"Cards\" DROP COLUMN \"TcgLowPrice\"");

            CatalogSchema.AddColumnIfMissing(ctx, "Cards", "TcgLowPrice", "decimal(18,2) NULL", "REAL NULL");
            CatalogSchema.AddColumnIfMissing(ctx, "Cards", "TcgLowPrice", "decimal(18,2) NULL", "REAL NULL");

            Assert.Equal(1, ctx.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM pragma_table_info('Cards') WHERE name = 'TcgLowPrice'").Single());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }

    [Fact]
    public void DataSourceOf_ReadsThePathWhateverElseTheStringCarries()
    {
        var path = Path.Combine(Path.GetTempPath(), "x", "omnicard.db");
        Assert.Equal(path, SqliteParity.DataSourceOf(SqliteStore.ConnectionString(path)));
        Assert.Equal(path, SqliteParity.DataSourceOf($"Data Source={path};Mode=ReadOnly"));
    }
}
