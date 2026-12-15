using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using OmniCard.Collection.Pricing;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;

namespace OmniCard.Tests.Services.Collection;

/// <summary>Price history: written only for held items and only when a price moves (one row per item per day), and
/// the movers read from it.</summary>
public class PriceHistoryServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Clock _clock = new(new DateTimeOffset(2026, 12, 14, 18, 0, 0, TimeSpan.Zero));
    private readonly Dictionary<(string Id, bool Foil), decimal> _market = [];
    private readonly Dictionary<(string Id, bool Foil), decimal> _low = [];
    private readonly FakeSealedCatalog _sealed = new();
    private readonly PriceHistoryService _history;
    private static readonly DateOnly Today = new(2026, 12, 14);

    public PriceHistoryServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();

        var game = new Mock<ICardGameService>();
        game.SetupGet(g => g.Game).Returns(CardGame.Mtg);
        game.Setup(g => g.GetCurrentPrices(It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
            .Returns((IEnumerable<string> ids, bool foil) => Lookup(_market, ids, foil));
        game.As<ILowPriceSource>().Setup(g => g.GetLowPrices(It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
            .Returns((IEnumerable<string> ids, bool foil) => Lookup(_low, ids, foil));
        _history = new PriceHistoryService(new Factory(_opts), [game.Object], _sealed, _clock);
    }

    public void Dispose() => _conn.Dispose();

    [Fact]
    public void Record_WritesHeldItemsOnlyWhenTheirPriceMoves_OneRowPerDay()
    {
        var shelf = SeedLocation("Shelf");
        SeedLot(Single("a", foil: false), 2, shelf);
        SeedLot(Single("b", foil: true), 1, shelf);
        SeedLot(Single("c", foil: false), 0, shelf);                // sold out: not held
        SeedLot(Single("d", foil: false), 1, shelf, traded: true);  // traded away: not held
        _market[("a", false)] = 10m;
        _low[("a", false)] = 8m;
        _market[("b", true)] = 20m;
        _market[("c", false)] = 5m;
        _market[("d", false)] = 7m;

        Assert.Equal(2, _history.Record(CardGame.Mtg)); // first sighting of a and b
        Assert.Equal(0, _history.Record(CardGame.Mtg)); // nothing moved

        _market[("a", false)] = 12m;
        Assert.Equal(1, _history.Record(CardGame.Mtg)); // same day: today's row is updated
        var a = new PriceItemKey(PriceItemKind.Single, CardGame.Mtg, "a", false);
        Assert.Equal([new PricePoint(Today, 12m, 8m)], _history.History(a));

        _clock.Advance(TimeSpan.FromDays(1));
        _market[("a", false)] = 15.004m;
        Assert.Equal(1, _history.Record(CardGame.Mtg));
        Assert.Equal([new PricePoint(Today, 12m, 8m), new PricePoint(Today.AddDays(1), 15m, 8m)], _history.History(a));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(3, ctx.PriceSnapshots.Count());
        Assert.DoesNotContain(ctx.PriceSnapshots, p => p.ItemId == "c" || p.ItemId == "d");
        Assert.True(ctx.PriceSnapshots.Single(p => p.ItemId == "b").Foil);
    }

    [Fact]
    public void RecordSealed_FollowsLinkedProductsThroughTheCatalog()
    {
        var shelf = SeedLocation("Sealed Shelf");
        _sealed.Add(541241, CardGame.Mtg, "Bloomburrow - Bundle", market: 180m);
        _sealed.Products[0].LowPrice = 170m;
        var bundle = SeedProduct(new Product { Game = CardGame.Mtg, Category = ProductCategory.Bundle, Name = "Bloomburrow - Bundle", TcgplayerProductId = 541241 });
        SeedLot(bundle, 2, shelf);
        SeedLot(SeedProduct(new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Unlinked box" }), 1, shelf);

        Assert.Equal(1, _history.RecordSealed(CardGame.Mtg));

        var key = _history.KeyOfProduct(bundle);
        Assert.Equal(new PriceItemKey(PriceItemKind.Sealed, CardGame.Mtg, "541241", false), key);
        Assert.Equal([new PricePoint(Today, 180m, 170m)], _history.History(key!));
        Assert.Equal(new PricePoint(Today, 180m, 170m), _history.Current(key!));
    }

    [Fact]
    public void Movers_CompareThePriceBeforeTheWindowWithTheLatest_ForHeldCopiesOfTheSite()
    {
        int shop;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var site = new Site { Name = "Main Street" };
            ctx.Sites.Add(site);
            ctx.SaveChanges();
            shop = site.Id;
        }
        var home = SeedLocation("Binder");
        var store = SeedLocation("Case", shop);
        var up = SeedLot(Single("up", foil: false), 3, home);
        SeedLot(Single("small", foil: false), 1, home);
        SeedLot(Single("down", foil: true), 1, home);
        SeedLot(Single("new", foil: false), 1, home);
        SeedLot(Single("elsewhere", foil: false), 1, store);

        Snap("up", false, -10, 10m);
        Snap("up", false, -3, 12m);  // inside the window: not the baseline
        Snap("up", false, 0, 15m);
        Snap("small", false, -10, 20m);
        Snap("small", false, 0, 19m); // −5%: under the threshold
        Snap("down", true, -8, 40m);
        Snap("down", true, -1, 30m);
        Snap("new", false, 0, 9m);    // nothing from before the window
        Snap("elsewhere", false, -9, 5m);
        Snap("elsewhere", false, 0, 10m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing { LotId = up, Channel = SalesChannel.TcgPlayer, Status = ListingStatus.Listed, ListedPrice = 11m, Quantity = 1 });
            ctx.Listings.Add(new Listing { LotId = up, Channel = SalesChannel.Manual, Status = ListingStatus.Sold, ListedPrice = 9m, Quantity = 1 });
            ctx.SaveChanges();
        }

        var all = _history.Movers(new PriceMoversQuery { Days = 7 });
        Assert.Equal(["elsewhere", "up", "down"], all.Select(m => m.Key.ItemId)); // +100%, +50%, −25%
        var first = all[1];
        Assert.Equal((10m, 15m, 50m), (first.OldPrice, first.NewPrice, first.ChangePercent));
        Assert.Equal(Today.AddDays(-10), first.OldDate);
        Assert.Equal((3, 1, 11m), (first.Copies, first.ListedCopies, first.ListedPrice));
        Assert.Equal(-25m, all[2].ChangePercent);

        Assert.Equal(["up", "down"], _history.Movers(new PriceMoversQuery { Days = 7 }, [Site.DefaultSiteId]).Select(m => m.Key.ItemId));
        Assert.Equal(["down"], _history.Movers(new PriceMoversQuery { Direction = PriceMoveDirection.Down }).Select(m => m.Key.ItemId));
        Assert.Equal(["up", "down"], _history.Movers(new PriceMoversQuery { MinPrice = 12m }).Select(m => m.Key.ItemId));
        // A 2-day window starts after up's last move before today, so its baseline is 12 (−3 days): +25%.
        Assert.Equal(25m, _history.Movers(new PriceMoversQuery { Days = 2 }).Single(m => m.Key.ItemId == "up").ChangePercent);
    }

    // ── Seeding ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Movers_BulkModes_HideStayingBulk_OrShowOnlyCardsThatLeftBulk()
    {
        var bin = SeedLocation("Bulk bin");
        SeedLot(Single("spiked", foil: false), 1, bin);   // $0.10 → $2: left bulk
        SeedLot(Single("doubled", foil: false), 1, bin);  // $0.05 → $0.20: moved, still bulk
        SeedLot(Single("real", foil: false), 1, bin);     // $5 → $8: never bulk
        SeedLot(Single("crept", foil: false), 1, bin);    // $0.24 → $0.26: left bulk by a hair
        Snap("spiked", false, -10, 0.10m);
        Snap("spiked", false, 0, 2m);
        Snap("doubled", false, -10, 0.05m);
        Snap("doubled", false, 0, 0.20m);
        Snap("real", false, -10, 5m);
        Snap("real", false, 0, 8m);
        Snap("crept", false, -10, 0.24m);
        Snap("crept", false, 0, 0.26m);
        var rules = new BulkRules([new BulkPricingRule { Game = CardGame.Mtg, Finish = BulkFinish.NonFoil, Threshold = 0.25m, Price = 5m }]);

        var hidden = _history.Movers(new PriceMoversQuery { Days = 7, MinPrice = 0m, Bulk = PriceMoversBulk.Hide }, null, rules);
        Assert.DoesNotContain(hidden, m => m.Key.ItemId == "doubled");
        Assert.Contains(hidden, m => m.Key.ItemId == "spiked");
        Assert.Contains(hidden, m => m.Key.ItemId == "real");

        // Left bulk ignores the smallest move and lowest price (crossing the threshold is the news).
        var left = _history.Movers(new PriceMoversQuery { Days = 7, Bulk = PriceMoversBulk.Left }, null, rules);
        Assert.Equal(["spiked", "crept"], left.Select(m => m.Key.ItemId));

        // Without rules nothing is bulk: Hide keeps everything that moved, Left finds nothing.
        Assert.Contains(_history.Movers(new PriceMoversQuery { Days = 7, MinPrice = 0m, Bulk = PriceMoversBulk.Hide }), m => m.Key.ItemId == "doubled");
        Assert.Empty(_history.Movers(new PriceMoversQuery { Days = 7, Bulk = PriceMoversBulk.Left }));
    }

    private void Snap(string id, bool foil, int day, decimal market)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.PriceSnapshots.Add(new PriceSnapshot
        {
            Kind = PriceItemKind.Single, Game = CardGame.Mtg, ItemId = id, Foil = foil, Date = Today.AddDays(day), Market = market,
        });
        ctx.SaveChanges();
    }

    private int SeedLocation(string name, int siteId = Site.DefaultSiteId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box, SiteId = siteId };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int Single(string cardId, bool foil) => SeedProduct(new Product
    {
        Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Card " + cardId, GameCardId = cardId, Foil = foil,
    });

    private int SeedProduct(Product product)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int SeedLot(int productId, int quantity, int locationId, bool traded = false)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, Condition = "NM", LocationId = locationId, IsTraded = traded };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private static Dictionary<string, decimal> Lookup(Dictionary<(string Id, bool Foil), decimal> prices, IEnumerable<string> ids, bool foil) =>
        ids.Where(id => prices.ContainsKey((id, foil))).ToDictionary(id => id, id => prices[(id, foil)]);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public void Advance(TimeSpan by) => _now += by;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
