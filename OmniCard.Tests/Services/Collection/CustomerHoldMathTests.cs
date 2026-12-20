using OmniCard.Collection.CustomerHolds;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.CustomerHolds;

namespace OmniCard.Tests.Services.Collection;

/// <summary>The pure rules of holding cards for customers: which requests take a copy, who gets it first, how many
/// each still wants, and the hold window.</summary>
public class CustomerHoldMathTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    private static CustomerBuyListItem Item(int id, string name = "Lightning Bolt", string cardId = "bolt-m10",
        CustomerBuyListMatchSpecificity spec = CustomerBuyListMatchSpecificity.AnyPrinting, int desired = 1,
        BuyListPriority priority = BuyListPriority.Normal, DateTime? created = null, int customer = 0) => new()
    {
        Id = id,
        CustomerId = customer == 0 ? id : customer,
        Game = CardGame.Mtg,
        Name = name,
        MatchName = BuyListMatcher.BaseName(name),
        GameCardId = cardId,
        MatchSpecificity = spec,
        DesiredQuantity = desired,
        Priority = priority,
        // A lower id is the older request unless the test says otherwise.
        CreatedAt = created ?? Now.AddDays(-30).AddMinutes(id),
    };

    private static HoldCandidate Copy(int lotId, string name = "Lightning Bolt", string cardId = "bolt-m10", int free = 1,
        bool foil = false, string? condition = "NM", int site = 1, decimal? price = null) =>
        new(lotId, CardGame.Mtg, cardId, name, foil, condition, site, free, price);

    private static readonly IReadOnlySet<(int, int)> NoneDeclined = new HashSet<(int, int)>();

    // ── Which requests take a copy ───────────────────────────────────────────────────────────────

    [Fact]
    public void AnyPrinting_TakesEveryPrintingOfTheName_ExactPrinting_OnlyItsOwn()
    {
        var any = Item(1);
        var exact = Item(2, spec: CustomerBuyListMatchSpecificity.ExactPrinting);
        var otherPrinting = Copy(10, "Lightning Bolt", "bolt-2xm");
        var samePrinting = Copy(11, "Lightning Bolt", "bolt-m10");

        Assert.True(CustomerHoldMath.Takes(any, otherPrinting, Now));
        Assert.True(CustomerHoldMath.Takes(any, samePrinting, Now));
        Assert.False(CustomerHoldMath.Takes(exact, otherPrinting, Now));
        Assert.True(CustomerHoldMath.Takes(exact, samePrinting, Now));
        Assert.False(CustomerHoldMath.Takes(any, Copy(12, "Shock", "shock-m19"), Now));
        // TCGplayer-style printing details in the name don't matter for any printing.
        Assert.True(CustomerHoldMath.Takes(any, Copy(13, "Lightning Bolt (Borderless)", "bolt-x"), Now));
    }

    [Fact]
    public void Finish_Condition_Price_Site_AndGame_AllFilter()
    {
        var foilOnly = Item(1);
        foilOnly.Finish = CustomerBuyListFinish.Foil;
        Assert.False(CustomerHoldMath.Takes(foilOnly, Copy(1), Now));
        Assert.True(CustomerHoldMath.Takes(foilOnly, Copy(1, foil: true), Now));

        var nonFoil = Item(2);
        nonFoil.Finish = CustomerBuyListFinish.NonFoil;
        Assert.False(CustomerHoldMath.Takes(nonFoil, Copy(1, foil: true), Now));

        var lpOrBetter = Item(3);
        lpOrBetter.MinCondition = "LP";
        Assert.True(CustomerHoldMath.Takes(lpOrBetter, Copy(1, condition: "NM"), Now));
        Assert.True(CustomerHoldMath.Takes(lpOrBetter, Copy(1, condition: "Lightly Played"), Now));
        Assert.False(CustomerHoldMath.Takes(lpOrBetter, Copy(1, condition: "MP"), Now));
        // An unknown condition is left to staff.
        Assert.True(CustomerHoldMath.Takes(lpOrBetter, Copy(1, condition: "Graded 9"), Now));

        var budget = Item(4);
        budget.MaxPrice = 2m;
        Assert.True(CustomerHoldMath.Takes(budget, Copy(1, price: 1.5m), Now));
        Assert.False(CustomerHoldMath.Takes(budget, Copy(1, price: 3m), Now));
        Assert.True(CustomerHoldMath.Takes(budget, Copy(1, price: null), Now));

        var shopOnly = Item(5);
        shopOnly.SiteId = 2;
        Assert.False(CustomerHoldMath.Takes(shopOnly, Copy(1, site: 1), Now));
        Assert.True(CustomerHoldMath.Takes(shopOnly, Copy(1, site: 2), Now));

        Assert.False(CustomerHoldMath.Takes(Item(6), Copy(1) with { Game = CardGame.Pokemon }, Now));
    }

    [Fact]
    public void ClosedOrLapsedRequests_TakeNothing()
    {
        var fulfilled = Item(1);
        fulfilled.Status = CustomerBuyListItemStatus.Fulfilled;
        var cancelled = Item(2);
        cancelled.Status = CustomerBuyListItemStatus.Cancelled;
        var lapsed = Item(3);
        lapsed.ExpiresAt = Now.AddMinutes(-1);
        var partly = Item(4);
        partly.Status = CustomerBuyListItemStatus.PartiallyMatched;

        Assert.False(CustomerHoldMath.Takes(fulfilled, Copy(1), Now));
        Assert.False(CustomerHoldMath.Takes(cancelled, Copy(1), Now));
        Assert.False(CustomerHoldMath.Takes(lapsed, Copy(1), Now));
        Assert.True(CustomerHoldMath.Takes(partly, Copy(1), Now));
    }

    // ── Who gets it ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Allocate_GivesCopiesByPriority_ThenOldestRequestFirst()
    {
        var older = Item(1, created: Now.AddDays(-10));
        var newer = Item(2, created: Now.AddDays(-1));
        var grail = Item(3, created: Now, priority: BuyListPriority.Grail);

        var one = CustomerHoldMath.Allocate([Copy(10)], [older, newer, grail], new Dictionary<int, int>(), NoneDeclined, Now);
        Assert.Equal(3, Assert.Single(one).ItemId);

        var three = CustomerHoldMath.Allocate([Copy(10, free: 3)], [newer, older, grail], new Dictionary<int, int>(), NoneDeclined, Now);
        Assert.Equal([3, 1, 2], three.Select(c => c.ItemId));
    }

    [Fact]
    public void Allocate_PartialQuantities_HoldWhatCame_AndCountWhatIsHeldAlready()
    {
        var wantsFour = Item(1, desired: 4);

        var claims = CustomerHoldMath.Allocate([Copy(10, free: 2)], [wantsFour], new Dictionary<int, int>(), NoneDeclined, Now);
        var claim = Assert.Single(claims);
        Assert.Equal((1, 10, 2), (claim.ItemId, claim.LotId, claim.Copies));

        // Two held already, one had before: one more wanted, whatever comes in.
        wantsFour.FulfilledQuantity = 1;
        var more = CustomerHoldMath.Allocate([Copy(11, free: 5)], [wantsFour], new Dictionary<int, int> { [1] = 2 }, NoneDeclined, Now);
        Assert.Equal(1, Assert.Single(more).Copies);

        // Satisfied: nothing more.
        Assert.Empty(CustomerHoldMath.Allocate([Copy(12, free: 5)], [wantsFour], new Dictionary<int, int> { [1] = 3 }, NoneDeclined, Now));
    }

    [Fact]
    public void Allocate_NeverGivesOneCopyTwice_AndSpreadsALotOverTheQueue()
    {
        var a = Item(1, desired: 2);
        var b = Item(2, desired: 2);
        var claims = CustomerHoldMath.Allocate([Copy(10, free: 3)], [a, b], new Dictionary<int, int>(), NoneDeclined, Now);
        Assert.Equal(3, claims.Sum(c => c.Copies));
        Assert.Equal(2, claims.Single(c => c.ItemId == 1).Copies);
        Assert.Equal(1, claims.Single(c => c.ItemId == 2).Copies);
    }

    [Fact]
    public void Allocate_SkipsARequestThatDeclinedThisLot_ButOffersItOtherLots()
    {
        var first = Item(1);
        var second = Item(2);
        var declined = new HashSet<(int, int)> { (1, 10) };

        var claim = Assert.Single(CustomerHoldMath.Allocate([Copy(10)], [first, second], new Dictionary<int, int>(), declined, Now));
        Assert.Equal(2, claim.ItemId);
        Assert.Equal(1, Assert.Single(CustomerHoldMath.Allocate([Copy(11)], [first, second], new Dictionary<int, int>(), declined, Now)).ItemId);
    }

    [Fact]
    public void StatusOf_FollowsWhatWasHadAndIsHeld()
    {
        var item = Item(1, desired: 4);
        Assert.Equal(CustomerBuyListItemStatus.Active, CustomerHoldMath.StatusOf(item, 0));
        Assert.Equal(CustomerBuyListItemStatus.PartiallyMatched, CustomerHoldMath.StatusOf(item, 2));
        item.FulfilledQuantity = 4;
        Assert.Equal(CustomerBuyListItemStatus.Fulfilled, CustomerHoldMath.StatusOf(item, 0));
        item.Status = CustomerBuyListItemStatus.Cancelled;
        Assert.Equal(CustomerBuyListItemStatus.Cancelled, CustomerHoldMath.StatusOf(item, 0));
    }

    // ── The hold window ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Window_StartsOnHold_OrOnContact_OrNever()
    {
        var onHold = new CustomerHoldSettings { DefaultHoldHours = 48, TimerStartsOn = HoldTimerStart.OnHold };
        var onContact = new CustomerHoldSettings { DefaultHoldHours = 48, TimerStartsOn = HoldTimerStart.OnContacted };
        var forever = new CustomerHoldSettings { DefaultHoldHours = 0 };

        Assert.Equal(Now.AddHours(48), CustomerHoldMath.ExpiryOnConfirm(onHold, Now));
        Assert.Null(CustomerHoldMath.ExpiryOnConfirm(onContact, Now));
        Assert.Null(CustomerHoldMath.ExpiryOnConfirm(forever, Now));
        // Staff's own time wins.
        Assert.Equal(Now.AddDays(5), CustomerHoldMath.ExpiryOnConfirm(onContact, Now, Now.AddDays(5)));

        // Starting on contact: an uncontacted hold never expires; contacting starts the window.
        var hold = new CustomerBuyListMatch { Status = CustomerHoldStatus.OnHold };
        Assert.False(CustomerHoldMath.IsExpired(hold, Now.AddYears(1)));
        Assert.Equal(Now.AddHours(48), CustomerHoldMath.ExpiryOnContact(hold, onContact, Now));

        // A time already running, or set by hand, isn't restarted by contacting.
        var running = new CustomerBuyListMatch { Status = CustomerHoldStatus.OnHold, HoldExpiresAt = Now.AddHours(3) };
        Assert.Equal(Now.AddHours(3), CustomerHoldMath.ExpiryOnContact(running, onContact, Now));
        var byHand = new CustomerBuyListMatch { Status = CustomerHoldStatus.OnHold, ExpiresSetByHand = true };
        Assert.Null(CustomerHoldMath.ExpiryOnContact(byHand, onContact, Now));
    }

    [Fact]
    public void Expiry_PendingNeverExpires_HeldExpiresAtItsTime_AndSoonIsFlagged()
    {
        var pending = new CustomerBuyListMatch { Status = CustomerHoldStatus.PendingHold, HoldExpiresAt = Now.AddHours(-1) };
        var held = new CustomerBuyListMatch { Status = CustomerHoldStatus.Contacted, HoldExpiresAt = Now.AddHours(5) };

        Assert.False(CustomerHoldMath.IsExpired(pending, Now));
        Assert.False(CustomerHoldMath.IsExpired(held, Now));
        Assert.True(CustomerHoldMath.IsExpiringSoon(held, Now, TimeSpan.FromHours(12)));
        Assert.False(CustomerHoldMath.IsExpiringSoon(held, Now, TimeSpan.FromHours(2)));
        Assert.True(CustomerHoldMath.IsExpired(held, Now.AddHours(5)));
        Assert.False(CustomerHoldMath.IsExpiringSoon(held, Now.AddHours(6), TimeSpan.FromHours(12)));
    }

    [Fact]
    public void Extend_AddsToTheExpiry_OrToNowWhenItHasPassed()
    {
        var running = new CustomerBuyListMatch { HoldExpiresAt = Now.AddHours(10) };
        var passed = new CustomerBuyListMatch { HoldExpiresAt = Now.AddHours(-10) };
        Assert.Equal(Now.AddHours(34), CustomerHoldMath.Extend(running, Now, TimeSpan.FromHours(24)));
        Assert.Equal(Now.AddHours(24), CustomerHoldMath.Extend(passed, Now, TimeSpan.FromHours(24)));
        Assert.Equal(Now.AddHours(24), CustomerHoldMath.Extend(new CustomerBuyListMatch(), Now, TimeSpan.FromHours(24)));
    }

    [Theory]
    [InlineData("nm", "NM")]
    [InlineData("Lightly Played", "LP")]
    [InlineData("moderately-played", "MP")]
    [InlineData("Damaged", "DMG")]
    [InlineData("", null)]
    [InlineData("whatever", null)]
    public void NormalizeCondition_StoresTheShortForm(string input, string? expected) =>
        Assert.Equal(expected, CustomerHoldMath.NormalizeCondition(input));
}
