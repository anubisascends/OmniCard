using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Intake;

namespace OmniCard.Tests.Web.Intake;

/// <summary>Buying at more than one site: each site has its own intake location (the older single one
/// still serves its own site), a buy is recorded at its site, the history is limited by site, and
/// deleting a site moves its buys and intake location.</summary>
public class IntakeSiteTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly Factory _factory;
    private readonly Store _settings = new();
    private readonly IntakeService _intake;
    private readonly SiteService _sites;
    private readonly int _shop, _shed, _homeBox, _shopBox, _shopBox2;

    public IntakeSiteTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        var opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(opts)) ctx.Database.EnsureCreated();
        _factory = new Factory(opts);

        var game = new Mock<ICardGameService>();
        game.SetupGet(g => g.Game).Returns(CardGame.Mtg);
        game.Setup(g => g.GetCurrentPrices(It.IsAny<IEnumerable<string>>(), It.IsAny<bool>()))
            .Returns((IEnumerable<string> ids, bool _) => ids.ToDictionary(id => id, _ => 10m));
        var cardService = new Mock<ICardService>();
        cardService.Setup(c => c.GetGameService(CardGame.Mtg)).Returns(game.Object);

        var buyList = BuyListServices.Create(_factory);
        var commits = new ScanCommitService(cardService.Object, new WebBinderCardService(_factory, new StubDataPath()),
            new Mock<ITagService>().Object, buyList, NullLogger<ScanCommitService>.Instance);
        _intake = new IntakeService(_factory, _settings, cardService.Object, commits, new StoreCreditService(_factory), buyList,
            NullLogger<IntakeService>.Instance);

        var access = new SiteAccessService(_factory);
        _sites = new SiteService(_factory, access, intakeSettings: _settings);
        _shop = _sites.Create("Shop", null).Id;
        _shed = _sites.Create("Shed", null).Id;
        _homeBox = AddLocation("Home intake", Site.DefaultSiteId);
        _shopBox = AddLocation("Shop intake", _shop);
        _shopBox2 = AddLocation("Shop counter", _shop);

        // The older single intake location (at the default site) plus the shop's own.
        _settings.Value.LocationId = _homeBox;
        _settings.Value.SiteLocationIds[_shop] = _shopBox;
    }

    public void Dispose() => _conn.Dispose();

    private int AddLocation(string name, int siteId)
    {
        using var db = _factory.CreateDbContext();
        var box = new StorageContainer { Name = name, ContainerType = ContainerType.Box, SiteId = siteId };
        db.StorageContainers.Add(box);
        db.SaveChanges();
        return box.Id;
    }

    private IntakeAcceptRequest Buy(int? siteId)
    {
        IReadOnlyList<IntakeQuoteLineRequest> lines =
        [
            new() { Item = new ScanCommitItem { Game = "Mtg", GameCardId = "a", Name = "Card a", SetCode = "tst", Quantity = 1 } },
        ];
        var quote = _intake.Quote(new IntakeQuoteRequest { Lines = lines, SiteId = siteId });
        return new IntakeAcceptRequest
        {
            Lines = lines, SiteId = siteId, ExpectedCashPaid = quote.CashPaid, ExpectedTradePaid = quote.TradePaid,
        };
    }

    private int? LotLocation(int intakeId)
    {
        using var db = _factory.CreateDbContext();
        var lotId = db.IntakeLines.Where(l => l.IntakeId == intakeId).Select(l => l.LotId).Single();
        return db.Lots.Where(l => l.Id == lotId).Select(l => l.LocationId).Single();
    }

    [Fact]
    public void Buying_AtASite_UsesItsOwnIntakeLocation_AndRecordsTheSite()
    {
        var atShop = _intake.Accept(Buy(_shop), 1, "clerk");
        var atHome = _intake.Accept(Buy(null), 1, "clerk");

        Assert.Equal(_shopBox, LotLocation(atShop.IntakeId));
        Assert.Equal(_homeBox, LotLocation(atHome.IntakeId));   // the older location still serves its own site
        Assert.Equal(_shop, _intake.Get(atShop.IntakeId)!.Summary.SiteId);
        Assert.Equal("Shop", _intake.Get(atShop.IntakeId)!.Summary.SiteName);
        Assert.Equal(Site.DefaultSiteId, _intake.Get(atHome.IntakeId)!.Summary.SiteId);
    }

    [Fact]
    public void ASiteWithoutAnIntakeLocation_CanQuoteButNotBuy()
    {
        Assert.Null(_intake.LocationFor(_settings.Get(), _shed));
        Assert.Equal(1, _intake.Quote(new IntakeQuoteRequest { Lines = Buy(_shed).Lines, SiteId = _shed }).CardCount);

        var refused = Assert.Throws<IntakeException>(() => _intake.Accept(Buy(_shed), 1, "clerk"));
        Assert.Equal(409, refused.StatusCode);
        using var db = _factory.CreateDbContext();
        Assert.Empty(db.Intakes);
    }

    [Fact]
    public void SavingSettings_ChangesOnlyThatSitesLocation()
    {
        var incoming = _settings.Get();
        incoming.LocationId = _shopBox2;
        Assert.Equal(_shop, _intake.SaveSettings(incoming, _shop));

        Assert.Equal(_shopBox2, _intake.LocationFor(_settings.Get(), _shop));
        Assert.Equal(_homeBox, _intake.LocationFor(_settings.Get(), Site.DefaultSiteId));

        // A location at another site is refused.
        var wrong = _settings.Get();
        wrong.LocationId = _homeBox;
        Assert.Throws<IntakeException>(() => _intake.SaveSettings(wrong, _shop));

        // Clearing the default site's location also retires the older single one.
        var cleared = _settings.Get();
        cleared.LocationId = null;
        _intake.SaveSettings(cleared, Site.DefaultSiteId);
        Assert.Null(_settings.Value.LocationId);
        Assert.Null(_intake.LocationFor(_settings.Get(), Site.DefaultSiteId));
        Assert.Equal(_shopBox2, _intake.LocationFor(_settings.Get(), _shop));
    }

    [Fact]
    public void History_IsLimitedToTheGivenSites()
    {
        var atShop = _intake.Accept(Buy(_shop), 1, "clerk");
        _intake.Accept(Buy(null), 1, "clerk");

        var shopOnly = _intake.List(0, 50, null, null, null, null, [_shop]);
        Assert.Equal(atShop.IntakeId, Assert.Single(shopOnly.Items).Id);
        Assert.Equal(2, _intake.List(0, 50, null, null, null, null).Total);
        Assert.Equal(0, _intake.List(0, 50, null, null, null, null, []).Total);
    }

    [Fact]
    public void DeletingASite_MovesItsBuysAndIntakeLocation()
    {
        var atShop = _intake.Accept(Buy(_shop), 1, "clerk");

        // The shed has no intake location, so it takes the shop's along with the shop's locations.
        _sites.Delete(_shop, _shed);

        Assert.Equal(_shed, _intake.Get(atShop.IntakeId)!.Summary.SiteId);
        Assert.Equal(_shopBox, _intake.LocationFor(_settings.Get(), _shed));
    }

    /// <summary>Intake settings kept in memory (a copy each read, like the file-backed service).</summary>
    private sealed class Store : IIntakeSettingsService
    {
        public IntakeSettings Value { get; private set; } = new() { BulkThreshold = 0 };
        public IntakeSettings Get() => Copy(Value);
        public void Save(IntakeSettings settings) => Value = Copy(settings);

        private static IntakeSettings Copy(IntakeSettings s) => new()
        {
            CashPercent = s.CashPercent, TradePercent = s.TradePercent, BulkThreshold = s.BulkThreshold,
            BulkMode = s.BulkMode, BulkRate = s.BulkRate, RoundingStep = s.RoundingStep, RoundingScope = s.RoundingScope,
            ConditionPercents = new(s.ConditionPercents, StringComparer.OrdinalIgnoreCase),
            LocationId = s.LocationId, SiteLocationIds = new(s.SiteLocationIds), CustomerView = s.CustomerView,
        };
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }

    private sealed class StubDataPath : IDataPathService
    {
        public string DataDirectory => Path.GetTempPath();
        public string ScansDirectory => Path.GetTempPath();
        public string TempScansDirectory => Path.GetTempPath();
        public string SymbolsCacheDirectory => Path.GetTempPath();
        public string LogsDirectory => Path.GetTempPath();
        public string TradesDirectory => Path.GetTempPath();
        public string? PendingDataDirectory => null;
        public bool IsMigrationPending => false;
        public void SetPendingDataDirectory(string path) { }
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}
