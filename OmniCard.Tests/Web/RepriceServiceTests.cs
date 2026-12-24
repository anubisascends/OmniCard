using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Shared.Slabs;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services.Pricing;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Pricing rules and reprice: which rule prices a copy, the preview (locked prices, auctions, unchanged),
/// applying it (eBay first, TCGplayer by hand, stale prices refused, the run log), sealed shelf prices, the automatic
/// reprice and the counter's shelf price.</summary>
public class RepriceServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-reprice-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<(string Id, bool Foil), decimal> _market = [];
    private readonly Dictionary<(string Id, bool Foil), decimal> _low = [];
    private readonly FakeSealedCatalog _sealed = new();
    private readonly FakeEbayListingService _ebay = new();
    private readonly PricingRuleService _rules;
    private readonly PricingSettingsService _settings;
    private readonly RepriceService _reprice;
    private readonly Factory _factory;
    private readonly int _shelf;

    public RepriceServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);

        var game = new Mock<ICardGameService>();
        game.SetupGet(g => g.Game).Returns(CardGame.Mtg);
        game.Setup(g => g.GetCurrentPrices(It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
            .Returns((IEnumerable<string> ids, bool foil) => Lookup(_market, ids, foil));
        game.As<ILowPriceSource>().Setup(g => g.GetLowPrices(It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
            .Returns((IEnumerable<string> ids, bool foil) => Lookup(_low, ids, foil));

        var counter = new CounterSettingsService(new DataPath(_dir));
        _rules = new PricingRuleService(_factory, [game.Object], counter, _sealed);
        _settings = new PricingSettingsService(new DataPath(_dir));
        _reprice = new RepriceService(_factory, _rules, _settings, NullLogger<RepriceService>.Instance, _ebay);
        _shelf = SeedLocation("Shelf");
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Rules_AreChecked_AndPricingFieldsAreAllowed()
    {
        Rule("Catch-all", "");
        Rule("Tagged in the case over $5", "tag:premium loc:case price>5");
        var ex = Assert.Throws<PricingRuleValidationException>(() => Rule("Wanted", "is:buylist"));
        Assert.Contains(ex.Errors, e => e.Contains("is:buylist"));
        Assert.Throws<PricingRuleValidationException>(() => Rule("Typo", "colr:red"));
        Assert.Throws<PricingRuleValidationException>(() => Rule("Bad limits", "", floor: 10m, ceiling: 5m));
    }

    [Fact]
    public void Preview_UsesTheFirstMatchingRule_AndLeavesLockedPricesAndAuctionsOut()
    {
        Rule("Premium", "tag:premium", percent: 120m);
        Rule("Everything", "");
        _market[("ring", false)] = 10m;
        _market[("rift", false)] = 20m;
        _market[("bolt", false)] = 1m;
        _market[("orb", false)] = 50m;

        var cheap = Listing(Lot(Single("ring"), 1), SalesChannel.Manual, 8m);                       // 8 → 10
        var premium = Listing(Lot(Single("rift"), 1, tag: "premium"), SalesChannel.Manual, 20m);    // 20 → 24
        var locked = Listing(Lot(Single("ring"), 1), SalesChannel.TcgPlayer, 9m, locked: true);     // left out
        var same = Listing(Lot(Single("bolt"), 4), SalesChannel.Manual, 1m);                        // unchanged
        var auction = Listing(Lot(Single("orb"), 1), SalesChannel.Ebay, 30m);
        EbayListing(LotOf(auction), EbayListingType.Auction);

        var preview = _reprice.Preview(new RepriceScope(null, null));
        Assert.Equal([cheap, premium], preview.Changes.Select(c => c.Id).Order());
        var p = preview.Changes.Single(c => c.Id == premium);
        Assert.Equal((20m, 24m, "Premium"), (p.OldPrice, p.NewPrice, p.RuleName));
        Assert.Equal(0.2m, p.ChangePercent);
        Assert.Equal((1, 1, 1), (preview.Unchanged, preview.Locked, preview.Auctions));

        var withLocked = _reprice.Preview(new RepriceScope(null, null, IncludeLocked: true));
        var l = withLocked.Changes.Single(c => c.Id == locked);
        Assert.True(l.Locked);
        Assert.True(l.Manual); // TCGplayer: typed in by hand
        Assert.DoesNotContain(withLocked.Changes, c => c.Id == same);
    }

    [Fact]
    public async Task Apply_SetsPrices_PushesEbay_ListsTcgplayerForHand_AndRefusesStalePrices()
    {
        Rule("Everything", "", basis: PriceBase.Low);
        _market[("ring", false)] = 10m;
        _low[("ring", false)] = 9m;
        var manual = Listing(Lot(Single("ring"), 1), SalesChannel.Manual, 8m, locked: true);
        var ebay = Listing(Lot(Single("ring"), 1), SalesChannel.Ebay, 8m);
        EbayListing(LotOf(ebay), EbayListingType.FixedPrice);
        var tcg = Listing(Lot(Single("ring"), 1), SalesChannel.TcgPlayer, 8m);
        var stale = Listing(Lot(Single("ring"), 1), SalesChannel.Manual, 8m);

        var run = await _reprice.ApplyAsync(
        [
            new RepriceApplyItem("listing", manual, 8m, 9m),
            new RepriceApplyItem("listing", ebay, 8m, 9m),
            new RepriceApplyItem("listing", tcg, 8m, 9m),
            new RepriceApplyItem("listing", stale, 7.5m, 9m),
        ], userId: null, canWrite: _ => true);

        Assert.Equal((3, 1, 1), (run.Changed, run.ManualUpdates, run.Failed));
        Assert.Equal([(LotOf(ebay), 9m)], _ebay.PriceUpdates);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var listings = ctx.Listings.ToDictionary(x => x.Id);
            Assert.Equal(9m, listings[manual].ListedPrice);
            Assert.False(listings[manual].PriceLocked); // a rule price unlocks it
            Assert.Equal(9m, listings[tcg].ListedPrice);
            Assert.Equal(8m, listings[stale].ListedPrice);
        }

        var logged = _reprice.Run(run.Id)!;
        Assert.Equal("manual", logged.Lines.Single(x => x.Id == tcg).Outcome);
        Assert.Equal("failed", logged.Lines.Single(x => x.Id == stale).Outcome);
        Assert.Single(_reprice.Runs());
    }

    [Fact]
    public async Task Apply_LeavesTheListingAlone_WhenEbayRefuses_OrTheSiteIsReadOnly()
    {
        Rule("Everything", "");
        _market[("ring", false)] = 10m;
        var ebay = Listing(Lot(Single("ring"), 1), SalesChannel.Ebay, 8m);
        EbayListing(LotOf(ebay), EbayListingType.FixedPrice);
        _ebay.PriceError = "eBay refused the price (400).";

        var run = await _reprice.ApplyAsync([new RepriceApplyItem("listing", ebay, 8m, 10m)], null, _ => true);
        Assert.Equal("eBay refused the price (400).", _reprice.Run(run.Id)!.Lines.Single().Error);

        _ebay.PriceError = null;
        var readOnly = await _reprice.ApplyAsync([new RepriceApplyItem("listing", ebay, 8m, 10m)], null, _ => false);
        Assert.Equal(1, readOnly.Failed);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(8m, ctx.Listings.Single(x => x.Id == ebay).ListedPrice);
        Assert.Empty(_ebay.PriceUpdates);
    }

    [Fact]
    public async Task SiteRules_PriceOnlyThatSitesCopies()
    {
        var shop = SeedSite("Main Street");
        var shopCase = SeedLocation("Case", shop);
        Rule("Shop markup", "", percent: 150m, siteId: shop);
        Rule("Everything", "");
        _market[("ring", false)] = 10m;
        var home = Listing(Lot(Single("ring"), 1), SalesChannel.Manual, 1m);
        var store = Listing(Lot(Single("ring"), 1, location: shopCase), SalesChannel.Manual, 1m);

        var preview = _reprice.Preview(new RepriceScope(null, null));
        Assert.Equal(10m, preview.Changes.Single(c => c.Id == home).NewPrice);
        Assert.Equal(15m, preview.Changes.Single(c => c.Id == store).NewPrice);
        // Scoped to the shop, only its copy.
        Assert.Equal([store], _reprice.Preview(new RepriceScope(null, [shop])).Changes.Select(c => c.Id));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task SealedShelfPrices_FollowSealedRules_AndLockedOnesWait()
    {
        Rule("Boxes", "t:box", applies: PricingTarget.Sealed, percent: 90m, rounding: PriceRounding.Cents99);
        var box = SeedProduct(new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Play Booster Box", LastMarketPrice = 150m });
        var handPriced = SeedProduct(new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Collector Box", LastMarketPrice = 300m,
            SellPrice = 320m, SellPriceLocked = true,
        });
        var notHeld = SeedProduct(new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Sold out box", LastMarketPrice = 100m });
        Lot(box, 2);
        Lot(handPriced, 1);
        Lot(notHeld, 0);

        var preview = _reprice.Preview(new RepriceScope(null, null, Listings: false, Products: true));
        var change = Assert.Single(preview.Changes);
        Assert.Equal(("product", box, 150m, 135.99m, 2), (change.Kind, change.Id, change.OldPrice, change.NewPrice, change.Quantity));
        Assert.Equal(1, preview.Locked);

        await _reprice.ApplyAsync([new RepriceApplyItem("product", box, 150m, 135.99m)], 1, _ => true);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(135.99m, ctx.Products.Single(p => p.Id == box).SellPrice);
    }

    [Fact]
    public async Task AutomaticReprice_TicksSitesOnly_HoldsEachMove_AndSkipsTcgplayerAndLockedPrices()
    {
        Rule("Everything", "");
        _market[("ring", false)] = 20m;
        var manual = Listing(Lot(Single("ring"), 1), SalesChannel.Manual, 10m);
        var tcg = Listing(Lot(Single("ring"), 1), SalesChannel.TcgPlayer, 10m);
        var locked = Listing(Lot(Single("ring"), 1), SalesChannel.Manual, 10m, locked: true);

        Assert.Null(await _reprice.RunAutomaticAsync()); // off until a site is ticked

        _settings.Save(new PricingSettings { AutoRepriceSiteIds = [Site.DefaultSiteId], MaxChangePercent = 20m });
        var run = await _reprice.RunAutomaticAsync();
        Assert.NotNull(run);
        Assert.True(run.Automatic);
        using var ctx = new OmniCardDbContext(_opts);
        var listings = ctx.Listings.ToDictionary(x => x.Id);
        Assert.Equal(12m, listings[manual].ListedPrice); // +20 % this run, the rest next time
        Assert.Equal(10m, listings[tcg].ListedPrice);
        Assert.Equal(10m, listings[locked].ListedPrice);
        Assert.Equal("Everything", _reprice.Run(run.Id)!.Lines.Single().RuleName);
    }

    [Fact]
    public void Counter_PricesUnlistedSinglesByTheRules_BeforeMarketTimesCondition()
    {
        var stock = new SellableStockService(_factory, cards: null, kiosk: null, pricing: _rules);
        _market[("ring", false)] = 10m;
        var ruled = Lot(Single("ring"), 1, condition: "LP", tag: "premium");
        var plain = Lot(Single("ring"), 1, condition: "LP");
        Func<string?, decimal> counter = c => c == "LP" ? 90m : 100m;

        // No rules yet: nothing priced by rules (the caller then falls back to market × condition).
        Assert.Empty(_rules.ShelfPrices([ruled, plain]));

        Rule("Premium", "tag:premium", percent: 200m, rounding: PriceRounding.Cents99);
        // 10 × 200 % × LP 90 % (the counter's table) = 18 → 18.99
        Assert.Equal(18.99m, stock.Find(ruled, counter)!.Price);
        Assert.False(_rules.ShelfPrices([plain]).ContainsKey(plain));
    }

    [Fact]
    public void Slabs_AreNeverPricedFromTheRawCardsMarket()
    {
        Rule("Everything", "", percent: 100m);
        _market[("ring", false)] = 10m;
        var slab = _opts.Slab(Lot(Single("ring"), 1));
        var raw = Lot(Single("ring"), 1);
        Listing(slab, SalesChannel.Manual, 400m);

        Assert.Equal([raw], _rules.ShelfPrices([slab, raw]).Keys);
        var stock = new SellableStockService(_factory, cards: null, kiosk: null, pricing: _rules);
        Assert.NotEqual(10m, stock.Find(slab, _ => 100m)?.Price);
        Assert.DoesNotContain(_reprice.Preview(new RepriceScope(null, null)).Changes, c => c.OldPrice == 400m);
    }

    // ── Seeding ──────────────────────────────────────────────────────────────────────────────────────

    private PricingRuleDto Rule(string name, string query, decimal percent = 100m, PriceBase basis = PriceBase.Market,
        PricingTarget applies = PricingTarget.Singles, PriceRounding rounding = PriceRounding.None, int? siteId = null,
        decimal? floor = null, decimal? ceiling = null) =>
        _rules.Create(new PricingRuleInput("Mtg", siteId, name, query, applies.ToString(), basis.ToString(), percent,
            floor, ceiling, rounding.ToString(), null, null, Enabled: true));

    private int SeedSite(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var site = new Site { Name = name };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    private int SeedLocation(string name, int siteId = Site.DefaultSiteId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box, SiteId = siteId };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int Single(string cardId, bool foil = false) => SeedProduct(new Product
    {
        Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Card " + cardId, GameCardId = cardId, Foil = foil,
        SetCode = "tst", CollectorNumber = "1",
    });

    private int SeedProduct(Product product)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int Lot(int productId, int quantity, string condition = "NM", int? location = null, string? tag = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, Condition = condition, LocationId = location ?? _shelf };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        if (tag is not null)
        {
            var t = ctx.Tags.FirstOrDefault(x => x.Name == tag) ?? new Tag { Name = tag };
            if (t.Id == 0) ctx.Tags.Add(t);
            ctx.SaveChanges();
            ctx.LotTags.Add(new LotTag { LotId = lot.Id, TagId = t.Id });
            ctx.SaveChanges();
        }
        return lot.Id;
    }

    private int Listing(int lotId, SalesChannel channel, decimal price, bool locked = false)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var listing = new Listing
        {
            LotId = lotId, Channel = channel, Status = ListingStatus.Listed, ListedPrice = price, PriceLocked = locked,
            Quantity = ctx.Lots.Single(l => l.Id == lotId).Quantity,
        };
        ctx.Listings.Add(listing);
        ctx.SaveChanges();
        return listing.Id;
    }

    private int LotOf(int listingId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Listings.Single(l => l.Id == listingId).LotId;
    }

    private void EbayListing(int lotId, EbayListingType type)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.EbayListings.Add(new EbayListing { LotId = lotId, EbayItemId = "123", Status = EbayListingStatus.Active, ListingType = type });
        ctx.SaveChanges();
    }

    private static Dictionary<string, decimal> Lookup(Dictionary<(string Id, bool Foil), decimal> prices, IEnumerable<string> ids, bool foil) =>
        ids.Where(id => prices.ContainsKey((id, foil))).ToDictionary(id => id, id => prices[(id, foil)]);

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }

    private sealed class DataPath(string dir) : IDataPathService
    {
        public string DataDirectory => dir;
        public string ScansDirectory => dir;
        public string TempScansDirectory => dir;
        public string SymbolsCacheDirectory => dir;
        public string LogsDirectory => dir;
        public string TradesDirectory => dir;
        public string? PendingDataDirectory => null;
        public bool IsMigrationPending => false;
        public void SetPendingDataDirectory(string path) { }
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}
