using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using OmniCard.Data;
using OmniCard.Shared.Sales;

namespace OmniCard.Tests.Data;

/// <summary>
/// The store's schema comes from EF migrations on two providers: SQL Server (OmniCard.Web/Migrations,
/// OmniCard Server) and SQLite (OmniCard.Migrations.Sqlite, OmniCard Personal). A model change needs a
/// migration in both; these tests fail when either is missing.
/// </summary>
public class StoreMigrationsTests
{
    [Fact]
    public void SqlServerMigrations_CoverTheModel()
    {
        var options = new DbContextOptionsBuilder<OmniCardDbContext>()
            .UseSqlServer("Server=unused;Database=unused;", sql => sql.MigrationsAssembly("OmniCard.Web"))
            .Options;
        using var ctx = new OmniCardDbContext(options);

        Assert.False(ctx.Database.HasPendingModelChanges(),
            "The model changed without a SQL Server migration: dotnet ef migrations add <Name> -p OmniCard.Web -s OmniCard.Web");
    }

    [Fact]
    public void SqliteMigrations_CoverTheModel()
    {
        var options = new DbContextOptionsBuilder<OmniCardDbContext>();
        SqliteStore.Configure(options, SqliteStore.ConnectionString("unused.db"));
        using var ctx = new OmniCardDbContext(options.Options);

        Assert.False(ctx.Database.HasPendingModelChanges(),
            "The model changed without a SQLite migration: dotnet ef migrations add <Name> -p OmniCard.Migrations.Sqlite -s OmniCard.Migrations.Sqlite");
    }

    [Fact]
    public void SqliteMigrations_BuildTheSameSchemaAsTheModel()
    {
        using var migrated = OpenMemory();
        using (var ctx = new OmniCardDbContext(Options(migrated)))
            ctx.Database.Migrate();

        using var created = OpenMemory();
        using (var ctx = new OmniCardDbContext(Options(created)))
            ctx.Database.EnsureCreated();

        Assert.Equal(Schema(created), Schema(migrated));
    }

    [Fact]
    public void SqliteMigrations_SeedTheDefaultSite()
    {
        using var connection = OpenMemory();
        using var ctx = new OmniCardDbContext(Options(connection));
        ctx.Database.Migrate();

        Assert.Contains(ctx.Sites, s => s.Id == Shared.Sites.Site.DefaultSiteId && s.IsDefault);
    }

    /// <summary>Ledgers from before customers had a balance: each entry gets its type and running balance.</summary>
    [Fact]
    public void SqliteMigrations_WorkOutStoreCreditBalances()
    {
        using var connection = OpenMemory();
        using var ctx = new OmniCardDbContext(Options(connection));
        var migrator = ctx.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
        migrator.Migrate("AddKioskCustomerAccounts");
        void Run(string sql)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
        Run("INSERT INTO Customers (Id, Name, CreatedAt) VALUES (1, 'Ann', '2026-01-01'), (2, 'Bob', '2026-01-01'), (3, 'Cy', '2026-01-01')");
        void Entry(int customer, string amount, string reason, string order = "NULL", string intake = "NULL") =>
            Run("INSERT INTO StoreCreditEntries (CustomerId, Amount, CreatedAt, CreatedByName, Reason, OrderId, IntakeId) " +
                $"VALUES ({customer}, {amount}, '2026-01-01', 'admin', '{reason}', {order}, {intake})");
        Entry(1, "20.1", "Intake #4", intake: "4");
        Entry(2, "7", "Goodwill");
        Entry(1, "-15.3", "Sale #9", order: "9");
        Entry(1, "15.3", "Payment on ticket #9 voided", order: "9");
        Entry(1, "0.2", "Refund on order #8", order: "8");

        ctx.Database.Migrate();

        Assert.Equal([20.3m, 7m, 0m], ctx.Customers.OrderBy(c => c.Id).Select(c => c.StoreCreditBalance).ToList());
        Assert.Equal(
            [(StoreCreditType.TradeInBuylist, 20.1m), (StoreCreditType.OrderRedemption, 4.8m), (StoreCreditType.OrderVoidReversal, 20.1m), (StoreCreditType.ReturnRefund, 20.3m)],
            ctx.StoreCreditEntries.Where(e => e.CustomerId == 1).OrderBy(e => e.Id).AsEnumerable().Select(e => (e.Type, e.BalanceAfter)));
        // The balance written here is the one the app compares with when it spends some.
        ctx.Customers.Single(c => c.Id == 1).StoreCreditBalance -= 20.3m;
        ctx.SaveChanges();
    }

