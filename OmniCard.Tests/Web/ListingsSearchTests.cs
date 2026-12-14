using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>
/// The Sales ▸ Listings grid (POST /api/listings/search): active listings searched with the collection
/// syntax plus channel:/status:, priced at market, sorted/grouped/paged over the whole set, with totals.
/// </summary>
public class ListingsSearchTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly ConfigurableGameService _mtg = new();
    private readonly ListingsController _controller;

    public ListingsSearchTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Database.EnsureCreated();
            ctx.Sites.Add(new Site { Id = 2, Name = "Shop" });
            ctx.StorageContainers.AddRange(
                new StorageContainer { Id = 1, Name = "Home box" },
                new StorageContainer { Id = 2, Name = "Shop box", SiteId = 2 });
            ctx.SaveChanges();
        }

        // Market prices by catalog id (non-foil).
        var prices = new Dictionary<string, decimal> { ["bolt"] = 2m, ["lotus"] = 10_000m, ["ape"] = 0.5m };
        _mtg.OnGetCurrentPrices = (ids, _) => ids.Where(prices.ContainsKey).ToDictionary(id => id, id => prices[id]);

        var factory = new Factory(_opts);
        var dataPath = new Mock<IDataPathService>();
        dataPath.SetupGet(d => d.DataDirectory).Returns(Path.GetTempPath());
        var imageCache = new CardImageCacheService(dataPath.Object, new StubHttpClientFactory(),
            NullLogger<CardImageCacheService>.Instance);
        // No signed-in user: only the default site is readable.
        var siteAccess = new RequestSiteAccess(new HttpContextAccessor(), new SiteAccessService(factory), factory);
        _controller = new ListingsController(
            new ListingService(factory, Mock.Of<ISalesSettingsService>()), factory, Mock.Of<IPickListPdfExporter>(),
            Mock.Of<IEbayListingService>(), Mock.Of<IEbayAuthService>(), new WebCardService([_mtg]),
            Options.Create(new EbaySettings { Environment = "sandbox" }), [_mtg], imageCache, siteAccess);
    }

    public void Dispose() => _conn.Dispose();

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }

    private int List(string name, string cardId, decimal price, SalesChannel channel = SalesChannel.Manual,
        ListingStatus status = ListingStatus.Listed, int quantity = 1, string set = "LEA", int location = 1)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Single, Name = name, SetName = $"Set {set}",
            SetCode = set, CollectorNumber = "1", GameCardId = cardId,
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = product.Id, Quantity = quantity, LocationId = location, Condition = "NM" };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        ctx.Listings.Add(new Listing
        {
            LotId = lot.Id, Channel = channel, Status = status, ListedPrice = price, Quantity = quantity,
            ListedAt = DateTime.UtcNow,
        });
        ctx.SaveChanges();
        return lot.Id;
    }

    private ListingSearchResultDto Search(string? q = null, string? sort = null, string? dir = null,
        List<string>? groupBy = null, int take = 100) =>
        _controller.Search(new ListingSearchRequest { Q = q, Sort = sort, Dir = dir, GroupBy = groupBy ?? [], Take = take }).Value!;

    private static List<string> Names(ListingSearchResultDto r) =>
        r.Items.Where(i => i.Listing is not null).Select(i => i.Listing!.Name).ToList();

    [Fact]
    public void SealedListings_AreRows_WithTheirMarketPrice_AndNoCondition()
    {
        List("Lightning Bolt", "bolt", 3m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var box = new Product
            {
                Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Duskmourn Play Booster Box",
                SetCode = "DSK", SetName = "Duskmourn", LastMarketPrice = 120m,
            };
            ctx.Products.Add(box);
            ctx.SaveChanges();
            var lot = new InventoryLot { ProductId = box.Id, Quantity = 3, LocationId = 1 };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            ctx.Listings.Add(new Listing
            {
                LotId = lot.Id, Channel = SalesChannel.TcgPlayer, Status = ListingStatus.Listed, ListedPrice = 130m,
                Quantity = 3, ListedAt = DateTime.UtcNow,
            });
            ctx.SaveChanges();
        }

        var row = Search("duskmourn").Items.Single().Listing!;
        Assert.Equal("Box", row.Category);
        Assert.Equal(120m, row.MarketPrice);
        Assert.Equal("", row.Condition);
        Assert.Equal("Home box", row.ContainerName);
        Assert.Equal("Single", Search("bolt").Items.Single().Listing!.Category);
        Assert.Equal(2, Search().Listings);
        Assert.Empty(Search("channel:manual duskmourn").Items);
    }

    [Fact]
    public void Rows_CarryMarketPrice_AndTotalsCoverEveryMatch()
    {
        List("Lightning Bolt", "bolt", 3m, quantity: 2);
        List("Black Lotus", "lotus", 9_000m);

        var result = Search(take: 1);

        Assert.Equal(2, result.Total);
        Assert.Single(result.Items); // paged…
        Assert.Equal(2, result.Listings); // …but the totals cover every match
        Assert.Equal(3, result.Copies);
        Assert.Equal(9_006m, result.ListedValue);
        Assert.Equal(10_004m, result.MarketValue);
        var lotus = Search().Items.Single(i => i.Listing!.Name == "Black Lotus").Listing!;
        Assert.Equal(10_000m, lotus.MarketPrice);
        Assert.Equal(9_000m, lotus.ListedPrice);
    }

    [Fact]
    public void SoldAndCancelledListings_AreLeftOut()
    {
        List("Lightning Bolt", "bolt", 3m);
        List("Black Lotus", "lotus", 1m, status: ListingStatus.Sold);
        List("Grizzled Ape", "ape", 1m, status: ListingStatus.Cancelled);

        Assert.Equal(["Lightning Bolt"], Names(Search()));
    }

    [Fact]
    public void Search_UsesCollectionSyntax_AndListingTokens()
    {
        List("Lightning Bolt", "bolt", 3m, SalesChannel.Ebay, set: "M10");
        List("Black Lotus", "lotus", 1m, SalesChannel.TcgPlayer, ListingStatus.Picked);
        List("Grizzled Ape", "ape", 1m, SalesChannel.Ebay, ListingStatus.Picked);

        Assert.Equal(["Lightning Bolt"], Names(Search("set:m10")));
        Assert.Equal(["Grizzled Ape", "Lightning Bolt"], Names(Search("channel:ebay")));
        Assert.Equal(["Grizzled Ape"], Names(Search("channel:EBAY status:picked")));
        // Two values of one field match either; a negated one excludes.
        Assert.Equal(["Black Lotus", "Grizzled Ape", "Lightning Bolt"], Names(Search("channel:tcgplayer channel:ebay")));
        Assert.Equal(["Black Lotus"], Names(Search("-channel:ebay")));
        Assert.Equal(["Black Lotus", "Grizzled Ape"], Names(Search("status:picked")));
        Assert.Equal(["Lightning Bolt"], Names(Search("-status:picked")));
        Assert.Empty(Names(Search("channel:nowhere")));
    }

    [Fact]
    public void SortByDifference_PutsCardsWithoutAMarketPriceLast()
    {
        List("Lightning Bolt", "bolt", 3m);        // +1.00
        List("Black Lotus", "lotus", 9_000m);      // −1000
        List("Unpriced", "none", 5m);              // no market price
        List("Grizzled Ape", "ape", 0.25m);        // −0.25

        Assert.Equal(["Black Lotus", "Grizzled Ape", "Lightning Bolt", "Unpriced"], Names(Search(sort: "difference")));
        Assert.Equal(["Lightning Bolt", "Grizzled Ape", "Black Lotus", "Unpriced"],
            Names(Search(sort: "difference", dir: "desc")));
        Assert.Equal(["Black Lotus", "Lightning Bolt", "Grizzled Ape", "Unpriced"],
            Names(Search(sort: "marketPrice", dir: "desc")));
    }

    [Fact]
    public void GroupByChannel_HeadersCarryMarketValueOfTheirCopies()
    {
        List("Lightning Bolt", "bolt", 3m, SalesChannel.Ebay, quantity: 3);
        List("Grizzled Ape", "ape", 1m, SalesChannel.Ebay);
        List("Black Lotus", "lotus", 9_000m, SalesChannel.Manual);

        var result = Search(groupBy: ["channel"]);

        var shape = result.Items.Select(i => i.Group is { } g ? $">{g.Key}" : i.Listing!.Name).ToList();
        // Channel groups follow the app's channel order (Manual, TCGplayer, eBay), as the filter lists them.
        Assert.Equal([">Manual", "Black Lotus", ">Ebay", "Grizzled Ape", "Lightning Bolt"], shape);
        var ebay = result.Items[2].Group!;
        Assert.Equal("channel", ebay.Field);
        Assert.Equal(4, ebay.Quantity);
        Assert.Equal(6.5m, ebay.Value);
        Assert.Equal(5, result.Total);
    }

    [Fact]
    public void ListingsOfCopiesInSitesTheUserCannotRead_AreLeftOut()
    {
        List("Lightning Bolt", "bolt", 3m, location: 1);
        List("Black Lotus", "lotus", 1m, location: 2);

        var result = Search();
        var rows = result.Items.Select(i => i.Listing!).ToDictionary(l => l.Name);

        Assert.Equal("Home box", rows["Lightning Bolt"].ContainerName);
        Assert.False(rows.ContainsKey("Black Lotus"));
        Assert.Equal(1, result.Listings);
    }

    [Fact]
    public void ListedLotIds_AreTheMatchedListingsNotYetPicked()
    {
        var bolt = List("Lightning Bolt", "bolt", 3m);
        List("Black Lotus", "lotus", 1m, status: ListingStatus.Picked);
        List("Grizzled Ape", "ape", 1m, set: "M10");

        Assert.Equal([bolt], Search("set:lea").ListedLotIds);
    }

    // --- ListingGrid / saved views ------------------------------------------------------------------

    [Fact]
    public void ParseQuery_SplitsListingTokensFromTheCardSearch()
    {
        var (card, filter) = ListingGrid.ParseQuery("bolt channel:tcgplayer -status:\"picked\" set:lea");

        Assert.Equal("bolt set:lea", card);
        Assert.Equal(["TcgPlayer"], filter.Channels);
        Assert.Equal(["Picked"], filter.NotStatuses);
        Assert.Empty(filter.Statuses);
    }

    [Fact]
    public void SavedViewSanitize_KeepsTheListingsChannelGroup()
    {
        var state = SavedViewService.Sanitize(new SavedViewStateDto { GroupColumns = ["Channel", "setCode", "bogus"] });

        Assert.Equal(["channel", "setCode"], state.GroupColumns);
    }
}
