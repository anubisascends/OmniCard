using OmniCard.Collection.Pricing;
using OmniCard.Shared.Pricing;

namespace OmniCard.Tests.Services.Collection;

/// <summary>The pricing-rule maths: base, percent, condition and foil, limits, rounding, the order rules are tried in,
/// and the automatic reprice's change limit.</summary>
public class PriceRuleEngineTests
{
    private static readonly Func<string?, decimal> Counter = c => c switch { "LP" => 90m, "MP" => 75m, _ => 100m };

    private static PricingRule Rule(PriceBase basis = PriceBase.Market, decimal percent = 100m, PriceRounding rounding = PriceRounding.None,
        decimal? floor = null, decimal? ceiling = null, string? conditions = null, decimal? foil = null) => new()
    {
        Id = 1, Name = "r", Base = basis, Percent = percent, Rounding = rounding, Floor = floor, Ceiling = ceiling,
        ConditionPercents = conditions, FoilPercent = foil, Applies = PricingTarget.Singles,
    };

    [Theory]
    [InlineData(PriceBase.Market, 10.0, 8.0, 10.0)]
    [InlineData(PriceBase.Low, 10.0, 8.0, 8.0)]
    [InlineData(PriceBase.Low, 10.0, null, 10.0)] // no low price: the market price stands in
    [InlineData(PriceBase.HigherOfMarketAndLow, 10.0, 12.0, 12.0)]
    [InlineData(PriceBase.LowerOfMarketAndLow, 10.0, 8.0, 8.0)]
    [InlineData(PriceBase.LowerOfMarketAndLow, null, 8.0, 8.0)]
    public void Base_PicksTheStartingPrice(PriceBase basis, double? market, double? low, double expected)
    {
        var price = PriceRuleEngine.Price(Rule(basis), new PriceInputs((decimal?)market, (decimal?)low, "NM"), Counter);
        Assert.Equal((decimal)expected, price!.Price);
    }

    [Fact]
    public void NoPrice_WhenThereIsNoBase()
    {
        Assert.Null(PriceRuleEngine.Price(Rule(), new PriceInputs(null, null, "NM"), Counter));
        Assert.Null(PriceRuleEngine.Price(Rule(), new PriceInputs(0m, null, "NM"), Counter));
    }

    [Fact]
    public void Percent_Condition_AndFoil_Multiply()
    {
        // 20 × 110 % × LP 90 % (the counter's table) = 19.80
        Assert.Equal(19.80m, PriceRuleEngine.Price(Rule(percent: 110m), new PriceInputs(20m, null, "LP"), Counter)!.Price);
        // The rule's own table replaces the counter's; a condition missing from it is 100 %.
        var own = Rule(conditions: """{"LP":50}""");
        Assert.Equal(10m, PriceRuleEngine.Price(own, new PriceInputs(20m, null, "LP"), Counter)!.Price);
        Assert.Equal(20m, PriceRuleEngine.Price(own, new PriceInputs(20m, null, "MP"), Counter)!.Price);
        // Foil only for foil copies.
        var foil = Rule(foil: 120m);
        Assert.Equal(24m, PriceRuleEngine.Price(foil, new PriceInputs(20m, null, "NM", Foil: true), Counter)!.Price);
        Assert.Equal(20m, PriceRuleEngine.Price(foil, new PriceInputs(20m, null, "NM", Foil: false), Counter)!.Price);
        // Sealed ignores condition and foil.
        Assert.Equal(22m, PriceRuleEngine.Price(Rule(percent: 110m, foil: 200m),
            new PriceInputs(20m, null, "LP", Foil: true, Single: false), Counter)!.Price);
    }

