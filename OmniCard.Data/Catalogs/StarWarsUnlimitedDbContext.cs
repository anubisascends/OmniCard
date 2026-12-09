using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class StarWarsUnlimitedDbContext : TcgCsvDbContext
{
    public StarWarsUnlimitedDbContext(DbContextOptions<StarWarsUnlimitedDbContext> options) : base(options) { }
}
