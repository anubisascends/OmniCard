using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Views;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>Merging locations into one box with lanes: each source lane becomes the lane the request names, cards
/// and deck origins follow, every reference to a deleted location points at the kept one, and nothing changes
/// when the request can't be carried out.</summary>
public sealed class LocationMergeServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly LocationMergeService _merge;
    private readonly StorageContainerService _containers;
    private int? _forSale;
    private readonly KioskSettings _kiosk = new();
    private readonly IntakeSettings _intake = new();
    private readonly FakeBuyListSettings _buyList = new();
    private readonly ScanFolderSettings _folders = new();

    public LocationMergeServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Database.EnsureCreated();
            ctx.StorageContainers.Add(new StorageContainer { Name = "Bulk", ContainerType = ContainerType.Bulk, IsSystem = true });
            ctx.SaveChanges();
        }
        _factory = new Factory(_opts);
        _containers = new StorageContainerService(_factory);

        var sales = new Mock<ISalesSettingsService>();
        sales.SetupGet(s => s.ForSaleLocationId).Returns(() => _forSale);
        sales.Setup(s => s.SetForSaleLocationId(It.IsAny<int?>())).Callback<int?>(id => _forSale = id);
        sales.Setup(s => s.RepointForSaleLocation(It.IsAny<int>(), It.IsAny<int>()))
            .Returns<int, int>((from, to) =>
            {
                if (_forSale != from) return false;
                _forSale = to;
                return true;
            });
        var kiosk = new Mock<IKioskSettingsService>();
        kiosk.Setup(k => k.Get()).Returns(() => _kiosk);
        var intake = new Mock<IIntakeSettingsService>();
        intake.Setup(i => i.Get()).Returns(() => _intake);
        var folders = new Mock<IScanFolderSettingsService>();
        folders.Setup(f => f.Get()).Returns(() => _folders);
        folders.Setup(f => f.Save(It.IsAny<ScanFolderSettings>())).Returns([]);

        _merge = new LocationMergeService(_factory, sales.Object, kiosk.Object, intake.Object, _buyList, folders.Object,
            NullLogger<LocationMergeService>.Instance);
    }

    public void Dispose() => _conn.Dispose();

    private int Box(string name, CardGame? game = null, ContainerType type = ContainerType.Box, string? sets = null)
    {
        var id = _containers.Create(name, type, game: game).Id;
        if (sets is not null) _containers.SetCardFilter(id, game, sets.Split(','));
        return id;
    }

    private int Lot(string name, int? locationId, CardGame game = CardGame.Mtg, string? section = null,
        ProductCategory category = ProductCategory.Single, int? originLocationId = null, string? originSection = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = game, Category = category, Name = name, SetCode = "SET", CollectorNumber = "1", GameCardId = name };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot
        {
            ProductId = product.Id, LocationId = locationId, Quantity = 1, Condition = "NM", Section = section,
            OriginLocationId = originLocationId, OriginSection = originSection,
        };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private InventoryLot Get(int lotId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Lots.AsNoTracking().First(l => l.Id == lotId);
    }

    private static MergeLocationsRequest Request(int keep, params (int Location, int Lane, string Name)[] lanes) => new()
    {
        KeepId = keep,
        LocationIds = lanes.Select(l => l.Location).Prepend(keep).Distinct().ToList(),
        Lanes = lanes.Select(l => new MergeLaneSourceDto { LocationId = l.Location, LaneId = l.Lane, LaneName = l.Name }).ToList(),
    };

    private List<StorageLane> LanesOf(int id)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.StorageLanes.AsNoTracking().Where(l => l.ContainerId == id).OrderBy(l => l.Position).ToList();
    }

    private bool Exists(int id)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.StorageContainers.Any(c => c.Id == id);
    }

    [Fact]
    public void MergingFourBoxes_MakesFourLanes_InTheChosenOrder_AndDeletesTheOthers()
    {
        var a = Box("Row A");
        var b = Box("Row B");
        var c = Box("Row C");
        var d = Box("Row D");
        var lotA = Lot("Card A", a);
        var lotC = Lot("Card C", c);

        var result = _merge.Apply(Request(a, (a, 0, "1"), (c, 0, "2"), (b, 0, "3"), (d, 0, "4")) with { Name = "Long box" });

        Assert.Equal(["1", "2", "3", "4"], LanesOf(a).Select(l => l.Name));
        Assert.Equal((a, "1"), (Get(lotA).LocationId!.Value, Get(lotA).Section));
        Assert.Equal((a, "2"), (Get(lotC).LocationId!.Value, Get(lotC).Section));
        Assert.False(Exists(b) || Exists(c) || Exists(d));
        Assert.Equal(["Row B", "Row C", "Row D"], result.Removed.Order());
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal("Long box", ctx.StorageContainers.Single(x => x.Id == a).Name);
    }

    [Fact]
    public void LanesTakeTheirSourcesGameAndSets_AndTheBoxTakesTheCommonGame()
    {
        var a = Box("Row A", CardGame.Mtg, sets: "mh3");
        var b = Box("Row B", CardGame.Mtg, sets: "blb");

        _merge.Apply(Request(a, (a, 0, "1"), (b, 0, "2")));

        var lanes = LanesOf(a);
        Assert.Equal([("1", "mh3"), ("2", "blb")], lanes.Select(l => (l.Name, l.DefaultSets!)));
        Assert.All(lanes, l => Assert.Equal(CardGame.Mtg, l.Game));
        using var ctx = new OmniCardDbContext(_opts);
        var box = ctx.StorageContainers.Single(x => x.Id == a);
        Assert.Equal(CardGame.Mtg, box.Game);
        Assert.Null(box.DefaultSets);
    }

    [Fact]
    public void RowsNamingTheSameLane_Combine_WhenTheirGamesAgree()
    {
        var a = Box("Row A", CardGame.Mtg, sets: "mh3");
        var b = Box("Row B", CardGame.Mtg, sets: "blb");
        var c = Box("Row C", CardGame.Mtg);
        var lotB = Lot("Card B", b);

        _merge.Apply(Request(a, (a, 0, "Front"), (b, 0, "front"), (c, 0, "Back")));

        var lanes = LanesOf(a);
        Assert.Equal(["Front", "Back"], lanes.Select(l => l.Name));
        Assert.Equal("mh3,blb", lanes[0].DefaultSets);
        Assert.Equal("Front", Get(lotB).Section);
    }

    [Fact]
    public void AnAnyGameRow_JoiningAGameRow_TakesItsGame()
    {
        var a = Box("Row A", CardGame.Mtg);
        var b = Box("Row B");
        Lot("Sol Ring", b);

        var preview = _merge.Preview(Request(a, (a, 0, "1"), (b, 0, "1")));

        Assert.Equal("Mtg", Assert.Single(preview.Lanes).Game);
    }

    [Fact]
    public void RowsOfDifferentGames_CantShareALane()
    {
        var a = Box("Row A", CardGame.Mtg);
        var b = Box("Row B", CardGame.Pokemon);

        Assert.Throws<LocationMergeService.LocationMergeException>(() => _merge.Preview(Request(a, (a, 0, "1"), (b, 0, "1"))));
    }

    [Fact]
    public void MergingIntoOneLane_LeavesABoxWithoutLanes()
    {
        var a = Box("Row A");
        var b = Box("Row B");
        var lot = Lot("Card", b, section: "old note");

        _merge.Apply(Request(a, (a, 0, "1"), (b, 0, "1")));

        Assert.Empty(LanesOf(a));
        Assert.Equal((a, (string?)null), (Get(lot).LocationId!.Value, Get(lot).Section));
    }

    [Fact]
    public void ASourceWithLanes_GivesEachOfItsLanes_AndDeckCopiesFollowTheirLane()
    {
        var a = Box("Row A");
        var b = Box("Two-lane box");
        var lanes = new StorageLaneService(_factory).SetLanes(b, [new LaneSpec(0, "x"), new LaneSpec(null, "y")]);
        var inY = Lot("In y", b, section: "y");
        var deck = Box("Deck", CardGame.Mtg, ContainerType.DeckBox);
        var fromY = Lot("From y", deck, originLocationId: b, originSection: "y");
        var fromA = Lot("From a", deck, originLocationId: a);

        _merge.Apply(Request(a, (a, 0, "1"), (b, lanes[0].Id, "2"), (b, lanes[1].Id, "3")));

        Assert.Equal("3", Get(inY).Section);
        Assert.Equal((a, "3"), (Get(fromY).OriginLocationId!.Value, Get(fromY).OriginSection));
        Assert.Equal((a, "1"), (Get(fromA).OriginLocationId!.Value, Get(fromA).OriginSection));
    }

    [Fact]
    public void EveryLaneOfEveryLocation_MustBeListed()
    {
        var a = Box("Row A");
        var b = Box("Two-lane box");
        var lanes = new StorageLaneService(_factory).SetLanes(b, [new LaneSpec(0, "x"), new LaneSpec(null, "y")]);

        Assert.Throws<LocationMergeService.LocationMergeException>(() =>
            _merge.Preview(Request(a, (a, 0, "1"), (b, lanes[0].Id, "2"))));
    }

    [Fact]
    public void OnlyBoxesAndDisplayCasesOfOneSite_CanBeMerged()
    {
        var a = Box("Row A");
        var binder = Box("Binder", type: ContainerType.Binder);
        Assert.Throws<LocationMergeService.LocationMergeException>(() => _merge.Preview(Request(a, (a, 0, "1"), (binder, 0, "2"))));

        var elsewhere = Box("Row B");
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var site = new OmniCard.Shared.Sites.Site { Name = "Shop" };
            ctx.Sites.Add(site);
            ctx.SaveChanges();
            ctx.StorageContainers.Single(c => c.Id == elsewhere).SiteId = site.Id;
            ctx.SaveChanges();
        }
        Assert.Throws<LocationMergeService.LocationMergeException>(() => _merge.Preview(Request(a, (a, 0, "1"), (elsewhere, 0, "2"))));
    }

    [Fact]
    public void ACardThatDoesntFitItsNewLanesGame_RefusesTheMerge_AndChangesNothing()
    {
        var a = Box("Row A", CardGame.Mtg);
        var b = Box("Row B");
        var pika = Lot("Pikachu", b, CardGame.Pokemon);

        Assert.Throws<LocationGameMismatchException>(() => _merge.Apply(Request(a, (a, 0, "1"), (b, 0, "1"))));

        Assert.True(Exists(b));
        Assert.Equal(b, Get(pika).LocationId);
    }

    [Fact]
    public void TheMergedNameAndGame_MustBeFreeInTheSite()
    {
        var a = Box("Row A", CardGame.Mtg);
        var b = Box("Row B", CardGame.Mtg);
        Box("Taken", CardGame.Mtg);

        Assert.Throws<LocationNameTakenException>(() => _merge.Preview(Request(a, (a, 0, "1"), (b, 0, "2")) with { Name = "Taken" }));
        // A deleted source's name is free for the merged location.
        _merge.Apply(Request(a, (a, 0, "1"), (b, 0, "2")) with { Name = "Row B" });
    }

    [Fact]
    public void SealedLots_ListingsIntakesBatchesAndSettings_PointAtTheKeptLocation()
    {
        var a = Box("Row A");
        var b = Box("Row B");
        var sealedLot = Lot("Booster box", b, category: ProductCategory.Box);
        var single = Lot("Card", b);
        _forSale = b;
        _kiosk.LocationIds = [a, b];
        _intake.LocationId = b;
        _buyList.Value.SetAsideLocationIds[CardGame.Mtg] = b;
        _folders.Folders.Add(new ScanFolderConfig { Game = CardGame.Mtg, Path = "x", DefaultContainerId = b });
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing { LotId = single, OriginalLocationId = b, Quantity = 1, Channel = SalesChannel.Manual });
            ctx.ScanBatches.Add(new OmniCard.Shared.Scanning.ScanBatch { Name = "b", Game = CardGame.Mtg, DefaultContainerId = b });
            ctx.SavedViews.Add(new SavedView { Page = SavedViewPage.Location, ContainerId = b, Name = "Mine", UserId = null });
            ctx.SaveChanges();
        }

        var preview = _merge.Preview(Request(a, (a, 0, "1"), (b, 0, "2")));
        Assert.Contains(preview.Repointed, r => r.Kind == "kiosk");
        Assert.Contains(preview.Repointed, r => r.Kind == "listings" && r.Count == 1);
        Assert.Equal(1, preview.MovedSealedLots);

        _merge.Apply(Request(a, (a, 0, "1"), (b, 0, "2")));

        Assert.Equal(a, Get(sealedLot).LocationId);
        Assert.Equal(a, _forSale);
        Assert.Equal([a], _kiosk.LocationIds);
        Assert.Equal(a, _intake.LocationId);
        Assert.Equal(a, _buyList.Value.SetAsideLocationIds[CardGame.Mtg]);
        Assert.Equal(a, _folders.Folders[0].DefaultContainerId);
        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(a, check.Listings.Single().OriginalLocationId);
        Assert.Equal(a, check.ScanBatches.Single().DefaultContainerId);
        Assert.Equal(a, check.SavedViews.Single().ContainerId);
    }

    [Fact]
    public void PurchaseOrders_DeliverToTheKeptLocation()
    {
        var a = Box("Row A");
        var b = Box("Row B");
        int orderId;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var supplier = new OmniCard.Shared.Purchasing.Supplier { Name = "Alliance" };
            ctx.Suppliers.Add(supplier);
            ctx.SaveChanges();
            var order = new OmniCard.Shared.Purchasing.PurchaseOrder { SupplierId = supplier.Id, ReceivingLocationId = b, CreatedAt = DateTime.UtcNow };
            order.Lines.Add(new OmniCard.Shared.Purchasing.PurchaseOrderLine { ProductId = 1, NameSnapshot = "Box", QuantityOrdered = 1, QuantityReceived = 1 });
            ctx.PurchaseOrders.Add(order);
            ctx.SaveChanges();
            ctx.PurchaseReceipts.Add(new OmniCard.Shared.Purchasing.PurchaseReceipt
            {
                PurchaseOrderId = order.Id, PurchaseOrderLineId = order.Lines[0].Id, LocationId = b, Quantity = 1, ReceivedAt = DateTime.UtcNow,
            });
            ctx.SaveChanges();
            orderId = order.Id;
        }

        Assert.Contains(_merge.Preview(Request(a, (a, 0, "1"), (b, 0, "2"))).Repointed, r => r.Kind == "purchaseOrders" && r.Count == 1);
        _merge.Apply(Request(a, (a, 0, "1"), (b, 0, "2")));

        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(a, check.PurchaseOrders.Single(o => o.Id == orderId).ReceivingLocationId);
        Assert.Equal(a, check.PurchaseReceipts.Single().LocationId);
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }
}
