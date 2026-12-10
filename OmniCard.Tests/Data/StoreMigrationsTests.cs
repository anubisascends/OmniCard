using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;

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
