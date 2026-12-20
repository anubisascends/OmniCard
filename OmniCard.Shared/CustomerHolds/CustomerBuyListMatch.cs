namespace OmniCard.Shared.CustomerHolds;

/// <summary>Where a hold stands. <see cref="PendingHold"/>, <see cref="OnHold"/> and <see cref="Contacted"/> keep the
/// copies for the customer (<see cref="CustomerBuyListMatch.IsActive"/>); "expired" is not stored: an active hold
/// whose <see cref="CustomerBuyListMatch.HoldExpiresAt"/> has passed (<c>CustomerHoldMath.IsExpired</c>).</summary>
public enum CustomerHoldStatus
{
    /// <summary>Flagged when the copies came in: kept for the customer, waiting for staff to confirm the hold. Its
    /// timer hasn't started.</summary>
    PendingHold,

    /// <summary>Held; the timer runs (unless it starts on contact, or the store holds without expiring).</summary>
    OnHold,

    /// <summary>Held, and the customer was told.</summary>
    Contacted,

    /// <summary>The customer had the copies (bought them, or an order was made for them).</summary>
    Fulfilled,

    /// <summary>Let go (declined, expired or not wanted): the copies went back to stock or to the next customer.</summary>
    Released,

    /// <summary>The copies left stock some other way (sold, deleted, merged away) before the hold ended.</summary>
    Cancelled,
}

/// <summary>When a hold's countdown starts.</summary>
public enum HoldTimerStart
{
    /// <summary>When the hold is confirmed.</summary>
    OnHold,

    /// <summary>When the customer is marked as contacted, so an uncontacted hold never expires.</summary>
    OnContacted,
}

/// <summary>
/// Copies of one lot matched to a <see cref="CustomerBuyListItem"/>: flagged when they came in, then held, the
/// customer contacted, and fulfilled or released. While <see cref="IsActive"/> the copies are reserved (they count
/// like copies on an open order: not sold to anyone else, listed or opened). <see cref="LotId"/> has no foreign key:
/// the lot may sell or go, and the hold is then cancelled the next time holds are read (<c>CustomerHoldService.Reconcile</c>).
/// Card details are snapshots, so the history still reads after the lot is gone.
/// </summary>
public class CustomerBuyListMatch
{
    public const int MaxNoteLength = 500;

    public int Id { get; set; }

    public int ItemId { get; set; }

    /// <summary>The item's customer (kept here to group and count holds without a join).</summary>
    public int CustomerId { get; set; }

    public int LotId { get; set; }

    public int Quantity { get; set; }

    public CustomerHoldStatus Status { get; set; }

    public string NameSnapshot { get; set; } = "";
    public string? SetCodeSnapshot { get; set; }
    public string? CollectorNumberSnapshot { get; set; }
    public string? ConditionSnapshot { get; set; }
    public bool IsFoilSnapshot { get; set; }

    /// <summary>When the hold was confirmed (null while pending).</summary>
    public DateTime? HoldStartedAt { get; set; }

    /// <summary>When the hold lapses; null = it doesn't (yet). Set from the hold window when the timer starts, or by
    /// hand (<see cref="ExpiresSetByHand"/>).</summary>
    public DateTime? HoldExpiresAt { get; set; }

    /// <summary>Staff set <see cref="HoldExpiresAt"/> themselves (an override or an extension): contacting the
    /// customer leaves it alone.</summary>
    public bool ExpiresSetByHand { get; set; }

    /// <summary>When the customer was first told.</summary>
    public DateTime? ContactedAt { get; set; }

    /// <summary>When they were last told, and how often.</summary>
    public DateTime? LastContactedAt { get; set; }
    public int ContactCount { get; set; }

    /// <summary>The latest contact note ("Left voicemail").</summary>
    public string? ContactNote { get; set; }

    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedByName { get; set; }

    /// <summary>Why it was released or cancelled, or what fulfilled it.</summary>
    public string? ResolvedNote { get; set; }

    /// <summary>The order made for the copies when the hold was turned into one (no foreign key).</summary>
    public int? OrderId { get; set; }

    public DateTime CreatedAt { get; set; }

    public bool IsActive => IsActiveStatus(Status);

    public static bool IsActiveStatus(CustomerHoldStatus status) =>
        status is CustomerHoldStatus.PendingHold or CustomerHoldStatus.OnHold or CustomerHoldStatus.Contacted;

    /// <summary>The statuses that keep copies (for queries, which can't call <see cref="IsActive"/>).</summary>
    public static readonly CustomerHoldStatus[] ActiveStatuses =
        [CustomerHoldStatus.PendingHold, CustomerHoldStatus.OnHold, CustomerHoldStatus.Contacted];
}
