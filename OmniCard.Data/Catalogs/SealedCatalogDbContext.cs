using Microsoft.EntityFrameworkCore;
using OmniCard.Shared.Inventory;

namespace OmniCard.Data.Catalogs;

/// <summary>
/// The sealed-product catalog: TCGplayer's sealed products for every game, from TCGCSV. Not per game, so it
/// is not in <see cref="CatalogDatabases.All"/> (whose entries are keyed by game); it has its own database
/// named with <see cref="Suffix"/> (SQL Server <c>OmniCard_Sealed</c>, SQLite <c>catalog-sealed.db</c>).
/// Like the card catalogs it is a disposable cache: <c>EnsureCreated</c>, refresh rewrites a game's rows,
/// and it is never backed up or transferred.
/// </summary>
public class SealedCatalogDbContext(DbContextOptions<SealedCatalogDbContext> options) : DbContext(options)
{
    public const string Suffix = "Sealed";

    public DbSet<SealedCatalogProduct> Products => Set<SealedCatalogProduct>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        SqliteParity.OnConfiguring(optionsBuilder);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        if (Database.IsSqlite())
            SqliteParity.ConfigureConventions(configurationBuilder);
    }

    /// <summary>Additive column upgrades (EnsureCreated never alters an existing database). None yet: add
    /// them here through <see cref="CatalogSchema.AddColumnIfMissing"/>.</summary>
    public void ApplySchemaUpgrades()
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var product = modelBuilder.Entity<SealedCatalogProduct>();
        product.ToTable("SealedProducts");
        product.HasKey(p => p.ProductId);
        product.Property(p => p.ProductId).ValueGeneratedNever();
        product.Property(p => p.Name).HasMaxLength(400);
        product.Property(p => p.SetCode).HasMaxLength(64);
        product.Property(p => p.SetName).HasMaxLength(256);
        product.Property(p => p.Upc).HasMaxLength(32);
        product.Property(p => p.MarketPrice).HasPrecision(18, 2);
        product.Property(p => p.LowPrice).HasPrecision(18, 2);
        product.HasIndex(p => p.Game);
        product.HasIndex(p => p.Upc);
        product.HasIndex(p => p.Name);
        product.Property(p => p.PriceUpdatedAt)
            .HasConversion(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
    }
}
