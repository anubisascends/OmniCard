using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Slabs;

namespace OmniCard.Tests.Fakes;

/// <summary>Turns a seeded lot into a graded card.</summary>
public static class SlabSeed
{
    public static int Slab(this DbContextOptions<OmniCardDbContext> options, int lotId, string cert = "12345678", string grade = "10",
        GradingCompany company = GradingCompany.Psa)
    {
        using var ctx = new OmniCardDbContext(options);
        ctx.Lots.Single(l => l.Id == lotId).Slab = Details(cert, grade, company);
        ctx.SaveChanges();
        return lotId;
    }

    public static SlabInfo Details(string cert = "12345678", string grade = "10", GradingCompany company = GradingCompany.Psa) => new()
    {
        GradingCompany = company, CertNumber = cert, Grade = grade, GradeValue = SlabExtensions.ParseGradeValue(grade),
    };

    public static (GradingCompany?, string?, string?) Label(this InventoryLot lot) => (lot.GradingCompany, lot.CertNumber, lot.Grade);
}
