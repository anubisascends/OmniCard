using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using OmniCard.Shared.Collection;

namespace OmniCard.Data.Transfer;

/// <summary>
/// The store as a copy target: integer keys are marked <c>ValueGeneratedNever</c> so every row keeps the id
/// it had (SQL Server needs <c>SET IDENTITY_INSERT</c> beside it, see <see cref="StoreCopier"/>). Everything
/// else, the SQL Server row versions included, comes from <see cref="OmniCardDbContext"/> unchanged.
/// </summary>
public sealed class TransferTargetContext(DbContextOptions<OmniCardDbContext> options) : OmniCardDbContext(options)
{
    protected override bool TracksLocations => false;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Ignore<CollectionCard>();
        // Mutate the metadata directly: modelBuilder.Entity(...) would re-run relationship discovery.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var key = entity.FindPrimaryKey();
            if (key is null)
                continue;
            foreach (var property in key.Properties)
                if (property.ClrType == typeof(int) || property.ClrType == typeof(long))
                    ((IMutableProperty)property).ValueGenerated = ValueGenerated.Never;
        }
    }
}
