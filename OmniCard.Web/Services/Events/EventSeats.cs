using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Events;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Shared.Events;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.Events;

/// <summary>An event request that can't be done: <see cref="StatusCode"/> is the HTTP answer, <see cref="Code"/> a
/// machine-readable reason for the kiosk.</summary>
public sealed class EventException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}

/// <summary>
/// Moves seats of a <see cref="StoreEvent"/> and the counter tickets their entry fees are on. Everything here changes the
/// caller's context, inside its transaction and <b>under the checkout's lock</b> (<c>CheckoutService.Paying</c>), so the
/// register, the kiosk and the sweep never give the same seat away twice. <see cref="CheckoutService"/> and
/// <see cref="ReturnService"/> call the hooks at the bottom when a ticket is paid, thrown away or returned.
/// </summary>
internal static class EventSeats
{
    public static int Taken(OmniCardDbContext ctx, int eventId) =>
        ctx.EventRegistrations.Count(r => r.EventId == eventId && (r.Status == EventRegistrationStatus.PendingPayment
            || r.Status == EventRegistrationStatus.Registered || r.Status == EventRegistrationStatus.CheckedIn));

    public static bool HasRoom(OmniCardDbContext ctx, StoreEvent ev) => ev.MaxSlots is not int max || Taken(ctx, ev.Id) < max;

    /// <summary>Gives a saved registration a seat: at once when the event is free, else kept until its ticket, made here, is
    /// paid. Saves.</summary>
    public static void Seat(OmniCardDbContext ctx, StoreEvent ev, EventRegistration reg, DateTime now, string by)
    {
        if (ev.EntryFee <= 0m)
        {
            reg.Status = EventRegistrationStatus.Registered;
            reg.PaymentStatus = EventPaymentStatus.Free;
            reg.ReservationExpiresAt = null;
        }
        else
        {
            var order = MakeTicket(ctx, ev, reg, now, by);
            reg.Status = EventRegistrationStatus.PendingPayment;
            reg.PaymentStatus = EventPaymentStatus.Unpaid;
            reg.ReservationExpiresAt = EventSchedule.HoldUntil(ev, now);
            reg.OrderId = order.Id;
        }
        ev.Revision++;
        ctx.SaveChanges();
    }

    /// <summary>The entry fee as an ad-hoc line of the Events department: taxed at that department's rate when the event is
    /// taxable.</summary>
    public static OrderLine FeeLine(OmniCardDbContext ctx, StoreEvent ev, int orderId, int? registrationId)
    {
        var department = ctx.Departments.AsNoTracking().FirstOrDefault(d => d.SystemKey == Departments.Events);
        var name = $"{ev.Title} – entry";
        return new OrderLine
        {
            OrderId = orderId,
            IsAdHoc = true,
            EventRegistrationId = registrationId,
            DepartmentId = department?.Id,
            DepartmentNameSnapshot = department?.Name,
            NameSnapshot = name,
            Quantity = 1,
            UnitSalePrice = ev.EntryFee,
            ShelfPrice = ev.EntryFee,
            Taxable = ev.IsTaxable,
        };
    }

