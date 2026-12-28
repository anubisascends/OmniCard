namespace OmniCard.Api.Contracts;

/// <summary>A store event as staff see it. <see cref="StartsAt"/> is UTC; <see cref="StartsAtLocal"/> is the wall time in
/// <see cref="TimeZone"/> (<c>yyyy-MM-ddTHH:mm</c>), which is what the editor edits. <see cref="Availability"/>:
/// <c>Unlimited</c>, <c>Open</c>, <c>Waitlist</c> or <c>Full</c>.</summary>
public sealed record StoreEventDto
{
    public int Id { get; init; }
    public int SiteId { get; init; }
    public string SiteName { get; init; } = "";
    public string Title { get; init; } = "";
    public string EventType { get; init; } = "";
    public string? Game { get; init; }
    public string? GameName { get; init; }
    public DateTime StartsAt { get; init; }
    public DateTime EndsAt { get; init; }
    public string StartsAtLocal { get; init; } = "";
    public string EndsAtLocal { get; init; } = "";
    public string TimeZone { get; init; } = "";
    public int? MaxSlots { get; init; }
    public bool EnableWaitlist { get; init; }
    public int? CheckInCutoffMinutes { get; init; }
    public DateTime CheckInClosesAt { get; init; }
    public decimal EntryFee { get; init; }
    public bool IsTaxable { get; init; }
    public int ReservationHoldHours { get; init; }
    public string? Description { get; init; }
    public string? PrizeSupportNotes { get; init; }
    public int? LinkedInventoryProductId { get; init; }
    public string? LinkedProductName { get; init; }
    public string? SeriesId { get; init; }
    public string Status { get; init; } = "";
    /// <summary>Seats taken, unpaid ones included.</summary>
    public int SeatsTaken { get; init; }
    public int Pending { get; init; }
    public int CheckedIn { get; init; }
    public int Waitlisted { get; init; }
    public int? SpotsLeft { get; init; }
    public string Availability { get; init; } = "";
    public bool SyncToGoogle { get; init; }
    /// <summary><c>Off</c>, <c>Pending</c>, <c>Synced</c> or <c>Failed</c>.</summary>
    public string SyncState { get; init; } = "Off";
    public DateTime? LastSyncedAt { get; init; }
    public string? SyncError { get; init; }
}

/// <summary>One customer's place in an event. <see cref="OrderId"/>: the counter ticket (or sale) its entry fee is on.
/// <see cref="NeedsRefund"/>: the event was cancelled and the fee wasn't given back yet.</summary>
public sealed record EventRegistrationDto(int Id, int CustomerId, string CustomerName, string? Email, string? Phone, string? PlayerId,
    string Status, string PaymentStatus, string Source, DateTime CreatedAt, DateTime? ReservationExpiresAt, int? OrderId,
    DateTime? CheckedInAt, bool KitGiven, decimal PrizeCredit, bool NeedsRefund, int? WaitlistPosition);

public sealed record StoreEventDetailDto(StoreEventDto Event, IReadOnlyList<EventRegistrationDto> Registrations)
{
    /// <summary>Players who should have a kit and don't yet.</summary>
    public int KitsDue { get; init; }
    /// <summary>Kits free to give at the event's site.</summary>
    public int KitsInStock { get; init; }
    /// <summary>Later dates of the same series (still open to change).</summary>
    public int LaterInSeries { get; init; }
    /// <summary>The time check-in closes has passed: unclaimed seats can be released, and sign-ups at the kiosk are over.</summary>
    public bool CheckInClosed { get; init; }
}

/// <summary>How a new event repeats: <see cref="Frequency"/> <c>Weekly</c> | <c>BiWeekly</c> | <c>Monthly</c>, for
/// <see cref="Count"/> dates or until <see cref="Until"/> (one of them).</summary>
public sealed record EventRecurrenceRequest(string Frequency, int? Count = null, DateOnly? Until = null);

/// <summary>Everything about an event that can be typed. Times are wall times in the store's zone. <see cref="Recurrence"/>
/// and <see cref="Publish"/> count only when it's made.</summary>
public sealed record StoreEventRequest
{
    public int SiteId { get; init; }
    public string Title { get; init; } = "";
    public string EventType { get; init; } = "Tournament";
    public string? Game { get; init; }
    public DateTime StartsAtLocal { get; init; }
    public DateTime EndsAtLocal { get; init; }
    public int? MaxSlots { get; init; }
    public bool EnableWaitlist { get; init; } = true;
    public int? CheckInCutoffMinutes { get; init; }
    public decimal EntryFee { get; init; }
    public bool IsTaxable { get; init; }
    public int ReservationHoldHours { get; init; } = 24;
    public string? Description { get; init; }
    public string? PrizeSupportNotes { get; init; }
    public int? LinkedInventoryProductId { get; init; }
    public bool SyncToGoogle { get; init; }
    public EventRecurrenceRequest? Recurrence { get; init; }
    public bool Publish { get; init; }
}

