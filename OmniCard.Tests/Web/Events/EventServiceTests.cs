using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Events;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Events;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Tests.Web.Events;

/// <summary>Store events: seats, waitlists, unpaid reservations and the tickets they are paid on, store credit only when
/// asked for, check-in and release, series, prizes and kits.</summary>
public sealed class EventServiceTests : IDisposable
{
    private static readonly SiteAccess All = SiteAccess.Unrestricted;
    private readonly EventFixture _f = new();
    private readonly int _ann, _bob, _cy;

    public EventServiceTests()
    {
        _ann = _f.Customer("Ann", credit: 100m);
        _bob = _f.Customer("Bob", credit: 5m);
        _cy = _f.Customer("Cy");
    }

    public void Dispose() => _f.Dispose();

    // ── Seats ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AFreeEvent_TakesTheCustomerAtOnce_AndOnlyOnce()
    {
        var id = _f.Event();
        var mine = await _f.SignUp(id, _ann, playerId: " 1234 ");
        Assert.Equal(("Registered", "Unlimited", (decimal?)null), (mine.MyStatus, mine.Availability, mine.TotalWithTax));
        Assert.Equal(("Registered", "Free", "1234", "Kiosk", null), Row(_f.Reg(id, _ann)));

        var again = await Assert.ThrowsAsync<EventException>(() => _f.SignUp(id, _ann));
        Assert.Equal((409, "already"), (again.StatusCode, again.Code));
        // The player id comes back at the next event of the same game.
        _f.Event(inHours: 72);
        Assert.All(_f.Events.ForKiosk(Site.DefaultSiteId, _ann), e => Assert.Equal("1234", e.LastPlayerId));

        static (string, string, string?, string, int?) Row(EventRegistrationDto r) => (r.Status, r.PaymentStatus, r.PlayerId, r.Source, r.OrderId);
    }

    [Fact]
    public async Task AnUnlimitedEvent_NeverFillsUp()
    {
        var id = _f.Event(slots: null);
        for (var i = 0; i < 30; i++) await _f.SignUp(id, _f.Customer("P" + i));
        var ev = _f.Get(id).Event;
        Assert.Equal((30, 0, null, "Unlimited"), (ev.SeatsTaken, ev.Waitlisted, ev.SpotsLeft, ev.Availability));
    }

    [Fact]
    public void ManyAtOnce_NeverOversellTheLastSeats()
    {
        var id = _f.Event(slots: 5);
        var customers = Enumerable.Range(0, 24).Select(i => _f.Customer("P" + i)).ToList();
        Parallel.ForEach(customers, new ParallelOptions { MaxDegreeOfParallelism = 12 }, c => _f.SignUp(id, c).GetAwaiter().GetResult());

        var detail = _f.Get(id);
        Assert.Equal((5, 19, 0), (detail.Event.SeatsTaken, detail.Event.Waitlisted, detail.Event.SpotsLeft));
        Assert.Equal(Enumerable.Range(1, 19), detail.Registrations.Where(r => r.Status == "Waitlisted").Select(r => r.WaitlistPosition!.Value));
    }

