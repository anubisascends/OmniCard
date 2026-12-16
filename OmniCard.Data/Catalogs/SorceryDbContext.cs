using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class SorceryDbContext : TcgCsvDbContext
{
    public SorceryDbContext(DbContextOptions<SorceryDbContext> options) : base(options) { }
}