/// <summary><see cref="Status"/>: <c>Published</c>, <c>InProgress</c>, <c>Completed</c>, <c>Cancelled</c> or <c>Draft</c>.
/// <see cref="Following"/>: also the later dates of its series.</summary>
public sealed record EventStatusRequest(string Status, bool Following = false, string? Reason = null);

public sealed record EventRegisterRequest(int CustomerId, string? PlayerId = null);
public sealed record EventPlayerRequest(string? PlayerId);
/// <summary><see cref="WithoutRefund"/>: take a paid player off and keep the entry fee.</summary>
public sealed record EventCancelRegistrationRequest(bool WithoutRefund = false, string? Reason = null);
/// <summary>What was done, and to how many.</summary>
public sealed record EventActionResultDto(int Count, StoreEventDetailDto Detail);

/// <summary>Store credit for a player: <see cref="Previous"/> is what the page showed as already given (409 when it moved,
/// so two people can't both pay the same prize).</summary>
public sealed record EventPrizeLineRequest(int RegistrationId, decimal Amount, decimal Previous);
public sealed record EventPrizesRequest(IReadOnlyList<EventPrizeLineRequest> Prizes);

/// <summary>Settings ▸ Events. <see cref="TimeZoneId"/> null = the server's (<see cref="ServerTimeZone"/>).</summary>
public sealed record EventSettingsDto(string? TimeZoneId, int ReservationHoldHours, bool ShowOnKiosk, bool ShowOnPublicPage)
{
    public string ServerTimeZone { get; init; } = "";
    /// <summary>New events can be written to Google Calendar.</summary>
    public bool GoogleConnected { get; init; }
}

/// <summary>The Google Calendar connection. The client secret is never sent back.</summary>
public sealed record GoogleCalendarStatusDto(string? ClientId, bool HasClientSecret, bool Connected, string? CalendarId, string? CalendarName,
    string RedirectUri)
{
    /// <summary>Google refused the sign-in (it was revoked or ran out): connect again.</summary>
    public bool NeedsReconnect { get; init; }
    public int Pending { get; init; }
    public int Failed { get; init; }
}
public sealed record GoogleCalendarCredentialsRequest(string ClientId, string? ClientSecret);
public sealed record GoogleCalendarDto(string Id, string Name, bool Primary);
public sealed record GoogleCalendarPickRequest(string CalendarId);
public sealed record GoogleAuthUrlDto(string Url);

/// <summary>An upcoming event at the kiosk, with the signed-in customer's own place in it (<see cref="MyStatus"/>, null when
/// they have none or nobody is signed in).</summary>
public sealed record KioskEventDto(int Id, string Title, string EventType, string? GameName, DateTime StartsAt, DateTime EndsAt, string TimeZone,
    decimal EntryFee, string Availability, int? SpotsLeft, string? Description)
{
    public string? MyStatus { get; init; }
    public DateTime? MyReservationExpiresAt { get; init; }
    public int? MyWaitlistPosition { get; init; }
    /// <summary>Their seat is paid for: only staff can take them off.</summary>
    public bool MyPaid { get; init; }
    /// <summary>Signed in: what a seat costs this customer with tax (null for a free event).</summary>
    public decimal? TotalWithTax { get; init; }
    /// <summary>Signed in: their store credit covers <see cref="TotalWithTax"/>.</summary>
    public bool CanPayWithCredit { get; init; }
    /// <summary>Signed in: the player id they used last for this game.</summary>
    public string? LastPlayerId { get; init; }
}

/// <summary>Sign up. <see cref="PayWithCredit"/> only when the customer chose it, with <see cref="ExpectedTotal"/> as they saw
/// it (409 when it moved).</summary>
public sealed record KioskEventSignUpRequest(string? PlayerId = null, bool PayWithCredit = false, decimal? ExpectedTotal = null);

/// <summary>An upcoming event on the public page: nothing about who signed up.</summary>
public sealed record PublicEventDto(string Title, string EventType, string? Game, DateTime StartsAt, DateTime EndsAt, string TimeZone,
    decimal EntryFee, string Availability, int? SpotsLeft, string? Description, string? PublicLocationName);
