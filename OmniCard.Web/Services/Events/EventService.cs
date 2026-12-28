using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Events;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Events;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Inventory;
using OmniCard.Web.Services.Reports;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.Events;

/// <summary>Who does something to an event.</summary>
public sealed record EventActor(int? UserId, string Name);

/// <summary>Told when events need writing to an outside calendar.</summary>
public interface IEventCalendar
{
    bool Connected { get; }
    /// <summary>Some events changed: sync them soon.</summary>
    void Wake();
}

/// <summary>
/// Store events (Events page, the kiosk's event list, the public page). Seats, waitlists and unpaid reservations change
/// only inside <see cref="Change{T}"/>: under the checkout's lock and in one transaction, so a capped event can't be
/// oversold however many sign up at once. A paid seat is an ordinary counter ticket (<see cref="EventSeats"/>).
/// Unpaid seats end on time by <see cref="Sweep"/> (every minute, and before anything reads the seats).
/// </summary>
public sealed class EventService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    CheckoutService checkout,
    CounterSettingsService counter,
    EventSettingsService settings,
    InventoryWriteOffService writeOffs,
    SellableStockService stock,
    IEventCalendar? calendar = null,
    TimeProvider? clock = null)
{
    public const string KioskName = "Kiosk";
    public const int MaxSlotsLimit = 10_000;
    public const decimal MaxFee = 10_000m;
    public const decimal MaxPrize = 10_000m;
    private const string LocalFormat = "yyyy-MM-dd'T'HH:mm";

    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The events of the sites asked for: those not over yet, soonest first, or the <paramref name="past"/> ones
    /// (ended, completed or cancelled), latest first.</summary>
    public IReadOnlyList<StoreEventDto> List(IReadOnlyCollection<int>? siteIds, bool past = false)
    {
        SweepIfDue();
        using var ctx = dbFactory.CreateDbContext();
        var now = Now;
        var events = ctx.StoreEvents.AsNoTracking();
        if (siteIds is not null) events = events.Where(e => siteIds.Contains(e.SiteId));
        events = past
            ? events.Where(e => e.EndsAt < now || e.Status == StoreEventStatus.Completed || e.Status == StoreEventStatus.Cancelled)
                .OrderByDescending(e => e.StartsAt).ThenByDescending(e => e.Id).Take(500)
            : events.Where(e => e.EndsAt >= now && e.Status != StoreEventStatus.Completed && e.Status != StoreEventStatus.Cancelled)
                .OrderBy(e => e.StartsAt).ThenBy(e => e.Id);
        return ToDtos(ctx, events.ToList());
    }

    public StoreEventDetailDto Get(int id, SiteAccess access)
    {
        SweepIfDue();
        using var ctx = dbFactory.CreateDbContext();
        return Detail(ctx, Find(ctx, id, access, write: false));
    }

    /// <summary>The roster as CSV: everyone with a seat, and the no-shows.</summary>
    public (string FileName, string Csv) Roster(int id, SiteAccess access)
    {
        var detail = Get(id, access);
        var csv = new StringBuilder("Customer Name,Email,Game Player ID,Payment Status,Check-In Status\r\n");
        foreach (var r in detail.Registrations.Where(r => r.Status is "PendingPayment" or "Registered" or "CheckedIn" or "NoShow")
                     .OrderBy(r => r.CustomerName, StringComparer.CurrentCultureIgnoreCase))
        {
            var checkIn = r.Status switch { "CheckedIn" => "Checked In", "NoShow" => "No Show", _ => "Not Checked In" };
            csv.AppendJoin(',', new[] { r.CustomerName, r.Email ?? "", r.PlayerId ?? "", r.PaymentStatus, checkIn }.Select(SalesReportService.Escape));
            csv.Append("\r\n");
        }
        var title = new string(detail.Event.Title.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return ($"roster-{(title.Length > 40 ? title[..40] : title)}-{detail.Event.StartsAtLocal[..10]}.csv", csv.ToString());
    }

    // ── Events ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Makes an event, or every date of a repeating one (each a row of its own). Returns their ids.</summary>
    public IReadOnlyList<int> Create(StoreEventRequest request, SiteAccess access, EventActor who)
    {
        CheckSite(access, request.SiteId);
        var zone = settings.Zone();
        var starts = new List<DateTime> { request.StartsAtLocal };
        if (request.Recurrence is { } repeat)
        {
            if (!Enum.TryParse<RecurrenceFrequency>(repeat.Frequency, true, out var frequency) || !Enum.IsDefined(frequency))
                throw new EventException(400, "bad-recurrence", $"Unknown repeat '{repeat.Frequency}'.");
            try
            {
                starts = [.. EventSchedule.Occurrences(request.StartsAtLocal, frequency, repeat.Count, repeat.Until)];
            }
            catch (ArgumentException ex)
            {
                throw new EventException(400, "bad-recurrence", ex.Message);
            }
        }
        var length = request.EndsAtLocal - request.StartsAtLocal;
        var series = starts.Count > 1 ? Guid.NewGuid().ToString("n") : null;

        var ids = Change(ctx =>
        {
            if (!ctx.Sites.Any(s => s.Id == request.SiteId))
                throw new EventException(404, "not-found", "Site not found.");
            var made = new List<StoreEvent>();
            foreach (var start in starts)
            {
                var ev = new StoreEvent
                {
                    CreatedAt = Now, CreatedByName = who.Name, SeriesId = series,
                    Status = request.Publish ? StoreEventStatus.Published : StoreEventStatus.Draft,
                };
                Write(ctx, ev, request, start, start + length, zone);
                Touch(ev);
                ctx.StoreEvents.Add(ev);
                made.Add(ev);
            }
            ctx.SaveChanges();
            return made.Select(e => e.Id).ToList();
        });
        calendar?.Wake();
        return ids;
    }

    /// <summary>Changes an event, and with <paramref name="following"/> the later dates of its series too: each keeps its
    /// own date (moved by as many days as this one was) and takes the rest. A new fee counts for new sign-ups only.</summary>
    public StoreEventDetailDto Update(int id, StoreEventRequest request, bool following, SiteAccess access)
    {
        CheckSite(access, request.SiteId);
        var zone = settings.Zone();
        var detail = Change(ctx =>
        {
            var ev = Find(ctx, id, access, write: true);
            RequireOpen(ev);
            var length = request.EndsAtLocal - request.StartsAtLocal;
            var days = (request.StartsAtLocal.Date - EventSchedule.ToLocal(ev.StartsAt, zone).Date).Days;
            var targets = following ? Later(ctx, ev) : [];
            Apply(ev, request.StartsAtLocal);
            foreach (var next in targets)
                Apply(next, EventSchedule.ToLocal(next.StartsAt, zone).Date.AddDays(days) + request.StartsAtLocal.TimeOfDay);
            return Detail(ctx, ev);

            void Apply(StoreEvent target, DateTime start)
            {
                var taken = EventSeats.Taken(ctx, target.Id);
                if (request.MaxSlots is int max && max < taken)
                    throw new EventException(409, "too-few-slots",
                        $"{taken} seats are already taken on {EventSchedule.ToLocal(target.StartsAt, zone):yyyy-MM-dd}: there can't be fewer than that.");
                if (request.SiteId != target.SiteId && ctx.EventRegistrations.Any(r => r.EventId == target.Id))
                    throw new EventException(409, "has-signups", "Customers signed up already, so the event can't move to another site.");
                Write(ctx, target, request, start, start + length, zone);
                Touch(target);
                // Seats kept past the new check-in time end with it.
                var now = Now;
                if (now < target.CheckInClosesAt)
                    foreach (var reg in ctx.EventRegistrations.Where(r => r.EventId == target.Id && r.ReservationExpiresAt > target.CheckInClosesAt).ToList())
                        reg.ReservationExpiresAt = target.CheckInClosesAt;
                ctx.SaveChanges();
                EventSeats.Fill(ctx, target, now); // more slots
            }
        });
        calendar?.Wake();
        return detail;
    }

    private static readonly Dictionary<StoreEventStatus, StoreEventStatus[]> Moves = new()
    {
        [StoreEventStatus.Draft] = [StoreEventStatus.Published, StoreEventStatus.Cancelled],
        [StoreEventStatus.Published] = [StoreEventStatus.Draft, StoreEventStatus.InProgress, StoreEventStatus.Completed, StoreEventStatus.Cancelled],
        [StoreEventStatus.InProgress] = [StoreEventStatus.Published, StoreEventStatus.Completed, StoreEventStatus.Cancelled],
        [StoreEventStatus.Completed] = [StoreEventStatus.InProgress],
        [StoreEventStatus.Cancelled] = [],
    };

    /// <summary>
    /// Publishes, starts, completes or cancels an event (with <paramref name="request"/>'s Following, also the later dates of
    /// its series that can make the same move). Cancelling gives up every seat: unpaid fees leave their tickets, and
    /// players who paid are listed as needing a refund. Completing ends unpaid seats and the waitlist.
    /// </summary>
    public StoreEventDetailDto SetStatus(int id, EventStatusRequest request, SiteAccess access, EventActor who)
    {
        if (!Enum.TryParse<StoreEventStatus>(request.Status, true, out var status) || !Enum.IsDefined(status))
            throw new EventException(400, "bad-status", $"Unknown status '{request.Status}'.");
        var detail = Change(ctx =>
        {
            var ev = Find(ctx, id, access, write: true);
            if (ev.Status != status)
            {
                if (!Moves[ev.Status].Contains(status))
                    throw new EventException(409, "bad-status", ev.Status == StoreEventStatus.Cancelled
                        ? "A cancelled event stays cancelled. Duplicate it to run it again."
                        : $"An event that is {ev.Status} can't become {status}.");
                Move(ctx, ev);
            }
            if (request.Following)
                foreach (var next in Later(ctx, ev).Where(e => e.Status != status && Moves[e.Status].Contains(status)))
                    Move(ctx, next);
            return Detail(ctx, ev);
        });
        calendar?.Wake();
        return detail;

        void Move(OmniCardDbContext ctx, StoreEvent ev)
        {
            var regs = ctx.EventRegistrations.Where(r => r.EventId == ev.Id).ToList();
            var active = regs.Where(r => r.IsActive).ToList();
            if (status == StoreEventStatus.Draft && active.Count > 0)
                throw new EventException(409, "has-signups", "Customers signed up already: cancel the event instead.");
            if (status == StoreEventStatus.Published && ev.Status == StoreEventStatus.Draft && ev.EndsAt <= Now)
                throw new EventException(409, "over", "This event is already over. Change its date first.");
            ev.Status = status;
            Touch(ev);
            ctx.SaveChanges();
            if (status is StoreEventStatus.Cancelled)
            {
                foreach (var reg in active)
                    End(ctx, ev, reg, EventRegistrationStatus.Cancelled);
                AuditLog.Add(ctx, AuditKinds.Event, AuditActor.Of(who.UserId, who.Name),
                    $"Event cancelled: {ev.Title} ({ev.StartsAt:yyyy-MM-dd}), {active.Count} sign-ups.", siteId: ev.SiteId,
                    reason: request.Reason, details: new { eventId = ev.Id, signUps = active.Count, paid = active.Count(r => r.PaymentStatus == EventPaymentStatus.Paid) }, at: Now);
            }
            else if (status is StoreEventStatus.Completed)
            {
                foreach (var reg in active.Where(r => r.Status == EventRegistrationStatus.Waitlisted))
                    End(ctx, ev, reg, EventRegistrationStatus.Cancelled);
                foreach (var reg in active.Where(r => r.Status == EventRegistrationStatus.PendingPayment && !EventSeats.HasMoney(ctx, r)))
                    End(ctx, ev, reg, EventRegistrationStatus.Expired);
            }
            ctx.SaveChanges();
        }

        // The event is no longer open for sign-ups here, so nobody moves up.
        static void End(OmniCardDbContext ctx, StoreEvent ev, EventRegistration reg, EventRegistrationStatus end)
        {
            // Money on an unfinished ticket stays there: the register refuses the entry and gives it back.
            if (reg.Status == EventRegistrationStatus.PendingPayment && EventSeats.HasMoney(ctx, reg))
            {
                reg.Status = end;
                reg.ReservationExpiresAt = null;
                ev.Revision++;
                ctx.SaveChanges();
            }
            else
                EventSeats.Release(ctx, ev, reg, end);
        }
    }

    /// <summary>Deletes a draft nobody signed up for; anything else is cancelled instead, so its record stays.</summary>
    public void Delete(int id, SiteAccess access)
    {
        Change(ctx =>
        {
            var ev = Find(ctx, id, access, write: true);
            if (ev.Status != StoreEventStatus.Draft || ev.GoogleCalendarEventId is not null || ctx.EventRegistrations.Any(r => r.EventId == id))
                throw new EventException(409, "not-draft", "Only a draft nobody signed up for can be deleted. Cancel the event instead.");
            ctx.StoreEvents.Remove(ev);
            ctx.SaveChanges();
            return 0;
        });
    }

    /// <summary>Tries the Google Calendar sync again now.</summary>
    public StoreEventDetailDto RetrySync(int id, SiteAccess access)
    {
        var detail = Change(ctx =>
        {
            var ev = Find(ctx, id, access, write: true);
            Touch(ev);
            ctx.SaveChanges();
            return Detail(ctx, ev);
        });
        calendar?.Wake();
        return detail;
    }

    // ── Players ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Signs a customer up: a seat (with a ticket to pay when there's a fee), or a place on the waitlist.</summary>
    public StoreEventDetailDto Register(int eventId, EventRegisterRequest request, SiteAccess access, EventActor who) =>
        Change(ctx =>
        {
            var ev = Find(ctx, eventId, access, write: true);
            if (ev.Status is not (StoreEventStatus.Published or StoreEventStatus.InProgress))
                throw new EventException(409, "not-open", "Publish the event before signing players up.");
            Add(ctx, ev, request.CustomerId, request.PlayerId, EventRegistrationSource.Staff, who.Name);
            return Detail(ctx, ev);
        });

    public StoreEventDetailDto SetPlayerId(int eventId, int registrationId, string? playerId, SiteAccess access) =>
        ForPlayer(eventId, registrationId, access, (ctx, _, reg) =>
        {
            reg.PlayerId = PlayerIdOf(playerId);
            ctx.SaveChanges();
        });

    /// <summary>Checks a player in. An unpaid seat has to be paid first; a no-show who turns up after all needs a free
    /// seat.</summary>
    public StoreEventDetailDto CheckIn(int eventId, int registrationId, SiteAccess access) =>
        ForPlayer(eventId, registrationId, access, (ctx, ev, reg) =>
        {
            if (reg.Status == EventRegistrationStatus.CheckedIn) return;
            if (reg.Status == EventRegistrationStatus.PendingPayment)
                throw new EventException(409, "unpaid", "Take the entry fee at the register first.");
            if (reg.Status == EventRegistrationStatus.NoShow)
            {
                if (ctx.EventRegistrations.AsNoTracking().Where(r => r.EventId == ev.Id && r.CustomerId == reg.CustomerId && r.Id != reg.Id).AsEnumerable().Any(r => r.IsActive))
                    throw new EventException(409, "already", "This customer is signed up again already.");
                if (!EventSeats.HasRoom(ctx, ev))
                    throw new EventException(409, "full", "Their seat was given away and the event is full.");
            }
            else if (reg.Status != EventRegistrationStatus.Registered)
                throw new EventException(409, "no-seat", "This customer has no seat.");
            reg.Status = EventRegistrationStatus.CheckedIn;
            reg.CheckedInAt = Now;
            ev.Revision++;
            ctx.SaveChanges();
        });

    public StoreEventDetailDto UndoCheckIn(int eventId, int registrationId, SiteAccess access) =>
        ForPlayer(eventId, registrationId, access, (ctx, ev, reg) =>
        {
            if (reg.Status != EventRegistrationStatus.CheckedIn) return;
            reg.Status = EventRegistrationStatus.Registered;
            reg.CheckedInAt = null;
            ev.Revision++;
            ctx.SaveChanges();
        });

    /// <summary>Gives a waitlisted customer a seat by hand (after check-in closed nobody moves up by themselves).</summary>
    public StoreEventDetailDto SeatFromWaitlist(int eventId, int registrationId, SiteAccess access, EventActor who) =>
        ForPlayer(eventId, registrationId, access, (ctx, ev, reg) =>
        {
            if (reg.Status != EventRegistrationStatus.Waitlisted)
                throw new EventException(409, "not-waiting", "This customer isn't on the waitlist any more.");
            if (!EventSeats.HasRoom(ctx, ev))
                throw new EventException(409, "full", "The event is full.");
            EventSeats.Seat(ctx, ev, reg, Now, who.Name);
        });

    /// <summary>Takes a customer off the event; the next one waiting moves up. A paid player's entry fee is refunded as a
    /// return on its sale (which takes them off by itself), or kept with <c>WithoutRefund</c>.</summary>
    public StoreEventDetailDto Cancel(int eventId, int registrationId, EventCancelRegistrationRequest request, SiteAccess access, EventActor who) =>
        ForPlayer(eventId, registrationId, access, (ctx, ev, reg) =>
        {
            if (!reg.IsActive) return;
            if (reg.PaymentStatus == EventPaymentStatus.Paid)
            {
                if (!request.WithoutRefund)
                    throw new EventException(409, "paid", $"The entry fee was paid: refund it as a return on order #{reg.OrderId}.");
                AuditLog.Add(ctx, AuditKinds.Event, AuditActor.Of(who.UserId, who.Name),
                    $"Paid player taken off {ev.Title} without a refund.", siteId: ev.SiteId, orderId: reg.OrderId, customerId: reg.CustomerId,
                    reason: request.Reason, details: new { eventId = ev.Id, registrationId = reg.Id }, at: Now);
            }
            RequireNoMoney(ctx, reg);
            EventSeats.Release(ctx, ev, reg, EventRegistrationStatus.Cancelled);
            EventSeats.Fill(ctx, ev, Now);
        });

    /// <summary>Once check-in has closed: everyone with a seat who isn't checked in loses it (no-show), so staff can seat
    /// people from the waitlist or at the door.</summary>
    public EventActionResultDto ReleaseUnclaimed(int eventId, SiteAccess access, EventActor who) =>
        Change(ctx =>
        {
            var ev = Find(ctx, eventId, access, write: true);
            RequireOpen(ev);
            if (Now < ev.CheckInClosesAt)
                throw new EventException(409, "too-early", "Check-in hasn't closed yet.");
            var regs = ctx.EventRegistrations.Where(r => r.EventId == eventId
                && (r.Status == EventRegistrationStatus.Registered || r.Status == EventRegistrationStatus.PendingPayment)).ToList();
            var released = 0;
            foreach (var reg in regs.Where(r => r.Status != EventRegistrationStatus.PendingPayment || !EventSeats.HasMoney(ctx, r)))
            {
                EventSeats.Release(ctx, ev, reg,
                    reg.Status == EventRegistrationStatus.Registered ? EventRegistrationStatus.NoShow : EventRegistrationStatus.Expired);
                released++;
            }
            if (released > 0)
            {
                AuditLog.Add(ctx, AuditKinds.Event, AuditActor.Of(who.UserId, who.Name), $"{ev.Title}: {released} unclaimed seats released.",
                    siteId: ev.SiteId, details: new { eventId, released }, at: Now);
                ctx.SaveChanges();
            }
            return new EventActionResultDto(released, Detail(ctx, ev));
        });

    // ── Prizes and kits ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Pays store credit to players of a completed event, all or nothing, on the store-credit ledger.</summary>
    public EventActionResultDto GivePrizes(int eventId, EventPrizesRequest request, SiteAccess access, EventActor who)
    {
        var prizes = (request.Prizes ?? []).Where(p => p.Amount != 0m).ToList();
        if (prizes.Count == 0) throw new EventException(400, "nothing", "Type a prize for at least one player.");
        if (prizes.Any(p => p.Amount < 0m || p.Amount > MaxPrize || decimal.Round(p.Amount, 2) != p.Amount))
            throw new EventException(400, "bad-prize", $"A prize is more than 0 and at most {MaxPrize:0}.");
        if (prizes.Select(p => p.RegistrationId).Distinct().Count() != prizes.Count)
            throw new EventException(400, "bad-prize", "A player is named twice.");
        return Change(ctx =>
        {
            var ev = Find(ctx, eventId, access, write: true);
            if (ev.Status != StoreEventStatus.Completed)
                throw new EventException(409, "not-completed", "Complete the event before giving prizes.");
            foreach (var prize in prizes)
            {
                var reg = ctx.EventRegistrations.FirstOrDefault(r => r.Id == prize.RegistrationId && r.EventId == eventId)
                          ?? throw new EventException(404, "not-found", "That player is no longer in the event.");
                if (!reg.HoldsSeat)
                    throw new EventException(409, "no-seat", "Only players who took part can win a prize.");
                if (reg.PrizeCredit != prize.Previous)
                    throw new EventException(409, "changed", "Prizes were given out meanwhile. Check the amounts and try again.");
                StoreCreditService.Post(ctx, reg.CustomerId, prize.Amount, StoreCreditType.EventPrize, $"Prize: {ev.Title}", who.UserId, who.Name);
                reg.PrizeCredit += prize.Amount;
                AuditLog.Add(ctx, AuditKinds.StoreCreditAdjust, AuditActor.Of(who.UserId, who.Name), $"Prize at {ev.Title}: {prize.Amount:0.00} store credit.",
                    siteId: ev.SiteId, customerId: reg.CustomerId, amount: prize.Amount, details: new { eventId, registrationId = reg.Id }, at: Now);
                ctx.SaveChanges();
            }
            ev.Revision++;
            ctx.SaveChanges();
            return new EventActionResultDto(prizes.Count, Detail(ctx, ev));
        });
    }

    /// <summary>Takes one of the event's kits out of the site's stock for each player who is checked in or paid and has none
    /// yet, as giveaway write-offs (oldest copies first).</summary>
    public EventActionResultDto GiveKits(int eventId, SiteAccess access, EventActor who) =>
        checkout.Paying(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            var ev = Find(ctx, eventId, access, write: true);
            if (ev.LinkedInventoryProductId is not int productId)
                throw new EventException(409, "no-kit", "No product is linked to this event.");
            if (ev.Status is not (StoreEventStatus.InProgress or StoreEventStatus.Completed))
                throw new EventException(409, "not-started", "Start the event before giving out kits.");
            var due = ctx.EventRegistrations.Where(r => r.EventId == eventId).AsEnumerable().Where(NeedsKit).ToList();
            if (due.Count == 0) return new EventActionResultDto(0, Detail(ctx, ev));

            var lots = FreeKits(ctx, productId, ev.SiteId);
            if (lots.Sum(l => l.Free) < due.Count)
                throw new EventException(409, "short", $"{due.Count} kits are needed and {lots.Sum(l => l.Free)} are free at this site.");
            var lines = new List<WriteOffLineRequest>();
            var left = due.Count;
            foreach (var (lotId, free) in lots)
            {
                var take = Math.Min(left, free);
                if (take <= 0) break;
                lines.Add(new WriteOffLineRequest(lotId, take));
                left -= take;
            }
            // Recorded as given first: if the copies can't be removed after all, that is undone below.
            var now = Now;
            foreach (var reg in due) reg.KitGivenAt = now;
            ev.Revision++;
            ctx.SaveChanges();
            try
            {
                writeOffs.WriteOff(new WriteOffBatchRequest(lines, nameof(WriteOffReason.Giveaway), null, null, $"Event: {ev.Title}"),
                    access, new InventoryActor(who.UserId, who.Name));
            }
            catch
            {
                foreach (var reg in due) reg.KitGivenAt = null;
                ctx.SaveChanges();
                throw;
            }
            return new EventActionResultDto(due.Count, Detail(ctx, ev));
        });

    private static bool NeedsKit(EventRegistration r) => r.KitGivenAt is null
        && (r.Status == EventRegistrationStatus.CheckedIn || r is { Status: EventRegistrationStatus.Registered, PaymentStatus: EventPaymentStatus.Paid });

    private List<(int LotId, int Free)> FreeKits(OmniCardDbContext ctx, int productId, int siteId)
    {
        var lots = ctx.Lots.AsNoTracking().Where(l => l.ProductId == productId && !l.IsMissing && !l.IsTraded)
            .OrderBy(l => l.AcquisitionDate).ThenBy(l => l.Id).Select(l => new { l.Id, l.Quantity, l.LocationId }).ToList()
            .Where(l => InventoryActions.SiteOf(ctx, l.LocationId) == siteId).ToList();
        if (lots.Count == 0) return [];
        var reserved = stock.ReservedCopies(ctx);
        var listed = InventoryActions.ListedCopies(ctx, lots.Select(l => l.Id).ToList());
        return lots.Select(l => (l.Id, InventoryActions.Free(l.Quantity, reserved.GetValueOrDefault(l.Id), listed.GetValueOrDefault(l.Id)))).ToList();
    }

    // ── The kiosk ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Upcoming published events at the kiosk's site, with the signed-in customer's own place in each.</summary>
    public IReadOnlyList<KioskEventDto> ForKiosk(int siteId, int? customerId)
    {
        if (!settings.Get().ShowOnKiosk) return [];
        SweepIfDue();
        using var ctx = dbFactory.CreateDbContext();
        var now = Now;
        var events = ctx.StoreEvents.AsNoTracking()
            .Where(e => e.SiteId == siteId && e.Status == StoreEventStatus.Published && e.StartsAt > now)
            .OrderBy(e => e.StartsAt).ThenBy(e => e.Id).ToList();
        return ToKiosk(ctx, events, customerId);
    }

    /// <summary>A signed-in customer signs themselves up. A free event is theirs at once; a paid one is kept until they pay at
    /// the counter, unless they chose to pay with store credit now (never by itself, and only when it covers it all).</summary>
    public async Task<KioskEventDto> SignUp(int eventId, int siteId, int customerId, KioskEventSignUpRequest request)
    {
        RecordedSale? sale = null;
        var dto = Change(ctx =>
        {
            var ev = ForSignUp(ctx, eventId, siteId);
            var reg = Add(ctx, ev, customerId, request.PlayerId, EventRegistrationSource.Kiosk, KioskName);
            if (request.PayWithCredit)
            {
                if (reg.Status != EventRegistrationStatus.PendingPayment)
                    throw new EventException(409, "changed", reg.Status == EventRegistrationStatus.Waitlisted
                        ? "The last seat was just taken. You can join the waitlist: nothing was paid."
                        : "This event is free now. Sign up again: nothing was paid.");
                var customer = ctx.Customers.First(c => c.Id == customerId);
                var total = checkout.EntryTotal(ctx, ev, customer.TaxExempt);
                if (request.ExpectedTotal != total)
                    throw new EventException(409, "changed", $"The entry fee is now {total:0.00}. Check it and try again: nothing was paid.");
                if (customer.StoreCreditBalance < total)
                    throw new EventException(409, "credit", "Your store credit doesn't cover the entry fee: nothing was paid.");
                var order = ctx.Orders.First(o => o.Id == reg.OrderId);
                (sale, _) = checkout.CompleteIn(ctx, order, new CounterCompleteRequest { ExpectedTotal = total },
                    [new CounterTender(PaymentTender.StoreCredit, total, null)], new Cashier(null, KioskName, false, false), atRegister: false);
            }
            return ToKiosk(ctx, [ev], customerId)[0];
        });
        if (sale is not null) await checkout.FinishAsync(sale);
        return dto;
    }

    /// <summary>A customer gives their own seat or place in line up. A paid one goes through the counter.</summary>
    public KioskEventDto Leave(int eventId, int siteId, int customerId) =>
        Change(ctx =>
        {
            var ev = ForSignUp(ctx, eventId, siteId);
            var reg = ctx.EventRegistrations.Where(r => r.EventId == eventId && r.CustomerId == customerId).AsEnumerable().FirstOrDefault(r => r.IsActive);
            if (reg is not null)
            {
                if (reg.PaymentStatus == EventPaymentStatus.Paid || reg.Status == EventRegistrationStatus.CheckedIn)
                    throw new EventException(409, "paid", "Please ask at the counter to be taken off this event.");
                RequireNoMoney(ctx, reg);
                EventSeats.Release(ctx, ev, reg, EventRegistrationStatus.Cancelled);
                EventSeats.Fill(ctx, ev, Now);
            }
            return ToKiosk(ctx, [ev], customerId)[0];
        });

    private StoreEvent ForSignUp(OmniCardDbContext ctx, int eventId, int siteId)
    {
        var ev = ctx.StoreEvents.FirstOrDefault(e => e.Id == eventId && e.SiteId == siteId);
        if (ev is null || !settings.Get().ShowOnKiosk || ev.Status == StoreEventStatus.Draft)
            throw new EventException(404, "not-found", "That event isn't on offer any more.");
        if (ev.Status != StoreEventStatus.Published || Now >= ev.CheckInClosesAt)
            throw new EventException(409, "closed", "Sign-ups for this event are closed. Please ask at the counter.");
        return ev;
    }

    private List<KioskEventDto> ToKiosk(OmniCardDbContext ctx, IReadOnlyList<StoreEvent> events, int? customerId)
    {
        var dtos = ToDtos(ctx, events);
        var ids = events.Select(e => e.Id).ToList();
        var mine = customerId is not int me ? [] : ctx.EventRegistrations.AsNoTracking()
            .Where(r => r.CustomerId == me && ids.Contains(r.EventId)).AsEnumerable().Where(r => r.IsActive).ToDictionary(r => r.EventId);
        var customer = customerId is int cid ? ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == cid) : null;
        var playerIds = customer is null ? [] : PlayerIds(ctx, customer.Id);
        return events.Select((ev, i) =>
        {
            var dto = dtos[i];
            var reg = mine.GetValueOrDefault(ev.Id);
            decimal? total = customer is not null && ev.EntryFee > 0m ? checkout.EntryTotal(ctx, ev, customer.TaxExempt) : null;
            return new KioskEventDto(ev.Id, ev.Title, dto.EventType, dto.GameName, dto.StartsAt, dto.EndsAt, dto.TimeZone, ev.EntryFee,
                dto.Availability, dto.SpotsLeft, ev.Description)
            {
                MyStatus = reg?.Status.ToString(),
                MyReservationExpiresAt = reg?.ReservationExpiresAt.AsUtc(),
                MyWaitlistPosition = reg?.Status == EventRegistrationStatus.Waitlisted ? Position(ctx, reg) : null,
                MyPaid = reg?.PaymentStatus == EventPaymentStatus.Paid,
                TotalWithTax = total,
                CanPayWithCredit = total is decimal t && customer!.StoreCreditBalance >= t,
                LastPlayerId = playerIds.GetValueOrDefault(ev.Game?.ToString() ?? ""),
            };
        }).ToList();
    }

    private static int Position(OmniCardDbContext ctx, EventRegistration reg) => 1 + ctx.EventRegistrations.Count(r =>
        r.EventId == reg.EventId && r.Status == EventRegistrationStatus.Waitlisted
        && (r.CreatedAt < reg.CreatedAt || (r.CreatedAt == reg.CreatedAt && r.Id < reg.Id)));

    /// <summary>The player id the customer typed last, per game ("" = events of no game).</summary>
    private static Dictionary<string, string> PlayerIds(OmniCardDbContext ctx, int customerId) =>
        (from r in ctx.EventRegistrations.AsNoTracking()
         join e in ctx.StoreEvents.AsNoTracking() on r.EventId equals e.Id
         where r.CustomerId == customerId && r.PlayerId != null
         orderby r.Id
         select new { e.Game, r.PlayerId }).AsEnumerable()
        .GroupBy(x => x.Game?.ToString() ?? "").ToDictionary(g => g.Key, g => g.Last().PlayerId!);

    // ── The public page ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Upcoming events are listed on the public page.</summary>
    public bool IsPublic => settings.Get().ShowOnPublicPage;

    /// <summary>Upcoming published events for anyone. Reads only: an unpaid seat whose time is over already counts as
    /// free.</summary>
    public IReadOnlyList<PublicEventDto> ForPublic(int take = 100)
    {
        if (!settings.Get().ShowOnPublicPage) return [];
        using var ctx = dbFactory.CreateDbContext();
        var now = Now;
        var events = ctx.StoreEvents.AsNoTracking().Where(e => e.Status == StoreEventStatus.Published && e.StartsAt > now)
            .OrderBy(e => e.StartsAt).ThenBy(e => e.Id).Take(take).ToList();
        var severalSites = ctx.Sites.Count() > 1;
        return ToDtos(ctx, events).Select(e => new PublicEventDto(e.Title, e.EventType, e.GameName, e.StartsAt, e.EndsAt, e.TimeZone,
            e.EntryFee, e.Availability, e.SpotsLeft, e.Description, severalSites ? e.SiteName : null)).ToList();
    }

    // ── Time ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Ends unpaid seats whose time is over and gives free seats to whoever waits. Returns how many changed.</summary>
    public int Sweep()
    {
        List<int> due;
        using (var ctx = dbFactory.CreateDbContext())
        {
            var now = Now;
            due = ctx.EventRegistrations.Where(r => r.Status == EventRegistrationStatus.PendingPayment && r.ReservationExpiresAt <= now)
                .Select(r => r.EventId).Union(ctx.EventRegistrations.Where(r => r.Status == EventRegistrationStatus.Waitlisted).Select(r => r.EventId))
                .ToList();
        }
        // One transaction per event: one that fails doesn't keep the others waiting.
        var changed = 0;
        Exception? failed = null;
        foreach (var id in due)
        {
            try
            {
                changed += Change(ctx => ctx.StoreEvents.FirstOrDefault(e => e.Id == id) is { } ev ? EventSeats.Expire(ctx, ev, Now) : 0);
            }
            catch (Exception ex)
            {
                failed = ex;
            }
        }
        return failed is null ? changed : throw new InvalidOperationException("Some events couldn't be swept.", failed);
    }

    private void SweepIfDue()
    {
        var now = Now;
        bool due;
        using (var ctx = dbFactory.CreateDbContext())
            due = ctx.EventRegistrations.Any(r => r.Status == EventRegistrationStatus.PendingPayment && r.ReservationExpiresAt <= now);
        if (!due) return;
        try { Sweep(); }
        catch (InvalidOperationException) { } // the background sweep logs it; reading goes on
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A change of seats: alone (the checkout's lock) and all or nothing.</summary>
    private T Change<T>(Func<OmniCardDbContext, T> change) => checkout.Paying(() =>
    {
        using var ctx = dbFactory.CreateDbContext();
        using var tx = ctx.Database.BeginTransaction();
        var result = change(ctx);
        tx.Commit();
        return result;
    });

    private StoreEventDetailDto ForPlayer(int eventId, int registrationId, SiteAccess access, Action<OmniCardDbContext, StoreEvent, EventRegistration> change) =>
        Change(ctx =>
        {
            var ev = Find(ctx, eventId, access, write: true);
            RequireOpen(ev);
            var reg = ctx.EventRegistrations.FirstOrDefault(r => r.Id == registrationId && r.EventId == eventId)
                      ?? throw new EventException(404, "not-found", "That player is no longer in the event.");
            change(ctx, ev, reg);
            return Detail(ctx, ev);
        });

    private EventRegistration Add(OmniCardDbContext ctx, StoreEvent ev, int customerId, string? playerId, EventRegistrationSource source, string by)
    {
        var now = Now;
        if (now >= ev.EndsAt)
            throw new EventException(409, "over", "This event is over.");
        if (!ctx.Customers.Any(c => c.Id == customerId))
            throw new EventException(404, "no-customer", "Customer not found.");
        if (counter.WalkInCustomerId(ctx) == customerId)
            throw new EventException(409, "walk-in", "Pick a customer: a seat needs a name.");
        // Seats whose time is over go to those already waiting before a newcomer.
        EventSeats.Expire(ctx, ev, now);
        if (ctx.EventRegistrations.Where(r => r.EventId == ev.Id && r.CustomerId == customerId).AsEnumerable().Any(r => r.IsActive))
            throw new EventException(409, "already", source == EventRegistrationSource.Kiosk
                ? "You are signed up for this event already." : "This customer is signed up already.");
        // Nobody jumps the line: while others wait, a newcomer waits too (staff can seat them by hand).
        var room = EventSeats.HasRoom(ctx, ev)
            && (now >= ev.CheckInClosesAt || !ctx.EventRegistrations.Any(r => r.EventId == ev.Id && r.Status == EventRegistrationStatus.Waitlisted));
        if (!room && !ev.EnableWaitlist)
            throw new EventException(409, "full", "This event is full.");
        var reg = new EventRegistration
        {
            EventId = ev.Id, CustomerId = customerId, PlayerId = PlayerIdOf(playerId), Source = source, CreatedAt = now, CreatedByName = by,
            Status = EventRegistrationStatus.Waitlisted,
            PaymentStatus = ev.EntryFee > 0m ? EventPaymentStatus.Unpaid : EventPaymentStatus.Free,
        };
        ctx.EventRegistrations.Add(reg);
        ev.Revision++;
        ctx.SaveChanges();
        if (room) EventSeats.Seat(ctx, ev, reg, now, by);
        return reg;
    }

    private static void RequireNoMoney(OmniCardDbContext ctx, EventRegistration reg)
    {
        if (reg.Status == EventRegistrationStatus.PendingPayment && EventSeats.HasMoney(ctx, reg))
            throw new EventException(409, "part-paid", $"Part of ticket #{reg.OrderId} is paid: finish or void it at the register.");
    }

    private static string? PlayerIdOf(string? text) => InventoryActions.Text(text, EventRegistration.MaxPlayerIdLength);

    private static void RequireOpen(StoreEvent ev)
    {
        if (ev.Status == StoreEventStatus.Cancelled) throw new EventException(409, "cancelled", "This event was cancelled.");
    }

    private static void CheckSite(SiteAccess access, int siteId)
    {
        if (!access.CanRead(siteId)) throw new EventException(404, "not-found", "Site not found.");
        if (!access.CanWrite(siteId)) throw new EventException(403, "read-only", "You can only look at this site's events.");
    }

    private static StoreEvent Find(OmniCardDbContext ctx, int id, SiteAccess access, bool write)
    {
        var ev = ctx.StoreEvents.FirstOrDefault(e => e.Id == id);
        if (ev is null || !access.CanRead(ev.SiteId)) throw new EventException(404, "not-found", "That event no longer exists.");
        if (write) CheckSite(access, ev.SiteId);
        return ev;
    }

    /// <summary>The later dates of the event's series that can still change.</summary>
    private static List<StoreEvent> Later(OmniCardDbContext ctx, StoreEvent ev) =>
        ev.SeriesId is null ? [] : ctx.StoreEvents
            .Where(e => e.SeriesId == ev.SeriesId && e.Id != ev.Id && e.StartsAt > ev.StartsAt
                && (e.Status == StoreEventStatus.Draft || e.Status == StoreEventStatus.Published))
            .OrderBy(e => e.StartsAt).ToList();

    /// <summary>The event changed: its Google copy, when it has or should have one, has to follow.</summary>
    private static void Touch(StoreEvent ev)
    {
        ev.Revision++;
        ev.SyncPending = ev.SyncToGoogle || ev.GoogleCalendarEventId is not null;
        if (!ev.SyncPending) ev.SyncError = null;
    }

    private void Write(OmniCardDbContext ctx, StoreEvent ev, StoreEventRequest r, DateTime startLocal, DateTime endLocal, TimeZoneInfo zone)
    {
        static EventException Bad(string message) => new(400, "invalid", message);
        var title = r.Title?.Trim() ?? "";
        if (title.Length is 0 or > StoreEvent.MaxTitleLength) throw Bad($"A title is 1 to {StoreEvent.MaxTitleLength} characters.");
        if (!Enum.TryParse<StoreEventType>(r.EventType, true, out var type) || !Enum.IsDefined(type)) throw Bad($"Unknown event type '{r.EventType}'.");
        CardGame? game = null;
        if (!string.IsNullOrWhiteSpace(r.Game))
            game = LocationsController.ParseGame(r.Game) ?? throw Bad($"Unknown game '{r.Game}'.");
        if (startLocal.Year is < 2000 or > 2100) throw Bad("Pick when the event starts.");
        if (endLocal <= startLocal) throw Bad("The event has to end after it starts.");
        if (endLocal - startLocal > TimeSpan.FromDays(14)) throw Bad("An event lasts at most 14 days.");
        if (r.MaxSlots is < 1 or > MaxSlotsLimit) throw Bad($"The number of slots is 1 to {MaxSlotsLimit}, or empty for no limit.");
        if (r.CheckInCutoffMinutes is < 0 or > 24 * 60) throw Bad("Check-in closes at most 24 hours before the start.");
        if (r.EntryFee < 0m || r.EntryFee > MaxFee || decimal.Round(r.EntryFee, 2) != r.EntryFee) throw Bad($"The entry fee is 0 to {MaxFee:0}.");
        if (r.ReservationHoldHours is < 1 or > EventSettings.MaxHoldHours) throw Bad($"Unpaid seats are kept 1 to {EventSettings.MaxHoldHours} hours.");
        if (r.Description?.Length > StoreEvent.MaxDescriptionLength) throw Bad($"The description is at most {StoreEvent.MaxDescriptionLength} characters.");
        if (r.PrizeSupportNotes?.Length > StoreEvent.MaxPrizeNotesLength) throw Bad($"The prize notes are at most {StoreEvent.MaxPrizeNotesLength} characters.");
        if (r.LinkedInventoryProductId is int productId && !ctx.Products.Any(p => p.Id == productId)) throw Bad("That product no longer exists.");

        ev.SiteId = r.SiteId;
        ev.Title = title;
        ev.EventType = type;
        ev.Game = game;
        ev.StartsAt = EventSchedule.ToUtc(startLocal, zone);
        ev.EndsAt = EventSchedule.ToUtc(endLocal, zone);
        ev.TimeZoneId = EventSchedule.IanaId(zone);
        ev.MaxSlots = r.MaxSlots;
        ev.EnableWaitlist = r.MaxSlots is not null && r.EnableWaitlist;
        ev.CheckInCutoffMinutes = r.CheckInCutoffMinutes;
        ev.EntryFee = r.EntryFee;
        ev.IsTaxable = r.IsTaxable;
        ev.ReservationHoldHours = r.ReservationHoldHours;
        ev.Description = InventoryActions.Text(r.Description, StoreEvent.MaxDescriptionLength);
        ev.PrizeSupportNotes = InventoryActions.Text(r.PrizeSupportNotes, StoreEvent.MaxPrizeNotesLength);
        ev.LinkedInventoryProductId = r.LinkedInventoryProductId;
        ev.SyncToGoogle = r.SyncToGoogle;
    }

    private sealed record Seats(int Taken, int Pending, int CheckedIn, int Waitlisted);

    private List<StoreEventDto> ToDtos(OmniCardDbContext ctx, IReadOnlyList<StoreEvent> events)
    {
        var now = Now;
        var ids = events.Select(e => e.Id).ToList();
        var seats = ctx.EventRegistrations.AsNoTracking().Where(r => ids.Contains(r.EventId))
            // An unpaid seat whose time is over is as good as free (unless money stands on its ticket).
            .Where(r => r.Status != EventRegistrationStatus.PendingPayment || r.ReservationExpiresAt > now
                || ctx.OrderPayments.Any(p => p.OrderId == r.OrderId))
            .GroupBy(r => new { r.EventId, r.Status }).Select(g => new { g.Key.EventId, g.Key.Status, Count = g.Count() }).ToList()
            .GroupBy(x => x.EventId).ToDictionary(g => g.Key, g =>
            {
                int Of(EventRegistrationStatus s) => g.Where(x => x.Status == s).Sum(x => x.Count);
                var (pending, registered, checkedIn) = (Of(EventRegistrationStatus.PendingPayment), Of(EventRegistrationStatus.Registered), Of(EventRegistrationStatus.CheckedIn));
                return new Seats(pending + registered + checkedIn, pending, checkedIn, Of(EventRegistrationStatus.Waitlisted));
            });
        var sites = InventoryActions.SiteNames(ctx);
        var productIds = events.Select(e => e.LinkedInventoryProductId).OfType<int>().Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id, p => p.Name);
        return events.Select(e =>
        {
            var s = seats.GetValueOrDefault(e.Id) ?? new Seats(0, 0, 0, 0);
            int? left = e.MaxSlots is int max ? Math.Max(0, max - s.Taken) : null;
            var zone = EventSchedule.Zone(e.TimeZoneId) ?? TimeZoneInfo.Utc;
            return new StoreEventDto
            {
                Id = e.Id, SiteId = e.SiteId, SiteName = sites.GetValueOrDefault(e.SiteId, ""), Title = e.Title, EventType = e.EventType.ToString(),
                Game = e.Game?.ToString(), GameName = e.Game?.DisplayName(), StartsAt = e.StartsAt.AsUtc(), EndsAt = e.EndsAt.AsUtc(),
                StartsAtLocal = EventSchedule.ToLocal(e.StartsAt, zone).ToString(LocalFormat, CultureInfo.InvariantCulture),
                EndsAtLocal = EventSchedule.ToLocal(e.EndsAt, zone).ToString(LocalFormat, CultureInfo.InvariantCulture),
                TimeZone = e.TimeZoneId, MaxSlots = e.MaxSlots, EnableWaitlist = e.EnableWaitlist, CheckInCutoffMinutes = e.CheckInCutoffMinutes,
                CheckInClosesAt = e.CheckInClosesAt.AsUtc(), EntryFee = e.EntryFee, IsTaxable = e.IsTaxable, ReservationHoldHours = e.ReservationHoldHours,
                Description = e.Description, PrizeSupportNotes = e.PrizeSupportNotes, LinkedInventoryProductId = e.LinkedInventoryProductId,
                LinkedProductName = e.LinkedInventoryProductId is int pid ? products.GetValueOrDefault(pid) : null,
                SeriesId = e.SeriesId, Status = e.Status.ToString(), SeatsTaken = s.Taken, Pending = s.Pending, CheckedIn = s.CheckedIn,
                Waitlisted = s.Waitlisted, SpotsLeft = left,
                Availability = left is null ? "Unlimited" : left > 0 && s.Waitlisted == 0 ? "Open" : e.EnableWaitlist ? "Waitlist" : "Full",
                SyncToGoogle = e.SyncToGoogle,
                SyncState = e.SyncError is not null ? "Failed" : e.SyncPending ? "Pending" : e.GoogleCalendarEventId is not null ? "Synced" : "Off",
                LastSyncedAt = e.LastSyncedAt.AsUtc(), SyncError = e.SyncError,
            };
        }).ToList();
    }

    private StoreEventDetailDto Detail(OmniCardDbContext ctx, StoreEvent ev)
    {
        var rows = (from r in ctx.EventRegistrations.AsNoTracking()
                    where r.EventId == ev.Id
                    join c in ctx.Customers.AsNoTracking() on r.CustomerId equals c.Id
                    orderby r.CreatedAt, r.Id
                    select new { Reg = r, c.Name, c.Email, c.Phone }).ToList();
        var line = 0;
        var regs = rows.Select(x => new EventRegistrationDto(x.Reg.Id, x.Reg.CustomerId, x.Name, x.Email, x.Phone, x.Reg.PlayerId,
            x.Reg.Status.ToString(), x.Reg.PaymentStatus.ToString(), x.Reg.Source.ToString(), x.Reg.CreatedAt.AsUtc(),
            x.Reg.ReservationExpiresAt.AsUtc(), x.Reg.OrderId, x.Reg.CheckedInAt.AsUtc(), x.Reg.KitGivenAt is not null, x.Reg.PrizeCredit,
            ev.Status == StoreEventStatus.Cancelled && x.Reg.PaymentStatus == EventPaymentStatus.Paid,
            x.Reg.Status == EventRegistrationStatus.Waitlisted ? ++line : null)).ToList();
        return new StoreEventDetailDto(ToDtos(ctx, [ev])[0], regs)
        {
            KitsDue = ev.LinkedInventoryProductId is null ? 0 : rows.Count(x => NeedsKit(x.Reg)),
            KitsInStock = ev.LinkedInventoryProductId is int productId ? FreeKits(ctx, productId, ev.SiteId).Sum(l => l.Free) : 0,
            LaterInSeries = Later(ctx, ev).Count,
            CheckInClosed = Now >= ev.CheckInClosesAt,
        };
    }
}
