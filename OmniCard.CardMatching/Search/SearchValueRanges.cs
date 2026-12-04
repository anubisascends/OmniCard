using System.Globalization;

namespace OmniCard.CardMatching.Search;

/// <summary>
/// Value parsing shared by the owned-collection <c>date:</c> and <c>price:</c> filters (the SQL builder and
/// the in-memory matcher), so both read a value the same way.
/// </summary>
public static class SearchValueRanges
{
    private static readonly string[] DayFormats = ["yyyy-MM-dd", "yyyy-M-d", "yyyy/MM/dd", "yyyy/M/d"];
    private static readonly string[] MonthFormats = ["yyyy-MM", "yyyy-M", "yyyy/MM", "yyyy/M"];

    /// <summary>
    /// A date value as a half-open range [<paramref name="start"/>, <paramref name="end"/>): a day
    /// (<c>2024-03-15</c>), a month (<c>2024-03</c>) or a year (<c>2024</c>). False when unreadable.
    /// </summary>
    public static bool TryParseDateRange(string value, out DateTime start, out DateTime end)
    {
        var v = value.Trim();
        if (DateTime.TryParseExact(v, DayFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            start = day.Date;
            end = start.AddDays(1);
            return true;
        }
        if (DateTime.TryParseExact(v, MonthFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
        {
            start = new DateTime(month.Year, month.Month, 1);
            end = start.AddMonths(1);
            return true;
        }
        if (v.Length == 4 && int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is >= 1 and <= 9998)
        {
            start = new DateTime(year, 1, 1);
            end = start.AddYears(1);
            return true;
        }
        start = end = default;
        return false;
    }

    /// <summary>
    /// The bounds a date operator keeps, as (inclusive lower, exclusive upper) — either may be null for
    /// "unbounded". <c>date:2024</c>/<c>date=2024</c> is the whole year; <c>&gt;</c> starts after it,
    /// <c>&gt;=</c> at its start, <c>&lt;</c> before its start and <c>&lt;=</c> by its end. Not-equal has
    /// no single range — callers negate the equal range.
    /// </summary>
    public static (DateTime? From, DateTime? Until) DateBounds(ComparisonOp op, DateTime start, DateTime end) => op switch
    {
        ComparisonOp.GreaterThan => (end, null),
        ComparisonOp.GreaterOrEqual => (start, null),
        ComparisonOp.LessThan => (null, start),
        ComparisonOp.LessOrEqual => (null, end),
        _ => (start, end),
    };

    /// <summary>Whether <paramref name="date"/> satisfies <c>date{op}{value}</c>. An unreadable value matches nothing.</summary>
    public static bool DateMatches(DateTime date, ComparisonOp op, string value)
    {
        if (!TryParseDateRange(value, out var start, out var end)) return false;
        var (from, until) = DateBounds(op, start, end);
        var inside = (from is null || date >= from) && (until is null || date < until);
        return op == ComparisonOp.NotEqual ? !inside : inside;
    }

    /// <summary>A money value: <c>5</c>, <c>4.99</c>, <c>$5</c>. False when unreadable.</summary>
    public static bool TryParseMoney(string value, out decimal amount) =>
        decimal.TryParse(value.Trim().TrimStart('$'), NumberStyles.Number, CultureInfo.InvariantCulture, out amount);

    /// <summary>Whether <paramref name="price"/> satisfies <c>price{op}{value}</c> (<c>:</c> and <c>=</c> are
    /// equality). An unreadable value matches nothing.</summary>
    public static bool PriceMatches(decimal price, ComparisonOp op, string value)
    {
        if (!TryParseMoney(value, out var amount)) return false;
        return op switch
        {
            ComparisonOp.NotEqual => price != amount,
            ComparisonOp.LessThan => price < amount,
            ComparisonOp.LessOrEqual => price <= amount,
            ComparisonOp.GreaterThan => price > amount,
            ComparisonOp.GreaterOrEqual => price >= amount,
            _ => price == amount,
        };
    }
}