    /// <summary>A parked counter ticket with the entry fee on it, waiting for the customer at the event's site.</summary>
    private static Order MakeTicket(OmniCardDbContext ctx, StoreEvent ev, EventRegistration reg, DateTime now, string by)
    {
        var exempt = ctx.Customers.AsNoTracking().Where(c => c.Id == reg.CustomerId).Select(c => c.TaxExempt).FirstOrDefault();
        var order = new Order
        {
            CustomerId = reg.CustomerId,
            SiteId = ev.SiteId,
            Channel = SalesChannel.Counter,
            Status = OrderStatus.Created,
            StageKey = OrderStatus.Created.ToString().ToLowerInvariant(),
            OrderDate = now,
            CreatedAt = now,
            ParkedAt = now,
            CashierName = by,
            TaxExempt = exempt,
            Notes = ev.Title.Length > CheckoutService.MaxNoteLength ? ev.Title[..CheckoutService.MaxNoteLength] : ev.Title,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        ctx.OrderLines.Add(FeeLine(ctx, ev, order.Id, reg.Id));
        return order;
    }

    /// <summary>Money stands on the registration's unpaid ticket (a tab): its seat isn't given up without the counter.</summary>
    public static bool HasMoney(OmniCardDbContext ctx, EventRegistration reg) =>
        reg.OrderId is int id && ctx.OrderPayments.Where(p => p.OrderId == id).Select(p => p.Amount).AsEnumerable().Sum() != 0m;

    /// <summary>Ends a registration and takes its unpaid entry fee off the ticket, which goes too when nothing else is on it.
    /// Saves. Call <see cref="Fill"/> afterwards.</summary>
    public static void Release(OmniCardDbContext ctx, StoreEvent ev, EventRegistration reg, EventRegistrationStatus status)
    {
        if (reg.Status == EventRegistrationStatus.PendingPayment && reg.OrderId is int orderId)
        {
            var order = ctx.Orders.FirstOrDefault(o => o.Id == orderId);
            var lines = ctx.OrderLines.Where(l => l.OrderId == orderId).ToList();
            var fee = lines.Where(l => l.EventRegistrationId == reg.Id).ToList();
            if (order is not null && CheckoutService.IsOpenCart(order) && fee.Count > 0)
            {
                ctx.OrderLines.RemoveRange(fee);
                order.CartRevision++; // a register showing it sees that it changed
                if (lines.Count == fee.Count && !ctx.OrderPayments.Any(p => p.OrderId == orderId))
                    ctx.Orders.Remove(order);
            }
            reg.OrderId = null;
        }
        reg.Status = status;
        reg.ReservationExpiresAt = null;
        ev.Revision++;
        ctx.SaveChanges();
    }

    /// <summary>Offers free seats to the waitlist, in order, until check-in closes (after that staff seat people by hand).
    /// Each one promoted is a notification, so staff can tell the customer. Saves.</summary>
    public static int Fill(OmniCardDbContext ctx, StoreEvent ev, DateTime now)
    {
        if (ev.Status is not (StoreEventStatus.Published or StoreEventStatus.InProgress) || now >= ev.CheckInClosesAt)
            return 0;
        var waiting = ctx.EventRegistrations.Where(r => r.EventId == ev.Id && r.Status == EventRegistrationStatus.Waitlisted)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id);
        var free = ev.MaxSlots is int max ? max - Taken(ctx, ev.Id) : int.MaxValue;
        if (free <= 0) return 0;
        var next = waiting.Take(free).ToList();
        foreach (var reg in next)
        {
            Seat(ctx, ev, reg, now, "Waitlist");
            Notify(ctx, NotificationKinds.EventWaitlistPromoted, ev, reg, now);
        }
        if (next.Count > 0) ctx.SaveChanges();
        return next.Count;
    }

    /// <summary>Gives up the event's unpaid seats whose time is over (not one with money on its ticket), then fills them.
    /// Saves.</summary>
    public static int Expire(OmniCardDbContext ctx, StoreEvent ev, DateTime now)
    {
        var due = ctx.EventRegistrations.Where(r => r.EventId == ev.Id && r.Status == EventRegistrationStatus.PendingPayment
            && r.ReservationExpiresAt != null && r.ReservationExpiresAt <= now).ToList();
        var expired = 0;
        foreach (var reg in due.Where(r => !HasMoney(ctx, r)))
        {
            Release(ctx, ev, reg, EventRegistrationStatus.Expired);
            Notify(ctx, NotificationKinds.EventReservationExpired, ev, reg, now);
            expired++;
        }
        if (expired > 0) ctx.SaveChanges();
        return expired + Fill(ctx, ev, now);
    }

