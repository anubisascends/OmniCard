using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;

namespace OmniCard.Data.Catalogs;

public class RiftboundDbContext : DbContext
{
    public DbSet<RiftboundCard> Cards => Set<RiftboundCard>();
    public DbSet<HashCorrection> HashCorrections => Set<HashCorrection>();

    public RiftboundDbContext(DbContextOptions<RiftboundDbContext> options) : base(options) { }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        SqliteParity.OnConfiguring(optionsBuilder);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Case-insensitive text + sortable prices on SQLite, as on SQL Server (see SqliteParity).
        if (Database.IsSqlite())
            SqliteParity.ConfigureConventions(configurationBuilder);
    }

    // Bump when the on-disk schema/data source changes incompatibly; a stored
    // user_version below this triggers a wipe-and-redownload in RiftboundService.
    public const int RiftboundSchemaVersion = 1;

    public int GetSchemaVersion()
    {
        // On SQL Server the schema is owned by EF migrations (PRAGMA is SQLite-only), so report the
        // current version — the DB is always "up to date" and never triggers a wipe-and-redownload.
        if (!Database.IsSqlite())
            return RiftboundSchemaVersion;

        var conn = Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void MarkMigrationComplete()
    {
        if (!Database.IsSqlite())
            return;

        var conn = Database.GetDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        // PRAGMA does not accept parameters; value is a compile-time constant.
        cmd.CommandText = $"PRAGMA user_version = {RiftboundSchemaVersion};";
        cmd.ExecuteNonQuery();
    }

    public void ApplySchemaUpgrades()
    {
        // SQL Server: EnsureCreated never alters an existing catalog DB, so columns added after it was
        // first created are added here (idempotent). The ALTER TABLEs below are the SQLite equivalents.
        if (!Database.IsSqlite())
        {
            CatalogSchema.AddSqlServerColumnIfMissing(this, "Cards", "LowPrice", "decimal(18,2) NULL");
            CatalogSchema.AddSqlServerColumnIfMissing(this, "Cards", "FoilLowPrice", "decimal(18,2) NULL");
            return;
        }

        var conn = Database.GetDbConnection();
        conn.Open();
        // Reserved for future additive columns (see OptcgDbContext for the pattern).
        AddColumnIfMissing(conn, "EdgeHash INTEGER");
        AddColumnIfMissing(conn, "LocalImagePath TEXT");
        AddColumnIfMissing(conn, "MarketPrice TEXT");
        AddColumnIfMissing(conn, "FoilMarketPrice TEXT");
        AddColumnIfMissing(conn, "LowPrice TEXT");
        AddColumnIfMissing(conn, "FoilLowPrice TEXT");
        AddColumnIfMissing(conn, "PriceUpdatedAt TEXT");
    }

    private static void AddColumnIfMissing(System.Data.Common.DbConnection conn, string columnDef)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"ALTER TABLE Cards ADD COLUMN {columnDef}";
        try
        {
            cmd.ExecuteNonQuery();
        }
        catch (SqliteException ex) when (ex.Message.Contains("duplicate column name") || ex.Message.Contains("readonly"))
        {
            // Column already exists, or the DB is read-only (Web app hitting a not-yet-migrated DB).
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var card = modelBuilder.Entity<RiftboundCard>();
        card.HasKey(c => c.Id);
        card.HasIndex(c => c.Name);
        card.HasIndex(c => c.SetId);
        card.HasIndex(c => c.CollectorNumber);
        card.HasIndex(c => c.ImageHash);
        card.HasIndex(c => c.EdgeHash);
        card.Property(c => c.PriceUpdatedAt)
            .HasConversion(
                v => v,
                v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        modelBuilder.Entity<HashCorrection>(e =>
        {
            e.HasKey(h => h.Id);
            e.Property(h => h.Id).ValueGeneratedOnAdd();
            e.HasIndex(h => h.ScanHash).IsUnique();
        });
    }
}
