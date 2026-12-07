using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sites;

namespace OmniCard.Collection;

/// <summary>Limits inventory lots to a set of sites (a lot's site is its location's; a lot with no
/// location counts as the default site — the same rule as
/// <see cref="CollectionQueryBuilder.ApplySiteFilter"/>). Null site ids = no limit (an administrator, or a
/// caller with no user such as MCP tools).</summary>
public static class LotSiteScope
{
    public static IQueryable<InventoryLot> Apply(
        IQueryable<InventoryLot> lots, OmniCardDbContext context, IReadOnlyCollection<int>? siteIds)
    {
        if (siteIds is null) return lots;
        var ids = siteIds.Distinct().ToList();
        var includeUnlocated = ids.Contains(Site.DefaultSiteId);
        var containerIds = context.StorageContainers.AsNoTracking()
            .Where(sc => ids.Contains(sc.SiteId))
            .Select(sc => sc.Id);
        return lots.Where(l =>
            (includeUnlocated && l.LocationId == null)
            || (l.LocationId != null && containerIds.Contains(l.LocationId.Value)));
    }
}
