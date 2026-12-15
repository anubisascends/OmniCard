using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class GundamDbContext : TcgCsvDbContext
{
    public GundamDbContext(DbContextOptions<GundamDbContext> options) : base(options) { }
}
