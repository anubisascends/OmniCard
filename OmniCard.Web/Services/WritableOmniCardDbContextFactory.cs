using Microsoft.EntityFrameworkCore;
using OmniCard.Data;

namespace OmniCard.Web.Services;

/// <summary>
/// Hands out <see cref="OmniCardDbContext"/> instances against the store (SQL Server, or SQLite for
/// OmniCard Personal — see <see cref="Data.StoreDb"/>). There's no read-only/writable split, so this
/// builds contexts from the same options as the DI-registered factory. It remains a distinct type only
/// because the binder-editor write services take it by concrete type.
/// </summary>
public sealed class WritableOmniCardDbContextFactory(DbContextOptions<OmniCardDbContext> options)
    : IDbContextFactory<OmniCardDbContext>
{
    public OmniCardDbContext CreateDbContext() => new(options);
}
