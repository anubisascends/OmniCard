using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Open product (the cost of opened copies shared among what came out, contents remembered, undo) and
/// Remove from inventory (gifts and other write-offs at cost, with the audit log).</summary>
public class ProductOpeningServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly ProductOpeningService _openings;
    private readonly InventoryWriteOffService _writeOffs;
    private static readonly SiteAccess All = SiteAccess.Unrestricted;
    private static readonly InventoryActor Me = new(7, "andrew");

    public ProductOpeningServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        var factory = new Factory(_opts);
        var stock = new SellableStockService(factory);
        _openings = new ProductOpeningService(factory, stock);
        _writeOffs = new InventoryWriteOffService(factory, stock);
    }

    public void Dispose() => _conn.Dispose();

    // ── The split ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Math_Even_GivesEveryItemTheSameShare_ToFourPlaces()
    {
        var rows = new[] { new OpeningShareRow(36, 0m) };
        var costs = OpeningMath.UnitCosts(165m, OpeningSplit.Even, rows);
        Assert.Equal(4.5833m, costs[0]);
        Assert.Equal(164.9988m, OpeningMath.Allocated(rows, costs));

        // A box topper among the packs costs the same as a pack when split evenly.
        var mixed = OpeningMath.UnitCosts(148m, OpeningSplit.Even, [new(36, 5m), new(1, 30m)]);
        Assert.Equal([4m, 4m], mixed);
    }

    [Fact]
    public void Math_ByValue_SharesInProportion_AndFallsBackToEvenWithNoValue()
    {
        // 36 packs at $5 + a $30 topper = $210 of value for $147 of cost: 70% each.
        var costs = OpeningMath.UnitCosts(147m, OpeningSplit.ByValue, [new(36, 5m), new(1, 30m)]);
        Assert.Equal([3.5m, 21m], costs);
        Assert.Equal(147m, OpeningMath.Allocated([new(36, 5m), new(1, 30m)], costs));

        Assert.Equal([2m], OpeningMath.UnitCosts(10m, OpeningSplit.ByValue, [new(5, 0m)]));
        Assert.Throws<ArgumentException>(() => OpeningMath.UnitCosts(10m, OpeningSplit.Even, []));
    }

    // ── Opening ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void OpeningADisplay_MakesAPackLotAtItsShare_AndTheDisplayLeavesAtCost()
    {
        var shelf = Location("Sealed shelf");
        var display = Product("TMNT Play Booster Display", ProductCategory.Box, upc: "0195166299999");
        var pack = Product("TMNT Play Booster Pack", ProductCategory.Pack);
        var lot = Lot(display, shelf, quantity: 1, cost: 165m);

        var opening = _openings.Open(Request(lot, 1, [ProductRow(pack, 36, shelf)], remember: true), All, Me);

        Assert.Equal(165m, opening.TotalCost);
        Assert.True(opening.ContentsSaved);
        var output = Assert.Single(opening.Outputs);
        Assert.Equal((36, 4.5833m), (output.Quantity, output.UnitCost));
        Assert.Equal("Sealed shelf", output.LocationName);
        Assert.True(opening.CanUndo);

        using var ctx = new OmniCardDbContext(_opts);
        Assert.False(ctx.Lots.Any(l => l.Id == lot)); // the emptied display lot is gone
        var packLot = Assert.Single(ctx.Lots.Where(l => l.ProductId == pack));
        Assert.Equal((36, 4.5833m, shelf), (packLot.Quantity, packLot.UnitCost!.Value, packLot.LocationId!.Value));
        Assert.Equal("Opened from TMNT Play Booster Display", packLot.Source);

        var open = Assert.Single(ctx.Movements.Where(m => m.Type == MovementType.Open));
        Assert.Equal((display, 1, 165m, opening.Id), (open.ProductId, open.Quantity, open.UnitValue!.Value, open.OpeningId!.Value));
        var acquire = Assert.Single(ctx.Movements.Where(m => m.Type == MovementType.Acquire));
        Assert.Equal((packLot.Id, 36, opening.Id), (acquire.LotId!.Value, acquire.Quantity, acquire.OpeningId!.Value));

        // The next display of the same product is filled in: 36 packs per display.
        var next = _openings.Product(display, null);
        var row = Assert.Single(next.Contents);
        Assert.Equal(("Product", pack, 36), (row.Kind, row.ProductId, row.Quantity));
        // The barcode finds it, leading zero or not.
        Assert.Equal(display, Assert.Single(_openings.Find("195166299999", null)).Id);
    }

    [Fact]
    public void OpeningAPack_IntoCardsToScan_MakesNoLot_AndSaysWhatEachCardCost()
    {
        var pack = Product("TMNT Play Booster Pack", ProductCategory.Pack);
        var lot = Lot(pack, Location("Packs"), quantity: 10, cost: 5m);

        var opening = _openings.Open(Request(lot, 1, [new OpenProductRowRequest("Cards", null, 14, null, null, null)]), All, Me);

        Assert.Equal((14, 0.3571m), (opening.Cards, opening.CardUnitCost!.Value));
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(9, ctx.Lots.Single(l => l.Id == lot).Quantity);
        Assert.Single(ctx.Lots); // nothing new
    }

    [Fact]
    public void OpeningSeveral_SharesTheirCost_AndRemembersContentsPerCopy()
    {
        var display = Product("Display", ProductCategory.Box);
        var pack = Product("Pack", ProductCategory.Pack);
        var lot = Lot(display, Location("Shelf"), quantity: 4, cost: 100m);

        var opening = _openings.Open(Request(lot, 2, [ProductRow(pack, 72, null)], remember: true), All, Me);

        Assert.Equal(200m, opening.TotalCost);
        Assert.Equal(2.7778m, opening.Outputs[0].UnitCost);
        Assert.Equal(36, Assert.Single(_openings.Product(display, null).Contents).Quantity);

        // Two displays short a pack (71) don't divide per display: the saved contents stay as they were.
        var short1 = _openings.Open(Request(lot, 2, [ProductRow(pack, 71, null)], remember: true), All, Me);
        Assert.False(short1.ContentsSaved);
        Assert.Equal(36, Assert.Single(_openings.Product(display, null).Contents).Quantity);
        Assert.Equal(2.8169m, short1.Outputs[0].UnitCost);
    }

    [Fact]
    public void Opening_ByValue_UsesTheValuesGiven()
    {
        var display = Product("Display", ProductCategory.Box);
        var pack = Product("Pack", ProductCategory.Pack);
        var topper = Product("Box topper", ProductCategory.Other);
        var lot = Lot(display, Location("Shelf"), quantity: 2, cost: 147m);

        var opening = _openings.Open(new OpenProductRequest(lot, 1, null, "ByValue",
            [new("Product", pack, 36, null, null, 5m), new("Product", topper, 1, null, null, 30m)], false, null), All, Me);

        Assert.Equal([3.5m, 21m], opening.Outputs.Select(o => o.UnitCost));
        var missing = Assert.Throws<InventoryActionException>(() => _openings.Open(new OpenProductRequest(lot, 1, null, "ByValue",
            [new("Product", pack, 36, null, null, null)], false, null), All, Me));
        Assert.Equal(400, missing.StatusCode);
    }

    [Fact]
    public void Opening_RefusesReservedOrListedCopies_SinglesAndRowsThatDontFit()
    {
        var display = Product("Display", ProductCategory.Box);
        var pack = Product("Pack", ProductCategory.Pack);
        var lot = Lot(display, Location("Shelf"), quantity: 2, cost: 100m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing { LotId = lot, Channel = SalesChannel.Manual, Status = ListingStatus.Listed, ListedPrice = 150m, Quantity = 1 });
            ctx.SaveChanges();
        }

        var tooMany = Assert.Throws<InventoryActionException>(() => _openings.Open(Request(lot, 2, [ProductRow(pack, 72, null)]), All, Me));
        Assert.Equal(409, tooMany.StatusCode);
        Assert.Contains("listed for sale", tooMany.Message);
        Assert.Equal(1, _openings.Product(display, null).Lots.Single().Free);

        // A location fixed to another game can't take the packs.
        var pokemonBox = Location("Pokémon box", CardGame.Pokemon);
        var wrongGame = Assert.Throws<InventoryActionException>(() => _openings.Open(Request(lot, 1, [ProductRow(pack, 36, pokemonBox)]), All, Me));
        Assert.Equal(409, wrongGame.StatusCode);

        var single = Product("Lightning Bolt", ProductCategory.Single);
        var singleLot = Lot(single, Location("Binder"), 1, 1m);
        Assert.Equal(400, Assert.Throws<InventoryActionException>(() => _openings.Open(Request(singleLot, 1, [ProductRow(pack, 1, null)]), All, Me)).StatusCode);

        // Nothing was changed by the refusals.
        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(2, check.Lots.Single(l => l.Id == lot).Quantity);
        Assert.Empty(check.ProductOpenings);
    }

    [Fact]
    public void Opening_CopiesWithNoCost_TakeTheCostTyped()
    {
        var display = Product("Display", ProductCategory.Box);
        var pack = Product("Pack", ProductCategory.Pack);
        var lot = Lot(display, Location("Shelf"), quantity: 1, cost: null);

        Assert.Equal(400, Assert.Throws<InventoryActionException>(() => _openings.Open(Request(lot, 1, [ProductRow(pack, 36, null)]), All, Me)).StatusCode);
        var opening = _openings.Open(Request(lot, 1, [ProductRow(pack, 36, null)]) with { UnitCost = 0m }, All, Me);
        Assert.Equal(0m, opening.Outputs[0].UnitCost);
    }

    [Fact]
    public void Opening_AtASiteTheUserCanOnlyRead_IsRefused()
    {
        var other = NewSite("Shop");
        var display = Product("Display", ProductCategory.Box);
        var pack = Product("Pack", ProductCategory.Pack);
        var lot = Lot(display, Location("Shop shelf", siteId: other), quantity: 1, cost: 100m);
        var readOnly = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [other] = SiteAccessLevel.Read });
        var hidden = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel>());

        Assert.Equal(403, Assert.Throws<InventoryActionException>(() => _openings.Open(Request(lot, 1, [ProductRow(pack, 36, null)]), readOnly, Me)).StatusCode);
        Assert.Equal(404, Assert.Throws<InventoryActionException>(() => _openings.Open(Request(lot, 1, [ProductRow(pack, 36, null)]), hidden, Me)).StatusCode);
    }

    // ── Undo ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Undo_PutsTheOpenedCopiesBack_AndRemovesWhatCameOut()
    {
        var shelf = Location("Shelf");
        var display = Product("Display", ProductCategory.Box);
        var pack = Product("Pack", ProductCategory.Pack);
        var lot = Lot(display, shelf, quantity: 1, cost: 165m);
        var opening = _openings.Open(Request(lot, 1, [ProductRow(pack, 36, shelf)]), All, Me);

        var undone = _openings.Undo(opening.Id, All, Me);

        Assert.NotNull(undone.UndoneAt);
        Assert.False(undone.CanUndo);
        using var ctx = new OmniCardDbContext(_opts);
        var back = Assert.Single(ctx.Lots);
        Assert.Equal((display, 1, 165m, shelf), (back.ProductId, back.Quantity, back.UnitCost!.Value, back.LocationId!.Value));
        Assert.DoesNotContain(ctx.Movements, m => m.Type == MovementType.Open);
        Assert.Equal(409, Assert.Throws<InventoryActionException>(() => _openings.Undo(opening.Id, All, Me)).StatusCode);
    }

    [Fact]
    public void Undo_IsRefused_OnceSomethingThatCameOutHasChanged()
    {
        var display = Product("Display", ProductCategory.Box);
        var pack = Product("Pack", ProductCategory.Pack);
        var lot = Lot(display, Location("Shelf"), quantity: 2, cost: 100m);
        var opening = _openings.Open(Request(lot, 1, [ProductRow(pack, 36, null)]), All, Me);

        // One pack is given away.
        _writeOffs.WriteOff(new WriteOffRequest(opening.Outputs[0].LotId!.Value, 1, "Giveaway", null, null, "League prize"), All, Me);

        Assert.False(_openings.History(null).Single().CanUndo);
        Assert.Equal(409, Assert.Throws<InventoryActionException>(() => _openings.Undo(opening.Id, All, Me)).StatusCode);
    }

    // ── Remove from inventory ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Gift_ToACustomer_TakesTheCopiesOutAtCost_WithAnAuditLine()
    {
        var display = Product("TMNT Play Booster Display", ProductCategory.Box, market: 180m);
        var lot = Lot(display, Location("Shelf"), quantity: 2, cost: 150m);
        int customer;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var c = new Customer { Name = "Casey Jones" };
            ctx.Customers.Add(c);
            ctx.SaveChanges();
            customer = c.Id;
        }

        var target = _writeOffs.Target(lot, All);
        Assert.Equal((2, 150m, 180m), (target.Free, target.UnitCost!.Value, target.UnitMarket!.Value));

        // A gift needs a recipient and a reason.
        Assert.Equal(400, Assert.Throws<InventoryActionException>(() => _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Gift", null, null, "Birthday"), All, Me)).StatusCode);
        Assert.Equal(400, Assert.Throws<InventoryActionException>(() => _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Gift", customer, null, " "), All, Me)).StatusCode);

        var gift = _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Gift", customer, null, "Birthday"), All, Me);

        Assert.Equal(("Gift", "Casey Jones", 150m, 180m), (gift.Reason, gift.RecipientName, gift.TotalCost, gift.TotalMarket));
        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(1, check.Lots.Single(l => l.Id == lot).Quantity);
        var movement = Assert.Single(check.Movements.Where(m => m.Type == MovementType.WriteOff));
        Assert.Equal((1, 150m, gift.Id), (movement.Quantity, movement.UnitValue!.Value, movement.WriteOffId!.Value));
        var audit = Assert.Single(check.AuditEvents);
        Assert.Equal((AuditKinds.WriteOff, 150m, customer), (audit.Kind, audit.Amount!.Value, audit.CustomerId!.Value));
        Assert.Contains("Casey Jones", audit.Summary);

        Assert.Single(_writeOffs.ForCustomer(customer, null));
        Assert.Single(_writeOffs.Between(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1), null));
        Assert.Empty(_writeOffs.Between(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1), [NewSite("Elsewhere")]));
    }

    [Fact]
    public void WriteOff_ToAWalkIn_TheLastCopy_RemovesTheLot_AndRefusesListedCopies()
    {
        var display = Product("Display", ProductCategory.Box);
        var lot = Lot(display, Location("Shelf"), quantity: 1, cost: 100m);
        var listed = Lot(display, Location("Case"), quantity: 1, cost: 100m);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing { LotId = listed, Channel = SalesChannel.Manual, Status = ListingStatus.Listed, ListedPrice = 150m });
            ctx.SaveChanges();
        }

        var gift = _writeOffs.WriteOff(new WriteOffRequest(lot, 1, "Gift", null, "Walk-in", "Kid's first box"), All, Me);
        Assert.Equal("Walk-in", gift.RecipientName);
        Assert.Null(gift.CustomerId);
        Assert.Equal(409, Assert.Throws<InventoryActionException>(() => _writeOffs.WriteOff(new WriteOffRequest(listed, 1, "Damaged", null, null, null), All, Me)).StatusCode);

        using var check = new OmniCardDbContext(_opts);
        Assert.False(check.Lots.Any(l => l.Id == lot));
        Assert.True(check.Lots.Any(l => l.Id == listed));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private static OpenProductRequest Request(int lotId, int quantity, IReadOnlyList<OpenProductRowRequest> rows, bool remember = false) =>
        new(lotId, quantity, null, null, rows, remember, null);

    private static OpenProductRowRequest ProductRow(int productId, int quantity, int? locationId) =>
        new("Product", productId, quantity, locationId, null, null);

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

    private int Product(string name, ProductCategory category, string? upc = null, decimal? market = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product { Game = CardGame.Mtg, Category = category, Name = name, SetCode = "TMT", Upc = upc, LastMarketPrice = market };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product.Id;
    }

    private int Lot(int productId, int locationId, int quantity, decimal? cost)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, LocationId = locationId, UnitCost = cost };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
