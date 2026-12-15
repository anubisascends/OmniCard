using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;

namespace OmniCard.Web.Services.Inventory;

/// <summary>An open-product or remove-from-inventory request that can't be done: <see cref="StatusCode"/> is the HTTP
/// status to answer with.</summary>
public sealed class InventoryActionException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>Who is acting (kept on the opening / write-off and the audit log).</summary>
public sealed record InventoryActor(int? UserId, string Name);

/// <summary>Shared rules of opening product and removing copies.</summary>
internal static class InventoryActions
{
    public const int MaxQuantity = 100_000;
    public const decimal MaxMoney = 10_000_000m;

    /// <summary>Copies per lot on an active listing (Listed or Picked).</summary>
    public static Dictionary<int, int> ListedCopies(OmniCardDbContext ctx, IReadOnlyCollection<int> lotIds) =>
        ctx.Listings.AsNoTracking()
            .Where(l => lotIds.Contains(l.LotId) && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
            .GroupBy(l => l.LotId)
            .Select(g => new { g.Key, Copies = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.Key, x => x.Copies);

    /// <summary>The copies of a lot that can be opened or removed: not on an open order, pre-order or kiosk hold, and
    /// not listed for sale (end the listing first).</summary>
    public static int Free(int quantity, int reserved, int listed) => Math.Max(0, quantity - reserved - listed);

    /// <summary>Each location's site and name.</summary>
    public static Dictionary<int, (int SiteId, string Name)> Locations(OmniCardDbContext ctx, IEnumerable<int?> ids)
    {
        var wanted = ids.OfType<int>().Distinct().ToList();
        return ctx.StorageContainers.AsNoTracking().Where(c => wanted.Contains(c.Id))
            .Select(c => new { c.Id, c.SiteId, c.Name }).ToList()
            .ToDictionary(c => c.Id, c => (c.SiteId, c.Name));
    }

    /// <summary>The site of a lot at <paramref name="locationId"/> (no location = the default site).</summary>
    public static int SiteOf(OmniCardDbContext ctx, int? locationId) =>
        locationId is int id
            ? ctx.StorageContainers.AsNoTracking().Where(c => c.Id == id).Select(c => (int?)c.SiteId).FirstOrDefault() ?? Site.DefaultSiteId
            : Site.DefaultSiteId;

    public static Dictionary<int, string> SiteNames(OmniCardDbContext ctx) =>
        ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);

    /// <summary>Read and write checks on the site a lot is in: can't read = not found.</summary>
    public static void CheckWrite(SiteAccess access, int siteId, string what)
    {
        if (!access.CanRead(siteId)) throw new InventoryActionException(404, $"{what} not found.");
        if (!access.CanWrite(siteId)) throw new InventoryActionException(403, "You can only look at this site's stock.");
    }

    public static string? Text(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
