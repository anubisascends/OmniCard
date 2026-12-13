using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class UnionArenaDbContext : TcgCsvDbContext
{
    public UnionArenaDbContext(DbContextOptions<UnionArenaDbContext> options) : base(options) { }
}
