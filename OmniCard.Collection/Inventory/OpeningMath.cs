using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

/// <summary>One row of what came out of an opening: how many items, and (to split by value) what one is worth.</summary>
public readonly record struct OpeningShareRow(int Quantity, decimal Value);

/// <summary>
/// Shares an opening's cost among what came out of it (see <see cref="ProductOpening"/>). Each row gets a cost per
/// item, rounded to four places (a lot's unit cost keeps four), so the rows add back up to the opened cost within a
/// fraction of a cent. <see cref="OpeningSplit.Even"/>: every item costs the same. <see cref="OpeningSplit.ByValue"/>:
/// in proportion to each item's value; with no value to go by it falls back to even. The SPA mirrors this in
/// <c>lib/openingMath.ts</c>.
/// </summary>
public static class OpeningMath
{
    public const int Places = 4;

    /// <summary>The cost of one item of each row, in the rows' order.</summary>
    /// <exception cref="ArgumentException">No items came out.</exception>
    public static IReadOnlyList<decimal> UnitCosts(decimal totalCost, OpeningSplit split, IReadOnlyList<OpeningShareRow> rows)
    {
        var items = rows.Sum(r => (long)Math.Max(0, r.Quantity));
        if (items <= 0) throw new ArgumentException("Nothing came out to share the cost among.", nameof(rows));

        var weight = split == OpeningSplit.ByValue
            ? rows.Sum(r => Math.Max(0, r.Quantity) * Math.Max(0m, r.Value))
            : 0m;
        if (weight <= 0m)
        {
            var even = Round(totalCost / items);
            return rows.Select(_ => even).ToList();
        }
        return rows.Select(r => Round(totalCost * Math.Max(0m, r.Value) / weight)).ToList();
    }

    /// <summary>What the rows add up to at their unit costs.</summary>
    public static decimal Allocated(IReadOnlyList<OpeningShareRow> rows, IReadOnlyList<decimal> unitCosts) =>
        rows.Select((r, i) => r.Quantity * unitCosts[i]).Sum();

    public static decimal Round(decimal value) => Math.Round(value, Places, MidpointRounding.AwayFromZero);
}
