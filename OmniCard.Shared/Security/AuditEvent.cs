namespace OmniCard.Shared.Security;

/// <summary>
/// One line of the audit log: something staff did that the owner may want to check later (a price changed at the
/// counter, a discount over the limit, a void or refund, a store-credit or gift-card adjustment, a register count,
/// an applied reprice…). Written in the same transaction as what it records; never changed afterwards.
/// <see cref="Summary"/> is plain English made when it happened; <see cref="Details"/> holds the before/after.
/// </summary>
public class AuditEvent
{
    public const int MaxSummaryLength = 500;
    public const int MaxReasonLength = 500;

    public long Id { get; set; }
    public DateTime At { get; set; }

    /// <summary>One of <see cref="AuditKinds"/>.</summary>
    public string Kind { get; set; } = "";

    /// <summary>Who did it (null = the system, e.g. an automatic reprice).</summary>
    public int? UserId { get; set; }
    public string UserName { get; set; } = "";

    /// <summary>The manager whose PIN approved it, when the user couldn't do it alone.</summary>
    public int? ApprovedByUserId { get; set; }
    public string? ApprovedByName { get; set; }

    public int? SiteId { get; set; }
    public int? OrderId { get; set; }
    public int? CustomerId { get; set; }

    /// <summary>The money it's about (a refund, an adjustment, an over/short, a price after a change).</summary>
    public decimal? Amount { get; set; }

    public string Summary { get; set; } = "";
    public string? Reason { get; set; }

    /// <summary>JSON: what it was before and after, and anything else worth keeping.</summary>
    public string? Details { get; set; }
}

/// <summary>The kinds of <see cref="AuditEvent"/>.</summary>
public static class AuditKinds
{
    /// <summary>A counter line's price changed away from the shelf price.</summary>
    public const string PriceOverride = "PriceOverride";
    /// <summary>A discount (or tax taken off) given on a manager's approval, or a paid sale over the discount limit.</summary>
    public const string Discount = "Discount";
    public const string Void = "Void";
    /// <summary>Money given back: a return with a refund, a cancelled pre-order's refund.</summary>
    public const string Refund = "Refund";
    public const string StoreCreditAdjust = "StoreCreditAdjust";
    public const string GiftCardAdjust = "GiftCardAdjust";
    /// <summary>A register shift closed: expected vs counted cash.</summary>
    public const string RegisterClose = "RegisterClose";
    /// <summary>Cash paid into or out of a register drawer.</summary>
    public const string CashMovement = "CashMovement";
    /// <summary>A reprice applied (by hand or automatically).</summary>
    public const string Reprice = "Reprice";
    public const string PinLockout = "PinLockout";
    public const string PinCleared = "PinCleared";
    public const string RegisterEnrolled = "RegisterEnrolled";
    public const string RegisterRevoked = "RegisterRevoked";
    /// <summary>Copies taken out of inventory without a sale: a gift, giveaway, damage, loss (Remove from inventory).</summary>
    public const string WriteOff = "WriteOff";
    /// <summary>A write-off voided: its copies came back into inventory.</summary>
    public const string WriteOffVoid = "WriteOffVoid";
    /// <summary>A customer's reward points changed by hand.</summary>
    public const string PointsAdjust = "PointsAdjust";
    /// <summary>A customer's reward level set (or locked) by hand.</summary>
    public const string RewardLevel = "RewardLevel";

    /// <summary>A customer's kiosk PIN set or removed by staff, set or changed by the customer, or locked after wrong tries.</summary>
    public const string KioskPin = "KioskPin";
    /// <summary>A customer changed their own address at a kiosk.</summary>
    public const string KioskAddress = "KioskAddress";
    /// <summary>A new customer made their own account at a kiosk.</summary>
    public const string KioskSignUp = "KioskSignUp";

    /// <summary>A store event cancelled, its unclaimed seats released, or a paid player taken off without a refund.</summary>
    public const string Event = "Event";

    /// <summary>An admin corrected a recorded movement between locations (and the stock with it).</summary>
    public const string LocationMovementEdit = "LocationMovementEdit";

    /// <summary>Stock dispatched to another site, received, received with a discrepancy, or called back.</summary>
    public const string StockTransfer = "StockTransfer";

    /// <summary>A CardNexus price set by hand, or the account's whole stock replaced.</summary>
    public const string CardNexus = "CardNexus";

    public static readonly IReadOnlyList<string> All =
    [
        PriceOverride, Discount, Void, Refund, StoreCreditAdjust, GiftCardAdjust, RegisterClose, CashMovement, Reprice,
        PinLockout, PinCleared, RegisterEnrolled, RegisterRevoked, WriteOff, WriteOffVoid, PointsAdjust, RewardLevel,
        KioskPin, KioskAddress, KioskSignUp, Event, LocationMovementEdit, StockTransfer, CardNexus,
    ];
}
