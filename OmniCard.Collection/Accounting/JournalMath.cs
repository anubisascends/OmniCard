using OmniCard.Collection.Sales;
using OmniCard.Shared.Accounting;

namespace OmniCard.Collection.Accounting;

/// <summary>An amount on an account: positive = debit, negative = credit.</summary>
public readonly record struct Posting(AccountingAccount Account, decimal Amount, int? DepartmentId = null);

/// <summary>Something that happened (a sale, a payment, a write-off) on a server-local day, perhaps in a register
/// shift, with the postings it makes. Its postings add up to zero.</summary>
public sealed record JournalEvent(DateOnly Day, int? ShiftId, IReadOnlyList<Posting> Postings);

/// <summary>One line of a journal entry; <see cref="Amount"/> is positive for a debit.</summary>
public sealed record JournalLine(AccountingAccount Account, int? DepartmentId, decimal Amount)
{
    public decimal Debit => Math.Max(0m, Amount);
    public decimal Credit => Math.Max(0m, -Amount);
}

/// <summary>A journal entry: the days it sums up, its date (the last of them) and its lines.</summary>
public sealed record JournalEntry(string Number, DateOnly Date, DateOnly From, int? ShiftId, IReadOnlyList<JournalLine> Lines)
{
    public decimal Debits => Lines.Sum(l => l.Debit);
    public decimal Credits => Lines.Sum(l => l.Credit);
}

/// <summary>
/// The arithmetic of the accounting export: whole cents per event, then sums. Because every event balances to the cent
/// before anything is added up, every entry does too, whatever the grouping.
/// </summary>
public static class JournalMath
{
    /// <summary>
    /// The event with its postings merged per account and department and rounded to cents. Rounding can leave a few
    /// pennies (prices that include tax, partial refunds): they go to <see cref="AccountingAccount.RoundingDifferences"/>.
    /// A larger difference is no rounding but a mistake, and is refused rather than hidden there.
    /// </summary>
    /// <exception cref="InvalidOperationException">The postings don't add up to zero.</exception>
    public static JournalEvent Event(DateOnly day, int? shiftId, params IEnumerable<Posting> postings)
    {
        var raw = postings.ToList();
        var exact = raw.Sum(p => p.Amount);
        if (Math.Abs(exact) >= 0.01m)
            throw new InvalidOperationException($"A journal posting on {day:yyyy-MM-dd} is out of balance by {exact:0.00##}.");
        var merged = raw.GroupBy(p => (p.Account, p.DepartmentId))
            .Select(g => new Posting(g.Key.Account, CheckoutMath.Round(g.Sum(p => p.Amount)), g.Key.DepartmentId))
            .Where(p => p.Amount != 0m)
            .ToList();
        var pennies = merged.Sum(p => p.Amount);
        if (pennies != 0m)
            merged.Add(new Posting(AccountingAccount.RoundingDifferences, -pennies));
        return new JournalEvent(day, shiftId, merged);
    }

    /// <summary>
    /// The events as journal entries, oldest first. <paramref name="days"/> are the days exported: a monthly entry that
    /// covers only some of its month gets a number of its own, so it isn't taken for the whole month's.
    /// </summary>
    public static IReadOnlyList<JournalEntry> Entries(IEnumerable<JournalEvent> events, AccountingGranularity granularity,
        IReadOnlyCollection<DateOnly> days, int? siteId = null)
    {
        var suffix = siteId is int site ? $"-L{site}" : "";
        return events
            .GroupBy(e => (
                Period: granularity == AccountingGranularity.Monthly ? new DateOnly(e.Day.Year, e.Day.Month, 1) : e.Day,
                Shift: granularity == AccountingGranularity.Shift ? e.ShiftId : null))
            .OrderBy(g => g.Key.Period).ThenBy(g => g.Key.Shift ?? int.MaxValue)
            .Select(g =>
            {
                var (from, to) = (g.Key.Period, g.Key.Period);
                var number = $"OC-{from:yyyyMMdd}" + (g.Key.Shift is int shift ? $"-S{shift}" : "");
                if (granularity == AccountingGranularity.Monthly)
                {
                    var covered = days.Where(d => d.Year == from.Year && d.Month == from.Month).ToList();
                    (from, to) = (covered.Min(), covered.Max());
                    number = covered.Count == DateTime.DaysInMonth(from.Year, from.Month)
                        ? $"OC-{from:yyyyMM}" : $"OC-{from:yyyyMMdd}-{to:dd}";
                }
                var lines = g.SelectMany(e => e.Postings)
                    .GroupBy(p => (p.Account, p.DepartmentId))
                    .Select(l => new JournalLine(l.Key.Account, l.Key.DepartmentId, l.Sum(p => p.Amount)))
                    .Where(l => l.Amount != 0m)
                    .OrderBy(l => l.Account).ThenBy(l => l.DepartmentId ?? 0)
                    .ToList();
                return new JournalEntry(number + suffix, to, from, g.Key.Shift, lines);
            })
            .Where(e => e.Lines.Count > 0)
            .ToList();
    }

    /// <summary>Whether every entry's debits equal its credits to the cent.</summary>
    public static bool Balanced(IEnumerable<JournalEntry> entries) => entries.All(e => e.Debits == e.Credits);
}
