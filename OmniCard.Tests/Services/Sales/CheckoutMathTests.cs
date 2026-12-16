using OmniCard.Collection.Sales;

namespace OmniCard.Tests.Services.Sales;

public class CheckoutMathTests
{
    private static CheckoutLineInput Line(int qty, decimal price, decimal discount = 0m, bool taxable = true) =>
        new(qty, price, discount, taxable);

    [Fact]
    public void Tax_IsAddedOnce_OnTheTaxableTotal_RoundedHalfAwayFromZero()
    {
        // 3 × 0.10 at 8.25 %: per line 0.0247… would round to 0.02 each; on the total it's 0.02475 → 0.02,
        // and 1.50 at 8.25 % = 0.12375 → 0.12. Together 1.80 × 8.25 % = 0.1485 → 0.15 (not 0.14).
        var totals = CheckoutMath.Compute([Line(3, 0.10m), Line(1, 1.50m)], CartDiscount.None, new TaxRule(8.25m, false, false));

        Assert.Equal(1.80m, totals.Subtotal);
        Assert.Equal(0.15m, totals.Tax);
        Assert.Equal(1.95m, totals.Total);
    }

    [Fact]
    public void Midpoint_RoundsAwayFromZero()
    {
        // 0.50 × 5 % = 0.025 → 0.03 (banker's rounding would give 0.02).
        var totals = CheckoutMath.Compute([Line(1, 0.50m)], CartDiscount.None, new TaxRule(5m, false, false));
        Assert.Equal(0.03m, totals.Tax);
    }

    [Fact]
    public void UntaxedLines_AndExemptSales_PayNoTax()
    {
        var mixed = CheckoutMath.Compute([Line(1, 10m), Line(1, 90m, taxable: false)], CartDiscount.None, new TaxRule(10m, false, false));
        Assert.Equal(10m, mixed.TaxableAmount);
        Assert.Equal(1m, mixed.Tax);
        Assert.Equal(101m, mixed.Total);

        var exempt = CheckoutMath.Compute([Line(1, 10m)], CartDiscount.None, new TaxRule(10m, false, Exempt: true));
        Assert.Equal(0m, exempt.Tax);
        Assert.Equal(10m, exempt.Total);
    }

    [Fact]
    public void PricesIncludingTax_ShowTheTaxInside_AndDontAddIt()
    {
        var totals = CheckoutMath.Compute([Line(1, 12m)], CartDiscount.None, new TaxRule(20m, PricesIncludeTax: true, false));

        Assert.Equal(2m, totals.Tax); // 12 − 12 / 1.2
        Assert.Equal(12m, totals.Total);
    }

    [Fact]
    public void LineDiscount_IsCapped_AtTheLine()
    {
        var totals = CheckoutMath.Compute([Line(2, 5m, discount: 25m)], CartDiscount.None, TaxRule.None);

        Assert.Equal(10m, totals.LineDiscounts);
        Assert.Equal(0m, totals.Total);
    }

    [Fact]
    public void CartDiscount_IsSharedAcrossLines_InWholeCents_ThatAddUp()
    {
        // 10 % off 3 × 3.33 = 0.999 → 1.00, shared 0.34 / 0.33 / 0.33.
        var totals = CheckoutMath.Compute([Line(1, 3.33m), Line(1, 3.33m), Line(1, 3.33m)],
            new CartDiscount(10m, 0m), TaxRule.None);

        Assert.Equal(1.00m, totals.CartDiscount);
        Assert.Equal(1.00m, totals.Lines.Sum(l => l.CartShare));
        Assert.All(totals.Lines, l => Assert.InRange(l.CartShare, 0.33m, 0.34m));
        Assert.Equal(8.99m, totals.Total);
    }