    private static void Notify(OmniCardDbContext ctx, string kind, StoreEvent ev, EventRegistration reg, DateTime now)
    {
        var customer = ctx.Customers.AsNoTracking().Where(c => c.Id == reg.CustomerId).Select(c => c.Name).FirstOrDefault() ?? "";
        Notifier.Add(ctx, kind, new { customer, title = ev.Title }, $"/events/{ev.Id}", Permissions.EventsView, ev.SiteId, at: now);
    }

    // ── What the register tells us ───────────────────────────────────────────────────────────────────

    private static List<(EventRegistration Reg, StoreEvent Event)> On(OmniCardDbContext ctx, IEnumerable<OrderLine> lines)
    {
        var ids = lines.Select(l => l.EventRegistrationId).OfType<int>().Distinct().ToList();
        if (ids.Count == 0) return [];
        var regs = ctx.EventRegistrations.Where(r => ids.Contains(r.Id)).ToList();
        var eventIds = regs.Select(r => r.EventId).Distinct().ToList();
        var events = ctx.StoreEvents.Where(e => eventIds.Contains(e.Id)).ToDictionary(e => e.Id);
        return regs.Select(r => (r, events[r.EventId])).ToList();
    }

    /// <summary>Refuses money for an entry fee whose seat is gone (the event was cancelled, or the reservation ended).</summary>
    /// <exception cref="CheckoutException">409.</exception>
    public static void RequireSeats(OmniCardDbContext ctx, IReadOnlyList<OrderLine> lines)
    {
        var held = On(ctx, lines).Where(x => x.Reg.Status == EventRegistrationStatus.PendingPayment).Select(x => x.Reg.Id).ToHashSet();
        var gone = lines.FirstOrDefault(l => l.EventRegistrationId is int id && !held.Contains(id));
        if (gone is not null)
            throw new CheckoutException(409, $"{gone.NameSnapshot}: this seat is no longer reserved. Take it off the ticket first.");
    }

    /// <summary>The ticket was paid in full: its seats are taken for good. Someone paying while the event is running is
    /// there, so they're checked in too. The caller saves.</summary>
    public static void Paid(OmniCardDbContext ctx, IReadOnlyList<OrderLine> lines, DateTime now)
    {
        foreach (var (reg, ev) in On(ctx, lines))
        {
            var here = ev.Status == StoreEventStatus.InProgress;
            reg.Status = here ? EventRegistrationStatus.CheckedIn : EventRegistrationStatus.Registered;
            if (here) reg.CheckedInAt = now;
            reg.PaymentStatus = EventPaymentStatus.Paid;
            reg.ReservationExpiresAt = null;
            ev.Revision++;
        }
    }

    /// <summary>Entry fees left their unpaid ticket (line removed, ticket thrown away): their seats go to the next in line.
    /// Saves.</summary>
    public static void Dropped(OmniCardDbContext ctx, IReadOnlyList<OrderLine> lines, DateTime now)
    {
        foreach (var (reg, ev) in On(ctx, lines).Where(x => x.Reg.Status == EventRegistrationStatus.PendingPayment))
        {
            reg.Status = EventRegistrationStatus.Cancelled;
            reg.ReservationExpiresAt = null;
            reg.OrderId = null;
            ev.Revision++;
            ctx.SaveChanges();
            Fill(ctx, ev, now);
        }
    }

    /// <summary>Entry fees were given back: the player is out unless already checked in. Saves.</summary>
    public static void Refunded(OmniCardDbContext ctx, IReadOnlyList<OrderLine> lines, DateTime now)
    {
        foreach (var (reg, ev) in On(ctx, lines))
        {
            reg.PaymentStatus = EventPaymentStatus.Refunded;
            if (reg.Status == EventRegistrationStatus.Registered) reg.Status = EventRegistrationStatus.Cancelled;
            ev.Revision++;
            ctx.SaveChanges();
            Fill(ctx, ev, now);
        }
    }
}
