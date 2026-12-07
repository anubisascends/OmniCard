using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardMatching.Search;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;
using OmniCard.Tests.Services.Ebay;

namespace OmniCard.Tests.Services.Collection;

/// <summary>
/// Search values must reach SQL as parameters, not literals in the statement text. Inlined values made every
/// distinct search a new ad-hoc statement: a single-use plan in SQL Server's cache and a new compiled query in
/// EF's, which bloated both processes' memory.
/// </summary>
public class SearchQueryParameterizationTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<OmniCardDbContext> _factory;

    public SearchQueryParameterizationTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_connection).Options;
        _factory = new TestDbContextFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        var product = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Single, GameCardId = "g1", Name = "Lightning Bolt",
            SetCode = "m10", CollectorNumber = "146", Color = "R", Rarity = "Common",
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        ctx.Lots.Add(new InventoryLot { ProductId = product.Id, AcquisitionDate = new DateTime(2024, 3, 5), Language = "ja" });
        ctx.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    /// <summary>The statement text without the parameter values ToQueryString prints above it.</summary>
    private string StatementFor(string q)
    {
        using var ctx = _factory.CreateDbContext();
        var sql = CollectionQueryBuilder.BuildFilteredQuery(ctx, q, CardGame.Mtg, null, null).ToQueryString();
        return string.Join('\n', sql.Split('\n').Where(l => !l.StartsWith(".param", StringComparison.Ordinal)));
    }

    private List<string> Search(string q)
    {
        using var ctx = _factory.CreateDbContext();
        return CollectionQueryBuilder.BuildFilteredQuery(ctx, q, CardGame.Mtg, null, null)
            .Select(c => c.Name).ToList();
    }

    [Theory]
    [InlineData("zzqbolt", "zzqbolt")]
    [InlineData("name:zzqbolt", "zzqbolt")]
    [InlineData("set:zzqm10", "zzqm10")]
    [InlineData("cn:zzq146", "zzq146")]
    [InlineData("type:zzqinstant", "zzqinstant")]
    [InlineData("loc:zzqbinder", "zzqbinder")]
    [InlineData("site:zzqshop", "zzqshop")]
    [InlineData("cond:zzqnm", "zzqnm")]
    [InlineData("lang:zzqxx", "zzqxx")]
    [InlineData("date>=2031-07", "2031")]
    public void Typed_values_are_not_in_the_statement_text(string q, string literal)
    {
        Assert.DoesNotContain(literal, StatementFor(q), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("name:bolt", "name:shock")]
    [InlineData("set:m10 cn:146", "set:dom cn:1")]
    [InlineData("date>=2024-03", "date>=2019-11")]
    [InlineData("lang:ja", "lang:fr")]
    [InlineData("site:zzqshop", "site:zzqshed")]
    public void Same_shaped_searches_share_one_statement(string a, string b)
    {
        Assert.Equal(StatementFor(a), StatementFor(b));
    }

    [Theory]
    [InlineData("bolt", true)]
    [InlineData("name:shock", false)]
    [InlineData("set:m10 cn:146", true)]
    [InlineData("cn:147", false)]
    [InlineData("lang:ja", true)]
    [InlineData("-lang:ja", false)]
    [InlineData("date>=2024-03", true)]
    [InlineData("date<2024-03", false)]
    [InlineData("c:r", true)]
    [InlineData("c:u", false)]
    public void Parameterized_searches_still_match(string q, bool matches)
    {
        Assert.Equal(matches, Search(q).Contains("Lightning Bolt"));
    }

    /// <summary>The production provider: the same searches render as one parameterized SQL Server statement
    /// (ToQueryString needs no connection, so this runs without a server).</summary>
    [Fact]
    public void Sql_server_statement_is_parameterized_and_shared()
    {
        var options = new DbContextOptionsBuilder<OmniCardDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True;").Options;
        string Statement(string q)
        {
            using var ctx = new OmniCardDbContext(options);
            var sql = CollectionQueryBuilder.BuildFilteredQuery(ctx, q, CardGame.Mtg, null, null).ToQueryString();
            return string.Join('\n', sql.Split('\n').Where(l => !l.StartsWith("DECLARE", StringComparison.Ordinal)));
        }

        var bolt = Statement("name:zzqbolt set:zzqm10");
        Assert.DoesNotContain("zzqbolt", bolt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("zzqm10", bolt, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(bolt, Statement("name:shock set:dom"));
    }

    [Fact]
    public void QueryValue_also_evaluates_in_memory()
    {
        var five = System.Linq.Expressions.Expression.Lambda<Func<int>>(QueryValue.Of(5)).Compile();
        Assert.Equal(5, five());
        var nullable = System.Linq.Expressions.Expression.Lambda<Func<int?>>(QueryValue.Of(7, typeof(int?))).Compile();
        Assert.Equal(7, nullable());
    }
}