    [Fact]
    public void CartDiscount_ComesOffBeforeTax_AndOnlyTaxedLinesShareInTheTaxBase()
    {
        // $20 off a $100 + $100 cart; half of it is untaxed. Taxable base = 100 − 10 = 90; tax 10 % = 9.
        var totals = CheckoutMath.Compute([Line(1, 100m), Line(1, 100m, taxable: false)],
            new CartDiscount(null, 20m), new TaxRule(10m, false, false));

        Assert.Equal(20m, totals.CartDiscount);
        Assert.Equal(90m, totals.TaxableAmount);
        Assert.Equal(9m, totals.Tax);
        Assert.Equal(189m, totals.Total);
    }

    [Fact]
    public void FixedCartDiscount_NeverExceedsTheCart()
    {
        var totals = CheckoutMath.Compute([Line(1, 5m)], new CartDiscount(null, 50m), new TaxRule(10m, false, false));

        Assert.Equal(5m, totals.CartDiscount);
        Assert.Equal(0m, totals.Total);
    }

    [Fact]
    public void Share_GivesTheOddCentsToTheLargestRemainders()
    {
        Assert.Equal([0.67m, 0.33m], CheckoutMath.Share(1m, [2m, 1m]));
        Assert.Equal([0m, 0m], CheckoutMath.Share(1m, [0m, 0m]));
        Assert.Equal(5m, CheckoutMath.Share(7m, [3m, 2m]).Sum()); // capped at the lines' value
    }

    // ── Department rates ─────────────────────────────────────────────────────────────────────────────

    private static CheckoutLineInput Rated(decimal price, decimal? rate, bool taxable = true) =>
        new(1, price, 0m, taxable, RatePercent: rate);

    [Fact]
    public void DepartmentRate_NullFollowsTheSale_ZeroIsExempt_CustomOverrides()
    {
        var totals = CheckoutMath.Compute([Rated(100m, null), Rated(50m, 0m), Rated(20m, 5m)], CartDiscount.None,
            new TaxRule(10m, false, false));

        Assert.Equal([10m, 0m, 5m], totals.Lines.Select(l => l.RatePercent));
        Assert.Equal([10m, 0m, 1m], totals.Lines.Select(l => l.Tax));
        Assert.Equal(11m, totals.Tax);
        Assert.Equal(181m, totals.Total);
        // Only rates that charged something are listed, lowest first.
        Assert.Equal([(5m, 20m, 1m), (10m, 100m, 10m)], totals.TaxGroups.Select(g => (g.RatePercent, g.Taxable, g.Tax)));
    }

    [Fact]
    public void ExemptSale_AndUntaxedLines_BeatADepartmentRate()
    {
        var exempt = CheckoutMath.Compute([Rated(100m, 7m)], CartDiscount.None, new TaxRule(10m, false, Exempt: true));
        Assert.Equal(0m, exempt.Tax);
        Assert.Equal(0m, exempt.Lines[0].RatePercent);

        var untaxed = CheckoutMath.Compute([Rated(100m, 7m, taxable: false)], CartDiscount.None, new TaxRule(10m, false, false));
        Assert.Equal(0m, untaxed.Tax);
        Assert.Empty(untaxed.TaxGroups);
    }

    [Fact]
    public void EachRate_IsTaxedOnceOnItsOwnTotal_AndSharedOverItsLines()
    {
        // At 8.25 %: 3 × 0.10 + 1.50 = 1.80 → 0.1485 → 0.15 (as one sale at one rate); the 5 % line is taxed apart.
        var totals = CheckoutMath.Compute([Line(3, 0.10m), Line(1, 1.50m), Rated(10m, 5m)], CartDiscount.None,
            new TaxRule(8.25m, false, false));
        Assert.Equal(0.65m, totals.Tax);
        Assert.Equal(0.15m, totals.Lines[0].Tax + totals.Lines[1].Tax);
        Assert.Equal(0.50m, totals.Lines[2].Tax);
    }

    [Fact]
    public void PricesIncludingTax_TakeEachRatesTaxOutOfItsLines()
    {
        var totals = CheckoutMath.Compute([Rated(110m, null), Rated(105m, 5m)], CartDiscount.None, new TaxRule(10m, true, false));
        Assert.Equal(15m, totals.Tax);   // 110 − 100 and 105 − 100
        Assert.Equal(215m, totals.Total);
    }
}
