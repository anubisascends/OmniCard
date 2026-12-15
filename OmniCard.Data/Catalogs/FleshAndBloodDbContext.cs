using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class FleshAndBloodDbContext : TcgCsvDbContext
{
    public FleshAndBloodDbContext(DbContextOptions<FleshAndBloodDbContext> options) : base(options) { }
}
