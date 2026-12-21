using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

/// <summary>
/// The arithmetic of shrinkage (stolen, lost and damaged copies, see <see cref="WriteOffReasons.Shrinkage"/>): what a
/// loss costs, when the cost is missing, and the trend over time (days, weeks from Monday, months) split by reason.
/// Pure: callers turn UTC times into local days first.
/// </summary>
public static class ShrinkageMath
{
    public static readonly IReadOnlyList<string> Periods = ["day", "week", "month"];

    /// <summary>The most periods a trend lists (a long range by day is cut to its last periods).</summary>
    public const int MaxPeriods = 400;

    /// <summary>What <paramref name="quantity"/> copies at <paramref name="unitCost"/> each cost, to the cent
    /// (no cost = $0).</summary>
    public static decimal Loss(int quantity, decimal? unitCost) =>
        Math.Round((unitCost ?? 0m) * quantity, 2, MidpointRounding.AwayFromZero);

    /// <summary>True when the copies had no cost recorded (null or $0), so their loss shows as $0.</summary>
    public static bool MissingCost(decimal? unitCost) => unitCost is null or <= 0m;

    /// <summary>The first day of the period holding <paramref name="day"/>.</summary>
    public static DateOnly PeriodStart(DateOnly day, string period) => period switch
    {
        "day" => day,
        "week" => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        "month" => new DateOnly(day.Year, day.Month, 1),
        _ => throw new ArgumentException($"Unknown period '{period}'.", nameof(period)),
    };

    /// <summary>Every period from the one holding <paramref name="from"/> to the one holding <paramref name="to"/>,
    /// empty ones included (so a chart shows the quiet stretches), at most <see cref="MaxPeriods"/> (the latest).</summary>
    public static IReadOnlyList<DateOnly> PeriodsBetween(DateOnly from, DateOnly to, string period)
    {
        var list = new List<DateOnly>();
        if (to < from) return list;
        var end = PeriodStart(to, period);
        for (var p = PeriodStart(from, period); p <= end; p = Next(p, period))
            list.Add(p);
        return list.Count > MaxPeriods ? list.GetRange(list.Count - MaxPeriods, MaxPeriods) : list;
    }

    private static DateOnly Next(DateOnly start, string period) => period switch
    {
        "day" => start.AddDays(1),
        "week" => start.AddDays(7),
        _ => start.AddMonths(1),
    };

    /// <summary>One shrinkage record for the trend: the local day it occurred, why, how many copies, what they cost.</summary>
    public sealed record Entry(DateOnly Day, WriteOffReason Reason, int Units, decimal Cost);

    /// <summary>One reason's share of a period.</summary>
    public sealed record ReasonTotal(WriteOffReason Reason, int Records, int Units, decimal Cost);

    /// <summary>One period of the trend.</summary>
    public sealed record PeriodTotal(DateOnly Period, int Units, decimal Cost, IReadOnlyList<ReasonTotal> ByReason);

    /// <summary>
    /// The trend: every period from <paramref name="from"/> to <paramref name="to"/> with the units and cost lost in it,
    /// split by each shrinkage reason (in <see cref="WriteOffReasons.Shrinkage"/> order, zeros kept so every period has
    /// the same series). Entries outside the range or not shrinkage are left out.
    /// </summary>
    public static IReadOnlyList<PeriodTotal> Trend(IEnumerable<Entry> entries, DateOnly from, DateOnly to, string period)
    {
        var periods = PeriodsBetween(from, to, period);
        var byPeriod = entries
            .Where(e => e.Day >= from && e.Day <= to && WriteOffReasons.IsShrinkage(e.Reason))
            .GroupBy(e => PeriodStart(e.Day, period))
            .ToDictionary(g => g.Key, g => g.ToList());
        return periods.Select(p =>
        {
            var inPeriod = byPeriod.GetValueOrDefault(p) ?? [];
            var reasons = WriteOffReasons.Shrinkage.Select(r =>
            {
                var of = inPeriod.Where(e => e.Reason == r).ToList();
                return new ReasonTotal(r, of.Count, of.Sum(e => e.Units), of.Sum(e => e.Cost));
            }).ToList();
            return new PeriodTotal(p, reasons.Sum(r => r.Units), reasons.Sum(r => r.Cost), reasons);
        }).ToList();
    }
}
