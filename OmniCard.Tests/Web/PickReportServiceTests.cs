using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Pick reports: made from stock aging lots, found again by code (typed or scanned), checked off by moving
/// the copies, confirming where they went or skipping them.</summary>
public class PickReportServiceTests : IDisposable
{
    private static readonly DateTime Today = new(2026, 12, 18, 15, 0, 0, DateTimeKind.Utc);
    private static readonly SiteAccess All = SiteAccess.Unrestricted;
    private static readonly InventoryActor Me = new(7, "andrew");

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly PickReportService _service;

    public PickReportServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        var factory = new Factory(_opts);
        _service = new PickReportService(factory, new SellableStockService(factory), new Clock(Today));
    }

    public void Dispose() => _conn.Dispose();

    // ── Codes ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void NewCode_IsPkAndSixUnambiguousCharacters()
    {
        for (var i = 0; i < 50; i++)
            Assert.Matches("^PK-[2-9A-HJ-NP-Z]{6}$", PickReportService.NewCode());
    }

    [Theory]
    [InlineData("PK-7KQ2MX", "PK-7KQ2MX")]
    [InlineData("  pk-7kq2mx\r\n", "PK-7KQ2MX")]
    [InlineData("pk 7kq 2mx", "PK-7KQ2MX")]
    [InlineData("7KQ2MX", "PK-7KQ2MX")]
    [InlineData("PK7KQ2MX", "PK-7KQ2MX")]
    [InlineData("", null)]
    [InlineData(" - ", null)]
    public void NormalizeCode_IgnoresCaseSpacesDashesAndTheMissingPrefix(string input, string? expected) =>
        Assert.Equal(expected, PickReportService.NormalizeCode(input));

    // ── Making one ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Create_SnapshotsUnlistedCopies_InShelfOrder_AndIsFoundByItsCode()
    {
        var b = Location("Box B");
        var a = Location("Box A");
        var old = Lot(Card("Lightning Bolt"), a, 5, acquired: Today.AddDays(-400));
        var newer = Lot(Card("Counterspell"), b, 2, acquired: Today.AddDays(-40));
        List(old, 2);

        var report = _service.Create(new CreatePickReportRequest([newer, old]), All, Me);

        Assert.Matches("^PK-", report.Code);
        Assert.Equal("Open", report.Status);
        Assert.Equal("andrew", report.CreatedByName);
        // Box A before Box B, whatever order they were picked in.
        Assert.Equal(["Lightning Bolt", "Counterspell"], report.Lines.Select(l => l.ProductName));
        var bolt = report.Lines[0];
        Assert.Equal((3, 400, "Box A", "atSource"), (bolt.Quantity, bolt.DaysAging, bolt.SourceLocationName, bolt.State));
        Assert.Equal("Pending", bolt.Outcome);
        Assert.False(bolt.IsVerified);

        // Typed in lower case without the dash, or scanned with a trailing Enter.
        Assert.Equal(report.Id, _service.Find(report.Code.ToLowerInvariant().Replace("-", " "), All).Id);
        Assert.Equal(report.Id, _service.Find(report.Code[3..] + "\r", All).Id);
        Assert.Equal(404, Assert.Throws<PickReportException>(() => _service.Find("PK-ZZZZZZ", All)).StatusCode);
        Assert.Single(_service.List(All, null, openOnly: true));
    }

    [Fact]
    public void Create_RefusesALotWhoseCopiesAreAllListed_OrThatIsGone()
    {
        var box = Location("Box");
        var listed = Lot(Card("Bolt"), box, 1);
        List(listed, 1);

        Assert.Equal(409, Assert.Throws<PickReportException>(() => _service.Create(new CreatePickReportRequest([listed]), All, Me)).StatusCode);
        Assert.Equal(404, Assert.Throws<PickReportException>(() => _service.Create(new CreatePickReportRequest([9999]), All, Me)).StatusCode);
        Assert.Equal(400, Assert.Throws<PickReportException>(() => _service.Create(new CreatePickReportRequest([]), All, Me)).StatusCode);
    }

    // ── Moving ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Move_TakesTheWholeLot_WritesAMoveMovement_AndCompletesTheReport()
    {
        var from = Location("Old shelf");
        var to = Location("New shelf");
        var first = Lot(Card("Bolt"), from, 3);
        var second = Lot(Card("Shock"), from, 1);
        var report = _service.Create(new CreatePickReportRequest([first, second]), All, Me);
        var boltLine = report.Lines.Single(l => l.LotId == first);

        var after = _service.Verify(report.Id, new VerifyPickLinesRequest([boltLine.Id], "move", to), All, Me, PickMoveRights.All);

        Assert.Equal("PartiallyVerified", after.Status);
        var line = after.Lines.Single(l => l.Id == boltLine.Id);
        Assert.Equal(("Moved", "New shelf", 3, "moved", "New shelf"),
            (line.Outcome, line.DestinationLocationName, line.MovedQuantity, line.State, line.CurrentLocationName));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            Assert.Equal(to, ctx.Lots.Single(l => l.Id == first).LocationId);
            var move = Assert.Single(ctx.Movements.Where(m => m.Type == MovementType.Move));
            Assert.Equal((first, 3), (move.LotId!.Value, move.Quantity));
        }

        var done = _service.Verify(report.Id, new VerifyPickLinesRequest(after.Lines.Select(l => l.Id).ToList(), "move", to), All, Me, PickMoveRights.All);
        Assert.Equal("Completed", done.Status);
        Assert.NotNull(done.CompletedAt);
        Assert.Empty(_service.List(All, null, openOnly: true));
    }

    [Fact]
    public void Move_OfSomeCopies_SplitsThemOff_WithTheLotsTags_AndLeavesListedCopiesBehind()
    {
        var from = Location("Old shelf");
        var to = Location("New shelf");
        var lot = Lot(Card("Bolt"), from, 3);
        List(lot, 1);
        Tag(lot, "signed");
        var report = _service.Create(new CreatePickReportRequest([lot]), All, Me);
        Assert.Equal(2, report.Lines[0].Quantity);

        var after = _service.Verify(report.Id, new VerifyPickLinesRequest([report.Lines[0].Id], "move", to), All, Me, PickMoveRights.All);

        var line = after.Lines[0];
        Assert.Equal(("Moved", 2, "New shelf", 2), (line.Outcome, line.MovedQuantity, line.CurrentLocationName, line.CurrentQuantity));
        using var ctx = new OmniCardDbContext(_opts);
        var original = ctx.Lots.Single(l => l.Id == lot);
        Assert.Equal((1, from), (original.Quantity, original.LocationId!.Value));
        var split = ctx.Lots.Single(l => l.Id != lot);
        Assert.Equal((2, to), (split.Quantity, split.LocationId!.Value));
        Assert.Contains(ctx.LotTags.Where(t => t.LotId == split.Id), t => t.TagId == ctx.Tags.Single().Id);
        Assert.Equal(split.Id, ctx.Movements.Single(m => m.Type == MovementType.Move).LotId);
    }

    [Fact]
    public void Move_IntoALaneBox_PicksTheLane()
    {
        var from = Location("Old shelf");
        var to = Location("Lane box");
        Lanes(to, ("Red", CardGame.Pokemon), ("Blue", CardGame.Mtg));
        var lot = Lot(Card("Bolt"), from, 1);
        var report = _service.Create(new CreatePickReportRequest([lot]), All, Me);

        var after = _service.Verify(report.Id, new VerifyPickLinesRequest([report.Lines[0].Id], "move", to), All, Me, PickMoveRights.All);

        Assert.Equal("Blue", after.Lines[0].DestinationSection);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal("Blue", ctx.Lots.Single(l => l.Id == lot).Section);
    }

    [Fact]
    public void Move_ThatOneLineCantMake_ChangesNothing()
    {
        var from = Location("Old shelf");
        var pokemonOnly = Location("Pokémon binder", CardGame.Pokemon);
        var mtg = Lot(Card("Bolt"), from, 1);
        var pokemon = Lot(Card("Pikachu", CardGame.Pokemon), from, 1);
        var report = _service.Create(new CreatePickReportRequest([mtg, pokemon]), All, Me);

        var ex = Assert.Throws<PickReportException>(() =>
            _service.Verify(report.Id, new VerifyPickLinesRequest(report.Lines.Select(l => l.Id).ToList(), "move", pokemonOnly), All, Me, PickMoveRights.All));

        Assert.Equal(409, ex.StatusCode);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.All(ctx.Lots, l => Assert.Equal(from, l.LocationId));
        Assert.All(ctx.PickReportLines, l => Assert.Equal(PickLineOutcome.Pending, l.Outcome));
    }

    [Fact]
    public void Move_OfSealed_NeedsTheInventoryRight()
    {
        var from = Location("Back room");
        var to = Location("Shelf");
        var box = Lot(Sealed("Play Booster Display"), from, 2);
        var report = _service.Create(new CreatePickReportRequest([box]), All, Me);
        var request = new VerifyPickLinesRequest([report.Lines[0].Id], "move", to);

        Assert.Equal(403, Assert.Throws<PickReportException>(() =>
            _service.Verify(report.Id, request, All, Me, new PickMoveRights(Singles: true, Sealed: false))).StatusCode);

        var after = _service.Verify(report.Id, request, All, Me, new PickMoveRights(Singles: false, Sealed: true));
        Assert.Equal(("Moved", "Completed"), (after.Lines[0].Outcome, after.Status));
    }

    // ── Already moved, gone, skipped ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Confirm_RecordsWhereCopiesMovedOnAnotherScreenAre_AndRefusesOnesStillInPlace()
    {
        var from = Location("Old shelf");
        var elsewhere = Location("Showcase");
        var moved = Lot(Card("Bolt"), from, 1);
        var stayed = Lot(Card("Shock"), from, 1);
        var report = _service.Create(new CreatePickReportRequest([moved, stayed]), All, Me);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Single(l => l.Id == moved).LocationId = elsewhere;
            ctx.SaveChanges();
        }
        var movedLine = report.Lines.Single(l => l.LotId == moved);
        var stayedLine = report.Lines.Single(l => l.LotId == stayed);

        var reopened = _service.Get(report.Id, All);
        Assert.Equal(("moved", "Showcase"), (reopened.Lines.Single(l => l.Id == movedLine.Id).State, reopened.Lines.Single(l => l.Id == movedLine.Id).CurrentLocationName));

        Assert.Equal(409, Assert.Throws<PickReportException>(() =>
            _service.Verify(report.Id, new VerifyPickLinesRequest([stayedLine.Id], "confirm"), All, Me, PickMoveRights.All)).StatusCode);
        var after = _service.Verify(report.Id, new VerifyPickLinesRequest([movedLine.Id], "confirm"), All, Me, PickMoveRights.None);

        var line = after.Lines.Single(l => l.Id == movedLine.Id);
        Assert.Equal(("Confirmed", elsewhere, "Showcase"), (line.Outcome, line.DestinationLocationId!.Value, line.DestinationLocationName));
        using var check = new OmniCardDbContext(_opts);
        Assert.Empty(check.Movements); // nothing moved
    }

    [Fact]
    public void AGoneLot_ShowsAsGone_CantBeMoved_ButCanBeSkipped_AndResetAgain()
    {
        var from = Location("Old shelf");
        var to = Location("New shelf");
        var lot = Lot(Card("Bolt"), from, 1);
        var report = _service.Create(new CreatePickReportRequest([lot]), All, Me);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Remove(ctx.Lots.Single(l => l.Id == lot)); // sold
            ctx.SaveChanges();
        }
        var lineId = report.Lines[0].Id;

        Assert.Equal("gone", _service.Get(report.Id, All).Lines[0].State);
        Assert.Equal(409, Assert.Throws<PickReportException>(() =>
            _service.Verify(report.Id, new VerifyPickLinesRequest([lineId], "move", to), All, Me, PickMoveRights.All)).StatusCode);

        var skipped = _service.Verify(report.Id, new VerifyPickLinesRequest([lineId], "skip"), All, Me, PickMoveRights.None);
        Assert.Equal(("Skipped", "Completed"), (skipped.Lines[0].Outcome, skipped.Status));

        var reset = _service.Reset(report.Id, new ResetPickLinesRequest([lineId]), All);
        Assert.Equal(("Pending", "Open"), (reset.Lines[0].Outcome, reset.Status));
        Assert.Null(reset.CompletedAt);
    }

    [Fact]
    public void Reset_RefusesALineThisReportMoved()
    {
        var lot = Lot(Card("Bolt"), Location("Old shelf"), 1);
        var to = Location("New shelf");
        var report = _service.Create(new CreatePickReportRequest([lot]), All, Me);
        _service.Verify(report.Id, new VerifyPickLinesRequest([report.Lines[0].Id], "move", to), All, Me, PickMoveRights.All);

        Assert.Equal(409, Assert.Throws<PickReportException>(() =>
            _service.Reset(report.Id, new ResetPickLinesRequest([report.Lines[0].Id]), All)).StatusCode);
    }

    // ── Sites ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AReportWithALineFromASiteYouCantRead_IsHidden_AndAReadOnlySiteCantBeCheckedOff()
    {
        var shop = NewSite("Shop");
        var home = Lot(Card("Bolt"), Location("Home box"), 1);
        var shopLot = Lot(Card("Shock"), Location("Shop box", siteId: shop), 1);
        var mixed = _service.Create(new CreatePickReportRequest([home, shopLot]), All, Me);
        var homeOnly = _service.Create(new CreatePickReportRequest([home]), All, Me);

        var noShop = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel>());
        Assert.Equal([homeOnly.Id], _service.List(noShop, null, openOnly: false).Select(r => r.Id));
        Assert.Equal(404, Assert.Throws<PickReportException>(() => _service.Get(mixed.Id, noShop)).StatusCode);
        Assert.Equal(404, Assert.Throws<PickReportException>(() => _service.Find(mixed.Code, noShop)).StatusCode);
        Assert.Equal([mixed.Id], _service.List(All, shop, openOnly: false).Select(r => r.Id));

        var readShop = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [shop] = SiteAccessLevel.Read });
        var shown = _service.Get(mixed.Id, readShop);
        Assert.False(shown.Lines.Single(l => l.LotId == shopLot).CanWrite);
        Assert.Equal(403, Assert.Throws<PickReportException>(() => _service.Verify(mixed.Id,
            new VerifyPickLinesRequest([shown.Lines.Single(l => l.LotId == shopLot).Id], "skip"), readShop, Me, PickMoveRights.All)).StatusCode);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private int NewSite(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var site = new Site { Name = name };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    private int Location(string name, CardGame? game = null, int siteId = Site.DefaultSiteId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box, Game = game, SiteId = siteId };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private void Lanes(int containerId, params (string Name, CardGame Game)[] lanes)
    {
        using var ctx = new OmniCardDbContext(_opts);
        for (var i = 0; i < lanes.Length; i++)
            ctx.StorageLanes.Add(new StorageLane { ContainerId = containerId, Position = i, Name = lanes[i].Name, Game = lanes[i].Game });
        ctx.SaveChanges();
    }

    private int Card(string name, CardGame game = CardGame.Mtg) => Product(name, ProductCategory.Single, game);

    private int Sealed(string name) => Product(name, ProductCategory.Box, CardGame.Mtg);

    private int Product(string name, ProductCategory category, CardGame game)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = game, Category = category, Name = name, SetCode = "TMT", GameCardId = Guid.NewGuid().ToString() };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int Lot(int productId, int locationId, int quantity, DateTime? acquired = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, LocationId = locationId, AcquisitionDate = acquired ?? Today.AddDays(-100) };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private void List(int lotId, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Listings.Add(new Listing { LotId = lotId, Channel = SalesChannel.Manual, Status = ListingStatus.Listed, ListedPrice = 1m, Quantity = quantity });
        ctx.SaveChanges();
    }

    private void Tag(int lotId, string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var tag = new Tag { Name = name };
        ctx.Tags.Add(tag);
        ctx.SaveChanges();
        ctx.LotTags.Add(new LotTag { LotId = lotId, TagId = tag.Id });
        ctx.SaveChanges();
    }

    private sealed class Clock(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
