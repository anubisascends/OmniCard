using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;

namespace OmniCard.Shared.Collection;

public interface IAnalyticsService
{
    /// <summary>The valuation of copies held (not traded away) in <paramref name="siteIds"/> (null = every
    /// site; an unlocated copy counts as the default site's).</summary>
    HoldingsValuation GetHoldings(IReadOnlyCollection<int>? siteIds = null);

    /// <summary>Computes realized P&amp;L from Sell movements. When <paramref name="since"/> is
    /// non-null, only Sell movements with <c>Timestamp &gt;= since</c> are included; the paired
    /// Acquire cost for a lot is always included regardless of its own timestamp. Null (default)
    /// means all-time.</summary>
    /// <para><paramref name="siteIds"/> limits it to copies sold from those sites (the site of the lot's
    /// location; a lot without one counts as the default site's) and orders made there (null = every site).</para>
    RealizedSummary GetRealized(DateTime? since = null, IReadOnlyCollection<int>? siteIds = null);

    /// <summary>Queries the raw inventory ledger (<c>Movements</c> joined to <c>Products</c>) for
    /// the movement history browser, applying <paramref name="filter"/>'s Type/Since/ProductQuery
    /// restrictions, ordering newest-first, and capping at <see cref="MovementFilter.Take"/>.</summary>
    IReadOnlyList<MovementView> GetMovements(MovementFilter filter);
}
