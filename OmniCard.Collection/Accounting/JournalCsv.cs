using System.Globalization;
using System.Text;
using OmniCard.Shared.Accounting;

namespace OmniCard.Collection.Accounting;

/// <summary>A journal line ready to write: the store's account names and the department's.</summary>
public sealed record JournalCsvRow(string Number, DateOnly Date, string EntryType, string AccountName, string AccountCode,
    string Department, decimal Amount, string Memo);

/// <summary>Writes journal lines as the import files of QuickBooks Online and Xero, or as a plain table.</summary>
public static class JournalCsv
{
    /// <summary>Xero wants a tax rate on every line; the tax itself is already a line of the journal.</summary>
    public const string XeroTaxRate = "Tax Exempt";

    public static readonly string[] QuickBooksColumns = ["JournalNo", "JournalDate", "AccountName", "Debits", "Credits", "Description", "Name"];
    public static readonly string[] XeroColumns = ["*Narration", "*Date", "*Description", "*AccountCode", "*TaxRate", "*Amount"];
    public static readonly string[] GenericColumns = ["Date", "EntryType", "AccountCode", "AccountName", "Department", "Debit", "Credit", "Memo", "ReferenceId"];

    public static string Write(AccountingExportFormat format, IEnumerable<JournalCsvRow> rows)
    {
        // Money is in US dollars, so the import files use US dates; the plain table uses ISO ones.
        static string UsDate(DateOnly d) => d.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
        static string Money(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        static string Debit(decimal v) => v > 0m ? Money(v) : "";
        static string Credit(decimal v) => v < 0m ? Money(-v) : "";

        var (columns, cells) = format switch
        {
            AccountingExportFormat.QuickBooks => (QuickBooksColumns, (Func<JournalCsvRow, string[]>)(r =>
                [r.Number, UsDate(r.Date), r.AccountName, Debit(r.Amount), Credit(r.Amount), r.Memo, ""])),
            AccountingExportFormat.Xero => (XeroColumns, r =>
                [r.Number, UsDate(r.Date), r.Memo, r.AccountCode, XeroTaxRate, Money(r.Amount)]),
            _ => (GenericColumns, r =>
                [r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.EntryType, r.AccountCode, r.AccountName, r.Department,
                    Debit(r.Amount), Credit(r.Amount), r.Memo, r.Number]),
        };
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(',', columns));
        foreach (var row in rows)
            csv.AppendLine(string.Join(',', cells(row).Select(Escape)));
        return csv.ToString();
    }

    /// <summary>A CSV cell: quoted where needed; text a spreadsheet would run as a formula is prefixed with an
    /// apostrophe (negative numbers stay as they are).</summary>
    public static string Escape(string value)
    {
        if (value.Length > 0 && "=+-@".Contains(value[0]) && !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
