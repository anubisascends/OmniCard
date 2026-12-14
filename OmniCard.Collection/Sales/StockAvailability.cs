using OmniCard.Data;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales;

/// <summary>The one availability rule for selling copies, shared by the order editor, the kiosk and the
/// locations overview: a lot's free copies are its quantity minus the copies on open orders (lines whose
/// stock hasn't gone out yet) minus what kiosk customers hold (<c>KioskService.HeldCopies</c>, added by the
/// web callers). The kiosk also keeps copies listed on TCGplayer or eBay off its shelves.</summary>
public static class StockAvailability
{
    /// <summary>Lines on open (Created/Packed) orders whose copies are still in inventory. A line of an order
    /// moved back from Shipped already took its copies out, so it reserves nothing.</summary>
    public static IQueryable<OrderLine> OpenLines(OmniCardDbContext ctx) =>
        from line in ctx.OrderLines
        join order in ctx.Orders on line.OrderId equals order.Id
        where line.LotId != null && line.StockRecordedAt == null
              && (order.Status == OrderStatus.Created || order.Status == OrderStatus.Packed)
        select line;

    /// <summary>Copies per lot on open orders (see <see cref="OpenLines"/>), optionally only for
    /// <paramref name="lotIds"/>.</summary>
    public static Dictionary<int, int> CommittedCopies(OmniCardDbContext ctx, IReadOnlyCollection<int>? lotIds = null)
    {
        var lines = OpenLines(ctx);
        if (lotIds is not null)
        {
            var ids = lotIds.Distinct().ToList();
            lines = lines.Where(l => ids.Contains(l.LotId!.Value));
        }
        return lines
            .GroupBy(l => l.LotId!.Value)
            .Select(g => new { LotId = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.LotId, x => x.Quantity);
    }

    /// <summary>Copies per lot actively listed on TCGplayer or eBay, which could sell there at any moment.
    /// In-store (Manual) listings don't count.</summary>
    public static Dictionary<int, int> ExternallyListedCopies(OmniCardDbContext ctx) =>
        ctx.Listings
            .Where(l => (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked) && l.Channel != SalesChannel.Manual)
            .GroupBy(l => l.LotId)
            .Select(g => new { LotId = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.LotId, x => x.Quantity);

    /// <summary>Adds <paramref name="more"/> into <paramref name="into"/> (per-lot copy counts).</summary>
    public static Dictionary<int, int> Add(Dictionary<int, int> into, IReadOnlyDictionary<int, int> more)
    {
        foreach (var (lotId, qty) in more)
            into[lotId] = into.GetValueOrDefault(lotId) + qty;
        return into;
    }
}
