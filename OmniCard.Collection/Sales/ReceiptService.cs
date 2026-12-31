using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;

namespace OmniCard.Collection.Sales;

public class ReceiptService(
    IOrderService orderService,
    ICustomerService customerService,
    ISalesSettingsService salesSettings,
    IDataPathService dataPathService) : IReceiptService
{
    public ReceiptDocument BuildReceipt(int orderId)
    {
        var order = orderService.GetOrder(orderId)
                    ?? throw new InvalidOperationException($"Order {orderId} not found.");
        var lines = orderService.GetLines(orderId);
        var customer = customerService.Get(order.CustomerId);
        var company = salesSettings.GetCompany();
        var receipt = salesSettings.GetReceipt();

        // Identical items (same name/set/condition/foil/price) collapse into one printed line
        // with a summed quantity — avoids one paper line per physical lot for bulk sales.
        var receiptLines = lines
            .GroupBy(l => l.GroupKey)
            .Select(g =>
            {
                var first = g.First();
                var quantity = g.Sum(l => l.Quantity);
                return new ReceiptLine
                {
                    Name = first.NameSnapshot,
                    Set = first.SetSnapshot,
                    Condition = first.ConditionSnapshot,
                    IsFoil = first.IsFoilSnapshot,
                    Quantity = quantity,
                    UnitSalePrice = first.UnitSalePrice,
                    LineTotal = quantity * first.UnitSalePrice,
                };
            }).ToList();

        var itemsTotal = receiptLines.Sum(l => l.LineTotal);
        var counter = order.Channel == SalesChannel.Counter;
        // Refunds (negative payments of a return) print on the return's own receipt; here only their total.
        var allPayments = orderService.GetPayments(orderId);
        var payments = PaymentLedger.WithoutVoided(allPayments.Where(p => p.ReturnId is null).ToList());
        // Paid on an earlier visit (a tab, a pre-order's deposit): printed with its date, for what it paid; its change
        // went back then.
        bool Earlier(OrderPayment p) => order.CompletedAt is DateTime completed && p.CreatedAt < completed;
        var refunded = -allPayments.Where(p => p.ReturnId is not null).Sum(p => p.Amount);
        var discount = lines.Sum(l => l.DiscountAmount + l.CartDiscountShare);
        var taxGroups = OrderTax.Groups(order, lines.ToList());
        var change = payments.Where(p => p.Tendered is not null && !Earlier(p)).Sum(p => p.Tendered!.Value - p.Amount);

        var points = orderService.GetRewardPoints(orderId);

        string? logoAbs = null;
        if (!string.IsNullOrWhiteSpace(company.LogoPath))
        {
            var candidate = Path.Combine(dataPathService.DataDirectory, company.LogoPath);
            if (File.Exists(candidate)) logoAbs = candidate;
        }

        return new ReceiptDocument
        {
            CompanyName = company.Name,
            CompanyAddressBlock = JoinBlock(
                company.AddressLine1, company.AddressLine2,
                JoinInline(company.City, company.State, company.PostalCode), company.Country),
            CompanyLogoAbsolutePath = logoAbs,
            CompanyLogoUrl = string.IsNullOrWhiteSpace(company.LogoPath)
                ? null
                : "/" + company.LogoPath.Replace('\\', '/'),
            CompanyEmail = company.Email,
            CompanyPhone = company.Phone,

            OrderNumber = order.OrderNumber ?? (counter ? $"#{order.Id}" : null),
            Channel = ChannelDisplay(order.Channel),
            OrderDate = order.OrderDate,
            TrackingNumber = order.TrackingNumber,
            Carrier = order.Carrier,

            CustomerName = customer?.Name ?? "",
            CustomerAddressBlock = customer is null || counter ? null : JoinBlock(
                customer.AddressLine1, customer.AddressLine2,
                JoinInline(customer.City, customer.State, customer.PostalCode), customer.Country),

            Lines = receiptLines,
            // A counter receipt is the customer's proof of what they paid, so it always shows prices.
            ShowPrices = receipt.ShowPrices || counter,
            ItemsTotal = itemsTotal,
            Shipping = order.ShippingChargedToBuyer,
            GrandTotal = order.GrandTotal(lines),
            FooterText = receipt.FooterText,

            IsCounterSale = counter,
            DiscountTotal = discount,
            TaxTotal = order.TaxTotal,
            TaxLine = taxGroups.Count == 1
                ? TaxLabel(order, taxGroups[0].RatePercent)
                : order.TaxTotal == 0m && order.TaxRate == 0m ? null : TaxLabel(order, order.TaxRate),
            TaxLines = taxGroups.Select(g => (TaxLabel(order, g.RatePercent), g.Tax)).ToList(),
            PricesIncludeTax = order.PricesIncludeTax,
            Payments = payments.Select(p => new ReceiptPayment
            {
                Tender = TenderDisplay(p.Tender),
                Amount = Earlier(p) ? p.Amount : p.Tendered ?? p.Amount,
                Reference = p.Reference,
                At = Earlier(p) ? DateTime.SpecifyKind(p.CreatedAt, DateTimeKind.Utc).ToLocalTime() : null,
            }).ToList(),
            Change = change,
            RefundedTotal = refunded,
            BalanceDue = payments.Count > 0 ? Math.Max(0m, order.GrandTotal(lines) - payments.Sum(p => p.Amount)) : 0m,
            PointsEarned = points?.Earned,
            PointsBalance = points?.Balance,
            CashierName = order.CashierName,

            WidthMm = receipt.WidthMm,
            MarginMm = receipt.MarginMm,
            FontPointSize = receipt.FontPointSize,
        };
    }

    public SlipDocument NewSlip(string title)
    {
        var company = salesSettings.GetCompany();
        var receipt = salesSettings.GetReceipt();
        string? logoAbs = null;
        if (!string.IsNullOrWhiteSpace(company.LogoPath))
        {
            var candidate = Path.Combine(dataPathService.DataDirectory, company.LogoPath);
            if (File.Exists(candidate)) logoAbs = candidate;
        }
        return new SlipDocument
        {
            CompanyName = company.Name,
            CompanyAddressBlock = JoinBlock(
                company.AddressLine1, company.AddressLine2,
                JoinInline(company.City, company.State, company.PostalCode), company.Country),
            CompanyLogoAbsolutePath = logoAbs,
            CompanyLogoUrl = string.IsNullOrWhiteSpace(company.LogoPath) ? null : "/" + company.LogoPath.Replace('\\', '/'),
            CompanyEmail = company.Email,
            CompanyPhone = company.Phone,
            Title = title,
            WidthMm = receipt.WidthMm,
            MarginMm = receipt.MarginMm,
            FontPointSize = receipt.FontPointSize,
        };
    }

    /// <summary>Human-friendly marketplace name for the receipt (the enum names aren't presentation-ready).</summary>
    /// <summary>E.g. "Sales tax 8.25%".</summary>
    private static string TaxLabel(Order order, decimal ratePercent) =>
        $"{(string.IsNullOrWhiteSpace(order.TaxLabel) ? "Tax" : order.TaxLabel)} {ratePercent.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}%";

    private static string ChannelDisplay(SalesChannel channel) => channel switch
    {
        SalesChannel.TcgPlayer => "TCGplayer",
        SalesChannel.Ebay => "eBay",
        SalesChannel.CardNexus => "CardNexus",
        SalesChannel.Manual => "Manual",
        SalesChannel.Counter => "In store",
        _ => channel.ToString(),
    };

    public static string TenderDisplay(PaymentTender tender) => tender switch
    {
        PaymentTender.StoreCredit => "Store credit",
        PaymentTender.GiftCard => "Gift card",
        PaymentTender.RewardPoints => "Reward points",
        _ => tender.ToString(),
    };

    /// <summary>Joins non-empty parts with newlines (multi-line address block).</summary>
    private static string? JoinBlock(params string?[] parts)
    {
        var kept = parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return kept.Count == 0 ? null : string.Join("\n", kept);
    }

    /// <summary>Joins non-empty parts with spaces (e.g. "City ST 12345").</summary>
    private static string? JoinInline(params string?[] parts)
    {
        var kept = parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return kept.Count == 0 ? null : string.Join(" ", kept);
    }
}
