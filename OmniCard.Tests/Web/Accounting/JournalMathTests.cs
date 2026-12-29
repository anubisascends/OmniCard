using OmniCard.Collection.Accounting;
using OmniCard.Shared.Accounting;
using static OmniCard.Shared.Accounting.AccountingAccount;

namespace OmniCard.Tests.Web.Accounting;

public class JournalMathTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);

    private static JournalEvent Sale(DateOnly day, decimal amount, int? shift = null) =>
        JournalMath.Event(day, shift, new Posting(CashDrawer, amount), new Posting(SinglesSales, -amount, 1));

    [Fact]
    public void PenniesLeftByRounding_GoToTheirOwnAccount()
    {
        // Three thirds of a dollar round to 33 cents each.
        var e = JournalMath.Event(Jan1, null, new Posting(CashDrawer, 1m),
            new Posting(SinglesSales, -1m / 3, 1), new Posting(SinglesSales, -1m / 3, 2), new Posting(SinglesSales, -1m + 2m / 3, 3));
        Assert.Equal(0m, e.Postings.Sum(p => p.Amount));
        Assert.Equal(-0.01m, Assert.Single(e.Postings, p => p.Account == RoundingDifferences).Amount);
    }

    [Fact]
    public void ADifferenceThatIsNoRounding_IsRefused() =>
        Assert.Throws<InvalidOperationException>(() => JournalMath.Event(Jan1, null, new Posting(CashDrawer, 10m), new Posting(SinglesSales, -9.99m)));

    [Fact]
    public void Entries_GroupByDayMonthOrShift_AndEachBalances()
    {
        JournalEvent[] events = [Sale(Jan1, 10m, 7), Sale(Jan1, 5m, 8), Sale(Jan1, 1m), Sale(Jan1.AddDays(1), 2.50m, 8), Sale(new DateOnly(2026, 2, 3), 4m)];
        var days = Enumerable.Range(0, 34).Select(Jan1.AddDays).ToList(); // 1 January to 3 February

        var daily = JournalMath.Entries(events, AccountingGranularity.Daily, days);
        Assert.Equal(["OC-20260101", "OC-20260102", "OC-20260203"], daily.Select(e => e.Number));
        Assert.Equal(16m, daily[0].Debits);

        // A month only partly in the range gets a number of its own.
        var monthly = JournalMath.Entries(events, AccountingGranularity.Monthly, days, siteId: 2);
        Assert.Equal(["OC-202601-L2", "OC-20260201-03-L2"], monthly.Select(e => e.Number));
        Assert.Equal((new DateOnly(2026, 1, 31), 18.50m), (monthly[0].Date, monthly[0].Credits));

        var shifts = JournalMath.Entries(events, AccountingGranularity.Shift, days);
        Assert.Equal(["OC-20260101-S7", "OC-20260101-S8", "OC-20260101", "OC-20260102-S8", "OC-20260203"], shifts.Select(e => e.Number));

        Assert.All((IReadOnlyList<JournalEntry>[])[daily, monthly, shifts], e => Assert.True(JournalMath.Balanced(e)));
    }

    [Fact]
    public void AnAccountThatNetsToZero_HasNoLine()
    {
        var entry = JournalMath.Entries([Sale(Jan1, 10m), Sale(Jan1, -10m)], AccountingGranularity.Daily, [Jan1]);
        Assert.Empty(entry);
    }

    private static readonly JournalCsvRow[] Rows =
    [
        new("OC-20260105", new DateOnly(2026, 1, 5), "Daily", "Cash, \"front\"", "1000", "", 12.5m, "OmniCard 2026-01-05"),
        new("OC-20260105", new DateOnly(2026, 1, 5), "Daily", "=Sales", "4000", "TCG Singles", -12.5m, "OmniCard 2026-01-05 · TCG Singles"),
    ];

    private static string[] Lines(AccountingExportFormat format) =>
        JournalCsv.Write(format, Rows).Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void QuickBooks_HasDebitAndCreditColumns_AndNoFormulas()
    {
        var lines = Lines(AccountingExportFormat.QuickBooks);
        Assert.Equal("JournalNo,JournalDate,AccountName,Debits,Credits,Description,Name", lines[0]);
        Assert.Equal("OC-20260105,01/05/2026,\"Cash, \"\"front\"\"\",12.50,,OmniCard 2026-01-05,", lines[1]);
        Assert.Equal("OC-20260105,01/05/2026,'=Sales,,12.50,OmniCard 2026-01-05 · TCG Singles,", lines[2]);
    }

    [Fact]
    public void Xero_HasSignedAmounts_AndAccountCodes()
    {
        var lines = Lines(AccountingExportFormat.Xero);
        Assert.Equal("*Narration,*Date,*Description,*AccountCode,*TaxRate,*Amount", lines[0]);
        Assert.Equal("OC-20260105,01/05/2026,OmniCard 2026-01-05,1000,Tax Exempt,12.50", lines[1]);
        Assert.EndsWith(",4000,Tax Exempt,-12.50", lines[2]);
    }

    [Fact]
    public void Generic_HasEveryColumn()
    {
        var lines = Lines(AccountingExportFormat.Generic);
        Assert.Equal("Date,EntryType,AccountCode,AccountName,Department,Debit,Credit,Memo,ReferenceId", lines[0]);
        Assert.Equal("2026-01-05,Daily,4000,'=Sales,TCG Singles,,12.50,OmniCard 2026-01-05 · TCG Singles,OC-20260105", lines[2]);
    }
}
