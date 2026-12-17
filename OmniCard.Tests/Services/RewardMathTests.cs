using OmniCard.Collection.Rewards;
using OmniCard.Shared.Rewards;

namespace OmniCard.Tests.Services;

/// <summary>The reward program's arithmetic: whole points per department, the multiplier, redeemed points and
/// refunds.</summary>
public class RewardMathTests
{
    [Theory]
    [InlineData(110, 10, 0, 0, 100)]   // never the tax
    [InlineData(110, 10, 50, 0, 60)]   // the deposit covers the tax
    [InlineData(110, 10, 5, 0, 100)]   // part of the tax
    [InlineData(110, 10, 30, 30, 70)]  // points already on it
    [InlineData(110, 10, 120, 0, 0)]
    [InlineData(110, 10, 100, 100, 0)] // only the tax is left
    public void Payable_IsWhatsDue_WithoutTheTax(decimal total, decimal tax, decimal paid, decimal withPoints, decimal most) =>
        Assert.Equal(most, RewardMath.Payable(total, tax, paid, withPoints));

    private static readonly RewardRates Rates = new(new Dictionary<int, decimal> { [1] = 5m, [2] = 15m, [3] = 0m }, Default: 10m);

    private static RewardLine Line(int department, decimal net) => new(department, $"D{department}", net);

    [Fact]
    public void EachDepartment_EarnsWholePoints_OnItsOwnSubtotal()
    {
        // 1: 12.50 + 14.50 = 27 / 5 = 5.4 → 5 (not 2 + 2 line by line); 2: 40 / 15 → 2; 3 earns nothing; 4 has no rule: 25 / 10 → 2.
        var earning = RewardMath.Earn([Line(1, 12.50m), Line(2, 40m), Line(1, 14.50m), Line(3, 500m), Line(4, 25m)], 0m, Rates, 1m, 0);

        Assert.Equal([(1, 27m, 5), (2, 40m, 2), (4, 25m, 2)], earning.Departments.Select(d => (d.DepartmentId!.Value, d.Spend, d.Points)));
        Assert.Equal(9, earning.Points);
        Assert.Equal(92m, earning.Spend);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(1.5, 7)] // 7.5
    [InlineData(2, 10)]
    [InlineData(0, 0)]
    public void TheMultiplier_AppliesToTheSale_RoundedDown(decimal multiplier, int points) =>
        Assert.Equal(points, RewardMath.Earn([Line(1, 25m)], 0m, Rates, multiplier, 0).Points);

    [Fact]
    public void TheOrderBonus_NeedsAPoint_AndIsNotMultiplied()
    {
        Assert.Equal(50, RewardMath.Earn([Line(1, 5m)], 0m, Rates, 3m, 50).Bonus);
        Assert.Equal(0, RewardMath.Earn([Line(1, 4.99m)], 0m, Rates, 3m, 50).Bonus);
    }

    [Fact]
    public void RedeemedPoints_ComeOffEveryLine_InProportion()
    {
        // 20 off 100: 12 off department 1's 60, 8 off the gift card's 40 (which earns nothing either way).
        var earning = RewardMath.Earn([Line(1, 60m), new RewardLine(null, null, 40m, Earns: false)], 20m, Rates, 1m, 0);
        Assert.Equal(48m, Assert.Single(earning.Departments).Spend);
        Assert.Equal(9, earning.Points);
        // Points covering everything (tax too) leave nothing to earn on.
        Assert.Equal(0, RewardMath.Earn([Line(1, 60m)], 64.95m, Rates, 1m, 10).Points);
    }

    [Fact]
    public void ARefund_LeavesWhatTheRestWouldHaveEarned()
    {
        var earning = RewardMath.Earn([Line(1, 27m), Line(2, 40m)], 0m, Rates, 2m, 10);
        Assert.Equal((14, 10), (earning.Points, earning.Bonus));
        var left = RewardMath.After(earning, new Dictionary<int, decimal> { [1] = 8m });
        Assert.Equal((10, 10, 59m), (left.Points, left.Bonus, left.Spend)); // (3 + 2) × 2
        left = RewardMath.After(earning, new Dictionary<int, decimal> { [1] = 27m, [2] = 40m });
        Assert.Equal((0, 0, 0m), (left.Points, left.Bonus, left.Spend));
    }

    [Fact]
    public void Redeeming_IsCappedByTheBalanceAndTheTotal_AndHasAMinimum()
    {
        // 100 points = $1.
        Assert.Equal(new RewardRedemption(500, 5m), RewardMath.Redeem(500, 1000, 20m, 100m, 0));
        Assert.Equal(new RewardRedemption(1000, 10m), RewardMath.Redeem(5000, 1000, 20m, 100m, 0));
        Assert.Equal(new RewardRedemption(725, 7.25m), RewardMath.Redeem(1000, 1000, 7.25m, 100m, 0));
        Assert.Equal(RewardRedemption.None, RewardMath.Redeem(400, 1000, 20m, 100m, 500));
        Assert.Equal(RewardRedemption.None, RewardMath.Redeem(100, -30, 20m, 100m, 0));
        // A rate that doesn't divide evenly: whole cents, and only the points they cost.
        Assert.Equal(new RewardRedemption(10, 0.33m), RewardMath.Redeem(10, 10, 20m, 30m, 0));
        Assert.Equal(new RewardRedemption(1, 0.03m), RewardMath.Redeem(1, 10, 20m, 30m, 0));
    }

    [Fact]
    public void ADepartmentRule_WithoutARate_UsesTheDefault_AndOneTurnedOffEarnsNothing()
    {
        var rates = RewardRates.From(new RewardSettings { DefaultDollarsPerPoint = 2m },
            [new() { DepartmentId = 1, DollarsPerPoint = 5m }, new() { DepartmentId = 2 }, new() { DepartmentId = 3, DollarsPerPoint = 1m, IsEligible = false }]);
        Assert.Equal((5m, 2m, 0m, 2m, 2m), (rates.For(1), rates.For(2), rates.For(3), rates.For(9), rates.For(null)));
    }
}
