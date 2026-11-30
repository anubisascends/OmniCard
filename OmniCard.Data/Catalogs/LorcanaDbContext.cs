using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

public class LorcanaDbContext : TcgCsvDbContext
{
    public LorcanaDbContext(DbContextOptions<LorcanaDbContext> options) : base(options) { }
}
