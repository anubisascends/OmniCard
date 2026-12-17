using System.Globalization;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Sales;
using OmniCard.Shared.Sales;

namespace OmniCard.Web.Services.Sales;

/// <summary>The slip of a ticket that isn't finished (a customer's tab): the items and total as they stand, every payment
/// with its date, what's paid and what's left.</summary>
public static class TabReceipt
{
    /// <param name="receipt">The order's receipt (<see cref="IReceiptService.BuildReceipt"/>), whose header and items are
    /// kept: an open cart's order doesn't carry its tax and discounts yet, so those come from <paramref name="cart"/>.</param>
    public static ReceiptDocument Build(ReceiptDocument receipt, CounterCartDto cart, IReadOnlyCollection<OrderPayment> payments, DateTime now)
    {
        receipt.IsTab = true;
        receipt.Title = cart.PaymentStatus switch
        {
            nameof(OrderPaymentStatus.PartiallyPaid) => "OPEN TAB / PARTIALLY PAID",
            nameof(OrderPaymentStatus.Paid) => "OPEN TAB / PAID IN FULL",
            _ => "OPEN TAB / NOT PAID YET",
        };
        receipt.OrderDate = now;
        receipt.ItemsTotal = cart.Subtotal;
        receipt.DiscountTotal = cart.LineDiscounts + cart.CartDiscount;
        receipt.TaxTotal = cart.Tax;
        receipt.PricesIncludeTax = cart.PricesIncludeTax;
        receipt.TaxLines = cart.TaxGroups.Select(g => (TaxLabel(cart, g.RatePercent), g.Tax)).ToList();
        receipt.TaxLine = receipt.TaxLines.Count == 1 ? receipt.TaxLines[0].Label
            : cart.Tax == 0m && cart.TaxRate == 0m ? null : TaxLabel(cart, cart.TaxRate);
        receipt.GrandTotal = cart.Total;
        receipt.Payments = PaymentLedger.WithoutVoided(payments).Select(p => new ReceiptPayment
        {
            Tender = ReceiptService.TenderDisplay(p.Tender),
            Amount = p.Amount,
            Reference = p.Reference,
            At = DateTime.SpecifyKind(p.CreatedAt, DateTimeKind.Utc).ToLocalTime(),
        }).ToList();
        receipt.Change = 0m;
        receipt.PaidTotal = cart.Paid;
        receipt.BalanceDue = cart.BalanceDue;
        return receipt;
    }

    private static string TaxLabel(CounterCartDto cart, decimal rate) =>
        $"{(string.IsNullOrWhiteSpace(cart.TaxLabel) ? "Tax" : cart.TaxLabel)} {rate.ToString("0.####", CultureInfo.InvariantCulture)}%";
}
