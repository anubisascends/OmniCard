using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class DragonBallSuperDbContext : TcgCsvDbContext
{
    public DragonBallSuperDbContext(DbContextOptions<DragonBallSuperDbContext> options) : base(options) { }
}
