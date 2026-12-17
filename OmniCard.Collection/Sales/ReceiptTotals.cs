using System.Globalization;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales;

/// <summary>The totals block of a receipt, as label + amount rows, shared by the HTML and PDF receipts so both
/// print the same lines.</summary>
public static class ReceiptTotals
{
    public static IEnumerable<(string Label, string Amount, bool Bold)> Rows(ReceiptDocument doc)
    {
        if (doc.IsReturn)
        {
            yield return ("Refund", Money(doc.GrandTotal), true);
            foreach (var payment in doc.Payments)
                yield return (string.IsNullOrWhiteSpace(payment.Reference) ? $"To {payment.Tender}" : $"To {payment.Tender} ({payment.Reference})",
                    Money(payment.Amount), false);
            yield break;
        }
        yield return ("Items", Money(doc.ItemsTotal), false);
        if (doc.DiscountTotal != 0m)
            yield return ("Discount", "-" + Money(doc.DiscountTotal), false);
        if (!doc.PricesIncludeTax)
            foreach (var (label, amount) in TaxRows(doc))
                yield return (label, Money(amount), false);
        if (!doc.IsCounterSale || doc.Shipping != 0m)
            yield return ("Shipping", Money(doc.Shipping), false);
        yield return ("Total", Money(doc.GrandTotal), true);
        if (doc.PricesIncludeTax)
            foreach (var (label, amount) in TaxRows(doc))
                yield return ($"Incl. {label}", Money(amount), false);
        foreach (var payment in doc.Payments)
            yield return ((payment.At is DateTime at ? at.ToString("yyyy-MM-dd HH:mm ", CultureInfo.InvariantCulture) : "")
                + (string.IsNullOrWhiteSpace(payment.Reference) ? payment.Tender : $"{payment.Tender} ({payment.Reference})"),
                Money(payment.Amount), false);
        if (doc.IsTab)
        {
            yield return ("Total paid to date", Money(doc.PaidTotal), true);
            yield return ("Remaining balance due", Money(doc.BalanceDue), true);
            yield break;
        }
        if (doc.Change != 0m)
            yield return ("Change", Money(doc.Change), false);
        if (doc.RefundedTotal != 0m)
            yield return ("Refunded", "-" + Money(doc.RefundedTotal), false);
        if (doc.BalanceDue > 0m)
            yield return ("Balance due", Money(doc.BalanceDue), true);
        if (doc.PointsEarned is int earned && earned != 0)
            yield return ("Points earned", earned.ToString("N0", CultureInfo.InvariantCulture), false);
        if (doc.PointsBalance is int points)
            yield return ("Points balance", points.ToString("N0", CultureInfo.InvariantCulture), false);
    }

    /// <summary>The tax rows: one per rate when the sale had several, else the one tax line (if any).</summary>
    private static IEnumerable<(string Label, decimal Amount)> TaxRows(ReceiptDocument doc) =>
        doc.TaxLines.Count > 1 ? doc.TaxLines
        : doc.TaxLine is not null ? [(doc.TaxLine, doc.TaxTotal)]
        : [];

    private static string Money(decimal value) =>
        (value < 0m ? "-$" : "$") + Math.Abs(value).ToString("N2", CultureInfo.InvariantCulture);
}
