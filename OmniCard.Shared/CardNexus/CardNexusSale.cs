namespace OmniCard.Shared.CardNexus;

/// <summary>A sale (an order where the account is the seller) as <c>GET /sales</c> and <c>GET /sales/{orderNumber}</c>
/// describe it, reduced to what OmniCard keeps. Dates are UTC; amounts are in the seller's currency.</summary>
public sealed record CardNexusSale
{
    public required string OrderNumber { get; init; }
    /// <summary>See <see cref="CardNexusSaleStatus"/>. CardNexus may add others.</summary>
    public required string Status { get; init; }
    public required DateTime PlacedAt { get; init; }
    public required DateTime UpdatedAt { get; init; }
    public DateTime? ShippedAt { get; init; }
    public DateTime? DeliveredAt { get; init; }
    public DateTime? CompletedAt { get; init; }

    /// <summary>"tracked" or "untracked".</summary>
    public string? ShippingService { get; init; }
    /// <summary>The buyer paid CardNexus for the shipping: the seller uses its labels and never gets that money.</summary>
    public bool ShippingManagedByCardNexus { get; init; }
    public DateTime? ShipBy { get; init; }
    /// <summary>Pre-orders only: the day it ships from.</summary>
    public DateOnly? ShipsOn { get; init; }
    public DateTime? UntrackedCloseAt { get; init; }
    public string? WebUrl { get; init; }

    public required string Currency { get; init; }
    public required IReadOnlyList<CardNexusSaleItem> Items { get; init; }
    public required CardNexusMoney Subtotal { get; init; }
    public required CardNexusMoney ShippingAmount { get; init; }
    public CardNexusSellerFee? SellerFee { get; init; }
    public CardNexusPayout? Payout { get; init; }
    public CardNexusMoney? Refunded { get; init; }

    public required CardNexusBuyer Buyer { get; init; }
    public CardNexusAddress? ShippingAddress { get; init; }
    public CardNexusImportVat? ImportVat { get; init; }
    /// <summary>An address made for this sale, forwarded to the buyer: not the buyer's own.</summary>
    public string? BuyerContactEmail { get; init; }

    /// <summary>"none" or "created" when CardNexus manages the shipping, else null.</summary>
    public string? LabelState { get; init; }

    /// <summary>Only on a single sale (<c>GET /sales/{orderNumber}</c>), not in the list.</summary>
    public CardNexusCancellation? Cancellation { get; init; }
    /// <summary>Only on a single sale, once it shipped or has a label.</summary>
    public CardNexusShipping? Shipping { get; init; }
}

public sealed record CardNexusShipping(string? TrackingNumber = null, string? Carrier = null, string? TrackingUrl = null, string? Status = null);

public sealed record CardNexusMoney(decimal Amount, string Currency);

public sealed record CardNexusSaleItem
{
    public string ProductName { get; init; } = "";
    public string? Condition { get; init; }
    public string? Language { get; init; }
    public string? Finish { get; init; }
    public required int Quantity { get; init; }
    public required CardNexusMoney UnitPrice { get; init; }
    public string? InventoryId { get; init; }
    /// <summary>The seller's own id of the inventory line (<see cref="CardNexusCustomId"/>).</summary>
    public string? CustomId { get; init; }
}

public sealed record CardNexusSellerFee(decimal Percentage, CardNexusMoney Amount);

public sealed record CardNexusPayout(CardNexusMoney? Amount = null, DateTime? EligibleAt = null, DateTime? PaidOutAt = null);

public sealed record CardNexusBuyer(string Username, string? Country = null);

public sealed record CardNexusAddress
{
    public string? RecipientName { get; init; }
    public string? Line1 { get; init; }
    public string? Line2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public string? CountryCode { get; init; }
    public string? Phone { get; init; }
}

public sealed record CardNexusImportVat(string Scheme, string Number);

public sealed record CardNexusCancellation(string? Reason = null, string? ReasonText = null, DateTime? RequestedAt = null, DateTime? AutoAcceptAt = null);

/// <summary>Where a sale is in its life (CardNexus's own words).</summary>
public static class CardNexusSaleStatus
{
    public const string LabelCreated = "created";
    public const string Untracked = "untracked";

    /// <summary>Only ever in a webhook: not paid yet, so not a sale yet.</summary>
    public const string PendingPayment = "pending_payment";
    public const string PendingShipment = "pending_shipment";
    public const string CancellationRequested = "cancellation_requested";
    public const string Shipped = "shipped";
    public const string Delivered = "delivered";
    public const string Completed = "completed";
    public const string DisputeOpen = "dispute_open";
    public const string DisputeEscalated = "dispute_escalated";

    /// <summary>The statuses <c>needsAction=true</c> lists.</summary>
    public static readonly string[] NeedsAction = [PendingShipment, CancellationRequested, DisputeOpen];

    /// <summary>Still going somewhere: worth asking CardNexus about again.</summary>
    public static readonly string[] Open = [PendingShipment, CancellationRequested, Shipped, Delivered, DisputeOpen, DisputeEscalated];

    /// <summary>Paid, and its copies are still with the seller.</summary>
    public static bool IsToShip(string status) => status is PendingShipment or CancellationRequested;

    /// <summary>cancelled_buyer, cancelled_seller, cancelled_auto.</summary>
    public static bool IsCancelled(string status) => status.StartsWith("cancelled", StringComparison.Ordinal);
}

/// <summary>The <c>customId</c> OmniCard gives its CardNexus inventory lines: <c>oc-card-{lotId}</c> for a single,
/// <c>oc-inv-{lotId}</c> for a sealed or retail product. Both name an inventory lot.</summary>
public static class CardNexusCustomId
{
    /// <summary>What every one of them starts with.</summary>
    public const string Prefix = "oc-";
    private static readonly string[] Prefixes = ["oc-card-", "oc-inv-"];

    public static string For(int lotId, bool isSingle) =>
        (isSingle ? "oc-card-" : "oc-inv-") + lotId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static int? LotId(string? customId)
    {
        var id = customId?.Trim() ?? "";
        var prefix = Prefixes.FirstOrDefault(p => id.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        return prefix is not null && int.TryParse(id.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var lot) ? lot : null;
    }
}
