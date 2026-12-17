using OmniCard.Collection.Sales;
using OmniCard.Shared.Rewards;

namespace OmniCard.Collection.Rewards;

/// <summary>One sale line for <see cref="RewardMath"/>: what it sold for after every discount and before tax.</summary>
/// <param name="Earns">False for a gift card being loaded: it can be paid with points but earns none.</param>
public sealed record RewardLine(int? DepartmentId, string? DepartmentName, decimal Net, bool Earns = true);

/// <summary>Money per point by department. <see cref="Default"/> is for departments without a rate and lines without a
/// department; a rate of 0 earns nothing.</summary>
public sealed record RewardRates(IReadOnlyDictionary<int, decimal> ByDepartment, decimal Default)
{
    public decimal For(int? departmentId) =>
        departmentId is int id && ByDepartment.TryGetValue(id, out var rate) ? rate : Default;

    public static RewardRates From(RewardSettings settings, IEnumerable<RewardDepartmentRule> rules) =>
        new(rules.ToDictionary(r => r.DepartmentId, r => r.IsEligible ? r.DollarsPerPoint ?? settings.DefaultDollarsPerPoint : 0m),
            settings.DefaultDollarsPerPoint);
}

/// <summary>What a department's lines on a sale earned: <see cref="Points"/> = whole points in <see cref="Spend"/>.</summary>
public sealed record RewardDepartmentEarning(int? DepartmentId, string? Name, decimal Spend, decimal DollarsPerPoint, int Points);

/// <summary>What a sale earns. Stored with its ledger entry (as JSON) so a refund can work out what's left of it.</summary>
public sealed record RewardEarning(IReadOnlyList<RewardDepartmentEarning> Departments, decimal Multiplier, int OrderBonus, decimal Credit)
{
    /// <summary>The departments' points before the level's multiplier.</summary>
    public int BasePoints => (int)Math.Min(int.MaxValue, Departments.Sum(d => (long)d.Points));
    /// <summary>Base points × multiplier, rounded down.</summary>
    public int Points => RewardMath.Whole(BasePoints * Multiplier);
    /// <summary>The level's flat bonus, when the sale earned at least one base point.</summary>
    public int Bonus => BasePoints > 0 ? OrderBonus : 0;
    /// <summary>The money that counted.</summary>
    public decimal Spend => Departments.Sum(d => d.Spend);
}

/// <summary>Points that can be used for an amount, and the store credit they make.</summary>
public sealed record RewardRedemption(int Points, decimal Credit)
{
    public static readonly RewardRedemption None = new(0, 0m);
}

/// <summary>
/// The reward program's arithmetic. A department earns one point per whole "dollars per point" of its lines' total on
/// the sale (never line by line), after discounts and redeemed points and before tax; the level's multiplier applies
/// to the sale's total, rounded down.
/// </summary>
public static class RewardMath
{
    public static int Whole(decimal value) => (int)Math.Clamp(Math.Floor(value), 0m, int.MaxValue);

    /// <param name="credit">Store credit from redeemed points: taken off the lines in proportion to their value.</param>
    public static RewardEarning Earn(IReadOnlyList<RewardLine> lines, decimal credit, RewardRates rates, decimal multiplier, int orderBonus)
    {
        var nets = lines.Select(l => Math.Max(0m, l.Net)).ToList();
        var off = CheckoutMath.Share(credit, nets);
        var departments = lines.Select((l, i) => (Line: l, Spend: nets[i] - off[i]))
            .Where(x => x.Line.Earns && rates.For(x.Line.DepartmentId) > 0m)
            .GroupBy(x => x.Line.DepartmentId)
            .Select(g => Department(g.Key, g.First().Line.DepartmentName, g.Sum(x => x.Spend), rates.For(g.Key)))
            .Where(d => d.Spend > 0m)
            .OrderBy(d => d.DepartmentId ?? int.MaxValue)
            .ToList();
        return new RewardEarning(departments, Math.Max(0m, multiplier), Math.Max(0, orderBonus), credit);
    }

    /// <summary>What's left of <paramref name="earning"/> once <paramref name="refunded"/> (money per department, before
    /// tax, less what went back as points) is taken off, at the rates and multiplier it was earned at.</summary>
    public static RewardEarning After(RewardEarning earning, IReadOnlyDictionary<int, decimal> refunded) => earning with
    {
        Departments = earning.Departments
            .Select(d => Department(d.DepartmentId, d.Name, Math.Max(0m, d.Spend - refunded.GetValueOrDefault(d.DepartmentId ?? 0)), d.DollarsPerPoint))
            .ToList(),
    };

    private static RewardDepartmentEarning Department(int? id, string? name, decimal spend, decimal rate) =>
        new(id, name, spend, rate, rate > 0m ? Whole(spend / rate) : 0);

    /// <summary>The most points can pay of a sale: what's still due, and never its tax. <paramref name="paid"/> is every
    /// payment so far and <paramref name="paidWithPoints"/> the part of it that points made.</summary>
    public static decimal Payable(decimal total, decimal tax, decimal paid = 0m, decimal paidWithPoints = 0m) =>
        Math.Max(0m, Math.Min(total - paid, total - tax - paidWithPoints));

    /// <summary>The store credit <paramref name="points"/> make, in whole cents (rounded down).</summary>
    public static decimal CreditFor(int points, decimal pointsPerDollar) =>
        points <= 0 || pointsPerDollar <= 0m ? 0m : Math.Floor(points * 100m / pointsPerDollar) / 100m;

    /// <summary>The points <paramref name="credit"/> costs (rounded up).</summary>
    public static int PointsFor(decimal credit, decimal pointsPerDollar) =>
        credit <= 0m ? 0 : (int)Math.Min(int.MaxValue, Math.Ceiling(credit * pointsPerDollar));

    /// <summary>
    /// What redeeming <paramref name="wanted"/> points comes to: never more than the <paramref name="balance"/> or the
    /// <paramref name="most"/> they can pay (<see cref="Payable"/>), and only the points that credit needs. Nothing when it's under
    /// <paramref name="minimum"/>.
    /// </summary>
    public static RewardRedemption Redeem(int wanted, int balance, decimal most, decimal pointsPerDollar, int minimum)
    {
        var credit = Math.Min(CreditFor(Math.Min(wanted, balance), pointsPerDollar), Math.Max(0m, most));
        var points = PointsFor(credit, pointsPerDollar);
        return credit <= 0m || points < minimum ? RewardRedemption.None : new RewardRedemption(points, credit);
    }
}
