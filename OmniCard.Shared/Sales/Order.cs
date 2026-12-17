using System.ComponentModel.DataAnnotations.Schema;
using OmniCard.Shared.Sites;

namespace OmniCard.Shared.Sales;

public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public SalesChannel Channel { get; set; }
    public string? OrderNumber { get; set; }
    public DateTime OrderDate { get; set; } = DateTime.UtcNow;
    public OrderStatus Status { get; set; }

    /// <summary>The <see cref="Site"/> the order is sold and fulfilled at. Orders are listed, searched and
    /// changed per site like cards; one made before sites existed sits at the site its copies came from
    /// (else the default site). An order with no lines yet moves to the site of the first copy added.</summary>
    public int SiteId { get; set; } = Site.DefaultSiteId;

    /// <summary>Key of the customizable <see cref="WorkflowLane"/> this order currently occupies on
    /// the kanban board. <see cref="Status"/> holds the lane's behavior (which drives accounting);
    /// this remembers the exact lane so two lanes sharing a behavior stay distinct. Null on legacy
    /// orders created before customizable lanes — those fall back to the default lane whose
    /// behavior matches <see cref="Status"/>.</summary>
    public string? StageKey { get; set; }

    public string? TrackingNumber { get; set; }
    public string? Carrier { get; set; }
    public decimal ShippingChargedToBuyer { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal MarketplaceFees { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ShippedAt { get; set; }

    /// <summary>Buyer-paid item count from a TCGPlayer import (null for non-imported orders);
    /// used for the order-editor reconciliation hint.</summary>
    public int? ImportedItemCount { get; set; }
    /// <summary>Buyer-paid product subtotal from a TCGPlayer import (null for non-imported orders).</summary>
    public decimal? ImportedProductValue { get; set; }

    // ── Counter sales (Sales ▸ Counter). Zero / null on every other order. ──

    /// <summary>A discount on the whole cart as a percentage of its lines (after their own discounts); when null,
    /// <see cref="CartDiscountAmount"/> is the cart discount instead.</summary>
    public decimal? CartDiscountPercent { get; set; }
    /// <summary>A fixed discount on the whole cart (used when <see cref="CartDiscountPercent"/> is null).</summary>
    public decimal CartDiscountAmount { get; set; }
    /// <summary>Every discount on the order: line discounts plus the cart discount.</summary>
    public decimal DiscountTotal { get; set; }
    /// <summary>Sales tax on the order (included in the line prices when <see cref="PricesIncludeTax"/>).</summary>
    public decimal TaxTotal { get; set; }
    /// <summary>The tax rate (percent) applied, from the site's tax settings when the sale was rung up.</summary>
    public decimal TaxRate { get; set; }
    /// <summary>What the receipt calls the tax (e.g. "Sales tax", "VAT").</summary>
    public string? TaxLabel { get; set; }
    /// <summary>Whether the line prices already include the tax (VAT-style), rather than adding it on top.</summary>
    public bool PricesIncludeTax { get; set; }
    /// <summary>No tax on this sale (a tax-exempt customer, or the cashier's choice).</summary>
    public bool TaxExempt { get; set; }
    /// <summary>Who rang the sale up.</summary>
    public int? CashierUserId { get; set; }
    public string? CashierName { get; set; }
    /// <summary>When a counter sale was paid for and its stock left (null while it is still a cart).</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>An open counter cart last put aside (a parked ticket, a customer's tab).</summary>
    public DateTime? ParkedAt { get; set; }
    /// <summary>Goes up with every change to an open counter cart, so a register holding an older copy of it is refused
    /// instead of changing what it can't see.</summary>
    public int CartRevision { get; set; }

    /// <summary>Reward points used on the order, less any given back.</summary>
    public int PointsRedeemed { get; set; }
    /// <summary>On an open counter cart: the points the customer wants to use, taken when the sale completes.</summary>
    public int PointsWanted { get; set; }
    /// <summary>The store credit <see cref="PointsRedeemed"/> made (the order's <see cref="PaymentTender.RewardPoints"/>
    /// payments).</summary>
    public decimal StoreCreditApplied { get; set; }

    // ── Pre-orders (Sales ▸ Pre-orders). False / null on every other order. ──

    /// <summary>A customer's pre-order of sealed product: booked at <see cref="OrderDate"/> (its place in the queue),
    /// lines without a lot wait for stock, picked up at the counter. While it's open (Created) it isn't on the
    /// Orders board or among the counter's carts; once picked up it's a completed counter sale.</summary>
    public bool IsPreOrder { get; set; }
    /// <summary>When the customer was told their pre-order is in (the call list), if anyone noted it.</summary>
    public DateTime? CustomerToldAt { get; set; }

    /// <summary>Whether this is a pre-order that hasn't been picked up or cancelled yet.</summary>
    [NotMapped] public bool IsOpenPreOrder => IsPreOrder && Status == OrderStatus.Created;

    /// <summary>What the buyer pays: the lines after discounts, plus tax unless prices include it, plus shipping.</summary>
    public decimal GrandTotal(IEnumerable<OrderLine> lines) =>
        lines.Sum(l => l.NetTotal) + (PricesIncludeTax ? 0m : TaxTotal) + ShippingChargedToBuyer;

    // ── Display-only fields (not persisted) hydrated for the kanban cards in OrdersViewModel.Load ──

    /// <summary>Customer name, resolved for card display.</summary>
    [NotMapped] public string? CustomerNameDisplay { get; set; }
    /// <summary>Sum of line quantities on this order (card display).</summary>
    [NotMapped] public int LineItemCount { get; set; }
    /// <summary>Sum of line (qty × unit price) on this order (card display).</summary>
    [NotMapped] public decimal LineTotal { get; set; }
    /// <summary>Accent colour (hex) of the lane this order sits in, resolved for the card stripe.</summary>
    [NotMapped] public string? StageColorDisplay { get; set; }
    /// <summary>Name of the order's site, resolved for display.</summary>
    [NotMapped] public string? SiteNameDisplay { get; set; }
}
