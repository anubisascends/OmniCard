using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

/// <summary>
/// The copies on their way between two sites (<see cref="StockTransfer"/>). They're in no lot, so nothing can sell
/// them, but the business still owns them: a valuation adds them through here. They belong to no one site, so they
/// count only where both of a transfer's sites are in view (every site, or a caller who can read both).
/// </summary>
public static class InTransitStock
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The items in transit between sites in <paramref name="siteIds"/> (null = every site).</summary>
    public static IQueryable<StockTransferItem> Items(OmniCardDbContext ctx, IReadOnlyCollection<int>? siteIds)
    {
        var transfers = ctx.StockTransfers.AsNoTracking().Where(t => t.Status == StockTransferStatus.InTransit);
        if (siteIds is not null)
        {
            var ids = siteIds.Distinct().ToList();
            transfers = transfers.Where(t => ids.Contains(t.FromSiteId) && ids.Contains(t.ToSiteId));
        }
        return from item in ctx.StockTransferItems.AsNoTracking()
               join transfer in transfers on item.StockTransferId equals transfer.Id
               where item.QuantityDispatched > 0
               select item;
    }

    /// <summary>
    /// The same as lots that were never saved, for totals that work on lots: each has its product, copies, cost and
    /// slab, no location, and a <b>negative</b> id (<see cref="IsInTransit"/>).
    /// </summary>
    public static List<InventoryLot> AsLots(OmniCardDbContext ctx, IReadOnlyCollection<int>? siteIds)
    {
        var rows = (from item in Items(ctx, siteIds)
                    join product in ctx.Products.AsNoTracking() on item.ProductId equals product.Id
                    select new { item, product }).ToList();
        return rows.Select(r => new InventoryLot
        {
            Id = -r.item.Id,
            ProductId = r.product.Id,
            Product = r.product,
            Quantity = r.item.QuantityDispatched,
            UnitCost = r.item.UnitCostSnapshot,
            Condition = r.item.Condition,
            Language = r.item.Language,
            Slab = Snapshot(r.item.LotSnapshot)?.Slab,
        }).ToList();
    }

    public static bool IsInTransit(InventoryLot lot) => lot.Id < 0;

    /// <summary>Whether copies of a product are in transit (it can't be deleted then).</summary>
    public static bool HasProduct(OmniCardDbContext ctx, int productId) => Items(ctx, null).Any(i => i.ProductId == productId);

    /// <summary>A stored copy snapshot; null when there is none (or it can't be read).</summary>
    public static WriteOffLotSnapshot? Snapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<WriteOffLotSnapshot>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
