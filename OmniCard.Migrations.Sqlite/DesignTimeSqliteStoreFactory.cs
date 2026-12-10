using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OmniCard.Data;

namespace OmniCard.Migrations.Sqlite;

/// <summary>
/// Lets <c>dotnet ef migrations add … -p OmniCard.Migrations.Sqlite -s OmniCard.Migrations.Sqlite</c>
/// build an <see cref="OmniCardDbContext"/> on SQLite without the web host. The file is never opened
/// when adding a migration.
/// </summary>
public sealed class DesignTimeSqliteStoreFactory : IDesignTimeDbContextFactory<OmniCardDbContext>
{
    public OmniCardDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<OmniCardDbContext>();
        SqliteStore.Configure(options, SqliteStore.ConnectionString(Path.Combine(Path.GetTempPath(), "omnicard-design.db")));
        return new OmniCardDbContext(options.Options);
    }
}
