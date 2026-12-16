using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Inventory;

namespace OmniCard.Tests.Web;

/// <summary>Settings ▸ Departments: the standard departments are seeded with fixed keys, every department can be
/// renamed and given a rate, names are unique among active ones, and a department in use is archived, never
/// deleted.</summary>
public class DepartmentServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly DepartmentService _departments;

    public DepartmentServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        _departments = new DepartmentService(new Factory(_opts));
    }

    public void Dispose() => _conn.Dispose();

    private DepartmentDto ByKey(string key) => _departments.List().Single(d => d.SystemKey == key);

    [Fact]
    public void StandardDepartments_AreSeeded_WithTheirSystemKeys()
    {
        var all = _departments.List();
        Assert.Equal(9, all.Count);
        Assert.Equal([Departments.TcgSingles, Departments.TcgSealed, Departments.Accessories, Departments.Graded,
            Departments.Events, Departments.Tabletop, Departments.Concessions, Departments.Bulk, Departments.Misc],
            all.Select(d => d.SystemKey));
        Assert.Equal(Departments.TcgSinglesId, ByKey(Departments.TcgSingles).Id);
        Assert.Equal(Departments.TcgSealedId, ByKey(Departments.TcgSealed).Id);
        Assert.All(all, d => Assert.Null(d.TaxRatePercent));
    }

    [Fact]
    public void RenamingASeededDepartment_KeepsItsKey_AndProductsStillFallBackToIt()
    {
        var singles = ByKey(Departments.TcgSingles);
        var renamed = _departments.Update(singles.Id, new DepartmentSaveRequest { Name = "Single Cards" });

        Assert.Equal("Single Cards", renamed.Name);
        Assert.Equal(Departments.TcgSingles, renamed.SystemKey);

        using var ctx = new OmniCardDbContext(_opts);
        var card = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring" };
        ctx.Products.Add(card);
        ctx.SaveChanges();
        Assert.Equal("Single Cards", DepartmentLookup.ForProducts(ctx, [card.Id])[card.Id].Name);
    }

    [Fact]
    public void TaxRate_NullFollowsTheSite_ZeroIsExempt_AndIsChecked()
    {
        var events = ByKey(Departments.Events);
        Assert.Equal(0m, _departments.Update(events.Id, new DepartmentSaveRequest { Name = events.Name, TaxRatePercent = 0m }).TaxRatePercent);
        Assert.Null(_departments.Update(events.Id, new DepartmentSaveRequest { Name = events.Name, TaxRatePercent = null }).TaxRatePercent);
        Assert.Equal(400, Assert.Throws<DepartmentException>(() =>
            _departments.Update(events.Id, new DepartmentSaveRequest { Name = events.Name, TaxRatePercent = -1m })).StatusCode);
        Assert.Equal(400, Assert.Throws<DepartmentException>(() =>
            _departments.Create(new DepartmentSaveRequest { Name = "  " })).StatusCode);
    }

    [Fact]
    public void Names_AreUniqueAmongActiveDepartments_IgnoringCase()
    {
        Assert.Equal(409, Assert.Throws<DepartmentException>(() =>
            _departments.Create(new DepartmentSaveRequest { Name = "tcg singles" })).StatusCode);
        var events = ByKey(Departments.Events);
        Assert.Equal(409, Assert.Throws<DepartmentException>(() =>
            _departments.Update(events.Id, new DepartmentSaveRequest { Name = "BULK & LOTS" })).StatusCode);

        // An archived department's name is free; restoring it while it's taken is refused.
        var accessories = ByKey(Departments.Accessories);
        _departments.SetActive(accessories.Id, active: false);
        var copy = _departments.Create(new DepartmentSaveRequest { Name = accessories.Name });
        Assert.Null(copy.SystemKey);
        Assert.Equal(409, Assert.Throws<DepartmentException>(() => _departments.SetActive(accessories.Id, active: true)).StatusCode);
    }

    [Fact]
    public void Fallbacks_CantBeArchived_OthersCanAndComeBack()
    {
        Assert.Equal(409, Assert.Throws<DepartmentException>(() => _departments.SetActive(Departments.TcgSinglesId, false)).StatusCode);
        Assert.Equal(409, Assert.Throws<DepartmentException>(() => _departments.SetActive(Departments.TcgSealedId, false)).StatusCode);
        Assert.False(ByKey(Departments.TcgSealed).CanArchive);

        var snacks = ByKey(Departments.Concessions);
        Assert.False(_departments.SetActive(snacks.Id, false).IsActive);
        Assert.DoesNotContain(_departments.List(includeArchived: false), d => d.Id == snacks.Id);
        Assert.True(_departments.SetActive(snacks.Id, true).IsActive);
    }

    [Fact]
    public void OnlyAnUnusedDepartmentYouMade_CanBeDeleted()
    {
        Assert.Equal(409, Assert.Throws<DepartmentException>(() => _departments.Delete(ByKey(Departments.Misc).Id)).StatusCode);

        var used = _departments.Create(new DepartmentSaveRequest { Name = "Magic Kits" });
        var sold = _departments.Create(new DepartmentSaveRequest { Name = "Old Events" });
        var unused = _departments.Create(new DepartmentSaveRequest { Name = "Spare" });
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Products.Add(new Product { Game = CardGame.Mtg, Category = ProductCategory.Other, Name = "Kit", DepartmentId = used.Id });
            var customer = new Customer { Name = "Riley" };
            ctx.Customers.Add(customer);
            ctx.SaveChanges();
            var order = new Order { CustomerId = customer.Id };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, NameSnapshot = "Entry", DepartmentId = sold.Id });
            ctx.SaveChanges();
        }

        Assert.Equal(1, _departments.Get(used.Id).Products);
        Assert.False(_departments.Get(used.Id).CanDelete);
        Assert.True(_departments.Get(sold.Id).HasSales);
        Assert.Equal(409, Assert.Throws<DepartmentException>(() => _departments.Delete(used.Id)).StatusCode);
        Assert.Equal(409, Assert.Throws<DepartmentException>(() => _departments.Delete(sold.Id)).StatusCode);
        _departments.Delete(unused.Id);
        Assert.DoesNotContain(_departments.List(), d => d.Id == unused.Id);
    }

    [Fact]
    public void Reorder_PutsTheGivenOnesFirst()
    {
        var snacks = ByKey(Departments.Concessions).Id;
        var events = ByKey(Departments.Events).Id;
        var list = _departments.Reorder([snacks, events]);
        Assert.Equal([snacks, events], list.Take(2).Select(d => d.Id));
        Assert.Equal(Departments.TcgSinglesId, list[2].Id);
    }

    [Fact]
    public void ProductCounts_PutProductsWithoutADepartmentInTheirCategorysDefault()
    {
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Products.AddRange(
                new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring" },
                new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Box" },
                new Product { Game = CardGame.Mtg, Category = ProductCategory.Pack, Name = "Pack" },
                new Product { Game = CardGame.Mtg, Category = ProductCategory.Other, Name = "Sleeves", DepartmentId = 3 });
            ctx.SaveChanges();
        }
        Assert.Equal(1, ByKey(Departments.TcgSingles).Products);
        Assert.Equal(2, ByKey(Departments.TcgSealed).Products);
        Assert.Equal(1, ByKey(Departments.Accessories).Products);
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    { public OmniCardDbContext CreateDbContext() => new(o); }
}
