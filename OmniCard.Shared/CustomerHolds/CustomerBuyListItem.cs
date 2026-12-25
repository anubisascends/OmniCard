using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;

namespace OmniCard.Shared.CustomerHolds;

/// <summary>Whether a customer's request takes any printing of the card or only the one it was added from.</summary>
public enum CustomerBuyListMatchSpecificity
{
    /// <summary>Any printing of the card (by its name without printing details, <see cref="BuyListMatcher.BaseName"/>).</summary>
    AnyPrinting,

    /// <summary>Only <see cref="CustomerBuyListItem.GameCardId"/> (one set + collector number).</summary>
    ExactPrinting,
}

/// <summary>The finish a customer's request takes.</summary>
public enum CustomerBuyListFinish
{
    Any,
    NonFoil,
    Foil,
}

/// <summary>Where a customer's request stands. <see cref="Active"/> and <see cref="PartiallyMatched"/> still take
/// copies; <see cref="PartiallyMatched"/> means some copies are held or bought already (see
/// <c>CustomerHoldMath.StatusOf</c>).</summary>
public enum CustomerBuyListItemStatus
{
    Active,
    PartiallyMatched,
    Fulfilled,
    Cancelled,
}

/// <summary>
/// One card a customer is looking for: the store's staff write it down, and copies of it coming into stock (scans,
/// imports, card adds, intake, returns) are matched to it and flagged to hold for the customer
/// (<see cref="CustomerBuyListMatch"/>). Unlike <see cref="BuyListEntry"/> (cards the store wants to buy), this is a
/// card the store means to sell to one customer. Deleting the customer deletes their list.
/// </summary>
public class CustomerBuyListItem
{
    public const int MaxNameLength = 300;
    public const int MaxNoteLength = 500;
    public const int MaxQuantity = 999;

    /// <summary>The most copies of one card a customer can ask for themselves at a kiosk.</summary>
    public const int MaxKioskQuantity = 20;

    public int Id { get; set; }

    public int CustomerId { get; set; }

    public CardGame Game { get; set; }

    /// <summary>The site whose stock it waits for, or null for any site.</summary>
    public int? SiteId { get; set; }

    /// <summary>The name of the printing it was added from.</summary>
    public string Name { get; set; } = "";

    /// <summary><see cref="Name"/> without printing details (<see cref="BuyListMatcher.BaseName"/>).</summary>
    public string MatchName { get; set; } = "";

    /// <summary>The printing it was added from: its art and label, and the only one it takes with
    /// <see cref="CustomerBuyListMatchSpecificity.ExactPrinting"/>.</summary>
    public string GameCardId { get; set; } = "";
    public string? SetCode { get; set; }
    public string? SetName { get; set; }
    public string? CollectorNumber { get; set; }
    public string? ImageUri { get; set; }

    public CustomerBuyListMatchSpecificity MatchSpecificity { get; set; }

    public CustomerBuyListFinish Finish { get; set; }

    /// <summary>The customer also takes graded copies (slabs). Off = raw copies only.</summary>
    public bool IncludeSlabs { get; set; }

    /// <summary>The worst condition taken (<c>NM</c>, <c>LP</c>, <c>MP</c>, <c>HP</c>, <c>DMG</c>); null = any. A slab
    /// has a grade instead, so it always passes.</summary>
    public string? MinCondition { get; set; }

    /// <summary>The most the customer will pay for one copy; copies whose market price is above it aren't matched.
    /// Null = no limit.</summary>
    public decimal? MaxPrice { get; set; }

    public BuyListPriority Priority { get; set; }

    public int DesiredQuantity { get; set; } = 1;

    /// <summary>Copies the customer has had (holds fulfilled).</summary>
    public int FulfilledQuantity { get; set; }

    public CustomerBuyListItemStatus Status { get; set; }

    /// <summary>Staff note (budget, what the customer said). Never shown to the customer: see <see cref="CustomerNote"/>.</summary>
    public string? Notes { get; set; }

    /// <summary>What the customer wrote themselves at a kiosk (shown to them and to staff).</summary>
    public string? CustomerNote { get; set; }

    /// <summary>The customer added it themselves at a kiosk.</summary>
    public bool AddedAtKiosk { get; set; }

    /// <summary>When the request lapses (it stops matching after this); null = never.</summary>
    public DateTime? ExpiresAt { get; set; }

    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