    [Fact]
    public async Task TheSameCustomerTwiceAtOnce_GetsOneSeat()
    {
        var id = _f.Event(slots: 5);
        var tries = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            try { await _f.SignUp(id, _ann); return true; }
            catch (EventException) { return false; }
        })));
        Assert.Single(tries, ok => ok);
        Assert.Single(_f.Get(id).Registrations);
    }

    [Fact]
    public async Task AFullEventWithoutAWaitlist_TakesNobodyElse()
    {
        var id = _f.Event(slots: 1, waitlist: false);
        await _f.SignUp(id, _ann);
        Assert.Equal("Full", _f.Get(id).Event.Availability);
        Assert.Equal("full", (await Assert.ThrowsAsync<EventException>(() => _f.SignUp(id, _bob))).Code);
    }

    [Fact]
    public async Task WhenAPlayerLeaves_TheFirstInLineMovesUp_AndStaffAreTold()
    {
        var id = _f.Event(slots: 1);
        await _f.SignUp(id, _ann);
        Assert.Equal(("Waitlisted", 1), (await _f.SignUp(id, _bob) is var b ? (b.MyStatus, b.MyWaitlistPosition) : default));
        Assert.Equal(2, (await _f.SignUp(id, _cy)).MyWaitlistPosition);

        _f.Events.Leave(id, Site.DefaultSiteId, _ann);
        Assert.Equal(("Cancelled", "Registered", "Waitlisted"), (_f.Reg(id, _ann).Status, _f.Reg(id, _bob).Status, _f.Reg(id, _cy).Status));
        using var ctx = _f.Db.CreateDbContext();
        var note = Assert.Single(ctx.Notifications);
        Assert.Equal((NotificationKinds.EventWaitlistPromoted, $"/events/{id}"), (note.Kind, note.Link));
        Assert.Contains("Bob", note.ArgsJson);
        // Ann may sign up again, at the end of the line.
        Assert.Equal(2, _f.SignUp(id, _ann).Result.MyWaitlistPosition);
    }

    // ── Paying ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task APaidEvent_KeepsTheSeatForADay_OnATicketAtTheCounter()
    {
        _f.Counter.Update(s => s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m });
        var id = _f.Event(slots: 8, fee: 20m, taxable: true);
        var mine = await _f.SignUp(id, _ann);
        Assert.Equal(("PendingPayment", _f.Now.AddHours(24), 22m, false), (mine.MyStatus, mine.MyReservationExpiresAt, mine.TotalWithTax, mine.MyPaid));

        var draft = Assert.Single(_f.Checkout.Drafts(Site.DefaultSiteId));
        Assert.Equal(("Ann", 22m, "Friday Night"), (draft.CustomerName, draft.Total, draft.Note));
        var line = Assert.Single(_f.Checkout.Get(draft.Id).Lines);
        Assert.True(line is { EventEntry: true, AdHoc: true });
        // Nothing left the customer's store credit by itself.
        Assert.Equal(100m, _f.Credit.Balance(_ann));

        await _f.Pay(draft.Id);
        var reg = _f.Reg(id, _ann);
        Assert.Equal(("Registered", "Paid", null, draft.Id), (reg.Status, reg.PaymentStatus, reg.ReservationExpiresAt, reg.OrderId));
        _f.Clock.Advance(30);
        Assert.Equal(0, _f.Events.Sweep());
        Assert.Equal("Registered", _f.Reg(id, _ann).Status);
        using var ctx = _f.Db.CreateDbContext();
        var sold = ctx.OrderLines.Single();
        Assert.Equal((Departments.Events, 2m), (ctx.Departments.Single(d => d.Id == sold.DepartmentId).SystemKey, sold.TaxAmount));
    }

    [Fact]
    public async Task AnUnpaidSeat_EndsAfter24Hours_AndGoesToTheWaitlist()
    {
        var id = _f.Event(slots: 1, fee: 20m, inHours: 100);
        await _f.SignUp(id, _ann);
        await _f.SignUp(id, _bob);
        var annsTicket = _f.Reg(id, _ann).OrderId!.Value;

        _f.Clock.Advance(23.9);
        Assert.Equal(0, _f.Events.Sweep());
        _f.Clock.Advance(0.2);
        // The public page never writes, but no longer counts the lapsed seat.
        Assert.Equal(1, Assert.Single(_f.Events.ForPublic()).SpotsLeft);
        // Reading is enough: nobody waits for the next sweep.
        var detail = _f.Get(id);
        Assert.Equal(("Expired", null), (detail.Registrations[0].Status, detail.Registrations[0].OrderId));
        Assert.Equal(("PendingPayment", _f.Now.AddHours(24)), (detail.Registrations[1].Status, detail.Registrations[1].ReservationExpiresAt));
        Assert.Equal(404, Assert.Throws<CheckoutException>(() => _f.Checkout.Get(annsTicket)).StatusCode);
        Assert.Equal("Bob", Assert.Single(_f.Checkout.Drafts(Site.DefaultSiteId)).CustomerName);
        using var ctx = _f.Db.CreateDbContext();
        Assert.Equal([NotificationKinds.EventReservationExpired, NotificationKinds.EventWaitlistPromoted], ctx.Notifications.OrderBy(n => n.Id).Select(n => n.Kind));
    }

    [Fact]
    public async Task AnUnpaidSeat_NeverOutlastsCheckIn()
    {
        var id = _f.Event(slots: 1, fee: 20m, inHours: 5, cutoff: 60);
        Assert.Equal(_f.Now.AddHours(4), (await _f.SignUp(id, _ann)).MyReservationExpiresAt);
        await _f.SignUp(id, _bob);
        _f.Clock.Advance(4);
        _f.Events.Sweep();
        // Check-in is closed: nobody moves up any more and the kiosk takes no one, staff do it by hand.
        Assert.Equal(("Expired", "Waitlisted"), (_f.Reg(id, _ann).Status, _f.Reg(id, _bob).Status));
        Assert.Equal("closed", (await Assert.ThrowsAsync<EventException>(() => _f.SignUp(id, _cy))).Code);
        _f.Events.SeatFromWaitlist(id, _f.Reg(id, _bob).Id, All, EventFixture.Boss);
        Assert.Equal("PendingPayment", _f.Reg(id, _bob).Status);
    }

    [Fact]
    public async Task ATicketWithOtherItems_KeepsThem_WhenTheSeatEnds()
    {
        var id = _f.Event(fee: 20m, inHours: 100);
        await _f.SignUp(id, _ann);
        var ticket = _f.Reg(id, _ann).OrderId!.Value;
        var cart = _f.Checkout.AddAdHoc(ticket, new CounterAdHocRequest { DepartmentId = 3, UnitPrice = 4m, Quantity = 1 }, EventFixture.Clerk);
        _f.Clock.Advance(25);
        _f.Events.Sweep();
        var after = _f.Checkout.Get(ticket);
        Assert.Equal((1, 4m), (after.Lines.Count, after.Total));
        // The register that still shows the entry is told.
        Assert.Equal(409, Assert.Throws<CheckoutException>(() => _f.Checkout.Park(ticket, null, cart.Revision)).StatusCode);
    }

    [Fact]
    public async Task ASeatSomeoneIsPayingOff_DoesntEnd()
    {
        var id = _f.Event(slots: 1, fee: 20m, inHours: 100);
        await _f.SignUp(id, _ann);
        await _f.SignUp(id, _bob);
        var reg = _f.Reg(id, _ann);
        _f.Checkout.AddPayment(reg.OrderId!.Value, new CounterPartialPaymentRequest { Tender = "Cash", Amount = 5m }, EventFixture.Clerk);
        _f.Clock.Advance(30);
        _f.Events.Sweep();
        Assert.Equal(("PendingPayment", "Waitlisted"), (_f.Reg(id, _ann).Status, _f.Reg(id, _bob).Status));
        Assert.Equal("part-paid", Assert.Throws<EventException>(() =>
            _f.Events.Cancel(id, reg.Id, new EventCancelRegistrationRequest(), All, EventFixture.Boss)).Code);
        await _f.Pay(reg.OrderId.Value);
        Assert.Equal("Paid", _f.Reg(id, _ann).PaymentStatus);
    }

    [Fact]
    public async Task StoreCredit_PaysOnlyWhenChosen_AndOnlyAllOfIt()
    {
        _f.Counter.Update(s => { s.SiteTax[Site.DefaultSiteId] = new SiteTaxSettings { RatePercent = 10m }; s.ShiftRequiredSiteIds.Add(Site.DefaultSiteId); });
        var id = _f.Event(slots: 5, fee: 20m, taxable: true);
        var offered = _f.Events.ForKiosk(Site.DefaultSiteId, _ann).Single();
        Assert.Equal((22m, true), (offered.TotalWithTax, offered.CanPayWithCredit));
        Assert.False(_f.Events.ForKiosk(Site.DefaultSiteId, _bob).Single().CanPayWithCredit);

        // Not enough, or another price than was shown: refused whole, no seat taken.
        Assert.Equal("credit", (await Assert.ThrowsAsync<EventException>(() => _f.SignUp(id, _bob, credit: true, expected: 22m))).Code);
        Assert.Equal("changed", (await Assert.ThrowsAsync<EventException>(() => _f.SignUp(id, _ann, credit: true, expected: 20m))).Code);
        Assert.Empty(_f.Get(id).Registrations);
        Assert.Empty(_f.Checkout.Drafts(Site.DefaultSiteId));
        Assert.Equal(100m, _f.Credit.Balance(_ann));

        var paid = await _f.SignUp(id, _ann, credit: true, expected: 22m);
        Assert.Equal(("Registered", true), (paid.MyStatus, paid.MyPaid));
        Assert.Equal(78m, _f.Credit.Balance(_ann));
        var reg = _f.Reg(id, _ann);
        Assert.Equal("Completed", _f.Checkout.Get(reg.OrderId!.Value).Status);
        Assert.Equal("paid", Assert.Throws<EventException>(() => _f.Events.Leave(id, Site.DefaultSiteId, _ann)).Code);
    }

    [Fact]
    public async Task StoreCredit_NeverPaysForAPlaceInLine()
    {
        var id = _f.Event(slots: 1, fee: 20m);
        await _f.SignUp(id, _cy);
        Assert.Equal("changed", (await Assert.ThrowsAsync<EventException>(() => _f.SignUp(id, _ann, credit: true, expected: 20m))).Code);
        Assert.Equal(100m, _f.Credit.Balance(_ann));
        Assert.Single(_f.Get(id).Registrations);
    }

    // ── At the register ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TakingTheEntryOffTheTicket_GivesTheSeatUp()
    {
        var id = _f.Event(slots: 1, fee: 20m);
        await _f.SignUp(id, _ann);
        await _f.SignUp(id, _bob);
        await _f.SignUp(id, _cy);
        var cart = _f.Checkout.Get(_f.Reg(id, _ann).OrderId!.Value);
        _f.Checkout.RemoveLine(cart.Id, cart.Lines[0].Id);
        Assert.Equal(("Cancelled", "PendingPayment"), (_f.Reg(id, _ann).Status, _f.Reg(id, _bob).Status));
        _f.Checkout.Discard(_f.Reg(id, _bob).OrderId!.Value, EventFixture.Clerk);
        Assert.Equal(("Cancelled", "PendingPayment"), (_f.Reg(id, _bob).Status, _f.Reg(id, _cy).Status));
    }

    [Fact]
    public async Task AnEntry_IsOneSeat_AtItsPrice_ForItsCustomer()
    {
        var id = _f.Event(fee: 20m);
        await _f.SignUp(id, _ann);
        var cart = _f.Checkout.Get(_f.Reg(id, _ann).OrderId!.Value);
        int Refused(Action act) => Assert.Throws<CheckoutException>(act).StatusCode;
        Assert.Equal(409, Refused(() => _f.Checkout.UpdateLine(cart.Id, cart.Lines[0].Id, new CounterLineUpdateRequest { Quantity = 2 }, EventFixture.Clerk)));
        Assert.Equal(409, Refused(() => _f.Checkout.SetCustomer(cart.Id, _bob)));
        // Unlike a price the cashier typed, this one takes the right to change prices.
        Assert.Equal(403, Refused(() => _f.Checkout.UpdateLine(cart.Id, cart.Lines[0].Id, new CounterLineUpdateRequest { UnitPrice = 1m }, EventFixture.Clerk)));
    }

    [Fact]
    public async Task AnAbandonedCartPurge_LeavesASeatsTicketAlone()
    {
        var id = _f.Event(fee: 20m, inHours: 400);
        _f.Events.Update(id, _f.Request(fee: 20m, inHours: 400) with { ReservationHoldHours = 100 }, false, All);
        await _f.SignUp(id, _ann);
        _f.Clock.Advance(50);
        Assert.Equal(0, _f.Checkout.PurgeAbandoned());
        Assert.Equal("PendingPayment", _f.Reg(id, _ann).Status);
    }

    [Fact]
    public async Task ARefund_TakesThePlayerOff_AndFillsTheSeat()
    {
        var id = _f.Event(slots: 1, fee: 20m);
        await _f.SignUp(id, _ann);
        await _f.SignUp(id, _bob);
        var reg = _f.Reg(id, _ann);
        await _f.Pay(reg.OrderId!.Value);
        Assert.Equal("paid", Assert.Throws<EventException>(() =>
            _f.Events.Cancel(id, reg.Id, new EventCancelRegistrationRequest(), All, EventFixture.Boss)).Code);

        var line = _f.Checkout.Get(reg.OrderId.Value).Lines[0];
        _f.Returns.Return(reg.OrderId.Value, new ReturnRequest
        {
            Lines = [new() { OrderLineId = line.Id, Quantity = 1, Restock = false }], Refunds = [new() { Tender = "Cash", Amount = 20m }],
        }, All, EventFixture.Manager);
        Assert.Equal(("Cancelled", "Refunded", "PendingPayment"), (_f.Reg(id, _ann).Status, _f.Reg(id, _ann).PaymentStatus, _f.Reg(id, _bob).Status));
    }

    [Fact]
    public async Task APaidPlayer_CanBeTakenOffWithoutARefund_OnTheRecord()
    {
        var id = _f.Event(fee: 20m);
        await _f.SignUp(id, _ann);
        var reg = _f.Reg(id, _ann);
        await _f.Pay(reg.OrderId!.Value);
        _f.Events.Cancel(id, reg.Id, new EventCancelRegistrationRequest(WithoutRefund: true, "Banned"), All, EventFixture.Boss);
        Assert.Equal(("Cancelled", "Paid"), (_f.Reg(id, _ann).Status, _f.Reg(id, _ann).PaymentStatus));
        using var ctx = _f.Db.CreateDbContext();
        Assert.Equal(("boss", "Banned"), ctx.AuditEvents.Where(a => a.Kind == AuditKinds.Event).AsEnumerable().Select(a => (a.UserName, a.Reason!)).Single());
    }

    // ── Check-in ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CheckIn_NeedsThePayment_AndUnclaimedSeatsAreReleasedAfterTheCutoff()
    {
        var id = _f.Event(slots: 3, fee: 20m, cutoff: 30, inHours: 10);
        foreach (var c in new[] { _ann, _bob, _cy }) await _f.SignUp(id, c);
        var dee = _f.Customer("Dee");
        await _f.SignUp(id, dee);
        await _f.Pay(_f.Reg(id, _ann).OrderId!.Value);
        await _f.Pay(_f.Reg(id, _bob).OrderId!.Value);
        Assert.Equal("unpaid", Assert.Throws<EventException>(() => _f.Events.CheckIn(id, _f.Reg(id, _cy).Id, All)).Code);
        _f.Events.CheckIn(id, _f.Reg(id, _ann).Id, All);

        Assert.Equal("too-early", Assert.Throws<EventException>(() => _f.Events.ReleaseUnclaimed(id, All, EventFixture.Boss)).Code);
        _f.Clock.Advance(9.6);
        var released = _f.Events.ReleaseUnclaimed(id, All, EventFixture.Boss);
        Assert.True(released.Detail.CheckInClosed);
        Assert.Equal(("CheckedIn", "NoShow", "Expired", "Waitlisted"),
            (_f.Reg(id, _ann).Status, _f.Reg(id, _bob).Status, _f.Reg(id, _cy).Status, _f.Reg(id, dee).Status));

        // Dee gets a seat at the door and pays while the event runs: checked in with it. Bob turns up late: still room.
        _f.Events.SeatFromWaitlist(id, _f.Reg(id, dee).Id, All, EventFixture.Boss);
        _f.Status(id, "InProgress");
        await _f.Pay(_f.Reg(id, dee).OrderId!.Value);
        Assert.Equal("CheckedIn", _f.Reg(id, dee).Status);
        _f.Events.CheckIn(id, _f.Reg(id, _bob).Id, All);
        Assert.Equal((3, 3), (_f.Get(id).Event.SeatsTaken, _f.Get(id).Event.CheckedIn));
    }

    [Fact]
    public async Task TheRoster_HasEveryPlayer_AndIsSafeInASpreadsheet()
    {
        var id = _f.Event(fee: 20m);
        await _f.SignUp(id, _ann, playerId: "=HYPERLINK(1)");
        await _f.SignUp(id, _bob, playerId: "77");
        await _f.Pay(_f.Reg(id, _bob).OrderId!.Value);
        _f.Events.CheckIn(id, _f.Reg(id, _bob).Id, All);
        var (name, csv) = _f.Events.Roster(id, All);
        Assert.Equal("roster-Friday-Night-2026-06-03.csv", name);
        Assert.Equal("Customer Name,Email,Game Player ID,Payment Status,Check-In Status\r\n"
            + "Ann,ann@example.com,'=HYPERLINK(1),Unpaid,Not Checked In\r\nBob,bob@example.com,77,Paid,Checked In\r\n", csv);
    }

    // ── Events ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ASeries_IsOneEventPerDate_ChangedAloneOrWithTheLaterOnes()
    {
        var ids = _f.Events.Create(_f.Request(slots: 8) with { Recurrence = new EventRecurrenceRequest("Weekly", Count: 3), Publish = false }, All, EventFixture.Boss);
        Assert.Equal(3, ids.Count);
        Assert.Equal(2, _f.Get(ids[0]).LaterInSeries);
        Assert.Empty(_f.Events.ForKiosk(Site.DefaultSiteId, null)); // drafts
        _f.Status(ids[0], "Published", following: true);
        Assert.Equal(3, _f.Events.ForKiosk(Site.DefaultSiteId, null).Count);

        // The second one moves by a day and an hour: so does the third; the first stays.
        var before = ids.Select(i => _f.Get(i).Event.StartsAt).ToList();
        var request = _f.Request(slots: 10) with { StartsAtLocal = before[1].AddDays(1).AddHours(1), EndsAtLocal = before[1].AddDays(1).AddHours(5), Title = "Modern" };
        _f.Events.Update(ids[1], request, following: true, All);
        Assert.Equal([before[0], before[1].AddHours(25), before[2].AddHours(25)], ids.Select(i => _f.Get(i).Event.StartsAt));
        Assert.Equal(["Friday Night", "Modern", "Modern"], ids.Select(i => _f.Get(i).Event.Title));

        // Two can't fit in one slot on the third date: nothing changes, not even the second.
        await _f.SignUp(ids[2], _ann);
        await _f.SignUp(ids[2], _bob);
        Assert.Equal("too-few-slots", Assert.Throws<EventException>(() => _f.Events.Update(ids[1], request with { MaxSlots = 1 }, true, All)).Code);
        Assert.Equal(10, _f.Get(ids[1]).Event.MaxSlots);
    }

    [Fact]
    public async Task MoreSlots_SeatTheWaitlist()
    {
        var id = _f.Event(slots: 1);
        await _f.SignUp(id, _ann);
        await _f.SignUp(id, _bob);
        _f.Events.Update(id, _f.Request(slots: 2), false, All);
        Assert.Equal("Registered", _f.Reg(id, _bob).Status);
    }

    [Fact]
    public async Task Cancelling_GivesUpEverySeat_AndListsWhoIsOwedMoney()
    {
        var id = _f.Event(slots: 2, fee: 20m);
        foreach (var c in new[] { _ann, _bob, _cy }) await _f.SignUp(id, c);
        await _f.Pay(_f.Reg(id, _ann).OrderId!.Value);
        _f.Checkout.AddPayment(_f.Reg(id, _bob).OrderId!.Value, new CounterPartialPaymentRequest { Tender = "Cash", Amount = 5m }, EventFixture.Clerk);
        var woken = _f.Google.Woken;
        var detail = _f.Status(id, "Cancelled");
        Assert.All(detail.Registrations, r => Assert.Equal("Cancelled", r.Status));
        Assert.Equal([true, false, false], detail.Registrations.Select(r => r.NeedsRefund));
        Assert.Equal(woken + 1, _f.Google.Woken);
        Assert.Empty(_f.Events.ForKiosk(Site.DefaultSiteId, null));
        // Bob's money is still on his ticket: the register won't sell him the seat, and he gets it back there.
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _f.Pay(_f.Reg(id, _bob).OrderId!.Value))).StatusCode);
        Assert.Equal("bad-status", Assert.Throws<EventException>(() => _f.Status(id, "Published")).Code);
    }

    [Fact]
    public void OnlyAnUntouchedDraft_IsDeleted()
    {
        var draft = _f.Events.Create(_f.Request() with { Publish = false }, All, EventFixture.Boss).Single();
        _f.Events.Delete(draft, All);
        Assert.Equal(404, Assert.Throws<EventException>(() => _f.Get(draft)).StatusCode);
        Assert.Equal("not-draft", Assert.Throws<EventException>(() => _f.Events.Delete(_f.Event(), All)).Code);
    }

    [Fact]
    public void Events_BelongToTheirSite()
    {
        int branch;
        using (var ctx = _f.Db.CreateDbContext())
        {
            var site = new Site { Name = "Branch" };
            ctx.Sites.Add(site);
            ctx.SaveChanges();
            branch = site.Id;
        }
        var id = _f.Event(siteId: branch);
        var nobody = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel>());
        var reader = SiteAccess.FromGrants(new Dictionary<int, SiteAccessLevel> { [branch] = SiteAccessLevel.Read });
        Assert.Equal(403, Assert.Throws<EventException>(() => _f.Events.Register(id, new EventRegisterRequest(_ann), reader, EventFixture.Boss)).StatusCode);
        Assert.Equal(id, Assert.Single(_f.Events.List(reader.ScopeTo(null))).Id);
        Assert.Equal(404, Assert.Throws<EventException>(() => _f.Events.Get(id, nobody)).StatusCode);
        Assert.Empty(_f.Events.List(nobody.ScopeTo(null)));
        Assert.Empty(_f.Events.ForKiosk(Site.DefaultSiteId, null));
        Assert.Single(_f.Events.ForKiosk(branch, null));
    }

    [Fact]
    public void TheWalkInCustomer_CantHaveASeat()
    {
        var id = _f.Event();
        var cart = _f.Checkout.Create(Site.DefaultSiteId, EventFixture.Clerk);
        Assert.Equal("walk-in", Assert.Throws<EventException>(() =>
            _f.Events.Register(id, new EventRegisterRequest(cart.CustomerId), All, EventFixture.Boss)).Code);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("end")]
    [InlineData("slots")]
    [InlineData("fee")]
    [InlineData("game")]
    [InlineData("type")]
    public void BadInput_IsRefused(string what)
    {
        var ok = _f.Request();
        var bad = what switch
        {
            "title" => ok with { Title = " " },
            "end" => ok with { EndsAtLocal = ok.StartsAtLocal },
            "slots" => ok with { MaxSlots = 0 },
            "fee" => ok with { EntryFee = -1m },
            "game" => ok with { Game = "Chess" },
            _ => ok with { EventType = "Party" },
        };
        Assert.Equal(400, Assert.Throws<EventException>(() => _f.Events.Create(bad, All, EventFixture.Boss)).StatusCode);
    }

    // ── Prizes and kits ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Prizes_ArePaidInStoreCredit_OnceEach()
    {
        var id = _f.Event();
        await _f.SignUp(id, _ann);
        await _f.SignUp(id, _bob);
        var (ann, bob) = (_f.Reg(id, _ann).Id, _f.Reg(id, _bob).Id);
        EventActionResultDto Give(params EventPrizeLineRequest[] prizes) => _f.Events.GivePrizes(id, new EventPrizesRequest(prizes), All, EventFixture.Boss);
        Assert.Equal("not-completed", Assert.Throws<EventException>(() => Give(new EventPrizeLineRequest(ann, 10m, 0m))).Code);
        _f.Status(id, "Completed");
        Assert.Equal(2, Give(new(ann, 25m, 0m), new(bob, 10m, 0m)).Count);
        Assert.Equal((125m, 15m), (_f.Credit.Balance(_ann), _f.Credit.Balance(_bob)));
        // The same click again, or from another screen, pays nobody twice.
        Assert.Equal("changed", Assert.Throws<EventException>(() => Give(new(bob, 5m, 10m), new(ann, 25m, 0m))).Code);
        Assert.Equal(15m, _f.Credit.Balance(_bob));
        using var ctx = _f.Db.CreateDbContext();
        Assert.Equal(2, ctx.StoreCreditEntries.Count(e => e.Type == StoreCreditType.EventPrize && e.Reason == "Prize: Friday Night"));
    }

    [Fact]
    public async Task Kits_LeaveStock_OnePerPlayer_Once()
    {
        int product;
        using (var ctx = _f.Db.CreateDbContext())
        {
            var shelf = new StorageContainer { Name = "Shelf", SiteId = Site.DefaultSiteId };
            var kit = new Product { Game = CardGame.Mtg, Category = ProductCategory.Other, Name = "Prerelease Kit" };
            ctx.AddRange(shelf, kit);
            ctx.SaveChanges();
            ctx.Lots.AddRange(
                new InventoryLot { ProductId = kit.Id, Quantity = 1, LocationId = shelf.Id, UnitCost = 20m, AcquisitionDate = new DateTime(2026, 1, 1) },
                new InventoryLot { ProductId = kit.Id, Quantity = 2, LocationId = shelf.Id, UnitCost = 22m, AcquisitionDate = new DateTime(2026, 2, 1) });
            ctx.SaveChanges();
            product = kit.Id;
        }
        var id = _f.Event(kit: product);
        foreach (var c in new[] { _ann, _bob, _cy }) await _f.SignUp(id, c);
        _f.Events.CheckIn(id, _f.Reg(id, _ann).Id, All);
        _f.Events.CheckIn(id, _f.Reg(id, _bob).Id, All);
        Assert.Equal((2, 3), (_f.Get(id).KitsDue, _f.Get(id).KitsInStock));
        Assert.Equal("not-started", Assert.Throws<EventException>(() => _f.Events.GiveKits(id, All, EventFixture.Boss)).Code);
        _f.Status(id, "InProgress");
        var given = _f.Events.GiveKits(id, All, EventFixture.Boss);
        Assert.Equal((2, 0, 1), (given.Count, given.Detail.KitsDue, given.Detail.KitsInStock));
        Assert.Equal(0, _f.Events.GiveKits(id, All, EventFixture.Boss).Count);
        using (var ctx = _f.Db.CreateDbContext())
            Assert.Equal([(1, 20m), (1, 22m)], ctx.InventoryWriteOffs.OrderBy(w => w.Id).AsEnumerable().Select(w => (w.Quantity, w.UnitCost!.Value)));

        // More players than kits: nobody gets one, and nothing leaves.
        var dee = _f.Customer("Dee");
        _f.Events.Register(id, new EventRegisterRequest(dee), All, EventFixture.Boss);
        foreach (var c in new[] { _cy, dee }) _f.Events.CheckIn(id, _f.Reg(id, c).Id, All);
        Assert.Equal("short", Assert.Throws<EventException>(() => _f.Events.GiveKits(id, All, EventFixture.Boss)).Code);
        Assert.Equal((2, 1), (_f.Get(id).KitsDue, _f.Get(id).KitsInStock));
    }
}
