using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Data.Locations;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Locations;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Issue #331: location types with department rules, the movement every relocation leaves behind, and an admin
/// correcting one with stock following.</summary>
public sealed class LocationTypesAndMovementsTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly LocationTypeService _types;
    private readonly LocationMovementService _movements;
    private readonly StorageContainerService _containers;
    private readonly WebBinderCardService _cards;
    private readonly int _boxId;
    private readonly int _shelfId;
    private static readonly InventoryActor Admin = new(1, "Admin");

    public LocationTypesAndMovementsTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = Open())
        {
            ctx.Database.EnsureCreated();
            ctx.StorageContainers.Add(new StorageContainer { Name = "Bulk", ContainerType = ContainerType.Bulk, IsSystem = true });
            ctx.SaveChanges();
        }
        var factory = new Factory(_opts);
        _types = new LocationTypeService(factory);
        _movements = new LocationMovementService(factory, new SellableStockService(factory));
        _containers = new StorageContainerService(factory);
        _cards = new WebBinderCardService(factory, new StubDataPath());
        _boxId = _containers.Create("Red Box", ContainerType.Box).Id;
        _shelfId = _containers.Create("Shelf", ContainerType.DisplayCase).Id;
    }

    public void Dispose() => _conn.Dispose();

    private OmniCardDbContext Open() => new(_opts);
    private static int TypeOf(ContainerType kind) => LocationTypes.IdOf(kind);

    private int Lot(string name, int? locationId, int quantity = 1, ProductCategory category = ProductCategory.Single,
        RetailCategory retail = RetailCategory.SealedTcg, int? page = null)
    {
        using var ctx = Open();
        var product = ctx.Products.FirstOrDefault(p => p.Name == name)
            ?? new Product { Game = CardGame.Mtg, Category = category, RetailCategory = retail, Name = name, SetCode = "SET", CollectorNumber = "1", GameCardId = name };
        var lot = new InventoryLot { Product = product, LocationId = locationId, Quantity = quantity, Condition = "NM", Page = page, Slot = page };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private int Sleeves(int? locationId) => Lot("Sleeves", locationId, 5, ProductCategory.Other, RetailCategory.Supplies);

    [Fact]
    public void ProductsIn_ListsEverythingButSingles_OneRowPerProductAndLane()
    {
        Lot("Sol Ring", _boxId);
        Sleeves(_boxId);
        Sleeves(_boxId);
        Sleeves(_shelfId);
        Lot("Sold out", _boxId, 0, ProductCategory.Box);
        var boxes = new[] { Lot("Play Box", _boxId, 2, ProductCategory.Box), Lot("Play Box", _boxId, 1, ProductCategory.Box) };
        using (var ctx = Open())
        {
            ctx.Lots.Single(l => l.Id == boxes[0]).Section = "Top";
            ctx.Lots.Single(l => l.Id == boxes[0]).UnitCost = 80m;
            ctx.SaveChanges();
        }

        using var read = Open();
        var rows = OmniCard.Web.Api.Controllers.LocationsController.ProductsIn(read, _boxId);
        Assert.Equal(
            [("Play Box", "SealedTcg", null, 1, null), ("Play Box", "SealedTcg", "Top", 2, 160m), ("Sleeves", "Supplies", null, 10, (decimal?)null)],
            rows.Select(r => (r.Name, r.Department, r.Lane, r.Quantity, r.TotalCost)));
    }

    private Dictionary<int, int> CopiesByLocation(string name)
    {
        using var ctx = Open();
        return ctx.Lots.Where(l => l.Product.Name == name && l.LocationId != null).AsEnumerable()
            .GroupBy(l => l.LocationId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
    }

    private List<LocationMovement> Recorded()
    {
        using var ctx = Open();
        return ctx.LocationMovements.Include(m => m.Items).Include(m => m.Edits).OrderBy(m => m.Id).ToList();
    }

    private LocationTypeDto Refuse(ContainerType kind, params LocationDepartment[] departments)
    {
        var type = _types.List().Single(t => t.Id == TypeOf(kind));
        return _types.Update(type.Id, new LocationTypeSaveRequest { Name = type.Name, DisallowedDepartments = departments.Select(d => d.ToString()).ToList() });
    }

    private static LocationMoveScope As(string user = "Riley", LocationMoveSource source = LocationMoveSource.ManualMove) =>
        LocationMoveScope.Begin(7, user, source);

    private LocationMovementDto MoveAsRiley(int quantity = 3)
    {
        var lot = Lot("Sol Ring", _boxId, 4);
        using (As()) _cards.MoveQuantitiesToContainer([(lot, quantity)], _shelfId);
        return _movements.Get(Recorded().Last().Id, canEdit: true);
    }

    private static EditLocationMovementRequest Change(LocationMovementDto m, int quantity, string reason = "Counted wrong") =>
        new() { Reason = reason, Revision = m.Revision, Items = [new LocationMovementItemEdit(m.Items[0].Id, quantity)] };

    // ── Types ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void BuiltInTypes_AreSeeded_AndTakeEverything_AndNewLocationsGetTheirs()
    {
        var types = _types.List();
        Assert.Equal(["Bulk", "Binder", "Box", "Deck Box", "Display Case"], types.Select(t => t.Name));
        Assert.All(types, t => { Assert.True(t.IsBuiltIn); Assert.Empty(t.DisallowedDepartments); });
        using var ctx = Open();
        Assert.All(ctx.StorageContainers.ToList(), c => Assert.Equal(TypeOf(c.ContainerType), c.LocationTypeId));
    }

    [Fact]
    public void ACustomType_KeepsItsKindAndRules_AndCanBeRenamed_ButNamesAreUnique()
    {
        var made = _types.Create(new LocationTypeSaveRequest { Name = "Snack shelf", Kind = "Box", DisallowedDepartments = ["Singles"] });
        Assert.False(made.IsBuiltIn);
        Assert.Equal(["Singles"], made.DisallowedDepartments);
        Assert.Equal("Rack", _types.Update(made.Id, new LocationTypeSaveRequest { Name = "Rack" }).Name);
        Assert.Equal(["Singles"], _types.List().Single(t => t.Id == made.Id).DisallowedDepartments);
        Assert.Equal(409, Assert.Throws<LocationAdminException>(() => _types.Create(new LocationTypeSaveRequest { Name = "rack" })).StatusCode);
        Assert.Equal(409, Assert.Throws<LocationAdminException>(() => _types.Delete(TypeOf(ContainerType.Box))).StatusCode);
        _types.Delete(made.Id);
        Assert.DoesNotContain(_types.List(), t => t.Id == made.Id);
    }

    [Fact]
    public void DisallowingADepartment_IsBlocked_AndListsTheLocationsThatHoldIt()
    {
        Sleeves(_boxId);
        var ex = Assert.Throws<LocationAdminException>(() => Refuse(ContainerType.Box, LocationDepartment.Supplies, LocationDepartment.Other));
        Assert.Equal(409, ex.StatusCode);
        var conflict = Assert.Single(ex.Conflicts);
        Assert.Equal((_boxId, "Red Box"), (conflict.LocationId, conflict.LocationName));
        Assert.Equal(["Supplies"], conflict.Departments);
        Assert.Empty(_types.List().Single(t => t.Id == TypeOf(ContainerType.Box)).DisallowedDepartments);
        Refuse(ContainerType.Box, LocationDepartment.Other); // nothing of it in the box
    }

    [Fact]
    public void Bulk_TakesEverything_AndATypeMustTakeSomething()
    {
        Assert.Equal(400, Assert.Throws<LocationAdminException>(() => Refuse(ContainerType.Bulk, LocationDepartment.Other)).StatusCode);
        Assert.Equal(400, Assert.Throws<LocationAdminException>(() => Refuse(ContainerType.Box, [.. LocationDepartments.All])).StatusCode);
    }

    // ── Putting things into a location ───────────────────────────────────────────────────────────────

    [Fact]
    public void MovingACard_IntoATypeThatRefusesSingles_IsBlocked()
    {
        var lot = Lot("Sol Ring", _boxId);
        Refuse(ContainerType.DisplayCase, LocationDepartment.Singles);
        var ex = Assert.Throws<LocationDepartmentException>(() => _cards.MoveCardsToContainer([lot], _shelfId));
        Assert.Contains("Shelf", ex.Message);
        Assert.Equal(1, CopiesByLocation("Sol Ring")[_boxId]);
        Assert.Empty(Recorded());
    }

    [Fact]
    public void TheStoreItselfRefuses_NewStockAndRecategorizedProducts()
    {
        Refuse(ContainerType.Box, LocationDepartment.Supplies);
        Assert.Throws<LocationDepartmentException>(() => Sleeves(_boxId));
        Lot("Deck", _boxId, 1, ProductCategory.Deck);
        using var ctx = Open();
        ctx.Products.Single(p => p.Name == "Deck").RetailCategory = RetailCategory.Supplies;
        Assert.Throws<LocationDepartmentException>(() => ctx.SaveChanges());
    }

    // ── A location's type ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ATypeThatRefusesTheContents_IsOfferedDisabled_AndRejected()
    {
        Sleeves(_boxId);
        Refuse(ContainerType.DisplayCase, LocationDepartment.Supplies);
        var offered = _types.Available(_boxId);
        var display = offered.Single(t => t.Id == TypeOf(ContainerType.DisplayCase));
        Assert.False(display.IsCompatible);
        Assert.Equal(["Supplies"], display.ConflictingDepartments);
        Assert.Contains("Supplies", display.DisabledReason);
        Assert.True(offered.Single(t => t.Id == TypeOf(ContainerType.Binder)).IsCompatible);
        Assert.DoesNotContain(offered, t => t.Kind == "Bulk");
        // A deck box holds one game; this box has none.
        Assert.False(offered.Single(t => t.Id == TypeOf(ContainerType.DeckBox)).IsCompatible);

        Assert.Equal(409, Assert.Throws<LocationAdminException>(() =>
            _types.SetType(_boxId, new SetLocationTypeRequest(TypeOf(ContainerType.DisplayCase)))).StatusCode);
        using var ctx = Open();
        Assert.Equal(ContainerType.Box, ctx.StorageContainers.Single(c => c.Id == _boxId).ContainerType);
    }

    [Fact]
    public void ChangingABinder_AsksBeforeClearingItsPockets()
    {
        var binder = _containers.Create("Trades", ContainerType.Binder).Id;
        var lot = Lot("Sol Ring", binder, page: 2);
        Assert.Equal(["binderLayout"], _types.Available(binder).Single(t => t.Id == TypeOf(ContainerType.Box)).Clears);
        Assert.Throws<LocationAdminException>(() => _types.SetType(binder, new SetLocationTypeRequest(TypeOf(ContainerType.Box))));
        _types.SetType(binder, new SetLocationTypeRequest(TypeOf(ContainerType.Box), ConfirmClear: true));
        using var ctx = Open();
        Assert.Equal(ContainerType.Box, ctx.StorageContainers.Single(c => c.Id == binder).ContainerType);
        Assert.Null(ctx.Lots.Single(l => l.Id == lot).Page);
    }

    // ── Recording ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AMove_RecordsWhoWhenWhereAndWhat()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);
        var m = MoveAsRiley();
        Assert.Equal((7, "Riley", "ManualMove"), (m.MovedByUserId, m.MovedByUserName, m.SourceAction));
        Assert.Equal((_boxId, "Red Box", _shelfId, "Shelf"), (m.FromLocationId, m.FromLocationName, m.ToLocationId, m.ToLocationName));
        Assert.InRange(m.MovedAt, before, DateTime.UtcNow.AddSeconds(1));
        var item = Assert.Single(m.Items);
        Assert.Equal(("Sol Ring", 3, "Singles", "Card"), (item.Name, item.Quantity, item.Department, item.ItemType));
        Assert.Contains("NM", item.Detail);
    }

    [Fact]
    public void OneAction_IsOneMovement_EvenWhenItSavesCardByCard_AndOutsideOneItIsTheSystems()
    {
        var (a, b) = (Lot("Sol Ring", _boxId), Lot("Brainstorm", _boxId));
        using (As())
        {
            _cards.MoveCardsToContainer([a], _shelfId);
            _cards.MoveCardsToContainer([b], _shelfId);
        }
        Assert.Equal(2, Assert.Single(Recorded()).Items.Count);
        _cards.MoveCardsToContainer([a], _boxId);
        Assert.Equal(LocationMoveScope.SystemUser, Recorded().Last().MovedByUserName);
    }

    [Fact]
    public void SellingOrEditingCopies_IsNoMovement_AndNewStockIsMarkedAsNew()
    {
        int lot;
        using (As(source: LocationMoveSource.ScanCommit)) lot = Lot("Sol Ring", _boxId, 4);
        var added = Assert.Single(Recorded());
        Assert.True(added.IsNewStock);
        Assert.Null(added.FromLocationId);
        Assert.False(_movements.Get(added.Id, canEdit: true).CanEdit);
        using (As())
        using (var ctx = Open())
        {
            var row = ctx.Lots.Single(l => l.Id == lot);
            row.Quantity = 1;
            row.Condition = "LP";
            ctx.SaveChanges();
        }
        Assert.Single(Recorded());
    }

    [Fact]
    public void ARolledBackMove_LeavesNoMovement_AndTheRetryIsRecorded()
    {
        var lot = Lot("Sol Ring", _boxId);
        using (As())
        {
            using (var ctx = Open())
            using (var tx = ctx.Database.BeginTransaction())
            {
                ctx.Lots.Single(l => l.Id == lot).LocationId = _shelfId;
                ctx.SaveChanges();
                tx.Rollback();
            }
            Assert.Empty(Recorded());
            _cards.MoveCardsToContainer([lot], _shelfId);
        }
        Assert.Single(Assert.Single(Recorded()).Items);
    }

    [Fact]
    public void TheList_FiltersByUserPlacesDepartmentItemAndDate()
    {
        MoveAsRiley();
        var sleeves = Sleeves(_boxId);
        using (var ctx = Open())
        {
            ctx.Lots.Single(l => l.Id == sleeves).LocationId = _shelfId;
            ctx.SaveChanges();
        }
        int Count(LocationMovementQuery q) => _movements.List(q, true).Total;
        Assert.Equal(2, Count(new()));
        Assert.Equal(1, Count(new() { UserId = 7 }));
        Assert.Equal(1, Count(new() { UserId = 0 }));
        Assert.Equal(2, Count(new() { FromLocationId = _boxId, ToLocationId = _shelfId }));
        Assert.Equal(0, Count(new() { FromLocationId = _shelfId }));
        Assert.Equal(1, Count(new() { Department = LocationDepartment.Supplies }));
        Assert.Equal(1, Count(new() { Item = "sol" }));
        Assert.Equal(0, Count(new() { Item = "sol", Department = LocationDepartment.Supplies }));
        Assert.Equal(0, Count(new() { To = DateTime.UtcNow.AddDays(-1) }));
        Assert.Equal(["Riley", "System"], _movements.Users().Select(u => u.Name));
    }

    // ── Correcting ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LoweringAndRaisingAQuantity_MovesTheStock_AndKeepsTheHistory()
    {
        var m = MoveAsRiley();
        m = _movements.Edit(m.Id, Change(m, 1, "Only one went"), Admin);
        Assert.Equal((3, 1), (CopiesByLocation("Sol Ring")[_boxId], CopiesByLocation("Sol Ring")[_shelfId]));
        m = _movements.Edit(m.Id, Change(m, 4, "All of them"), Admin);
        Assert.Equal(new Dictionary<int, int> { [_shelfId] = 4 }, CopiesByLocation("Sol Ring"));

        Assert.Equal(("All of them", "Admin", 2), (m.LastEditReason, m.LastEditedByUserName, m.Revision));
        Assert.Equal([(1, 4), (3, 1)], m.Edits.Select(e => (e.Changes[0].Before!.Value, e.Changes[0].After!.Value)));
        Assert.Single(Recorded()); // a correction isn't another movement
        using var ctx = Open();
        Assert.Equal(2, ctx.AuditEvents.Count(a => a.Kind == AuditKinds.LocationMovementEdit));
    }

    [Fact]
    public void RemovingAnItem_AddingOne_AndChangingTheDestination_AllReconcile()
    {
        var m = MoveAsRiley();
        var other = Lot("Brainstorm", _boxId, 2);
        var drawer = _containers.Create("Drawer", ContainerType.Box).Id;
        Assert.Contains(_movements.Candidates(m.Id, "brain"), c => c.LotId == other && c.Available == 2);

        m = _movements.Edit(m.Id, new EditLocationMovementRequest
        {
            Reason = "Wrong card, wrong place", Revision = 0, ToLocationId = drawer,
            Items = [new LocationMovementItemEdit(m.Items[0].Id, 0)], Add = [new LocationMovementItemAdd(other, 2)],
        }, Admin);

        Assert.Equal(4, CopiesByLocation("Sol Ring")[_boxId]);
        Assert.Equal(new Dictionary<int, int> { [drawer] = 2 }, CopiesByLocation("Brainstorm"));
        Assert.Equal("Drawer", m.ToLocationName);
        Assert.True(m.Items.Single(i => i.Name == "Sol Ring").IsRemoved);
        Assert.Equal(2, m.TotalQuantity);
        Assert.Equal(["added", "destination", "removed"], m.Edits[0].Changes.Select(c => c.Kind).Order());
    }

    [Fact]
    public void AnEditThatNeedsSoldMovedOrListedCopies_ChangesNothing()
    {
        var m = MoveAsRiley();
        Assert.Contains("only", Assert.Throws<LocationAdminException>(() => _movements.Edit(m.Id, Change(m, 9), Admin)).Message);

        var lot = m.Items[0].LotId!.Value;
        using (var ctx = Open())
        {
            ctx.Listings.Add(new Listing { LotId = lot, Quantity = 3, Status = ListingStatus.Listed });
            ctx.SaveChanges();
        }
        Assert.Contains("listed", Assert.Throws<LocationAdminException>(() => _movements.Edit(m.Id, Change(m, 0), Admin)).Message);
        using (var ctx = Open())
        {
            ctx.Listings.RemoveRange(ctx.Listings);
            ctx.Lots.Single(l => l.Id == lot).Quantity = 1; // two sold since
            ctx.SaveChanges();
        }
        var ex = Assert.Throws<LocationAdminException>(() => _movements.Edit(m.Id, Change(m, 0), Admin));
        Assert.Equal(409, ex.StatusCode);
        Assert.Contains("Sol Ring", ex.Message);
        Assert.Equal((1, 1), (CopiesByLocation("Sol Ring")[_boxId], CopiesByLocation("Sol Ring")[_shelfId]));
        Assert.Empty(Assert.Single(Recorded()).Edits);
    }

    [Fact]
    public void AnEdit_NeedsAReason_TheCurrentRevision_AndADestinationThatTakesTheItems()
    {
        var m = MoveAsRiley();
        Assert.Equal(400, Assert.Throws<LocationAdminException>(() => _movements.Edit(m.Id, Change(m, 1, "  "), Admin)).StatusCode);
        Assert.Equal(400, Assert.Throws<LocationAdminException>(() => _movements.Edit(m.Id, Change(m, 3), Admin)).StatusCode);
        _movements.Edit(m.Id, Change(m, 2), Admin);
        Assert.Equal(409, Assert.Throws<LocationAdminException>(() => _movements.Edit(m.Id, Change(m, 1), Admin)).StatusCode);

        var snacks = _types.Create(new LocationTypeSaveRequest { Name = "Snacks", Kind = "Box", DisallowedDepartments = ["Singles"] });
        var rack = _containers.Create("Rack", ContainerType.Box, locationTypeId: snacks.Id).Id;
        Assert.Throws<LocationDepartmentException>(() =>
            _movements.Edit(m.Id, new EditLocationMovementRequest { Reason = "x", Revision = 1, ToLocationId = rack }, Admin));
        Assert.Equal(2, CopiesByLocation("Sol Ring")[_shelfId]);
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    { public OmniCardDbContext CreateDbContext() => new(o); }

    private sealed class StubDataPath : IDataPathService
    {
        public string DataDirectory => Path.GetTempPath();
        public string ScansDirectory => Path.GetTempPath();
        public string TempScansDirectory => Path.GetTempPath();
        public string SymbolsCacheDirectory => Path.GetTempPath();
        public string LogsDirectory => Path.GetTempPath();
        public string TradesDirectory => Path.GetTempPath();
        public string? PendingDataDirectory => null;
        public void SetPendingDataDirectory(string path) { }
        public bool IsMigrationPending => false;
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}
