using System.ComponentModel.DataAnnotations.Schema;

namespace OmniCard.Shared.Sales;

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    /// <summary>The lot this line sold (nullable — the lot may be removed once shipped).</summary>
    public int? LotId { get; set; }
    public int? ProductId { get; set; }
    public string NameSnapshot { get; set; } = "";
    public string? SetSnapshot { get; set; }
    public string? ConditionSnapshot { get; set; }
    public bool IsFoilSnapshot { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal UnitSalePrice { get; set; }

    /// <summary>When this line's copies left inventory (its Sell movement was written), else null. Set once:
    /// moving a shipped order back and shipping it again never takes the copies out twice, and a line whose
    /// stock is out no longer reserves copies, can't be removed and keeps its order from being deleted.</summary>
    public DateTime? StockRecordedAt { get; set; }

    /// <summary>The copy's language when it was sold (null = English).</summary>
    public string? LanguageSnapshot { get; set; }
    /// <summary>The copy's foil finish (e.g. "Etched") when it was sold.</summary>
    public string? FoilTypeSnapshot { get; set; }
    /// <summary>What one copy cost the store (the lot's unit cost when the line was added): returns restock at
    /// it and margin reports read it.</summary>
    public decimal? UnitCostSnapshot { get; set; }
    /// <summary>Where the copies were kept when they were sold (the lot's location and lane), so a return can put
    /// them back there by default. No FK: the location may since be gone (the return then offers the intake
    /// location).</summary>
    public int? LocationIdSnapshot { get; set; }
    public string? SectionSnapshot { get; set; }
    /// <summary>The binder pocket the copies were in when they were sold (null when loose), so a return to that
    /// location goes back into it while it's free. Follows the binder's page edits; a merge clears it.</summary>
    public int? PageSnapshot { get; set; }
    public int? SlotSnapshot { get; set; }
    /// <summary>The grading details of a slab when it was sold (<see cref="Slabs.SlabInfo"/> as JSON), so a return
    /// brings the slab back; null for a raw card.</summary>
    public string? SlabSnapshot { get; set; }
    /// <summary>A discount on this line, in money, for the whole line (not per copy).</summary>
    public decimal DiscountAmount { get; set; }
    /// <summary>This line's share of the order's cart discount, written when a counter sale completes.</summary>
    public decimal CartDiscountShare { get; set; }
    /// <summary>Whether sales tax applies to this line (defaults from the site's taxable categories).</summary>
    public bool Taxable { get; set; } = true;
    /// <summary>A line that sells (loads) a gift card rather than stock: the card it loads. It has no lot, is never
    /// taxed or discounted, and loads the card when the sale completes.</summary>
    public int? GiftCardId { get; set; }
    /// <summary>An ad-hoc line rung up at the register: a <see cref="DepartmentId"/> (set when it goes in the cart)
    /// and a typed price, with no lot, no product and so no stock to take out. Its name is the department's (plus
    /// the cashier's note); it is taxed at the department's rate and can be refunded but never restocked.</summary>
    public bool IsAdHoc { get; set; }
    /// <summary>The <see cref="Events.EventRegistration"/> this ad-hoc line is the entry fee of: paying the ticket pays for
    /// the seat, taking the line off gives it up (<c>EventSeats</c>). No foreign key.</summary>
    public int? EventRegistrationId { get; set; }

    /// <summary>The shelf price when the copy went into a counter cart (null for other orders); a different
    /// <see cref="UnitSalePrice"/> means the cashier changed it.</summary>
    public decimal? ShelfPrice { get; set; }
    /// <summary>Who typed a price other than the shelf price, if anyone (null on a site without sign-in).</summary>
    public int? PriceOverriddenByUserId { get; set; }

    /// <summary>The department the line sold under, written when the sale completes or its stock goes out (no FK:
    /// reports keep it even if the department changes). Null on older lines: the product's department then.</summary>
    public int? DepartmentId { get; set; }
    /// <summary>The department's name when the line sold, so renaming it later doesn't rewrite past receipts.</summary>
    public string? DepartmentNameSnapshot { get; set; }
    /// <summary>The tax rate (percent) applied to this line when the sale completed: 0 when it wasn't taxed. Null on
    /// lines sold before departments (the order's <see cref="Order.TaxRate"/> then) and on orders not taxed here.</summary>
    public decimal? TaxRatePercent { get; set; }
    /// <summary>This line's share of the sale's tax, written with <see cref="TaxRatePercent"/>. Null = shared out
    /// of <see cref="Order.TaxTotal"/> by net value (<c>OrderTax.LineShares</c>).</summary>
    public decimal? TaxAmount { get; set; }

    /// <summary>What the line sells for after its own discount and its share of the cart discount, before tax.</summary>
    [NotMapped]
    public decimal NetTotal => Quantity * UnitSalePrice - DiscountAmount - CartDiscountShare;

    /// <summary>What one copy sold for after discounts (the Sell movement's unit value).</summary>
    [NotMapped]
    public decimal NetUnitPrice => Quantity > 0 ? NetTotal / Quantity : UnitSalePrice;

    /// <summary>Identifies lines that represent the same distinct item (for grouping identical
    /// lines in the UI/receipt) — not persisted.</summary>
    [NotMapped]
    public string GroupKey => $"{NameSnapshot}|{SetSnapshot}|{ConditionSnapshot}|{IsFoilSnapshot}|{UnitSalePrice}";
}
