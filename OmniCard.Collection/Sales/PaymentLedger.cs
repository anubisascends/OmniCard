using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales;

/// <summary>
/// What a sale that isn't finished comes to against what has been paid on it (a parked ticket, a customer's tab).
/// <see cref="PaidWithPoints"/> is the part of <see cref="Paid"/> that reward points made: they can't pay tax, so taking
/// items off can leave more paid with points than the rest of the sale takes, even while money is still due.
/// </summary>
public sealed record TabBalance(decimal Total, decimal Tax, decimal Paid, decimal PaidWithPoints = 0m)
{
    /// <summary>What's still to pay.</summary>
    public decimal Due => Math.Max(0m, Total - Paid);

    /// <summary>Paid with points beyond what the sale takes: goes back as points.</summary>
    public decimal PointsOver => Math.Max(0m, PaidWithPoints - Math.Max(0m, Total - Tax));

    /// <summary>Money paid beyond the sale: goes back as money.</summary>
    public decimal MoneyOver => Math.Max(0m, Paid - Total - PointsOver);

    /// <summary>All that has to go back (or be covered by more items) before the sale can be parked, paid or finished.</summary>
    public decimal Overpaid => PointsOver + MoneyOver;

    public OrderPaymentStatus Status => Paid <= 0m ? OrderPaymentStatus.Unpaid
        : Paid < Total ? OrderPaymentStatus.PartiallyPaid : OrderPaymentStatus.Paid;
}

/// <summary>Reads an order's payments, which are append-only: voiding one adds a negative payment that names it
/// (<see cref="OrderPayment.ReversesPaymentId"/>), and other money given back is a negative payment on its own.</summary>
public static class PaymentLedger
{
    /// <summary>
    /// What's left of each payment taken (payment id → amount) once voids and refunds are off: a void comes off the
    /// payment it names, any other refund off the latest payments of its own tender first, then off the other money.
    /// Points only ever come off points.
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> Left(IReadOnlyCollection<OrderPayment> payments)
    {
        var taken = payments.Where(p => p.Amount > 0m).OrderByDescending(p => p.Id).ToList();
        var left = taken.ToDictionary(p => p.Id, p => p.Amount);
        decimal TakeOff(int id, decimal amount)
        {
            var off = Math.Min(amount, left[id]);
            left[id] -= off;
            return amount - off;
        }

        var refunds = payments.Where(p => p.Amount < 0m).OrderBy(p => p.Id).ToList();
        foreach (var r in refunds.Where(r => r.ReversesPaymentId is int id && left.ContainsKey(id)))
            TakeOff(r.ReversesPaymentId!.Value, -r.Amount);
        foreach (var r in refunds.Where(r => r.ReversesPaymentId is not int id || !left.ContainsKey(id)))
        {
            var amount = -r.Amount;
            var points = r.Tender == PaymentTender.RewardPoints;
            foreach (var p in taken.Where(p => p.Tender == r.Tender)
                         .Concat(taken.Where(p => !points && p.Tender != r.Tender && p.Tender != PaymentTender.RewardPoints)))
            {
                if (amount <= 0m) break;
                amount = TakeOff(p.Id, amount);
            }
        }
        return left;
    }

    /// <summary>The payments worth printing: a voided payment and its void cancel out, so neither shows.</summary>
    public static IReadOnlyList<OrderPayment> WithoutVoided(IReadOnlyCollection<OrderPayment> payments)
    {
        var voided = payments.Where(p => p.ReversesPaymentId is not null).GroupBy(p => p.ReversesPaymentId!.Value)
            .Where(g => payments.Any(p => p.Id == g.Key && p.Amount + g.Sum(r => r.Amount) == 0m))
            .Select(g => g.Key).ToHashSet();
        return payments.Where(p => !voided.Contains(p.Id) && !(p.ReversesPaymentId is int id && voided.Contains(id)))
            .OrderBy(p => p.Id).ToList();
    }
}