    [Theory]
    [InlineData(PriceRounding.None, 4.123, 4.12)]
    [InlineData(PriceRounding.Cents99, 4.12, 4.99)]
    [InlineData(PriceRounding.Cents99, 4.99, 4.99)]
    [InlineData(PriceRounding.Cents99, 5.0, 5.99)]
    [InlineData(PriceRounding.Cents99, 0.10, 0.99)]
    [InlineData(PriceRounding.Cents49And99, 4.12, 4.49)]
    [InlineData(PriceRounding.Cents49And99, 4.50, 4.99)]
    [InlineData(PriceRounding.Cents49And99, 0.30, 0.49)]
    [InlineData(PriceRounding.Quarter, 4.12, 4.25)]
    [InlineData(PriceRounding.Quarter, 4.25, 4.25)]
    [InlineData(PriceRounding.WholeDollar, 4.01, 5.0)]
    [InlineData(PriceRounding.WholeDollar, 4.0, 4.0)]
    public void Rounding_GoesUpToTheEnding(PriceRounding rounding, double price, double expected) =>
        Assert.Equal((decimal)expected, PriceRuleEngine.Round((decimal)price, rounding));

    [Fact]
    public void Limits_HoldThePrice_AndTheCeilingWinsOverRounding()
    {
        Assert.Equal(0.49m, PriceRuleEngine.Price(Rule(floor: 0.49m), new PriceInputs(0.05m, null, "NM"), Counter)!.Price);
        Assert.Equal(50m, PriceRuleEngine.Price(Rule(ceiling: 50m), new PriceInputs(80m, null, "NM"), Counter)!.Price);
        // 49.50 rounds up to 49.99 under the 49.75 ceiling: the ceiling wins.
        Assert.Equal(49.75m, PriceRuleEngine.Price(Rule(rounding: PriceRounding.Cents99, ceiling: 49.75m),
            new PriceInputs(49.50m, null, "NM"), Counter)!.Price);
    }

    [Fact]
    public void InOrder_SiteRulesFirst_ThenEverySite_ByPosition_SkippingDisabledAndOtherSites()
    {
        PricingRule R(int id, int? site, int position, bool enabled = true) =>
            new() { Id = id, SiteId = site, Position = position, Enabled = enabled, Name = id.ToString() };
        var rules = new[] { R(1, null, 1), R(2, 5, 2), R(3, 5, 1), R(4, 6, 1), R(5, null, 0, enabled: false), R(6, null, 2) };

        Assert.Equal([3, 2, 1, 6], PriceRuleEngine.InOrder(rules, 5).Select(r => r.Id));
        Assert.Equal([1, 6], PriceRuleEngine.InOrder(rules, null).Select(r => r.Id));
    }

    [Fact]
    public void FirstMatch_Decides_EvenWhenItHasNoPrice()
    {
        var narrow = new PricingRule { Id = 1, Name = "foils", Applies = PricingTarget.Singles };
        var broad = new PricingRule { Id = 2, Name = "all", Applies = PricingTarget.Singles };
        var sealedRule = new PricingRule { Id = 3, Name = "boxes", Applies = PricingTarget.Sealed };
        PricingRule[] ordered = [sealedRule, narrow, broad];

        Assert.Same(narrow, PriceRuleEngine.FirstMatch(ordered, single: true, _ => true));
        Assert.Same(sealedRule, PriceRuleEngine.FirstMatch(ordered, single: false, _ => true));
        // The narrow rule matches but there's no market price: no price, not the broad rule's.
        Assert.Null(PriceRuleEngine.Price(ordered, new PriceInputs(null, null, "NM"), _ => true, Counter));
    }

    [Theory]
    [InlineData(10.0, 15.0, 20.0, 12.0)]
    [InlineData(10.0, 7.0, 20.0, 8.0)]
    [InlineData(10.0, 11.0, 20.0, 11.0)]
    [InlineData(0.0, 5.0, 20.0, 5.0)] // nothing to hold it to
    public void LimitChange_HoldsTheMoveToTheLargestChange(double old, double proposed, double max, double expected) =>
        Assert.Equal((decimal)expected, PriceRuleEngine.LimitChange((decimal)old, (decimal)proposed, (decimal)max));
}
