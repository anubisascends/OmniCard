using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardMatching.Search;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Services.Ebay;

namespace OmniCard.Tests.Services.Collection;

/// <summary>
/// <c>site:</c> on owned-collection search: a copy's site is its location's, and a copy with no location is
/// in the default site. The SQL builder and the in-memory matcher (over a populated
/// <see cref="Shared.Collection.CollectionCard.SiteName"/>) must agree.
/// </summary>
public class CollectionSiteSearchTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly IDbContextFactory<OmniCardDbContext> _factory;

    public CollectionSiteSearchTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_connection).Options;
        _factory = new TestDbContextFactory(options);
        using var ctx = _factory.CreateDbContext();
        ctx.Database.EnsureCreated();
        ctx.Sites.Single(s => s.Id == Site.DefaultSiteId).Name = "Home";
        ctx.SaveChanges();

        var shop = new Site { Name = "Card Shop" };
        var shed = new Site { Name = "Shed" };
        ctx.Sites.AddRange(shop, shed);
        ctx.SaveChanges();
        var homeBox = Box(ctx, "Home box", Site.DefaultSiteId);
        var shopBox = Box(ctx, "Shop box", shop.Id);
        var shedBox = Box(ctx, "Shed box", shed.Id);

        Seed(ctx, "home", homeBox);
        Seed(ctx, "loose", null); // no location → default site
        Seed(ctx, "shop", shopBox);
        Seed(ctx, "shed", shedBox);
    }

    public void Dispose() => _connection.Dispose();

    private static int Box(OmniCardDbContext ctx, string name, int siteId)
    {
        var box = new StorageContainer { Name = name, ContainerType = ContainerType.Box, SiteId = siteId };
        ctx.StorageContainers.Add(box);
        ctx.SaveChanges();
        return box.Id;
    }

    private static void Seed(OmniCardDbContext ctx, string id, int? locationId)
    {
        var product = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Single, GameCardId = id, Name = "Card " + id,
            SetCode = "dom", CollectorNumber = "1",
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        ctx.Lots.Add(new InventoryLot { ProductId = product.Id, Quantity = 1, LocationId = locationId });
        ctx.SaveChanges();
    }

    private static string Ids(IEnumerable<string> ids) => string.Join(",", ids.Order());

    [Theory]
    [InlineData("site:shop", "shop")]
    [InlineData("site:\"card shop\"", "shop")]
    [InlineData("site=\"Card Shop\"", "shop")]
    [InlineData("site=shop", "")]
    [InlineData("site:home", "home,loose")]
    [InlineData("site:h", "home,loose,shed,shop")]
    [InlineData("-site:home", "shed,shop")]
    [InlineData("site!=Shed", "home,loose,shop")]
    [InlineData("site:shop or site:shed", "shed,shop")]
    [InlineData("site:nowhere", "")]
    public void Sql_And_InMemory_Agree(string q, string expected)
    {
        using var ctx = _factory.CreateDbContext();
        var sql = CollectionQueryBuilder.BuildFilteredQuery(ctx, q, CardGame.Mtg, null, null)
            .Select(c => c.GameCardId).ToList();
        Assert.Equal(expected, Ids(sql));

        var all = CollectionQueryBuilder.BuildFilteredQuery(ctx, "", CardGame.Mtg, null, null).ToList();
        CollectionQueryBuilder.PopulateSiteNames(ctx, all);
        var filter = ScryfallQueryParser.ParseFilter(q)!;
        var inMemory = all.Where(c => CollectionCardMatcher.Matches(c, filter)).Select(c => c.GameCardId);
        Assert.Equal(expected, Ids(inMemory));
    }

    [Fact]
    public void PopulateSiteNames_Puts_Unlocated_Copies_In_The_Default_Site()
    {
        using var ctx = _factory.CreateDbContext();
        var all = CollectionQueryBuilder.BuildFilteredQuery(ctx, "", CardGame.Mtg, null, null).ToList();
        CollectionQueryBuilder.PopulateSiteNames(ctx, all);
        Assert.Equal("Home", all.Single(c => c.GameCardId == "loose").SiteName);
        Assert.Equal("Card Shop", all.Single(c => c.GameCardId == "shop").SiteName);
    }

    [Fact]
    public void Site_Search_Combines_With_The_Site_Scope()
    {
        using var ctx = _factory.CreateDbContext();
        var ids = CollectionQueryBuilder.BuildFilteredQuery(ctx, "site:h", CardGame.Mtg, null, null,
                siteIds: [Site.DefaultSiteId])
            .Select(c => c.GameCardId).ToList();
        Assert.Equal("home,loose", Ids(ids));
    }
}
