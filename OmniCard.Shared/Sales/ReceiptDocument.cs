namespace OmniCard.Shared.Sales;

public class ReceiptDocument
{
    // Company header
    public string? CompanyName { get; set; }
    public string? CompanyAddressBlock { get; set; }
    public string? CompanyLogoAbsolutePath { get; set; }
    /// <summary>Web-servable URL for the logo (e.g. "/branding/company-logo.png"); used by the HTML
    /// receipt view. The PDF exporter uses <see cref="CompanyLogoAbsolutePath"/> instead.</summary>
    public string? CompanyLogoUrl { get; set; }
    public string? CompanyEmail { get; set; }
    public string? CompanyPhone { get; set; }

    // Order info
    public string? OrderNumber { get; set; }
    /// <summary>Human-friendly sales channel the order came through (e.g. "TCGplayer", "eBay").</summary>
    public string? Channel { get; set; }
    public DateTime OrderDate { get; set; }
    public string? TrackingNumber { get; set; }
    public string? Carrier { get; set; }

    // Customer
    public string CustomerName { get; set; } = "";
    public string? CustomerAddressBlock { get; set; }

    // Lines + totals
    public IReadOnlyList<ReceiptLine> Lines { get; set; } = [];
    public bool ShowPrices { get; set; }
    public decimal ItemsTotal { get; set; }
    public decimal Shipping { get; set; }
    public decimal GrandTotal { get; set; }
    public string? FooterText { get; set; }

    // Counter sales: no ship-to block; discounts, tax, how it was paid and who rang it up.
    public bool IsCounterSale { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal TaxTotal { get; set; }
    /// <summary>E.g. "Sales tax 8.25%"; null when the sale carried no tax.</summary>
    public string? TaxLine { get; set; }
    /// <summary>A sale taxed at several rates (departments with their own rate): one row per rate, e.g.
    /// "Sales tax 8.25%" and "Sales tax 5%", printed instead of <see cref="TaxLine"/>. Empty = one rate.</summary>
    public IReadOnlyList<(string Label, decimal Amount)> TaxLines { get; set; } = [];
    /// <summary>The tax is already in the prices (printed as "incl."), not added on top.</summary>
    public bool PricesIncludeTax { get; set; }
    public IReadOnlyList<ReceiptPayment> Payments { get; set; } = [];
    public decimal Change { get; set; }
    /// <summary>What's still owed on an order that has been part paid (0 = nothing, or no payments yet).</summary>
    public decimal BalanceDue { get; set; }
    /// <summary>A sale that isn't finished (a parked ticket): prints every payment so far with its date, the total paid
    /// and what's still due.</summary>
    public bool IsTab { get; set; }
    /// <summary>On a tab: everything paid so far.</summary>
    public decimal PaidTotal { get; set; }
    public string? CashierName { get; set; }
    /// <summary>Reward points the order earned (what returns took back taken off) and the customer's points after it;
    /// null on an order no points moved on.</summary>
    public int? PointsEarned { get; set; }
    public int? PointsBalance { get; set; }

    // Returns. On a sale's receipt: money given back since (refunds aren't listed as payments).
    public decimal RefundedTotal { get; set; }
    /// <summary>A return receipt: the lines are the copies that came back (at their refund), the total is the
    /// refund and <see cref="Payments"/> are where the money went.</summary>
    public bool IsReturn { get; set; }
    /// <summary>Printed under the header, e.g. "RETURN" or "VOID".</summary>
    public string? Title { get; set; }
    public string? ReturnReason { get; set; }

    // Layout
    public double WidthMm { get; set; }
    public double MarginMm { get; set; }
    public double FontPointSize { get; set; }
}

public class ReceiptPayment
{
    /// <summary>"Cash", "Card", "Store credit" or "Other".</summary>
    public string Tender { get; set; } = "";
    /// <summary>What the customer handed over (cash before change), else the amount paid.</summary>
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    /// <summary>When it was paid (store time), for a sale paid over several visits; null = with the sale.</summary>
    public DateTime? At { get; set; }
}

public class ReceiptLine
{
    public string Name { get; set; } = "";
    public string? Set { get; set; }
    public string? Condition { get; set; }
    public bool IsFoil { get; set; }
    public int Quantity { get; set; }
    public decimal UnitSalePrice { get; set; }
    public decimal LineTotal { get; set; }
}