    /// <summary>Locations from before location types (issue #331): each gets the built-in type of what it already is.</summary>
    [Fact]
    public void SqliteMigrations_GiveExistingLocationsTheirType()
    {
        using var connection = OpenMemory();
        using var ctx = new OmniCardDbContext(Options(connection));
        var all = ctx.Database.GetMigrations().ToList();
        var before = all[all.FindIndex(m => m.EndsWith("AddLocationTypesAndMovements", StringComparison.Ordinal)) - 1];
        ctx.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().Migrate(before);
        var required = new List<string>();
        using (var info = connection.CreateCommand())
        {
            info.CommandText = "SELECT name FROM pragma_table_info('StorageContainers') WHERE \"notnull\" = 1 AND dflt_value IS NULL AND name NOT IN ('Id', 'Name', 'ContainerType', 'SiteId')";
            using var reader = info.ExecuteReader();
            while (reader.Read()) required.Add(reader.GetString(0));
        }
        foreach (var type in Enum.GetNames<Shared.Storage.ContainerType>())
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = $"INSERT INTO StorageContainers (Name, ContainerType, SiteId{string.Concat(required.Select(r => ", " + r))}) " +
                $"VALUES ('My {type}', '{type}', 1{string.Concat(required.Select(_ => ", 0"))})";
            insert.ExecuteNonQuery();
        }

        ctx.Database.Migrate();

        var rows = ctx.StorageContainers.AsNoTracking().Where(c => c.Name.StartsWith("My ")).ToList();
        Assert.Equal(5, rows.Count);
        Assert.All(rows, c => Assert.Equal(Shared.Storage.LocationTypes.IdOf(c.ContainerType), c.LocationTypeId));
        Assert.Equal(5, ctx.LocationTypeDefinitions.Count());
    }

    private static SqliteConnection OpenMemory()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    private static DbContextOptions<OmniCardDbContext> Options(SqliteConnection connection) =>
        new DbContextOptionsBuilder<OmniCardDbContext>()
            .UseSqlite(connection, sqlite => sqlite.MigrationsAssembly(SqliteStore.MigrationsAssembly))
            .Options;

    /// <summary>Every table's columns (name, type, collation-bearing declaration, null, key, default)
    /// and every index's definition, sorted, without EF's own history and lock tables.</summary>
    private static List<string> Schema(SqliteConnection connection)
    {
        var rows = new List<string>();
        var tables = new List<string>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '__EFMigrations%'";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                tables.Add(reader.GetString(0));
        }
        foreach (var table in tables)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $"SELECT name, type, \"notnull\", pk, dflt_value FROM pragma_table_info('{table}')";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                rows.Add($"{table}.{reader.GetString(0)} {reader.GetString(1)} notnull={reader.GetInt64(2)} pk={reader.GetInt64(3)} default={(reader.IsDBNull(4) ? "-" : reader.GetString(4))}");
        }
        using (var cmd = connection.CreateCommand())
        {
            // The table's own SQL carries each column's COLLATE clause; compare it per column via the
            // index list and the CREATE statements of indexes.
            cmd.CommandText = "SELECT name, sql FROM sqlite_master WHERE type = 'index' AND sql IS NOT NULL";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                rows.Add($"index {reader.GetString(0)}: {reader.GetString(1)}");
        }
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT name, sql FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '__EFMigrations%'";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                rows.Add($"collations {reader.GetString(0)}: {CountOf(reader.GetString(1), "COLLATE NOCASE")}");
        }
        rows.Sort(StringComparer.Ordinal);
        return rows;
    }

    private static int CountOf(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
