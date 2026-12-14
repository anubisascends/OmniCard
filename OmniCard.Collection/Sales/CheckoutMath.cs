namespace OmniCard.Collection.Sales;

/// <summary>One line of a sale for <see cref="CheckoutMath"/>.</summary>
/// <param name="Discount">The line's own discount, in money for the whole line.</param>
/// <param name="Discountable">Whether the cart discount reaches this line (a gift card being loaded isn't).</param>
public sealed record CheckoutLineInput(int Quantity, decimal UnitPrice, decimal Discount, bool Taxable, bool Discountable = true);

/// <summary>A cart discount: <see cref="Percent"/> of the lines (after their own discounts) when set, else the
/// fixed <see cref="Amount"/>.</summary>
public sealed record CartDiscount(decimal? Percent, decimal Amount)
{
    public static readonly CartDiscount None = new(null, 0m);
}

/// <summary>How a sale is taxed: <see cref="RatePercent"/> on the taxable lines, added on top or already
/// included in the prices; nothing when <see cref="Exempt"/>.</summary>
public sealed record TaxRule(decimal RatePercent, bool PricesIncludeTax, bool Exempt)
{
    public static readonly TaxRule None = new(0m, false, false);
}

/// <summary>A line's money after <see cref="CheckoutMath.Compute"/>: its own discount (clamped to the line) and
/// its share of the cart discount.</summary>
public sealed record CheckoutLineTotal(decimal Gross, decimal Discount, decimal CartShare, decimal Net);

/// <summary>A sale's totals. <see cref="Total"/> is what the customer pays: the lines after every discount, plus
/// the tax unless the prices already include it.</summary>
public sealed record CheckoutTotals(
    IReadOnlyList<CheckoutLineTotal> Lines,
    decimal Subtotal,
    decimal LineDiscounts,
    decimal CartDiscount,
    decimal TaxableAmount,
    decimal Tax,
    decimal Total)
{
    public decimal DiscountTotal => LineDiscounts + CartDiscount;
}

/// <summary>
/// The one place a sale's discounts and tax are worked out, so the cart the cashier sees, the total checked at
/// payment and the receipt always agree. Money rounds to the cent, half away from zero; the tax is computed once
/// on the taxable total (never line by line), and the cart discount is shared across the lines in proportion to
/// their value so each line's net is known (returns and profit use it).
/// </summary>
public static class CheckoutMath
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static CheckoutTotals Compute(IReadOnlyList<CheckoutLineInput> lines, CartDiscount cart, TaxRule tax)
    {
        var gross = lines.Select(l => Round(Math.Max(0, l.Quantity) * Math.Max(0m, l.UnitPrice))).ToList();
        var own = lines.Select((l, i) => Math.Clamp(Round(l.Discount), 0m, gross[i])).ToList();
        var afterOwn = gross.Select((g, i) => g - own[i]).ToList();

        var discountable = afterOwn.Select((a, i) => lines[i].Discountable ? a : 0m).ToList();
        var discountableTotal = discountable.Sum();
        var cartDiscount = cart.Percent is decimal pct
            ? Round(discountableTotal * Math.Clamp(pct, 0m, 100m) / 100m)
            : Math.Clamp(Round(cart.Amount), 0m, discountableTotal);
        var shares = Share(cartDiscount, discountable);

        var totals = lines.Select((_, i) => new CheckoutLineTotal(gross[i], own[i], shares[i], afterOwn[i] - shares[i])).ToList();
        var net = totals.Sum(t => t.Net);
        var taxable = totals.Where((_, i) => lines[i].Taxable).Sum(t => t.Net);

        var rate = tax.Exempt ? 0m : Math.Max(0m, tax.RatePercent);
        decimal taxAmount;
        if (rate == 0m || taxable == 0m)
            taxAmount = 0m;
        else if (tax.PricesIncludeTax)
            taxAmount = Round(taxable - taxable / (1m + rate / 100m));
        else
            taxAmount = Round(taxable * rate / 100m);

        var total = tax.PricesIncludeTax ? net : net + taxAmount;
        return new CheckoutTotals(totals, gross.Sum(), own.Sum(), cartDiscount, taxable, taxAmount, total);
    }

    /// <summary>Splits <paramref name="amount"/> across <paramref name="weights"/> in proportion, in whole cents
    /// that add up exactly (largest remainders get the odd cents), never more than a line's own value.</summary>
    public static IReadOnlyList<decimal> Share(decimal amount, IReadOnlyList<decimal> weights)
    {
        var result = new decimal[weights.Count];
        var total = weights.Sum();
        if (amount <= 0m || total <= 0m) return result;
        amount = Math.Min(amount, total);

        var cents = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);
        var exact = weights.Select(w => cents * w / total).ToList();
        var floors = exact.Select(e => (long)Math.Floor(e)).ToArray();
        var left = cents - floors.Sum();
        foreach (var i in exact.Select((e, i) => (Remainder: e - Math.Floor(e), i)).OrderByDescending(x => x.Remainder).ThenBy(x => x.i).Select(x => x.i))
        {
            if (left <= 0) break;
            floors[i]++;
            left--;
        }
        for (var i = 0; i < result.Length; i++)
            result[i] = floors[i] / 100m;
        return result;
    }
}
