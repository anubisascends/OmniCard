using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardMatching.Search;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Services.Ebay;

namespace OmniCard.Tests.Services.Collection;

/// <summary>
/// <c>date:</c> (acquisition date) and <c>price:</c> (live market price) on owned-collection search. Both
/// were listed in the syntax help but used to fall back to a name search; the SQL builder and the
/// in-memory matcher must agree.
/// </summary>
public class CollectionDatePriceSearchTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<OmniCardDbContext> _factory;

    public CollectionDatePriceSearchTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_connection).Options;
        _factory = new TestDbContextFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private void Seed(string id, DateTime acquired, bool foil = false)
    {
        using var ctx = _factory.CreateDbContext();
        var product = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Single, GameCardId = id, Name = "Card " + id,
            SetCode = "dom", CollectorNumber = id, Foil = foil,
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        ctx.Lots.Add(new InventoryLot { ProductId = product.Id, AcquisitionDate = acquired });
        ctx.SaveChanges();
    }

    private List<string> Search(string q, IReadOnlyDictionary<CardGame, ICardGameService>? services = null)
    {
        using var ctx = _factory.CreateDbContext();
        return CollectionQueryBuilder.BuildFilteredQuery(ctx, q, CardGame.Mtg, null, null, services)
            .Select(c => c.GameCardId).ToList().Order().ToList();
    }

    private void SeedDates()
    {
        Seed("a", new DateTime(2023, 12, 31, 10, 0, 0));
        Seed("b", new DateTime(2024, 3, 15, 8, 0, 0));
        Seed("c", new DateTime(2024, 3, 16, 23, 0, 0));
        Seed("d", new DateTime(2025, 1, 2));
    }

    [Theory]
    [InlineData("date:2024", "b,c")]
    [InlineData("date=2024-03", "b,c")]
    [InlineData("date:2024-03-15", "b")]
    [InlineData("date>=2024-03-16", "c,d")]
    [InlineData("date>2024", "d")]
    [InlineData("date<2024", "a")]
    [InlineData("date<=2024-03", "a,b,c")]
    [InlineData("date!=2024", "a,d")]
    [InlineData("-date:2024", "a,d")]
    [InlineData("date:2024-03-15 or date:2025", "b,d")]
    [InlineData("date:soon", "")]
    public void Date_FiltersByAcquisitionDate(string q, string expected)
    {
        SeedDates();
        Assert.Equal(expected, string.Join(",", Search(q)));
    }

    [Theory]
    [InlineData("date>=2024-03-16")]
    [InlineData("date!=2024")]
    [InlineData("date<=2024-03")]
    public void Date_InMemoryMatcherAgreesWithSql(string q)
    {
        SeedDates();
        using var ctx = _factory.CreateDbContext();
        var all = CollectionQueryBuilder.BuildFilteredQuery(ctx, "", CardGame.Mtg, null, null).ToList();
        var inMemory = CollectionCardMatcher.Filter(all, q).Select(c => c.GameCardId).Order();
        Assert.Equal(string.Join(",", Search(q)), string.Join(",", inMemory));
    }

    private static IReadOnlyDictionary<CardGame, ICardGameService> Prices()
    {
        var svc = new ConfigurableGameService
        {
            OnGetCurrentPrices = (ids, foil) => ids.ToDictionary(id => id, id => (id, foil) switch
            {
                ("a", false) => 0.25m,
                ("b", false) => 5m,
                ("c", true) => 12.5m,
                _ => 0m,
            }),
        };
        return new Dictionary<CardGame, ICardGameService> { [CardGame.Mtg] = svc };
    }

    [Theory]
    [InlineData("price>=5", "b,c")]
    [InlineData("price<1", "a,d")]
    [InlineData("price=5", "b")]
    [InlineData("price>$10", "c")]
    [InlineData("-price<1", "b,c")]
    [InlineData("price>10 or name:\"card a\"", "a,c")]
    public void Price_FiltersByMarketPrice(string q, string expected)
    {
        Seed("a", DateTime.UtcNow);
        Seed("b", DateTime.UtcNow);
        Seed("c", DateTime.UtcNow, foil: true);
        Seed("d", DateTime.UtcNow);
        Assert.Equal(expected, string.Join(",", Search(q, Prices())));
    }

    [Theory]
    [InlineData("is:bulk", "a,c,d")]   // a under $1, c a foil under $20, d unpriced
    [InlineData("-is:bulk", "b")]
    [InlineData("is:bulk is:foil", "c")]
    [InlineData("is:bulk or name:\"card b\"", "a,b,c,d")]
    public void IsBulk_FollowsTheBulkPricingRules(string q, string expected)
    {
        Seed("a", DateTime.UtcNow);
        Seed("b", DateTime.UtcNow);
        Seed("c", DateTime.UtcNow, foil: true);
        Seed("d", DateTime.UtcNow);
        using var _ = Shared.Pricing.BulkRules.Use(new Shared.Pricing.BulkRules(
        [
            new Shared.Pricing.BulkPricingRule { Game = CardGame.Mtg, Finish = Shared.Pricing.BulkFinish.NonFoil, Threshold = 1m, Price = 5m },
            new Shared.Pricing.BulkPricingRule { Game = CardGame.Mtg, Finish = Shared.Pricing.BulkFinish.Foil, Threshold = 20m, Price = 5m },
        ]));

        Assert.Equal(expected, string.Join(",", Search(q, Prices())));
    }

    [Fact]
    public void IsBulk_WithoutRules_MatchesNothing()
    {
        Seed("a", DateTime.UtcNow);
        using var _ = Shared.Pricing.BulkRules.Use(Shared.Pricing.BulkRules.None);
        Assert.Empty(Search("is:bulk", Prices()));
        Assert.Empty(Search("is:bulk")); // no catalog to price from
    }

    [Fact]
    public void Price_WithoutGameServices_MatchesNothing()
    {
        Seed("a", DateTime.UtcNow);
        Assert.Empty(Search("price>=0"));
    }

    [Theory]
    [InlineData("2024", 2024, 1, 1, 2025, 1, 1)]
    [InlineData("2024-02", 2024, 2, 1, 2024, 3, 1)]
    [InlineData("2024-2-29", 2024, 2, 29, 2024, 3, 1)]
    public void DateRange_ParsesDayMonthYear(string v, int y1, int m1, int d1, int y2, int m2, int d2)
    {
        Assert.True(SearchValueRanges.TryParseDateRange(v, out var start, out var end));
        Assert.Equal(new DateTime(y1, m1, d1), start);
        Assert.Equal(new DateTime(y2, m2, d2), end);
    }
}
