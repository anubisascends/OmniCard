using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Fakes;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CustomerHolds;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web;

/// <summary>Customer buy lists and holds: cards coming in are flagged for the customers waiting, held copies are
/// reserved, holds are confirmed, contacted, extended, fulfilled or released (and the copies cascade to the next
/// customer), and holds on copies that left stock are cancelled.</summary>
public class CustomerHoldServiceTests : IDisposable
{
    private static readonly SiteAccess All = SiteAccess.Unrestricted;

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Settings _settings = new();
    private readonly MutableClock _clock = new(new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));
    private readonly SellableStockService _stock;
    private readonly CustomerHoldService _holds;

    public CustomerHoldServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        var factory = new Factory(_opts);
        _stock = new SellableStockService(factory);
        _holds = new CustomerHoldService(factory, _settings, _stock, NullLogger<CustomerHoldService>.Instance, _clock);
    }

    public void Dispose() => _conn.Dispose();

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    // ── Requests ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Add_MergesTheSameCardAskedForTheSameWay()
    {
        var ann = Customer("Ann");
        var first = Want(ann, "Lightning Bolt", desired: 2);
        var again = Want(ann, "Lightning Bolt", desired: 1);
        var foil = Want(ann, "Lightning Bolt", finish: "Foil");

        Assert.True(again.Merged);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(3, again.DesiredQuantity);
        Assert.NotEqual(first.Id, foil.Id);
        Assert.Equal(2, _holds.Items(ann, null, closed: false).Items.Count);
    }

    // ── OmniCard Personal ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Personal_LetsOldHoldsGo_KeepsTheRequests_AndHoldsNothingNew()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", desired: 2);
        var box = Location("Box");
        var lot = Lot(Card("Lightning Bolt"), box, 1);
        Assert.Single(_holds.MatchNewLots([lot]));
        Assert.Equal(0, _stock.Available(lot));

        var personal = new CustomerHoldService(new Factory(_opts), _settings, _stock, NullLogger<CustomerHoldService>.Instance, _clock,
            new OmniCard.Web.Data.AppEdition(OmniCard.Web.Data.Edition.Personal));
        Assert.Equal(1, personal.ReleaseAll());
        Assert.Equal(0, personal.ReleaseAll());

        Assert.Equal(1, _stock.Available(lot));
        Assert.Equal(("Active", 0), (ItemOf(ann).Status, ItemOf(ann).HeldQuantity));
        Assert.Empty(personal.MatchNewLots([Lot(Card("Lightning Bolt"), box, 1)]));
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(CustomerHoldStatus.Released, ctx.CustomerBuyListMatches.Single().Status);
    }

    // ── Matching cards coming in ─────────────────────────────────────────────────────────────────

    [Fact]
    public void NewLots_AreFlaggedForTheCustomerWaiting_AndTheCopiesAreReserved()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt");
        var box = Location("Box");
        var lot = Lot(Card("Lightning Bolt", "bolt-2xm"), box, 3);

        var flagged = _holds.MatchNewLots([lot]);

        var hold = Assert.Single(flagged);
        Assert.Equal(("Ann", 1, "PendingHold", "Box"), (hold.CustomerName, hold.Quantity, hold.Status, hold.LocationName));
        Assert.Equal(2, _stock.Available(lot));
        Assert.Equal("PartiallyMatched", ItemOf(ann).Status);
        // Matching the same lot again doesn't hold another copy: the request is satisfied.
        Assert.Empty(_holds.MatchNewLots([lot]));
    }

    [Fact]
    public void ASlab_IsNotHeldForSomeoneWantingTheCard()
    {
        Want(Customer("Ann"), "Lightning Bolt");
        Assert.Empty(_holds.MatchNewLots([_opts.Slab(Lot(Card("Lightning Bolt"), Location("Case"), 1))]));
    }

    [Fact]
    public void ASlab_IsHeldForARequestThatTakesSlabs_WhateverItsCondition()
    {
        var ann = Customer("Ann");
        var item = Want(ann, "Lightning Bolt", desired: 2, slabs: true);
        Assert.True(item.IncludeSlabs);
        Assert.NotEqual(item.Id, Want(Customer("Bob"), "Lightning Bolt", priority: "Grail").Id); // raw copies only: never asked
        _holds.Update(item.Id, new CustomerBuyListItemUpdateRequest
            { IncludeSlabs = true, MinCondition = "NM", MaxPrice = 1m, DesiredQuantity = 2 }, All, "staff");

        var lot = _opts.Slab(Lot(Card("Lightning Bolt"), Location("Case"), 1));
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Lots.Where(l => l.Id == lot).ExecuteUpdate(u => u.SetProperty(l => l.Condition, "HP"));

        var stock = Assert.Single(_holds.StockFor(item.Id, All));
        Assert.Equal(("Lightning Bolt (PSA 10 #12345678)", (string?)null), (stock.Name, stock.Condition));

        var hold = Assert.Single(_holds.MatchNewLots([lot]));
        Assert.Equal((item.Id, "Lightning Bolt (PSA 10 #12345678)", (decimal?)null), (hold.ItemId, hold.Name, hold.UnitPrice));
        Assert.Equal(0, _stock.Available(lot));
    }

    [Fact]
    public void ExactPrinting_IgnoresOtherPrintings()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", cardId: "bolt-m10", exact: true);
        var box = Location("Box");
        var other = Lot(Card("Lightning Bolt", "bolt-2xm"), box, 1);
        var same = Lot(Card("Lightning Bolt", "bolt-m10"), box, 1);

        Assert.Empty(_holds.MatchNewLots([other]));
        Assert.Single(_holds.MatchNewLots([same]));
    }

    [Fact]
    public void PartialQuantities_HoldWhatCame_AndKeepTheRestWanted()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", desired: 4);
        var box = Location("Box");

        Assert.Equal(2, _holds.MatchNewLots([Lot(Card("Lightning Bolt"), box, 2)]).Sum(h => h.Quantity));
        var item = ItemOf(ann);
        Assert.Equal(("PartiallyMatched", 2), (item.Status, item.HeldQuantity));

        Assert.Equal(2, _holds.MatchNewLots([Lot(Card("Lightning Bolt"), box, 5)]).Sum(h => h.Quantity));
        Assert.Equal(4, ItemOf(ann).HeldQuantity);
    }

    [Fact]
    public void SeveralCustomers_GetCopiesByPriority_ThenFirstComeFirstServed()
    {
        var early = Customer("Early");
        var late = Customer("Late");
        var vip = Customer("VIP");
        Want(early, "Lightning Bolt");
        _clock.Advance(TimeSpan.FromHours(1));
        Want(late, "Lightning Bolt");
        _clock.Advance(TimeSpan.FromHours(1));
        Want(vip, "Lightning Bolt", priority: "Grail");
        var box = Location("Box");

        Assert.Equal("VIP", Assert.Single(_holds.MatchNewLots([Lot(Card("Lightning Bolt"), box, 1)])).CustomerName);
        Assert.Equal("Early", Assert.Single(_holds.MatchNewLots([Lot(Card("Lightning Bolt"), box, 1)])).CustomerName);
        Assert.Equal("Late", Assert.Single(_holds.MatchNewLots([Lot(Card("Lightning Bolt"), box, 1)])).CustomerName);
    }

    [Fact]
    public void ListedCopies_AndCopiesOnOrders_AreNotHeld()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", desired: 5);
        var lot = Lot(Card("Lightning Bolt"), Location("Box"), 3);
        List(lot, 1);
        OrderLine(lot, 1);

        Assert.Equal(1, Assert.Single(_holds.MatchNewLots([lot])).Quantity);
    }

    // ── The hold window ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Confirm_StartsTheWindow_AndContactKeepsIt()
    {
        _settings.Value = new CustomerHoldSettings { DefaultHoldHours = 48, TimerStartsOn = HoldTimerStart.OnHold };
        var hold = FlagOne();

        var held = Assert.Single(_holds.Confirm(new CustomerHoldConfirmRequest([hold.Id]), All, "staff").Holds);
        Assert.Equal(("OnHold", Now.AddHours(48)), (held.Status, held.HoldExpiresAt));

        _clock.Advance(TimeSpan.FromHours(10));
        var told = Assert.Single(_holds.Contact(new CustomerHoldContactRequest([hold.Id], "Left voicemail"), All).Holds);
        Assert.Equal(("Contacted", "Left voicemail", 1), (told.Status, told.ContactNote, told.ContactCount));
        Assert.Equal(Now.AddHours(38), told.HoldExpiresAt);
    }

    [Fact]
    public void TimerStartingOnContact_NeverExpiresBeforeTheCustomerIsTold()
    {
        _settings.Value = new CustomerHoldSettings { DefaultHoldHours = 24, TimerStartsOn = HoldTimerStart.OnContacted, AutoReleaseExpired = true };
        var hold = FlagOne();
        _holds.Confirm(new CustomerHoldConfirmRequest([hold.Id]), All, "staff");

        _clock.Advance(TimeSpan.FromDays(30));
        Assert.Equal(0, _holds.Sweep());
        var told = Assert.Single(_holds.Contact(new CustomerHoldContactRequest([hold.Id]), All).Holds);
        Assert.Equal(Now.AddHours(24), told.HoldExpiresAt);

        _clock.Advance(TimeSpan.FromHours(25));
        Assert.Equal(1, _holds.Sweep());
        Assert.Equal("Released", HoldsOf(hold.CustomerId, history: true).Single().Status);
    }

    [Fact]
    public void ConfirmWithATime_AndExtend_SetTheExpiryByHand()
    {
        _settings.Value = new CustomerHoldSettings { DefaultHoldHours = 48 };
        var hold = FlagOne();
        var friday = Now.AddDays(3);

        Assert.Equal(friday, Assert.Single(_holds.Confirm(new CustomerHoldConfirmRequest([hold.Id], friday), All, "staff").Holds).HoldExpiresAt);
        var longer = Assert.Single(_holds.Extend(new CustomerHoldExtendRequest([hold.Id], Hours: 24), All).Holds);
        Assert.Equal((friday.AddHours(24), true), (longer.HoldExpiresAt, longer.ExpiresSetByHand));

        Assert.Equal(400, Assert.Throws<CustomerHoldException>(() =>
            _holds.Extend(new CustomerHoldExtendRequest([hold.Id], Until: Now.AddHours(-1)), All)).StatusCode);
    }

    [Fact]
    public void ExpiredHolds_StayFlagged_UnlessAutoReleaseIsOn()
    {
        _settings.Value = new CustomerHoldSettings { DefaultHoldHours = 1 };
        var hold = FlagOne();
        _holds.Confirm(new CustomerHoldConfirmRequest([hold.Id]), All, "staff");
        _clock.Advance(TimeSpan.FromHours(2));

        Assert.Equal(0, _holds.Sweep());
        var shown = Assert.Single(_holds.Holds(All, null, null, history: false));
        Assert.True(shown.Expired);
        Assert.Equal(1, _holds.Count(All, null).Expired);
    }

    // ── Release and cascade ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void Release_OffersTheCopyToTheNextCustomer_NeverTheSameOneAgain()
    {
        var first = Customer("First");
        var second = Customer("Second");
        Want(first, "Lightning Bolt");
        _clock.Advance(TimeSpan.FromMinutes(1));
        Want(second, "Lightning Bolt");
        var lot = Lot(Card("Lightning Bolt"), Location("Box"), 1);
        var hold = Assert.Single(_holds.MatchNewLots([lot]));
        Assert.Equal("First", hold.CustomerName);

        var result = _holds.Release(new CustomerHoldReleaseRequest([hold.Id], "Declined"), All, "staff");

        Assert.Equal("Released", Assert.Single(result.Holds).Status);
        var next = Assert.Single(result.CustomerHolds);
        Assert.Equal(("Second", "PendingHold"), (next.CustomerName, next.Status));
        // First still wants the card, but not this copy.
        Assert.Equal("Active", ItemOf(first).Status);
        var nextRelease = _holds.Release(new CustomerHoldReleaseRequest([next.Id]), All, "staff");
        Assert.Empty(nextRelease.CustomerHolds);
        Assert.Equal(1, _stock.Available(lot));
    }

    [Fact]
    public void Release_StopWanting_CancelsTheRequest_AndItsOtherHolds()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", desired: 2);
        var box = Location("Box");
        var a = Assert.Single(_holds.MatchNewLots([Lot(Card("Lightning Bolt"), box, 1)]));
        Assert.Single(_holds.MatchNewLots([Lot(Card("Lightning Bolt"), box, 1)]));

        _holds.Release(new CustomerHoldReleaseRequest([a.Id], StopWanting: true), All, "staff");

        Assert.Equal("Cancelled", ItemOf(ann, closed: true).Status);
        Assert.Empty(_holds.Holds(All, null, ann, history: false));
    }

    // ── Fulfilling ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Fulfill_WithAnOrder_PutsTheCopiesOnAnOpenOrder_AndCountsThemHad()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", desired: 2);
        var lot = Lot(Card("Lightning Bolt"), Location("Box"), 2);
        var holds = _holds.MatchNewLots([lot]);

        var result = _holds.Fulfill(new CustomerHoldFulfillRequest(holds.Select(h => h.Id).ToList()), All, "staff");

        var orderId = Assert.Single(result.OrderIds);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var order = ctx.Orders.Single(o => o.Id == orderId);
            Assert.Equal((ann, OrderStatus.Created, SalesChannel.Manual, Site.DefaultSiteId), (order.CustomerId, order.Status, order.Channel, order.SiteId));
            Assert.Equal(2, ctx.OrderLines.Where(l => l.OrderId == orderId).Sum(l => l.Quantity));
        }
        var item = ItemOf(ann, closed: true);
        Assert.Equal(("Fulfilled", 2, 0), (item.Status, item.FulfilledQuantity, item.HeldQuantity));
        // The order reserves the copies now.
        Assert.Equal(0, _stock.Available(lot));
    }

    [Fact]
    public void Fulfill_WithoutAnOrder_EndsTheHold_AndFreesTheCopies()
    {
        var hold = FlagOne(out var lot);
        _holds.Fulfill(new CustomerHoldFulfillRequest([hold.Id], CreateOrder: false), All, "staff");
        Assert.Equal(1, _stock.Available(lot));
        Assert.Equal(409, Assert.Throws<CustomerHoldException>(() =>
            _holds.Release(new CustomerHoldReleaseRequest([hold.Id]), All, "staff")).StatusCode);
    }

    // ── Copies leaving stock ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void HoldsOnCopiesThatLeftStock_AreCancelled_OrShrunk()
    {
        var ann = Customer("Ann");
        var bob = Customer("Bob");
        Want(ann, "Lightning Bolt", desired: 2);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Want(bob, "Lightning Bolt");
        var lot = Lot(Card("Lightning Bolt"), Location("Box"), 3);
        Assert.Equal(3, _holds.MatchNewLots([lot]).Sum(h => h.Quantity));

        // Two copies sold some other way: the newest hold (Bob's) goes first, then Ann's shrinks.
        SetQuantity(lot, 1);
        var left = _holds.Holds(All, null, null, history: false);
        var only = Assert.Single(left);
        Assert.Equal(("Ann", 1), (only.CustomerName, only.Quantity));
        Assert.Equal("Cancelled", _holds.Holds(All, null, bob, history: true).Single().Status);

        // The lot is deleted outright: nothing crashes, the hold is cancelled.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Where(l => l.Id == lot).ExecuteDelete();
        }
        Assert.Empty(_holds.Holds(All, null, null, history: false));
        Assert.Equal("Active", ItemOf(ann).Status);
    }

    [Fact]
    public void HeldCopies_CantBeListed()
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", desired: 2);
        var lot = Lot(Card("Lightning Bolt"), Location("Box"), 3);
        var hold = Assert.Single(_holds.MatchNewLots([lot]));
        var listings = new ListingService(new Factory(_opts), new Moq.Mock<ISalesSettingsService>().Object);

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => listings.ListForSaleSplitting(lot, SalesChannel.Manual, 1m, 2));
        Assert.Contains("held for a customer", refused.Message);
        Assert.Equal(0, listings.ListForSale([lot], SalesChannel.Manual, 1m, 2));
        Assert.NotEqual(0, listings.ListForSaleSplitting(lot, SalesChannel.Manual, 1m, 1));
        Assert.Equal("PendingHold", hold.Status);
    }

    // ── Stock already on hand ────────────────────────────────────────────────────────────────────

    [Fact]
    public void StockFor_AndHoldStock_HoldCopiesAlreadyOnHand()
    {
        var box = Location("Box");
        var bolt = Lot(Card("Lightning Bolt", "bolt-a"), box, 2);
        Lot(Card("Lightning Bolt", "bolt-b", foil: true), box, 1);
        Lot(Card("Shock"), box, 1);
        var ann = Customer("Ann");
        var item = Want(ann, "Lightning Bolt", desired: 3, finish: "NonFoil");

        var stock = _holds.StockFor(item.Id, All);
        Assert.Equal([(bolt, 2)], stock.Select(s => (s.LotId, s.FreeCopies)));

        var held = _holds.HoldStock(item.Id, new CustomerHoldStockRequest(), All, "staff");
        var hold = Assert.Single(held.Holds);
        Assert.Equal(("OnHold", 2), (hold.Status, hold.Quantity));
        Assert.Empty(_holds.StockFor(item.Id, All));
    }

    // ── Moving to the hold location ──────────────────────────────────────────────────────────────

    [Fact]
    public void Confirm_CanMoveTheHeldCopiesToTheHoldLocation_SplittingTheLot()
    {
        var box = Location("Box");
        var shelf = Location("Holds shelf");
        _settings.Value = new CustomerHoldSettings { SiteHoldLocationIds = { [Site.DefaultSiteId] = shelf } };
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt");
        var lot = Lot(Card("Lightning Bolt"), box, 3);
        var hold = Assert.Single(_holds.MatchNewLots([lot]));

        var moved = Assert.Single(_holds.Confirm(new CustomerHoldConfirmRequest([hold.Id], MoveToHoldLocation: true), All, "staff").Holds);

        Assert.Equal("Holds shelf", moved.LocationName);
        Assert.NotEqual(lot, moved.LotId);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(2, ctx.Lots.Single(l => l.Id == lot).Quantity);
        Assert.Equal((1, shelf), (ctx.Lots.Single(l => l.Id == moved.LotId).Quantity, ctx.Lots.Single(l => l.Id == moved.LotId).LocationId));
        Assert.Equal(1, StockAvailability.CustomerHeldCopies(ctx).GetValueOrDefault(moved.LotId));
    }

    // ── Sites ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void HoldsAtASiteTheCallerCantRead_AreHidden_AndCantBeActedOn()
    {
        int shop;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var site = new Site { Name = "Shop" };
            ctx.Sites.Add(site);
            ctx.SaveChanges();
            shop = site.Id;
        }
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt");
        var hold = Assert.Single(_holds.MatchNewLots([Lot(Card("Lightning Bolt"), Location("Shop box", shop), 1)]));
        var homeOnly = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel>());
        var readShop = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [shop] = SiteAccessLevel.Read });

        Assert.Empty(_holds.Holds(homeOnly, null, null, history: false));
        Assert.False(Assert.Single(_holds.Holds(readShop, null, null, history: false)).CanWrite);
        Assert.Equal(403, Assert.Throws<CustomerHoldException>(() =>
            _holds.Confirm(new CustomerHoldConfirmRequest([hold.Id]), readShop, "staff")).StatusCode);
        Assert.Equal(0, _holds.Count(homeOnly, null).Pending);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────

    private CustomerHoldDto FlagOne() => FlagOne(out _);

    private CustomerHoldDto FlagOne(out int lot, int copies = 1)
    {
        var ann = Customer("Ann");
        Want(ann, "Lightning Bolt", desired: copies);
        lot = Lot(Card("Lightning Bolt"), Location("Box"), copies);
        return _holds.MatchNewLots([lot]).Single();
    }

    private IReadOnlyList<CustomerHoldDto> HoldsOf(int customerId, bool history) => _holds.Holds(All, null, customerId, history);

    private CustomerBuyListItemDto ItemOf(int customerId, bool closed = false) =>
        _holds.Items(customerId, null, closed).Items.Single();

    private CustomerBuyListItemDto Want(int customerId, string name, string cardId = "bolt-m10", bool exact = false, int desired = 1,
        string finish = "Any", string priority = "Normal", bool slabs = false) =>
        _holds.Add(new CustomerBuyListItemCreateRequest
        {
            CustomerId = customerId,
            Game = "Mtg",
            Name = name,
            GameCardId = cardId,
            MatchSpecificity = exact ? "ExactPrinting" : "AnyPrinting",
            DesiredQuantity = desired,
            Finish = finish,
            Priority = priority,
            IncludeSlabs = slabs,
        }, "staff");

    private int Customer(string name)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new Customer { Name = name, Email = $"{name.ToLowerInvariant()}@example.com" };
        ctx.Customers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int Location(string name, int siteId = Site.DefaultSiteId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var c = new StorageContainer { Name = name, ContainerType = ContainerType.Box, SiteId = siteId };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private int Card(string name, string? cardId = null, bool foil = false)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var p = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Single, Name = name, SetCode = "TST",
            GameCardId = cardId ?? Guid.NewGuid().ToString(), Foil = foil,
        };
        ctx.Products.Add(p);
        ctx.SaveChanges();
        return p.Id;
    }

    private int Lot(int productId, int locationId, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var lot = new InventoryLot { ProductId = productId, Quantity = quantity, LocationId = locationId, Condition = "NM" };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private void SetQuantity(int lotId, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Lots.Where(l => l.Id == lotId).ExecuteUpdate(u => u.SetProperty(l => l.Quantity, quantity));
    }

    private void List(int lotId, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Listings.Add(new Listing { LotId = lotId, Channel = SalesChannel.Manual, Status = ListingStatus.Listed, ListedPrice = 1m, Quantity = quantity });
        ctx.SaveChanges();
    }

    private void OrderLine(int lotId, int quantity)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var customer = new Customer { Name = "Someone" };
        ctx.Customers.Add(customer);
        ctx.SaveChanges();
        var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Manual, Status = OrderStatus.Created, SiteId = Site.DefaultSiteId };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.OrderLines.Add(new OmniCard.Shared.Sales.OrderLine { OrderId = order.Id, LotId = lotId, Quantity = quantity, NameSnapshot = "Bolt" });
        ctx.SaveChanges();
    }

    private sealed class Settings : ICustomerHoldSettingsService
    {
        public CustomerHoldSettings Value { get; set; } = new();
        public CustomerHoldSettings Get() => Value;
        public void Save(CustomerHoldSettings settings) => Value = settings;
    }

    private sealed class MutableClock(DateTime start) : TimeProvider
    {
        private DateTime _now = start;
        public void Advance(TimeSpan by) => _now += by;
        public override DateTimeOffset GetUtcNow() => new(_now);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
