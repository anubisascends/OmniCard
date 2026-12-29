using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Audit.Exporters;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Ebay;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Stock transfers between sites: who may do what when, copies in transit being sellable nowhere but still
/// owned, cost and acquired date carried over, location rules, shortages written off, extras, and calling one back.</summary>
public class StockTransferServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Bought = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly SiteAccess All = SiteAccess.Unrestricted;
    private static readonly InventoryActor Me = new(7, "andrew");

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly SellableStockService _stock;
    private readonly StockTransferService _svc;
    private readonly Mock<IEbayListingService> _ebay = new();
    private readonly int _east;
    private readonly int _shelf;
    private readonly int _eastShelf;

    public StockTransferServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        _stock = new SellableStockService(_factory);
        var listings = new ListingService(_factory, Mock.Of<ISalesSettingsService>());
        _svc = new StockTransferService(_factory, _stock, new ListingEnder(_factory, listings, _ebay.Object, Mock.Of<ICardService>()), clock: new Clock(Now));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var east = new Site { Name = "East" };
            ctx.Sites.Add(east);
            ctx.SaveChanges();
            _east = east.Id;
        }
        _shelf = Location("Shelf");
        _eastShelf = Location("East shelf", siteId: _east);
    }

    public void Dispose() => _conn.Dispose();

    // ── Creating ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Create_NumbersTransfersByYear_AndRefusesTheSameSite()
    {
        var lot = Lot(Product("Booster Box"), _shelf, 3, 80m);

        Assert.Equal("TRF-2026-0001", Draft((lot, 1)).TransferNumber);
        Assert.Equal("TRF-2026-0002", Draft((lot, 1)).TransferNumber);
        var same = Assert.Throws<InventoryActionException>(() => _svc.Create(new(_east, _east), All, Me));
        Assert.Equal(400, same.StatusCode);
        Assert.Contains("same site", same.Message);
    }

    [Fact]
    public void Create_WithOneSite_SaysToAddAnother()
    {
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Remove(ctx.StorageContainers.Single(c => c.Id == _eastShelf));
            ctx.Sites.Remove(ctx.Sites.Single(s => s.Id == _east));
            ctx.SaveChanges();
        }
        var ex = Assert.Throws<InventoryActionException>(() => _svc.Create(new(Site.DefaultSiteId, 99), All, Me));
        Assert.Equal("Configure at least two Sites in Settings to create Inter-Site Stock Transfers.", ex.Message);
    }

    [Fact]
    public void Items_MustBeAtTheSendingSite_OnceEach_AndNoMoreThanThereAre()
    {
        var lot = Lot(Product("Box"), _shelf, 2, 80m);
        var elsewhere = Lot(Product("Deck"), _eastShelf, 2, 10m);

        Assert.Equal(409, Code(() => Draft((elsewhere, 1))));
        Assert.Equal(409, Code(() => Draft((lot, 3))));
        Assert.Equal(400, Code(() => Draft((lot, 1), (lot, 1))));
        Assert.Equal(400, Code(() => Draft((lot, 0))));
    }

    [Fact]
    public void Update_ReplacesTheItems_AndAStaleRevisionIsRefused()
    {
        var a = Lot(Product("Box"), _shelf, 2, 80m);
        var b = Lot(Product("Deck"), _shelf, 5, 10m);
        var draft = Draft((a, 1));

        var changed = _svc.Update(draft.Id, new(draft.Revision, "Van", "T1", "Careful", [new(b, 4), new(a, 2)]), All);

        Assert.Equal([("Deck", 4), ("Box", 2)], changed.Items.Select(i => (i.ProductName, i.QuantityRequested)));
        Assert.Equal(("Van", "T1", "Careful"), (changed.CarrierOrCourier, changed.TrackingNumber, changed.Notes));
        Assert.Equal(409, Code(() => _svc.Update(draft.Id, new(draft.Revision, null, null, null, []), All)));
    }

    // ── Who may do what ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ARequest_IsSentByTheReceivingSite_AndDispatchedByTheSendingOne()
    {
        // North is the one site with the stock; East's clerk can read it but not change it.
        var north = NewSite("North");
        var shelf = Location("North shelf", siteId: north);
        var lot = Lot(Product("Box"), shelf, 4, 80m);
        var eastClerk = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [_east] = SiteAccessLevel.Write, [north] = SiteAccessLevel.Read });
        var northClerk = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [north] = SiteAccessLevel.Write });

        Assert.Equal(403, Code(() => _svc.Create(new(north, _east, Items: [new(lot, 1)]), eastClerk, Me)));
        var request = _svc.Create(new(north, _east, IsRequest: true, Items: [new(lot, 2)]), eastClerk, Me);
        Assert.Equal((true, false), (request.CanEdit, request.CanDispatch));
        Assert.Equal(409, await CodeAsync(() => _svc.DispatchAsync(request.Id, new(request.Revision), northClerk, Me)));

        var sent = _svc.Submit(request.Id, request.Revision, eastClerk);
        Assert.Equal(("Requested", false), (sent.Status, sent.CanDispatch));
        Assert.Equal(403, await CodeAsync(() => _svc.DispatchAsync(sent.Id, new(sent.Revision), eastClerk, Me)));
        // The sending site can't see East, but still sees and fills the request.
        var seen = _svc.Get(sent.Id, northClerk);
        Assert.Equal(("East", true), (seen.ToSiteName, seen.CanDispatch));

        var onItsWay = await _svc.DispatchAsync(sent.Id, new(sent.Revision, [new(seen.Items[0].Id, 1)]), northClerk, Me);
        Assert.Equal(("InTransit", 2, 1), (onItsWay.Status, onItsWay.Items[0].QuantityRequested, onItsWay.Items[0].QuantityDispatched));
        Assert.Equal(403, Code(() => Receive(onItsWay, true, access: northClerk)));
        Assert.Equal("Received", Receive(onItsWay, true, access: eastClerk).Status);

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal([(NotificationKinds.TransferRequested, north), (NotificationKinds.TransferDispatched, _east)],
            ctx.Notifications.OrderBy(n => n.Id).AsEnumerable().Select(n => (n.Kind, n.SiteId!.Value)));
    }

    [Fact]
    public void ATransfer_IsHidden_FromSomeoneWhoCanReadNeitherSite()
    {
        var north = NewSite("North");
        var lot = Lot(Product("Box"), _eastShelf, 1, 80m);
        var transfer = _svc.Create(new(_east, north, Items: [new(lot, 1)]), All, Me);
        var other = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel>());

        Assert.Equal(404, Code(() => _svc.Get(transfer.Id, other)));
        Assert.Empty(_svc.List("outgoing", other.ReadableSiteIds));
    }

    [Fact]
    public async Task Lists_SplitByDirectionAndStatus()
    {
        var lot = Lot(Product("Box"), _shelf, 9, 80m);
        var draft = Draft((lot, 1));
        var transit = await Dispatched((lot, 2));
        var done = Receive(await Dispatched((lot, 3)), true);

        int[] Ids(string view, int? site) => _svc.List(view, All.ScopeTo(site)).Select(t => t.Id).Order().ToArray();
        Assert.Equal([draft.Id, transit.Id], Ids("incoming", _east));
        Assert.Empty(Ids("incoming", Site.DefaultSiteId));
        Assert.Equal([draft.Id, transit.Id], Ids("outgoing", Site.DefaultSiteId));
        Assert.Equal([transit.Id], Ids("transit", _east));
        Assert.Equal([done.Id], Ids("history", _east));
        Assert.Equal((1, 0), (_svc.IncomingCount([_east]), _svc.IncomingCount([Site.DefaultSiteId])));
        Assert.Equal(2, Assert.Single(_svc.InTransit([_east])).Quantity);
    }

    // ── In transit ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Dispatch_TakesTheCopiesOut_SoNeitherSiteCanSellThem_ButTheyAreStillOwned()
    {
        var product = Product("Booster Box", market: 100m);
        var lot = Lot(product, _shelf, 5, 80m);

        await Dispatched((lot, 3));

        Assert.Equal(2, _stock.Available(lot));
        Assert.Equal(2, _stock.Search(new SellableStockQuery("Booster", null, null, ListedOnly: false)).Sum(s => s.Available));
        Assert.Empty(_stock.Search(new SellableStockQuery("Booster", null, [_east], ListedOnly: false)));

        var inventory = new InventoryService(_factory);
        Assert.Equal((5, 400m, 500m, 3), Totals(inventory.GetValuation()));
        Assert.Equal((5, 400m, 500m, 3), Totals(inventory.GetValuation(siteIds: [Site.DefaultSiteId, _east])));
        Assert.Equal((2, 160m, 200m, 0), Totals(inventory.GetValuation(siteIds: [Site.DefaultSiteId]))); // belongs to neither site alone
        Assert.Equal((0, 0m, 0m, 0), Totals(inventory.GetValuation(siteIds: [_east])));

        var holdings = new AnalyticsService(_factory, []).GetHoldings();
        Assert.Equal((5, 400m, 500m), (holdings.TotalUnits, holdings.TotalCost, holdings.TotalMarket));
        Assert.Equal(3, holdings.BySite.Single(l => l.Key == AnalyticsService.InTransitName).Units);
        Assert.Equal(2, holdings.ByLocation.Single(l => l.Key == "Shelf").Units);
        // Moving stock isn't selling it.
        Assert.Equal(0, new AnalyticsService(_factory, []).GetRealized().TotalSold);
    }

    [Fact]
    public async Task Dispatch_RefusesCopiesOnAnOrder_AndChangesNothing()
    {
        var product = Product("Box");
        var free = Lot(Product("Deck"), _shelf, 1, 5m);
        var lot = Lot(product, _shelf, 2, 80m);
        Order(lot, product, 1);
        var draft = Draft((free, 1), (lot, 2));

        var ex = await Assert.ThrowsAsync<InventoryActionException>(() => _svc.DispatchAsync(draft.Id, new(draft.Revision), All, Me));

        Assert.Equal(409, ex.StatusCode);
        Assert.Contains("1 on orders or holds", ex.Message);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(1, ctx.Lots.Single(l => l.Id == free).Quantity);
        Assert.Equal(StockTransferStatus.Draft, ctx.StockTransfers.Single().Status);
    }

    [Fact]
    public async Task Dispatch_OfListedCopies_AsksFirst_ThenEndsTheListing()
    {
        var lot = Lot(Product("Box"), _shelf, 2, 80m);
        List(lot, SalesChannel.Manual, 1);

        // One copy isn't listed, so it can just go.
        await Dispatched((lot, 1));
        var draft = Draft((lot, 1));
        await Assert.ThrowsAsync<TransferListedException>(() => _svc.DispatchAsync(draft.Id, new(draft.Revision), All, Me));
        Assert.Equal(1, _stock.Available(lot));

        var sent = await _svc.DispatchAsync(draft.Id, new(draft.Revision, EndListings: true), All, Me);
        Assert.Equal("InTransit", sent.Status);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.False(ctx.Lots.Any(l => l.Id == lot));
        Assert.False(ctx.Listings.Any(l => l.Status == ListingStatus.Listed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dispatch_OfACopyOnEbay_GoesOnlyWhenEbayEndedTheListing(bool ebayEnds)
    {
        var lot = Lot(Product("Lightning Bolt", ProductCategory.Single), _shelf, 1, 1m);
        List(lot, SalesChannel.Ebay, 1);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.EbayListings.Add(new EbayListing { LotId = lot, EbayItemId = "123", Status = EbayListingStatus.Active, ListedPrice = 2m });
            ctx.SaveChanges();
        }
        _ebay.Setup(e => e.EndListingAsync(It.IsAny<EbayListing>())).ReturnsAsync(ebayEnds);
        var draft = Draft((lot, 1));

        if (ebayEnds) Assert.Equal("InTransit", (await _svc.DispatchAsync(draft.Id, new(draft.Revision, EndListings: true), All, Me)).Status);
        else
        {
            Assert.Equal(409, await CodeAsync(() => _svc.DispatchAsync(draft.Id, new(draft.Revision, EndListings: true), All, Me)));
            using var ctx = new OmniCardDbContext(_opts);
            Assert.True(ctx.Listings.Any(l => l.LotId == lot && l.Status == ListingStatus.Listed)); // still for sale here too
        }
    }

    [Fact]
    public async Task ALotWhoseEbayListingAlsoSellsOtherCopies_CantBeEmptied()
    {
        var product = Product("Lightning Bolt", ProductCategory.Single);
        var backing = Lot(product, _shelf, 1, 1m, "NM");
        var other = Lot(product, _shelf, 1, 1m, "NM");
        List(backing, SalesChannel.Ebay, 1);
        List(other, SalesChannel.Ebay, 1);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.EbayListings.Add(new EbayListing { LotId = backing, EbayItemId = "123", Status = EbayListingStatus.Active, ListedPrice = 2m });
            ctx.SaveChanges();
        }
        var draft = Draft((backing, 1));

        var ex = await Assert.ThrowsAsync<InventoryActionException>(() => _svc.DispatchAsync(draft.Id, new(draft.Revision, EndListings: true), All, Me));
        Assert.Contains("shares its eBay listing", ex.Message);
        _ebay.VerifyNoOtherCalls();
    }

    // ── Receiving ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Receive_MakesTheSameCopies_AtTheirCostAndAcquiredDate()
    {
        var product = Product("Lightning Bolt", ProductCategory.Single);
        var lot = Lot(product, _shelf, 3, 1.2345m, "LP", tag: "Signed");
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var row = ctx.Lots.Single(l => l.Id == lot);
            (row.Language, row.Note, row.ScanImagePath) = ("ja", "creased", "scans/a.jpg");
            ctx.SaveChanges();
        }

        var done = Receive(await Dispatched((lot, 3)), true);

        Assert.Equal(("Received", "andrew", Now), (done.Status, done.ReceivedByName, done.ReceivedAt));
        using var check = new OmniCardDbContext(_opts);
        var arrived = check.Lots.Single();
        Assert.Equal(done.Items[0].DestinationLotId, arrived.Id);
        Assert.Equal((product, _eastShelf, 3, 1.2345m, Bought), (arrived.ProductId, arrived.LocationId!.Value, arrived.Quantity, arrived.UnitCost!.Value, arrived.AcquisitionDate));
        Assert.Equal(("LP", "ja", "creased", "scans/a.jpg"), (arrived.Condition, arrived.Language, arrived.Note, arrived.ScanImagePath));
        Assert.Equal(arrived.Id, check.LotTags.Single().LotId);
        Assert.All(check.Movements, m => Assert.Equal(MovementType.Move, m.Type)); // neither a purchase nor a sale
        Assert.Empty(check.InventoryWriteOffs);
        var moved = check.LocationMovements.Include(m => m.Items).Single();
        Assert.Equal(("Shelf", "East shelf", LocationMoveSource.SiteTransfer, 3), (moved.FromLocationName, moved.ToLocationName, moved.SourceAction, moved.Items.Single().Quantity));
        Assert.Equal([AuditKinds.StockTransfer, AuditKinds.StockTransfer], check.AuditEvents.Select(a => a.Kind));
    }

    [Fact]
    public async Task ASlab_ArrivesAsTheSameSlab()
    {
        var lot = Lot(Product("Charizard", ProductCategory.Single), _shelf, 1, 500m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Single(l => l.Id == lot).Slab = new SlabInfo { GradingCompany = GradingCompany.Psa, Grade = "10", GradeValue = 10, CertNumber = "12345678" };
            ctx.SaveChanges();
        }
        var sent = await Dispatched((lot, 1));

        Assert.Equal([sent.Items[0].Id], _svc.FindItems(sent.Id, "12345678", All));
        Assert.Equal(400, Code(() => Receive(sent, true, (0, 2, "FoundExtra", "two?"))));
        Receive(sent, true);

        using var check = new OmniCardDbContext(_opts);
        var arrived = check.Lots.Single();
        Assert.Equal((GradingCompany.Psa, "10", "12345678", 1), (arrived.GradingCompany!.Value, arrived.Grade, arrived.CertNumber, arrived.Quantity));
    }

    [Fact]
    public async Task ProgressCanBeSaved_BeforeCompleting()
    {
        var sent = await Dispatched((Lot(Product("Box"), _shelf, 5, 80m), 5));

        var saved = Receive(sent, false, (0, 2, null, null));

        Assert.Equal(("InTransit", 2), (saved.Status, saved.Items[0].QuantityReceived));
        using (var ctx = new OmniCardDbContext(_opts)) Assert.False(ctx.Lots.Any());
        Assert.Equal("Received", Receive(saved, true).Status);
        Assert.Equal(409, Code(() => Receive(sent, true))); // the first screen is out of date
    }

    [Fact]
    public async Task Receiving_NeedsALocationAtTheReceivingSite_ThatTakesTheItem()
    {
        int cardsOnly;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var type = new LocationTypeDefinition { Name = "Cards only", Kind = ContainerType.Box };
            ctx.LocationTypeDefinitions.Add(type);
            ctx.SaveChanges();
            ctx.LocationTypeDepartmentRules.Add(new LocationTypeDepartmentRule { LocationTypeId = type.Id, Department = LocationDepartment.SealedTcg });
            var c = new StorageContainer { Name = "Card box", ContainerType = ContainerType.Box, SiteId = _east, LocationTypeId = type.Id };
            ctx.StorageContainers.Add(c);
            ctx.SaveChanges();
            cardsOnly = c.Id;
        }
        var sent = await Dispatched((Lot(Product("Box"), _shelf, 1, 80m), 1));
        StockTransferDto At(int? location) => _svc.Receive(sent.Id, new(sent.Revision, [new(sent.Items[0].Id, 1, location)], true), All, Me);

        Assert.Equal(400, Code(() => At(null)));
        Assert.Equal(400, Code(() => At(_shelf)));
        Assert.Throws<LocationDepartmentException>(() => At(cardsOnly));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            Assert.False(ctx.Lots.Any());
            Assert.Equal(StockTransferStatus.InTransit, ctx.StockTransfers.Single().Status);
        }
        Assert.Equal("Received", At(_eastShelf).Status);
    }

    [Theory]
    [InlineData("ShortShipped", WriteOffReason.Lost)]
    [InlineData("DamagedInTransit", WriteOffReason.Damaged)]
    public async Task AShortage_NeedsAReasonAndNote_AndIsWrittenOffAtCost(string reason, WriteOffReason expected)
    {
        var lot = Lot(Product("Box", market: 100m), _shelf, 5, 80m);
        var sent = await Dispatched((lot, 5));

        Assert.Equal(400, Code(() => Receive(sent, true, (0, 3, null, "Two are missing"))));
        Assert.Equal(400, Code(() => Receive(sent, true, (0, 3, reason, null))));
        Assert.Equal(400, Code(() => Receive(sent, true, (0, 3, "FoundExtra", "Not extra at all"))));
        var done = Receive(sent, true, (0, 3, reason, "Two are missing"));

        Assert.Equal(("ReceivedWithDiscrepancy", reason), (done.Status, done.Items[0].DiscrepancyReason));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            Assert.Equal(3, ctx.Lots.Single().Quantity);
            var loss = ctx.InventoryWriteOffs.Single();
            Assert.Equal((expected, 2, 80m, 100m, Site.DefaultSiteId), (loss.Reason, loss.Quantity, loss.UnitCost!.Value, loss.UnitMarket!.Value, loss.SiteId));
            Assert.Equal(done.Items[0].WriteOffId, loss.Id);
            Assert.Contains(done.TransferNumber, loss.Note);
            var note = ctx.Notifications.OrderBy(n => n.Id).Last();
            Assert.Equal((NotificationKinds.TransferDiscrepancy, true, Permissions.TransfersCancel), (note.Kind, note.IsWarning, note.Permission));
        }
        // The rest of the books: 3 copies left, 2 lost at cost.
        Assert.Equal((3, 240m, 300m, 0), Totals(new InventoryService(_factory).GetValuation()));
        Assert.Equal(160m, new AnalyticsService(_factory, []).GetRealized().TotalShrinkage);

        // Found after all: voiding the write-off puts them back where they were sent from.
        new InventoryWriteOffService(_factory, _stock, new Clock(Now)).Void(done.Items[0].WriteOffId!.Value, "Found them", All, Me);
        using var after = new OmniCardDbContext(_opts);
        var back = after.Lots.Single(l => l.LocationId == _shelf);
        Assert.Equal((2, 80m, Bought), (back.Quantity, back.UnitCost!.Value, back.AcquisitionDate));
    }

    [Fact]
    public async Task NothingArrived_IsAllWrittenOff_WithoutALocation()
    {
        var sent = await Dispatched((Lot(Product("Box"), _shelf, 2, 80m), 2));

        var done = _svc.Receive(sent.Id, new(sent.Revision, [new(sent.Items[0].Id, 0, Reason: "ShortShipped", Notes: "Parcel lost")], true), All, Me);

        Assert.Equal("ReceivedWithDiscrepancy", done.Status);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.False(ctx.Lots.Any());
        Assert.Equal(2, ctx.InventoryWriteOffs.Single().Quantity);
    }

    [Fact]
    public async Task ExtraCopies_ComeOffTheSendingLot_AndOnlyTheRestIsNewStock()
    {
        var lot = Lot(Product("Box"), _shelf, 5, 80m);
        var sent = await Dispatched((lot, 4)); // one is left on the shelf

        var done = Receive(sent, true, (0, 6, null, "Two extra in the parcel"));

        Assert.Equal(("ReceivedWithDiscrepancy", "FoundExtra"), (done.Status, done.Items[0].DiscrepancyReason));
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal((_eastShelf, 6), ctx.Lots.AsEnumerable().Select(l => (l.LocationId!.Value, l.Quantity)).Single());
        Assert.Equal(1, ctx.Movements.Single(m => m.Type == MovementType.Adjust).Quantity);
        Assert.Empty(ctx.InventoryWriteOffs);
    }

    [Fact]
    public async Task Scans_FindItems_ByBarcodeSkuAndCardLabel()
    {
        var box = Product("Box", upc: "0012345678905", sku: "BX-1");
        var boxLot = Lot(box, _shelf, 1, 80m);
        var card = Lot(Product("Lightning Bolt", ProductCategory.Single), _shelf, 1, 1m);
        var sent = await Dispatched((boxLot, 1), (card, 1));

        Assert.Equal([sent.Items[0].Id], _svc.FindItems(sent.Id, "12345678905", All));
        Assert.Equal([sent.Items[0].Id], _svc.FindItems(sent.Id, "bx-1", All));
        Assert.Equal([sent.Items[1].Id], _svc.FindItems(sent.Id, $"https://shop.example/card/{card}", All));
        Assert.Empty(_svc.FindItems(sent.Id, "999999999993", All));

        var more = Lot(box, _shelf, 2, 80m);
        Assert.Equal((more, 2), Assert.Single(_svc.FindStock(Site.DefaultSiteId, null, "BX-1", All)) is var s ? (s.LotId, s.Available) : default);
    }

    // ── Cancelling ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cancel_BeforeDispatch_MovesNothing_AndInTransitNeedsTheRight()
    {
        var lot = Lot(Product("Box"), _shelf, 5, 80m);
        var draft = Draft((lot, 2));
        Assert.Equal("Cancelled", _svc.Cancel(draft.Id, new(draft.Revision), All, Me, mayRecall: false).Status);
        Assert.Equal(5, _stock.Available(lot));

        var sent = await Dispatched((lot, 2));
        Assert.Equal(403, Code(() => _svc.Cancel(sent.Id, new(sent.Revision), All, Me, mayRecall: false)));
        var back = _svc.Cancel(sent.Id, new(sent.Revision, "Wrong box"), All, Me, mayRecall: true);
        Assert.Equal(("Cancelled", "Wrong box", 0), (back.Status, back.CancelReason, back.Unplaced));
        Assert.Equal(5, _stock.Available(lot));
        Assert.Equal(409, Code(() => _svc.Cancel(sent.Id, new(back.Revision), All, Me, mayRecall: true)));
        Assert.Equal(409, Code(() => Receive(back, true)));
    }

    [Fact]
    public async Task Cancel_MakesAnEmptiedLotAgain_WhereItWas()
    {
        var binder = Location("Binder", ContainerType.Binder);
        var lot = Lot(Product("Lightning Bolt", ProductCategory.Single), binder, 1, 1.5m, "NM", tag: "Trade");
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var row = ctx.Lots.Single(l => l.Id == lot);
            (row.Page, row.Slot, row.ScanImagePath) = (2, 3, "scans/a.jpg");
            ctx.SaveChanges();
        }
        var sent = await Dispatched((lot, 1));

        _svc.Cancel(sent.Id, new(sent.Revision), All, Me, mayRecall: true);

        using var check = new OmniCardDbContext(_opts);
        var back = check.Lots.Single();
        Assert.Equal((binder, 2, 3, "NM", 1.5m, Bought, "scans/a.jpg"),
            (back.LocationId!.Value, back.Page!.Value, back.Slot!.Value, back.Condition, back.UnitCost!.Value, back.AcquisitionDate, back.ScanImagePath));
        Assert.Equal(back.Id, check.LotTags.Single().LotId);
    }

    [Fact]
    public async Task Cancel_KeepsACostApart_AndSaysWhenTheLocationIsGone()
    {
        var product = Product("Box");
        var lot = Lot(product, _shelf, 5, 80m);
        var sent = await Dispatched((lot, 2));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Single(l => l.Id == lot).UnitCost = 90m; // corrected meanwhile
            ctx.SaveChanges();
        }
        _svc.Cancel(sent.Id, new(sent.Revision), All, Me, mayRecall: true);
        using (var ctx = new OmniCardDbContext(_opts))
            Assert.Equal([(2, 80m), (3, 90m)], ctx.Lots.AsEnumerable().Select(l => (l.Quantity, l.UnitCost!.Value)).Order());

        var gone = Location("Gone");
        var other = Lot(product, gone, 1, 70m);
        var second = await Dispatched((other, 1));
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Remove(ctx.StorageContainers.Single(c => c.Id == gone));
            ctx.SaveChanges();
        }
        Assert.Equal(1, _svc.Cancel(second.Id, new(second.Revision), All, Me, mayRecall: true).Unplaced);
    }

    // ── Around it ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ASiteWithOpenTransfers_CantBeDeleted_AndFinishedOnesMoveWithIt()
    {
        var sites = new SiteService(_factory, new SiteAccessService(_factory));
        var sent = await Dispatched((Lot(Product("Box"), _shelf, 1, 80m), 1));
        var ex = Assert.Throws<InvalidOperationException>(() => sites.Delete(_east, null));
        Assert.Contains(sent.TransferNumber, ex.Message);

        Receive(sent, true);
        Assert.True(sites.Delete(_east, null));
        Assert.Equal(Site.DefaultSiteId, _svc.Get(sent.Id, All).ToSiteId);
    }

    [Fact]
    public async Task Papers_AreWritten()
    {
        var sent = await Dispatched((Lot(Product("Box", sku: "BX-1"), _shelf, 3, 80m), 3));
        var done = Receive(sent, true, (0, 2, "DamagedInTransit", "Crushed corner"));
        var (transfer, from, to) = _svc.ForPdf(done.Id, All);
        Assert.Equal("East", to);
        var pdf = new StockTransferPdfExporter();
        foreach (var export in new Action<string>[] { p => pdf.ExportPackingSlip(transfer, from, to, p), p => pdf.ExportDiscrepancies(transfer, from, to, p) })
        {
            var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
            try
            {
                export(path);
                Assert.True(new FileInfo(path).Length > 1000);
            }
            finally { File.Delete(path); }
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private StockTransferDto Draft(params (int Lot, int Quantity)[] items) =>
        _svc.Create(new(Site.DefaultSiteId, _east, Items: items.Select(i => new StockTransferItemRequest(i.Lot, i.Quantity)).ToList()), All, Me);

    private async Task<StockTransferDto> Dispatched(params (int Lot, int Quantity)[] items)
    {
        var draft = Draft(items);
        return await _svc.DispatchAsync(draft.Id, new(draft.Revision), All, Me);
    }

    /// <summary>Receives onto the East shelf: everything as sent, but for the items given (by index).</summary>
    private StockTransferDto Receive(StockTransferDto t, bool complete, params (int Index, int Quantity, string? Reason, string? Notes)[] changes) =>
        Receive(t, complete, All, changes);

    private StockTransferDto Receive(StockTransferDto t, bool complete, SiteAccess access, params (int Index, int Quantity, string? Reason, string? Notes)[] changes)
    {
        var lines = t.Items.Select((i, n) => changes.Where(c => c.Index == n)
            .Select(c => new StockTransferReceiveLine(i.Id, c.Quantity, _eastShelf, null, c.Reason, c.Notes))
            .FirstOrDefault() ?? new StockTransferReceiveLine(i.Id, i.QuantityDispatched, _eastShelf)).ToList();
        return _svc.Receive(t.Id, new(t.Revision, lines, complete), access, Me);
    }

    private static (int, decimal, decimal, int) Totals(InventoryValuation v) => (v.TotalUnits, v.TotalCost, v.TotalMarket, v.InTransitUnits);

    private static int Code(Action action) => Assert.Throws<InventoryActionException>(action).StatusCode;
    private static async Task<int> CodeAsync(Func<Task> action) => (await Assert.ThrowsAsync<InventoryActionException>(action)).StatusCode;

    private int NewSite(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var site = new Site { Name = name };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    private int Location(string name, ContainerType type = ContainerType.Box, int siteId = Site.DefaultSiteId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = type, SiteId = siteId, TotalPages = 10, SlotsPerPage = 9 };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int Product(string name, ProductCategory category = ProductCategory.Box, decimal? market = null, string? upc = null, string? sku = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = CardGame.Mtg, Category = category, Name = name, SetCode = "TMT", LastMarketPrice = market, Upc = upc, Sku = sku };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int Lot(int productId, int locationId, int quantity, decimal? cost, string? condition = null, string? tag = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, LocationId = locationId, UnitCost = cost, Condition = condition, AcquisitionDate = Bought };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        if (tag is not null)
        {
            var row = new Tag { Name = tag };
            ctx.Tags.Add(row);
            ctx.SaveChanges();
            ctx.LotTags.Add(new LotTag { LotId = lot.Id, TagId = row.Id });
            ctx.SaveChanges();
        }
        return lot.Id;
    }

    private void List(int lotId, SalesChannel channel, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Listings.Add(new Listing { LotId = lotId, Channel = channel, Status = ListingStatus.Listed, ListedPrice = 2m, Quantity = quantity });
        ctx.SaveChanges();
    }

    private void Order(int lotId, int productId, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = "Buyer" };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Manual, Status = OrderStatus.Created, OrderDate = Now };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, LotId = lotId, ProductId = productId, NameSnapshot = "x", Quantity = quantity, UnitSalePrice = 2m });
        ctx.SaveChanges();
    }

    private sealed class Clock(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
