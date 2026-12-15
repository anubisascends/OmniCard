using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Purchasing;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Purchasing;

namespace OmniCard.Tests.Web;

/// <summary>Purchasing: suppliers, purchase orders, receiving at landed cost into lots, reorder points, low stock
/// and Reorder to draft orders.</summary>
public class PurchasingServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly PurchasingService _svc;
    private static readonly SiteAccess All = SiteAccess.Unrestricted;
    private static readonly Purchaser Buyer = new(7, "buyer");

    public PurchasingServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        _svc = new PurchasingService(_factory);
    }

    public void Dispose() => _conn.Dispose();

    // ── Landed cost ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LandedCost_SharesShippingAndFeesByOrderedValue()
    {
        var box = new PurchaseOrderLine { QuantityOrdered = 6, UnitCost = 100m };   // 600
        var pack = new PurchaseOrderLine { QuantityOrdered = 40, UnitCost = 10m };  // 400
        PurchaseOrderLine[] lines = [box, pack];

        // 50 shipping + 10 fees on 1,000 = 6% on top of every copy.
        Assert.Equal(106m, PurchasingMath.LandedUnitCost(box, lines, 50m, 10m));
        Assert.Equal(10.60m, PurchasingMath.LandedUnitCost(pack, lines, 50m, 10m));
        Assert.Equal(100m, PurchasingMath.LandedUnitCost(box, lines, 0m, 0m));
    }

    [Fact]
    public void LandedCost_WithNothingToShareBy_SpreadsExtrasPerCopy()
    {
        var free = new PurchaseOrderLine { QuantityOrdered = 4, UnitCost = 0m };
        Assert.Equal(2.50m, PurchasingMath.LandedUnitCost(free, [free], 10m, 0m));
        Assert.Equal(0, PurchasingMath.Suggested(onHand: 5, onOrder: 3, orderUpTo: 6));
        Assert.Equal(4, PurchasingMath.Suggested(onHand: 1, onOrder: 1, orderUpTo: 6));
    }

    // ── Receiving ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Receiving_MakesALotAtLandedCost_WithAnAcquireMovement_ThenTopsItUp()
    {
        var shelf = Location("Back room");
        var product = Product("Bloomburrow Play Booster Box", upc: "0195166253281");
        var supplier = Supplier("Alliance");
        var order = _svc.Create(new PurchaseOrderCreateRequest(null, supplier, shelf, "INV-1", null, 12m, 0m, null), All, Buyer);
        order = _svc.AddLine(order.Id, new PurchaseOrderLineRequest(product, 4, 100m), All);
        order = _svc.MarkOrdered(order.Id, All);
        Assert.Equal("Ordered", order.Status);
        Assert.Equal(103m, Assert.Single(order.Lines).LandedUnitCost);

        var first = _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, null, false), All, Buyer);
        Assert.Equal("PartlyReceived", first.Order.Status);
        Assert.Equal(103m, first.Receipt.LandedUnitCost);

        // The rest arrives by scanning the barcode, which matches without its leading zero.
        var rest = _svc.Receive(order.Id, new PurchaseReceiveRequest(null, "195166253281", 3, null, false), All, Buyer);
        Assert.Equal("Received", rest.Order.Status);
        Assert.NotNull(rest.Order.ReceivedAt);
        Assert.Equal(2, rest.Order.Receipts.Count);

        using var ctx = new OmniCardDbContext(_opts);
        var lot = Assert.Single(ctx.Lots.Where(l => l.ProductId == product));
        Assert.Equal((4, 103m, shelf), (lot.Quantity, lot.UnitCost, lot.LocationId!.Value));
        Assert.Equal($"PO #{order.Id} (Alliance)", lot.Source);
        var moves = ctx.Movements.Where(m => m.ProductId == product).ToList();
        Assert.All(moves, m => Assert.Equal(MovementType.Acquire, m.Type));
        Assert.Equal(4, moves.Sum(m => m.Quantity));
        Assert.All(moves, m => Assert.Equal(lot.Id, m.LotId));
    }

    [Fact]
    public void Receiving_IntoAnotherPlace_MakesItsOwnLot_AndARemovedLotIsNotToppedUp()
    {
        var back = Location("Back room");
        var front = Location("Front case");
        var product = Product("Foundations Collector Box");
        var order = OrderOf(product, 6, 50m, back);

        _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 2, null, false), All, Buyer);
        _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, front, false), All, Buyer);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Where(l => l.LocationId == back).ExecuteUpdate(s => s.SetProperty(l => l.IsMissing, true));
        }
        _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, null, false), All, Buyer);

        using var check = new OmniCardDbContext(_opts);
        var lots = check.Lots.Where(l => l.ProductId == product).OrderBy(l => l.Id).ToList();
        Assert.Equal([(back, 2), (front, 1), (back, 1)], lots.Select(l => (l.LocationId!.Value, l.Quantity)));
    }

    [Fact]
    public void OverReceipt_NeedsAllowOver()
    {
        var product = Product("Duskmourn Bundle");
        var order = OrderOf(product, 2, 30m, Location("Back room"));
        var line = order.Lines[0].Id;

        var ex = Assert.Throws<PurchasingException>(() =>
            _svc.Receive(order.Id, new PurchaseReceiveRequest(line, null, 3, null, false), All, Buyer));
        Assert.Equal((409, "overReceipt"), (ex.StatusCode, ex.Code));

        var result = _svc.Receive(order.Id, new PurchaseReceiveRequest(line, null, 3, null, AllowOver: true), All, Buyer);
        Assert.Equal("Received", result.Order.Status);
        Assert.Equal(3, result.Order.Lines[0].QuantityReceived);

        // A finished order takes nothing more.
        Assert.Equal(409, Assert.Throws<PurchasingException>(() =>
            _svc.Receive(order.Id, new PurchaseReceiveRequest(line, null, 1, null, true), All, Buyer)).StatusCode);
    }

    [Fact]
    public void Receiving_KeepsTheLocationsGame_AndNeedsAPlace()
    {
        var pokemonOnly = Location("Pokémon shelf", CardGame.Pokemon);
        var product = Product("Modern Horizons 3 Play Booster Box");
        var order = OrderOf(product, 1, 200m, null);

        Assert.Equal(400, Assert.Throws<PurchasingException>(() =>
            _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, null, false), All, Buyer)).StatusCode);
        Assert.Equal(409, Assert.Throws<PurchasingException>(() =>
            _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, pokemonOnly, false), All, Buyer)).StatusCode);
        Assert.Equal(404, Assert.Throws<PurchasingException>(() =>
            _svc.Receive(order.Id, new PurchaseReceiveRequest(null, "999999999999", 1, Location("Shelf"), false), All, Buyer)).StatusCode);
    }

    [Fact]
    public void ReceivingOnADraft_CountsAsOrdered()
    {
        var product = Product("Lorcana Booster Box");
        var supplier = Supplier("GTS");
        var order = _svc.Create(new PurchaseOrderCreateRequest(null, supplier, Location("Back room"), null, null, 0m, 0m, null), All, Buyer);
        order = _svc.AddLine(order.Id, new PurchaseOrderLineRequest(product, 2, 90m), All);

        var result = _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, null, false), All, Buyer);
        Assert.Equal("PartlyReceived", result.Order.Status);
        Assert.NotNull(result.Order.OrderedAt);
    }

    // ── Order rules ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Lines_AddUpByProduct_AndOnlySealedProductsCanBeOrdered()
    {
        var product = Product("Pack");
        var order = OrderOf(product, 2, 4m, null);
        order = _svc.AddLine(order.Id, new PurchaseOrderLineRequest(product, 3, 4m), All);
        Assert.Equal(5, Assert.Single(order.Lines).QuantityOrdered);

        var single = Product("Lightning Bolt", ProductCategory.Single);
        Assert.Equal(400, Assert.Throws<PurchasingException>(() =>
            _svc.AddLine(order.Id, new PurchaseOrderLineRequest(single, 1, 1m), All)).StatusCode);
    }

    [Fact]
    public void CancelCloseAndDelete_FollowWhatArrived()
    {
        var product = Product("Box");
        var shelf = Location("Back room");
        var order = OrderOf(product, 4, 10m, shelf);
        _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, null, false), All, Buyer);

        Assert.Equal(409, Assert.Throws<PurchasingException>(() => _svc.Cancel(order.Id, All)).StatusCode);
        Assert.Equal(409, Assert.Throws<PurchasingException>(() => _svc.Delete(order.Id, All)).StatusCode);
        Assert.Equal(409, Assert.Throws<PurchasingException>(() => _svc.RemoveLine(order.Id, order.Lines[0].Id, All)).StatusCode);
        Assert.Equal(400, Assert.Throws<PurchasingException>(() =>
            _svc.UpdateLine(order.Id, order.Lines[0].Id, new PurchaseOrderLineUpdateRequest(0, 10m), All)).StatusCode);

        var closed = _svc.Close(order.Id, All);
        Assert.Equal("Received", closed.Status);

        // A finished order keeps everything but its notes.
        var update = new PurchaseOrderUpdateRequest(closed.SupplierId, null, "changed", null, 99m, 0m, "Short one box");
        var updated = _svc.Update(order.Id, update, All);
        Assert.Equal(("Short one box", 0m, (string?)null), (updated.Notes, updated.Shipping, updated.Reference));

        var draft = OrderOf(product, 1, 10m, null, markOrdered: false);
        _svc.Cancel(draft.Id, All);
        _svc.Delete(draft.Id, All);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.False(ctx.PurchaseOrders.Any(o => o.Id == draft.Id));
    }

    [Fact]
    public void Suppliers_ChangeOnlyOnDrafts_AndOneWithOrdersCantBeDeleted()
    {
        var product = Product("Box");
        var order = OrderOf(product, 1, 10m, null);
        var other = Supplier("Southern Hobby");
        Assert.Equal(409, Assert.Throws<PurchasingException>(() =>
            _svc.Update(order.Id, new PurchaseOrderUpdateRequest(other, null, null, null, 0m, 0m, null), All)).StatusCode);

        Assert.Equal(409, Assert.Throws<PurchasingException>(() => _svc.DeleteSupplier(order.SupplierId)).StatusCode);

        _svc.SetReorderPoint(product, Site.DefaultSiteId, new ReorderPointRequest(1, 4, other), All);
        _svc.DeleteSupplier(other);
        Assert.Null(Assert.Single(_svc.ReorderPoints(product, All)).SupplierId);
    }

    [Fact]
    public void SiteAccess_HidesOtherSitesOrders_AndReadOnlySitesCantReceive()
    {
        var shop = NewSite("Shop");
        var shopShelf = Location("Shop shelf", siteId: shop);
        var product = Product("Box");
        var supplier = Supplier("Alliance");
        var order = _svc.Create(new PurchaseOrderCreateRequest(shop, supplier, shopShelf, null, null, 0m, 0m, null), All, Buyer);
        order = _svc.AddLine(order.Id, new PurchaseOrderLineRequest(product, 2, 10m), All);

        var none = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel>());
        var reader = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [shop] = SiteAccessLevel.Read });
        Assert.Equal(404, Assert.Throws<PurchasingException>(() => _svc.Order(order.Id, none)).StatusCode);
        Assert.Empty(_svc.Orders(none.ReadableSiteIds, null, null));
        Assert.False(_svc.Order(order.Id, reader).CanWrite);
        Assert.Equal(403, Assert.Throws<PurchasingException>(() =>
            _svc.Receive(order.Id, new PurchaseReceiveRequest(order.Lines[0].Id, null, 1, null, false), reader, Buyer)).StatusCode);

        // A receiving location must be at the order's site.
        Assert.Equal(400, Assert.Throws<PurchasingException>(() =>
            _svc.Update(order.Id, new PurchaseOrderUpdateRequest(supplier, Location("Home shelf"), null, null, 0m, 0m, null), All)).StatusCode);
    }

    // ── Low stock + Reorder ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LowStock_CountsOnHandAndOnOrder_PerSite()
    {
        var shelf = Location("Shelf");
        var box = Product("Box");
        var plenty = Product("Plenty");
        Lot(box, shelf, 1);
        Lot(box, shelf, 5, missing: true);
        Lot(plenty, shelf, 10);
        _svc.SetReorderPoint(box, Site.DefaultSiteId, new ReorderPointRequest(2, 6, null), All);
        _svc.SetReorderPoint(plenty, Site.DefaultSiteId, new ReorderPointRequest(2, 6, null), All);
        OrderOf(box, 2, 80m, shelf);

        var row = Assert.Single(_svc.LowStock(null));
        Assert.Equal((box, 1, 2, 3), (row.ProductId, row.OnHand, row.OnOrder, row.Suggested));
        Assert.Equal(80m, row.LastUnitCost);
        Assert.NotNull(row.SupplierId);

        Assert.Equal(400, Assert.Throws<PurchasingException>(() =>
            _svc.SetReorderPoint(box, Site.DefaultSiteId, new ReorderPointRequest(5, 5, null), All)).StatusCode);
    }

    [Fact]
    public void Reorder_FillsADraftPerSupplier_AddsToAnExistingOne_AndNamesProductsWithNoSupplier()
    {
        var shelf = Location("Shelf");
        var alliance = Supplier("Alliance");
        var gts = Supplier("GTS");
        var a = Product("Box A");
        var b = Product("Box B");
        var c = Product("Box C");
        var orphan = Product("Never bought");
        _svc.SetReorderPoint(a, Site.DefaultSiteId, new ReorderPointRequest(1, 4, alliance), All);
        _svc.SetReorderPoint(b, Site.DefaultSiteId, new ReorderPointRequest(1, 3, alliance), All);
        _svc.SetReorderPoint(c, Site.DefaultSiteId, new ReorderPointRequest(1, 2, gts), All);
        _svc.SetReorderPoint(orphan, Site.DefaultSiteId, new ReorderPointRequest(1, 2, null), All);

        // An open draft to Alliance already has two of A, which count as on order.
        var draft = _svc.Create(new PurchaseOrderCreateRequest(null, alliance, shelf, null, null, 0m, 0m, null), All, Buyer);
        _svc.AddLine(draft.Id, new PurchaseOrderLineRequest(a, 2, 25m), All);

        var result = _svc.Reorder(new ReorderRequest(null, null), All, Buyer);
        Assert.Equal(["Never bought"], result.NoSupplier);
        Assert.Equal(3, result.Lines);
        Assert.Equal(2, result.OrderIds.Count);
        Assert.Contains(draft.Id, result.OrderIds);

        var toAlliance = _svc.Order(draft.Id, All);
        Assert.Equal([(a, 4), (b, 3)], toAlliance.Lines.Select(l => (l.ProductId, l.QuantityOrdered)).OrderBy(x => x.Item1));
        var toGts = _svc.Order(result.OrderIds.Single(id => id != draft.Id), All);
        Assert.Equal(("Draft", (int?)null), (toGts.Status, toGts.ReceivingLocationId));
        Assert.Equal(2, Assert.Single(toGts.Lines).QuantityOrdered);

        // Everything is covered now: nothing more to order.
        Assert.Equal(0, _svc.Reorder(new ReorderRequest(null, null), All, Buyer).Lines);
    }

    [Fact]
    public void Reorder_TakesOnlyThePickedProductAtThePickedSite()
    {
        var shop = NewSite("Shop");
        var supplier = Supplier("Alliance");
        var box = Product("Box");
        _svc.SetReorderPoint(box, Site.DefaultSiteId, new ReorderPointRequest(1, 3, supplier), All);
        _svc.SetReorderPoint(box, shop, new ReorderPointRequest(1, 5, supplier), All);

        var result = _svc.Reorder(new ReorderRequest(null, [new ReorderPick(box, shop)]), All, Buyer);
        var order = _svc.Order(Assert.Single(result.OrderIds), All);
        Assert.Equal((shop, 5), (order.SiteId, Assert.Single(order.Lines).QuantityOrdered));
    }

    [Fact]
    public void ADraftsPrice_IsNotTheLastPricePaid()
    {
        var box = Product("Box");
        OrderOf(box, 1, 80m, null);
        OrderOf(box, 1, 0m, null, markOrdered: false);
        Assert.Equal(80m, Assert.Single(_svc.Products("Box", null)).LastUnitCost);

        var fresh = Product("Fresh");
        OrderOf(fresh, 1, 50m, null, markOrdered: false);
        Assert.Null(Assert.Single(_svc.Products("Fresh", null)).LastUnitCost);
    }

    [Fact]
    public void Products_FindsSealedByNameSetOrBarcode_WithTheLastPricePaid()
    {
        var box = Product("Aetherdrift Play Booster Box", upc: "195166278871");
        Product("Aetherdrift Collector Booster Box");
        Product("Aetherdrift Lightning Bolt", ProductCategory.Single);
        OrderOf(box, 1, 99m, null);

        Assert.Equal(2, _svc.Products("aetherdrift", null).Count);
        var hit = Assert.Single(_svc.Products("0195166278871", null));
        Assert.Equal((box, 99m), (hit.Id, hit.LastUnitCost));
    }

    [Fact]
    public void DeletingASite_MovesItsOrders_AndKeepsTheTargetsReorderPoint()
    {
        var shop = NewSite("Shop");
        var supplier = Supplier("Alliance");
        var box = Product("Box");
        var order = _svc.Create(new PurchaseOrderCreateRequest(shop, supplier, null, null, null, 0m, 0m, null), All, Buyer);
        _svc.SetReorderPoint(box, shop, new ReorderPointRequest(1, 9, null), All);
        _svc.SetReorderPoint(box, Site.DefaultSiteId, new ReorderPointRequest(2, 4, null), All);
        var other = Product("Other");
        _svc.SetReorderPoint(other, shop, new ReorderPointRequest(0, 3, null), All);

        new SiteService(_factory, new SiteAccessService(_factory)).Delete(shop, Site.DefaultSiteId);

        Assert.Equal(Site.DefaultSiteId, _svc.Order(order.Id, All).SiteId);
        using var ctx = new OmniCardDbContext(_opts);
        var points = ctx.ReorderPoints.OrderBy(p => p.ProductId).ToList();
        Assert.Equal([(box, Site.DefaultSiteId, 2), (other, Site.DefaultSiteId, 0)],
            points.Select(p => (p.ProductId, p.SiteId, p.ReorderAt)));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private PurchaseOrderDto OrderOf(int productId, int quantity, decimal unitCost, int? locationId, bool markOrdered = true)
    {
        var supplier = Supplier("Supplier " + Guid.NewGuid().ToString("N")[..6]);
        var order = _svc.Create(new PurchaseOrderCreateRequest(null, supplier, locationId, null, null, 0m, 0m, null), All, Buyer);
        order = _svc.AddLine(order.Id, new PurchaseOrderLineRequest(productId, quantity, unitCost), All);
        return markOrdered ? _svc.MarkOrdered(order.Id, All) : order;
    }

    private int Supplier(string name) => _svc.SaveSupplier(null, new SupplierRequest(name, null, null, null, null, null)).Id;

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

    private int Product(string name, ProductCategory category = ProductCategory.Box, string? upc = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = CardGame.Mtg, Category = category, Name = name, SetCode = "TST", SetName = "Test", Upc = upc };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private void Lot(int productId, int locationId, int quantity, bool missing = false)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Lots.Add(new InventoryLot { ProductId = productId, Quantity = quantity, LocationId = locationId, UnitCost = 1m, IsMissing = missing });
        ctx.SaveChanges();
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
