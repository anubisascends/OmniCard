namespace OmniCard.Shared.CardNexus;

/// <summary>
/// A buyer's offer to the seller as CardNexus last described it; one row per offer and account (unique). Agreeing to one
/// makes no order and holds no copies: the buyer has two days to buy at that price, and the order then comes in like any other.
/// </summary>
public class CardNexusOffer
{
    public const int MaxIdLength = 200;

    public int Id { get; set; }
    public int SettingsId { get; set; }
    /// <summary>CardNexus's id.</summary>
    public string OfferId { get; set; } = "";
    /// <summary>See <see cref="CardNexusOfferStatus"/>.</summary>
    public string Status { get; set; } = "";
    public string BuyerUsername { get; set; } = "";

    /// <summary>The proposal on the table: an answer names it, so nobody agrees to an amount they didn't see.</summary>
    public string? ProposalId { get; set; }
    /// <summary>"buyer" or "seller".</summary>
    public string? ProposalBy { get; set; }
    public decimal OfferedAmount { get; set; }
    /// <summary>What the items cost without the offer.</summary>
    public decimal OriginalAmount { get; set; }
    public string Currency { get; set; } = "";
    public int ItemCount { get; set; }
    public int TotalQuantity { get; set; }

    /// <summary>"buyer", "seller", or null when nobody has to answer.</summary>
    public string? AwaitingResponseFrom { get; set; }
    public int BuyerProposalCount { get; set; }
    public string? VoidReason { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>CardNexus's own "last changed": an older copy never overwrites a newer one.</summary>
    public DateTime UpdatedAt { get; set; }
    /// <summary>Until when the buyer can buy at the agreed price; null before that.</summary>
    public DateTime? ExpiresAt { get; set; }
    /// <summary>What the seller may do now ("accept decline counter cancel"), separated by spaces.</summary>
    public string Actions { get; set; } = "";

    /// <summary>The proposal <see cref="Lines"/> were read for; another one than <see cref="ProposalId"/> = read them again.</summary>
    public string? LinesProposalId { get; set; }
    /// <summary>What staff were last told about.</summary>
    public string? Notified { get; set; }
    public DateTime SyncedAt { get; set; }

    public List<CardNexusOfferLine> Lines { get; set; } = [];

    public IReadOnlyList<string> ActionList => Actions.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>One item of a <see cref="CardNexusOffer"/>.</summary>
public class CardNexusOfferLine
{
    public int Id { get; set; }
    public int CardNexusOfferId { get; set; }
    /// <summary>CardNexus's id of the line for sale: <see cref="CardNexusListing.InventoryLineId"/> of the copies.</summary>
    public string ListingId { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string? ImageUrl { get; set; }
    public int Quantity { get; set; }
    public decimal OriginalUnitPrice { get; set; }
    /// <summary>Its share of the proposal on the table.</summary>
    public decimal? OfferedUnitPrice { get; set; }
}

public static class CardNexusOfferStatus
{
    public const string Pending = "pending", Countered = "countered", Accepted = "accepted", Declined = "declined",
        Cancelled = "cancelled", Voided = "voided";

    /// <summary>Still being talked about.</summary>
    public static readonly string[] Open = [Pending, Countered];
}
