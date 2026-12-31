using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Notifications;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Services.Ebay;
using OmniCard.Web.Services.Sales;

namespace OmniCard.Web.Services.CardNexus;

/// <summary>Takes copies sold on CardNexus off eBay as soon as the order is in, not only when it ships: until then eBay could
/// sell them a second time.</summary>
public sealed class CardNexusEbayGuard(
    SellableStockService stock, ListingEnder ender, IEbayListingService ebay, IDbContextFactory<OmniCardDbContext> factory,
    TimeProvider clock, ILogger<CardNexusEbayGuard> logger)
{
    private readonly Dictionary<int, (int Failures, DateTime Next)> _failed = [];

    private sealed record Oversold(int ListingId, int LotId, int ProductId, string? Condition, bool IsSlab, int Listed, int Left, string Name, int OrderId, int SiteId);

    public async Task RunAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var o in Find())
        {
            ct.ThrowIfCancellationRequested();
            var (failures, next) = _failed.GetValueOrDefault(o.LotId);
            if (next > now) continue;
            if (await LowerAsync(o))
            {
                _failed.Remove(o.LotId);
                logger.LogInformation("Lot {LotId} sold on CardNexus: {Left} left on eBay", o.LotId, o.Left);
                continue;
            }
            _failed[o.LotId] = (failures + 1, now + TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, failures))));
            logger.LogWarning("Lot {LotId} sold on CardNexus, but eBay still offers it", o.LotId);
            if (failures > 0) continue;
            using var ctx = factory.CreateDbContext();
            Notifier.Add(ctx, NotificationKinds.CardNexusEbayNotEnded, new { name = o.Name }, $"/sales/orders?order={o.OrderId}",
                Permissions.SalesListingsView, o.SiteId, warning: true, at: now);
            ctx.SaveChanges();
        }
    }

    private List<Oversold> Find()
    {
        using var ctx = factory.CreateDbContext();
        var rows = (from line in StockAvailability.OpenLines(ctx)
                    join order in ctx.Orders on line.OrderId equals order.Id
                    where order.Channel == SalesChannel.CardNexus
                    join listing in ctx.Listings on line.LotId equals (int?)listing.LotId
                    where listing.Channel == SalesChannel.Ebay && (listing.Status == ListingStatus.Listed || listing.Status == ListingStatus.Picked)
                    join lot in ctx.Lots on listing.LotId equals lot.Id
                    join product in ctx.Products on lot.ProductId equals product.Id
                    select new { Listing = listing, Lot = lot, product.Name, OrderId = order.Id, order.SiteId })
            .AsNoTracking().ToList();
        if (rows.Count == 0) return [];
        var reserved = stock.ReservedCopies(ctx);
        return rows.DistinctBy(r => r.Listing.Id)
            .Select(r => new Oversold(r.Listing.Id, r.Lot.Id, r.Lot.ProductId, r.Lot.Condition, r.Lot.IsSlab(), r.Listing.Quantity,
                Math.Max(0, r.Lot.Quantity - reserved.GetValueOrDefault(r.Lot.Id)), r.Name, r.OrderId, r.SiteId))
            .Where(o => o.Listed > o.Left).ToList();
    }

    private async Task<bool> LowerAsync(Oversold o)
    {
        if (o.Left == 0 || o.IsSlab) return await ender.EndAsync(o.LotId, requireEbay: true);
        // Raw copies of one printing share an eBay listing.
        if (ender.FindBacking(o.ProductId, o.Condition) is { } backing)
        {
            var total = ender.ActiveEbayQuantity(o.ProductId, o.Condition) - (o.Listed - o.Left);
            if (await ebay.SetQuantityAsync(backing.BackingLotId, total) is { } error)
            {
                logger.LogWarning("eBay: {Error}", error);
                return false;
            }
        }
        using var ctx = factory.CreateDbContext();
        ctx.Listings.Where(l => l.Id == o.ListingId).ExecuteUpdate(s => s.SetProperty(l => l.Quantity, o.Left));
        return true;
    }
}
