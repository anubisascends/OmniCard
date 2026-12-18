using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class DigimonDbContext : TcgCsvDbContext
{
    public DigimonDbContext(DbContextOptions<DigimonDbContext> options) : base(options) { }
}
