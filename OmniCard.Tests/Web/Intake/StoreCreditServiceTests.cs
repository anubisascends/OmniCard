using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Intake;

namespace OmniCard.Tests.Web.Intake;

/// <summary>The store-credit ledger: manual credits/debits with a reason, and no overdraw.</summary>
public class StoreCreditServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly StoreCreditService _credit;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly int _ada;
    private readonly int _bob;

    public StoreCreditServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        var opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        _opts = opts;
        using var db = new OmniCardDbContext(opts);
        db.Database.EnsureCreated();
        var ada = new Customer { Name = "Ada" };
        var bob = new Customer { Name = "Bob" };
        db.Customers.AddRange(ada, bob);
        db.SaveChanges();
        (_ada, _bob) = (ada.Id, bob.Id);
        _credit = new StoreCreditService(new Factory(opts));
    }

    public void Dispose() => _conn.Dispose();

    [Fact]
    public void Credits_And_Debits_Sum_To_The_Balance()
    {
        Assert.Equal(25m, _credit.Adjust(_ada, 25m, "Goodwill", 1, "admin"));
        Assert.Equal(15m, _credit.Adjust(_ada, -10m, "Spent at counter", 1, "admin"));

        Assert.Equal(15m, _credit.Balance(_ada));
        var entries = _credit.Entries(_ada);
        Assert.Equal(2, entries.Count);
        Assert.Equal("Spent at counter", entries[0].Reason);
        Assert.Equal("admin", entries[0].CreatedByName);
    }

    [Fact]
    public void Debit_Beyond_The_Balance_Is_Refused()
    {
        _credit.Adjust(_ada, 5m, "Goodwill", null, "admin");

        var ex = Assert.Throws<StoreCreditException>(() => _credit.Adjust(_ada, -5.01m, "Too much", null, "admin"));
        Assert.Equal(409, ex.StatusCode);
        Assert.Equal(5m, _credit.Balance(_ada));
    }

    [Theory]
    [InlineData(0, "Reason")]
    [InlineData(5, "  ")]
    public void Zero_Amount_Or_Blank_Reason_Is_Refused(decimal amount, string reason)
    {
        var ex = Assert.Throws<StoreCreditException>(() => _credit.Adjust(_ada, amount, reason, null, "admin"));
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public void Unknown_Customer_Is_Not_Found()
    {
        var ex = Assert.Throws<StoreCreditException>(() => _credit.Adjust(9999, 5m, "Reason", null, "admin"));
        Assert.Equal(404, ex.StatusCode);
    }

    [Fact]
    public void Each_Entry_Keeps_Its_Type_And_The_Balance_It_Left()
    {
        _credit.Adjust(_ada, 45m, "Binder traded in", 1, "admin", StoreCreditType.TradeInBuylist);
        _credit.Adjust(_bob, 3m, "Goodwill", 1, "admin");
        _credit.Adjust(_ada, -12.5m, "Typo", 1, "admin");

        Assert.Equal([(StoreCreditType.ManualAdjustment, -12.5m, 32.5m), (StoreCreditType.TradeInBuylist, 45m, 45m)],
            _credit.Entries(_ada).Select(e => (e.Type, e.Amount, e.BalanceAfter)));
        using var db = new OmniCardDbContext(_opts);
        Assert.Equal((32.5m, 3m), (db.Customers.Single(c => c.Id == _ada).StoreCreditBalance, db.Customers.Single(c => c.Id == _bob).StoreCreditBalance));
    }

    [Theory]
    [InlineData(StoreCreditType.OrderRedemption, 5)]
    [InlineData(StoreCreditType.OrderVoidReversal, 5)]
    [InlineData(StoreCreditType.TradeInBuylist, -5)]
    public void Staff_Cant_Fake_A_Sales_Entry(StoreCreditType type, decimal amount)
    {
        _credit.Adjust(_ada, 20m, "Goodwill", null, "admin");
        var ex = Assert.Throws<StoreCreditException>(() => _credit.Adjust(_ada, amount, "Reason", null, "admin", type));
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public void The_History_Is_Paged_And_Searched()
    {
        for (var i = 1; i <= 7; i++) _credit.Adjust(_ada, i, $"Gift {i}", null, i % 2 == 0 ? "maria" : "admin");
        _credit.Adjust(_ada, 1m, "Cards", null, "admin", StoreCreditType.TradeInBuylist);
        _credit.Adjust(_bob, 1m, "Gift 1", null, "maria");

        var (second, total) = _credit.Page(_ada, 1, 3, null, null);
        Assert.Equal(8, total);
        Assert.Equal(["Gift 5", "Gift 4", "Gift 3"], second.Select(e => e.Reason));
        Assert.Equal(3, _credit.Page(_ada, 0, 25, "maria", null).Total);
        Assert.Equal("Cards", Assert.Single(_credit.Page(_ada, 0, 25, null, StoreCreditType.TradeInBuylist).Items).Reason);
        Assert.Equal(0, _credit.Page(_ada, 0, 25, "nobody", null).Total);
    }

    [Fact]
    public void Two_Writers_That_Read_The_Same_Balance_Cant_Both_Spend_It()
    {
        _credit.Adjust(_ada, 50m, "Goodwill", null, "admin");
        using var first = new OmniCardDbContext(_opts);
        using var second = new OmniCardDbContext(_opts);
        // Neither took the lock: both see 50.
        StoreCreditService.Post(first, _ada, -40m, StoreCreditType.OrderRedemption, "Order #1", null, "a", orderId: 1);
        StoreCreditService.Post(second, _ada, -40m, StoreCreditType.OrderRedemption, "Order #2", null, "b", orderId: 2);
        first.SaveChanges();

        Assert.Throws<DbUpdateConcurrencyException>(() => second.SaveChanges());
        Assert.Equal(10m, _credit.Balance(_ada));
        Assert.Equal(1, _credit.Entries(_ada).Count(e => e.OrderId != null));
    }

    [Fact]
    public void Debits_At_Once_Never_Overdraw()
    {
        _credit.Adjust(_ada, 50m, "Goodwill", null, "admin");
        var taken = 0;
        Parallel.For(0, 10, _ =>
        {
            try
            {
                _credit.Adjust(_ada, -20m, "Spent", null, "admin");
                Interlocked.Increment(ref taken);
            }
            catch (StoreCreditException ex) when (ex.StatusCode == 409) { }
        });
        Assert.Equal(2, taken);
        Assert.Equal(10m, _credit.Balance(_ada));
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }
}
