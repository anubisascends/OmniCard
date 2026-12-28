using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Events;

public enum StoreEventType
{
    Tournament,
    PreRelease,
    SpecialRelease,
    League,
    OpenPlay,
    Other,
}

public enum StoreEventStatus
{
    /// <summary>Being prepared: only staff see it.</summary>
    Draft,
    /// <summary>Open for sign-ups; shown at the kiosk and on the public page until it starts.</summary>
    Published,
    InProgress,
    Completed,
    Cancelled,
}

/// <summary>
/// Something the store runs that customers sign up for (Events): a tournament, a prerelease, open play. Times are UTC;
/// <see cref="TimeZoneId"/> is the store's zone when it was saved, which every screen shows them in. Each date of a
/// repeating event is a row of its own, joined by <see cref="SeriesId"/>. Seats are counted from its
/// <see cref="EventRegistration"/>s; <see cref="Revision"/> goes up with every change of them, so two processes can't
/// both give the last seat away.
/// </summary>
public class StoreEvent
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;
    public const int MaxPrizeNotesLength = 2000;
    public const int MaxSyncErrorLength = 500;
    public const int DefaultHoldHours = 24;

    public int Id { get; set; }
    public int SiteId { get; set; } = Sites.Site.DefaultSiteId;
    public string Title { get; set; } = "";
    public StoreEventType EventType { get; set; }
    /// <summary>The game played; null for a general event.</summary>
    public CardGame? Game { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    /// <summary>The IANA zone the times were entered in.</summary>
    public string TimeZoneId { get; set; } = "UTC";
    /// <summary>The most players; null = no limit.</summary>
    public int? MaxSlots { get; set; }
    /// <summary>Once full, customers can queue for a seat (only with <see cref="MaxSlots"/>).</summary>
    public bool EnableWaitlist { get; set; } = true;
    /// <summary>Check-in closes this many minutes before the start; null = at the start.</summary>
    public int? CheckInCutoffMinutes { get; set; }
    /// <summary>What a seat costs, before tax. 0 = free. Changing it affects new sign-ups only.</summary>
    public decimal EntryFee { get; set; }
    public bool IsTaxable { get; set; }
    /// <summary>How long an unpaid seat is kept.</summary>
    public int ReservationHoldHours { get; set; } = DefaultHoldHours;
    /// <summary>Description, format and rules, shown to customers.</summary>
    public string? Description { get; set; }
    /// <summary>Prize support, for staff.</summary>
    public string? PrizeSupportNotes { get; set; }
    /// <summary>The product (a prerelease kit) each player gets one of.</summary>
    public int? LinkedInventoryProductId { get; set; }
    /// <summary>Shared by the dates of a repeating event.</summary>
    public string? SeriesId { get; set; }
    public StoreEventStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; } = "";
    /// <summary>Goes up with every change of the event or its seats (a concurrency token).</summary>
    public int Revision { get; set; }

    /// <summary>Keep a copy in the store's Google Calendar while it's published.</summary>
    public bool SyncToGoogle { get; set; }
    /// <summary>Its id in Google Calendar; null while it isn't there.</summary>
    public string? GoogleCalendarEventId { get; set; }
    /// <summary>The calendar that copy is in (the store may pick another one later).</summary>
    public string? GoogleCalendarId { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    /// <summary>Changed since the last sync.</summary>
    public bool SyncPending { get; set; }
    /// <summary>Why the last sync failed; null when it didn't.</summary>
    public string? SyncError { get; set; }

    /// <summary>When check-in closes: sign-ups end, unpaid seats are given up, and unclaimed ones can be released.</summary>
    public DateTime CheckInClosesAt => StartsAt.AddMinutes(-(CheckInCutoffMinutes ?? 0));
}

public enum EventRegistrationStatus
{
    /// <summary>A seat is kept until it's paid for at the counter or <see cref="EventRegistration.ReservationExpiresAt"/>.</summary>
    PendingPayment,
    Registered,
    Waitlisted,
    CheckedIn,
    /// <summary>Not paid for in time.</summary>
    Expired,
    Cancelled,
    /// <summary>Not checked in when staff released the unclaimed seats.</summary>
    NoShow,
}

public enum EventPaymentStatus
{
    Free,
    Unpaid,
    Paid,
    Refunded,
}

public enum EventRegistrationSource
{
    Staff,
    Kiosk,
}

/// <summary>
/// One customer's place in a <see cref="StoreEvent"/>. A paid event's seat is a line on a counter ticket
/// (<see cref="OrderId"/>, <c>OrderLine.EventRegistrationId</c>): paying the ticket pays for the seat, so tax, register
/// shifts, reports and refunds work as for any sale. At most one active registration per customer and event
/// (a filtered unique index).
/// </summary>
public class EventRegistration
{
    public const int MaxPlayerIdLength = 100;

    public int Id { get; set; }
    public int EventId { get; set; }
    public int CustomerId { get; set; }
    public EventRegistrationStatus Status { get; set; }
    public EventPaymentStatus PaymentStatus { get; set; }
    public EventRegistrationSource Source { get; set; }
    /// <summary>The player's id in the game's organized play (DCI, Bandai TCG+…).</summary>
    public string? PlayerId { get; set; }
    /// <summary>When they signed up: the waitlist's order.</summary>
    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; } = "";
    public DateTime? ReservationExpiresAt { get; set; }
    /// <summary>The ticket the entry fee is on (no foreign key: an unpaid one is deleted with the reservation).</summary>
    public int? OrderId { get; set; }
    public DateTime? CheckedInAt { get; set; }
    /// <summary>When the player's kit left stock.</summary>
    public DateTime? KitGivenAt { get; set; }
    /// <summary>Store credit won here, so a prize isn't paid out twice.</summary>
    public decimal PrizeCredit { get; set; }

    /// <summary>Takes up a seat.</summary>
    public bool HoldsSeat => Status is EventRegistrationStatus.PendingPayment or EventRegistrationStatus.Registered or EventRegistrationStatus.CheckedIn;
    /// <summary>Still in the event or waiting for it.</summary>
    public bool IsActive => HoldsSeat || Status == EventRegistrationStatus.Waitlisted;

    /// <summary>SQL for <see cref="IsActive"/> (the filtered unique index).</summary>
    public const string ActiveFilter = "[Status] IN ('PendingPayment','Registered','Waitlisted','CheckedIn')";
}

/// <summary>Store-wide event settings (<c>event-settings.json</c> in the data directory).</summary>
public sealed class EventSettings
{
    public const int MaxHoldHours = 24 * 30;

    /// <summary>The store's IANA time zone; null = the server's.</summary>
    public string? TimeZoneId { get; set; }
    /// <summary>How long new events keep an unpaid seat.</summary>
    public int ReservationHoldHours { get; set; } = StoreEvent.DefaultHoldHours;
    /// <summary>Signed-in customers can sign up at the kiosk.</summary>
    public bool ShowOnKiosk { get; set; } = true;
    /// <summary>List upcoming events on the public browsing page (when that is on).</summary>
    public bool ShowOnPublicPage { get; set; } = true;
}
