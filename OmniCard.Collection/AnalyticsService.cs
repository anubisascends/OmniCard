using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;

namespace OmniCard.Collection;

/// <summary>
/// Read-only reporting over the unified inventory store: current holdings valuation
/// (cost vs. live/manual market price) and realized P&amp;L from completed sales, less shrinkage (stolen, lost and
/// damaged copies at cost, see <see cref="RealizedSummary.TotalShrinkage"/>).
/// </summary>
public class AnalyticsService : IAnalyticsService
{
    private readonly IDbContextFactory<OmniCardDbContext> _dbContextFactory;
    private readonly Dictionary<CardGame, ICardGameService> _gameServices;
    private readonly IBulkPricingSettingsService? _bulk;
    private readonly bool _countShrinkage;

    /// <param name="bulk">Bulk pricing; without it nothing is valued as bulk.</param>
    /// <param name="countShrinkage">False in OmniCard Personal, which has no shrinkage: realized profit then leaves out
    /// any recorded before it was a store-only feature, rather than subtracting an amount nothing shows.</param>
    public AnalyticsService(IDbContextFactory<OmniCardDbContext> dbContextFactory, IEnumerable<ICardGameService> gameServices,
        IBulkPricingSettingsService? bulk = null, bool countShrinkage = true)
    {
        _dbContextFactory = dbContextFactory;
        _gameServices = gameServices.ToDictionary(s => s.Game);
        _bulk = bulk;
        _countShrinkage = countShrinkage;
    }

    /// <summary>The breakdown line of copies on their way between two sites.</summary>
    public const string InTransitName = "In transit";

    public HoldingsValuation GetHoldings(IReadOnlyCollection<int>? siteIds = null)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        var lots = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Include(l => l.Product).Where(l => !l.IsTraded).ToList();
        // Copies on their way between two sites in view are in no lot, but still owned.
        lots.AddRange(InTransitStock.AsLots(ctx, siteIds));
        var containers = ctx.StorageContainers.AsNoTracking().Select(c => new { c.Id, c.Name, c.SiteId }).ToList();
        var containerNames = containers.ToDictionary(c => c.Id, c => c.Name);
        var siteOfContainer = containers.ToDictionary(c => c.Id, c => c.SiteId);
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);

        var marketByLotId = new Dictionary<int, decimal>(lots.Count);
        var bulkRules = _bulk?.Rules ?? BulkRules.None;
        int bulkUnits = 0, unpricedBulkUnits = 0;
        var bulkValue = 0m;

        // Singles: batch live prices by (Game, IsFoil) via GetCurrentPrices, keyed by GameCardId. A bulk single
        // counts at the bulk rate (BulkRules), not its own price.
        foreach (var gameGroup in lots.Where(l => l.Product.Category == ProductCategory.Single).GroupBy(l => l.Product.RequiredGame()))
        {
            _gameServices.TryGetValue(gameGroup.Key, out var gameService);
            foreach (var foilGroup in gameGroup.GroupBy(l => l.Product.Foil))
            {
                IReadOnlyDictionary<string, decimal> prices = new Dictionary<string, decimal>();
                if (gameService is not null)
                {
                    var gameCardIds = foilGroup
                        .Select(l => l.Product.GameCardId)
                        .Where(id => !string.IsNullOrEmpty(id))
                        .Distinct()
                        .ToList();
                    prices = gameService.GetCurrentPrices(gameCardIds!, foilGroup.Key);
                }

                foreach (var lot in foilGroup)
                {
                    var price = lot.Product.GameCardId is { Length: > 0 } id
                        ? prices.GetValueOrDefault(id)
                        : 0m;
                    var value = bulkRules.Evaluate(gameGroup.Key, lot.Product.Foil, lot.Product.FoilType, price, lot.GradingCompany is not null);
                    marketByLotId[lot.Id] = value.UnitValue * lot.Quantity;
                    if (!value.IsBulk) continue;
                    bulkUnits += lot.Quantity;
                    bulkValue += value.UnitValue * lot.Quantity;
                    if (value.Unpriced) unpricedBulkUnits += lot.Quantity;
                }
            }
        }

        // Sealed/non-single products: market comes from the persisted eBay-derived
        // Product.LastMarketPrice (Task 1, Phase 3), refreshed via ISealedPriceUpdateService. Never bulk.
        foreach (var lot in lots.Where(l => l.Product.Category != ProductCategory.Single))
            marketByLotId[lot.Id] = (lot.Product.LastMarketPrice ?? 0m) * lot.Quantity;

        decimal CostOf(InventoryLot l) => l.Quantity * (l.UnitCost ?? 0m);
        decimal MarketOf(InventoryLot l) => marketByLotId.GetValueOrDefault(l.Id);

        var totalUnits = lots.Sum(l => l.Quantity);
        var totalCost = lots.Sum(CostOf);
        var totalMarket = lots.Sum(MarketOf);

        List<ValuationLine> Breakdown<TKey>(Func<InventoryLot, TKey> keySelector, Func<TKey, string> keyName) =>
            lots.GroupBy(keySelector)
                .Select(g => new ValuationLine(keyName(g.Key), g.Sum(l => l.Quantity), g.Sum(CostOf), g.Sum(MarketOf)))
                .ToList();

        var byGame = Breakdown(l => l.Product.Game, g => g?.ToString() ?? "");
        var byCategory = Breakdown(l => l.Product.Category, c => c.ToString());
        const int inTransit = -1;
        var byLocation = Breakdown(
            l => InTransitStock.IsInTransit(l) ? inTransit : l.LocationId,
            locationId => locationId == inTransit ? InTransitName
                : locationId.HasValue && containerNames.TryGetValue(locationId.Value, out var name)
                ? name
                : "Unassigned");
        var bySite = Breakdown(
            l => InTransitStock.IsInTransit(l) ? inTransit
                : l.LocationId is int id && siteOfContainer.TryGetValue(id, out var site) ? site : Site.DefaultSiteId,
            site => site == inTransit ? InTransitName : siteNames.GetValueOrDefault(site) ?? $"#{site}");

        return new HoldingsValuation(totalUnits, totalCost, totalMarket, byGame, byCategory, byLocation, bySite,
            bulkUnits, bulkValue, unpricedBulkUnits);
    }

    public RealizedSummary GetRealized(DateTime? since = null, IReadOnlyCollection<int>? siteIds = null)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        var movements = ctx.Movements.AsNoTracking().ToList();
        var products = ctx.Products.AsNoTracking().ToDictionary(p => p.Id);
        // The site each sold lot was kept at (a lot without a location, or gone, counts as the default site's).
        var siteOfLot = (from lot in ctx.Lots.AsNoTracking()
                         join container in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals container.Id
                         select new { lot.Id, container.SiteId })
            .ToDictionary(x => x.Id, x => x.SiteId);
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        // What one copy cost, as each order line recorded it when the copy sold (lots made by scans, imports and
        // splits carry no Acquire movement, so the line is the reliable record of their cost).
        var lineCosts = ctx.OrderLines.AsNoTracking()
            .Where(l => l.UnitCostSnapshot != null)
            .Select(l => new { l.Id, Cost = l.UnitCostSnapshot!.Value })
            .ToDictionary(x => x.Id, x => x.Cost);
        // Lots still in stock: their own unit cost, the last resort for a sale with neither.
        var lotCosts = ctx.Lots.AsNoTracking()
            .Where(l => l.UnitCost != null)
            .Select(l => new { l.Id, Cost = l.UnitCost!.Value })
            .ToDictionary(x => x.Id, x => x.Cost);

        var soldLots = new List<(CardGame? Game, int Site, int Quantity, decimal Proceeds, decimal Cost)>();

        foreach (var lotGroup in movements.Where(m => m.LotId.HasValue).GroupBy(m => m.LotId!.Value))
        {
            var site = siteOfLot.TryGetValue(lotGroup.Key, out var lotSite) ? lotSite : Site.DefaultSiteId;
            if (siteIds is not null && !siteIds.Contains(site)) continue;
            // Sales, and money given back on them, within the period. A Return also takes its copies off the sold
            // count (they're back in stock); a Refund only takes the money (the copies stayed gone, so their cost
            // is still realized). A return in a later period than its sale shows there as a negative.
            var inPeriod = lotGroup.Where(m => !since.HasValue || m.Timestamp >= since.Value).ToList();
            var sells = inPeriod.Where(m => m.Type == MovementType.Sell).ToList();
            var returns = inPeriod.Where(m => m.Type == MovementType.Return).ToList();
            var refunds = inPeriod.Where(m => m.Type == MovementType.Refund).ToList();
            if (sells.Count == 0 && returns.Count == 0 && refunds.Count == 0)
                continue; // unsold lot, or no sales within the period: excluded

            static decimal Value(IEnumerable<InventoryMovement> ms) => ms.Sum(m => m.Quantity * (m.UnitValue ?? 0m));
            var quantity = sells.Sum(m => m.Quantity) - returns.Sum(m => m.Quantity);
            var proceeds = Value(sells) - Value(returns) - Value(refunds);

            // Cost per copy actually sold (never the whole lot's: the copies left still belong to held inventory,
            // and would otherwise be counted twice, once here and once in GetHoldings). A sale through an order uses
            // the cost its line recorded; otherwise the lot's Acquire movements (averaged), else the lot's own unit
            // cost while it still exists. Copies that came back (Return) take their cost back off; a Refund leaves
            // it counted.
            var acquires = lotGroup.Where(m => m.Type == MovementType.Acquire).ToList();
            var acquiredQuantity = acquires.Sum(m => m.Quantity);
            var acquiredCost = acquires.Sum(m => m.Quantity * (m.UnitValue ?? 0m));
            var fallbackUnitCost = acquiredQuantity > 0
                ? acquiredCost / acquiredQuantity
                : lotCosts.GetValueOrDefault(lotGroup.Key);
            decimal UnitCostOf(InventoryMovement m) =>
                m.OrderLineId is int lineId && lineCosts.TryGetValue(lineId, out var lineCost) ? lineCost : fallbackUnitCost;
            var cost = sells.Sum(m => m.Quantity * UnitCostOf(m)) - returns.Sum(m => m.Quantity * UnitCostOf(m));

            var productId = lotGroup.First().ProductId;
            var game = products.TryGetValue(productId, out var product) ? product.Game : (CardGame?)null;

            soldLots.Add((game, site, quantity, proceeds, cost));
        }

        var totalSold = soldLots.Sum(l => l.Quantity);
        var totalProceeds = soldLots.Sum(l => l.Proceeds);
        var totalCost = soldLots.Sum(l => l.Cost);

        var byGame = soldLots
            .GroupBy(l => l.Game?.ToString() ?? "Unknown")
            .Select(g => new RealizedLine(g.Key, g.Sum(l => l.Quantity), g.Sum(l => l.Proceeds), g.Sum(l => l.Cost)))
            .ToList();
        var bySite = soldLots
            .GroupBy(l => l.Site)
            .Select(g => new RealizedLine(siteNames.GetValueOrDefault(g.Key) ?? $"#{g.Key}",
                g.Sum(l => l.Quantity), g.Sum(l => l.Proceeds), g.Sum(l => l.Cost)))
            .ToList();

        // Fees and shipping come from Orders (both eBay-synced and manual orders emit a Sell
        // movement, but fees/shipping only live on the Order row), scoped to orders that have
        // actually shipped/completed within the period.
        var orders = ctx.Orders.AsNoTracking()
            .Where(o => (o.Status == OrderStatus.Shipped || o.Status == OrderStatus.Completed)
                        && o.ShippedAt != null
                        && (!since.HasValue || o.ShippedAt >= since.Value))
            .ToList()
            .Where(o => siteIds is null || siteIds.Contains(o.SiteId))
            .ToList();
        var totalFees = orders.Sum(o => o.MarketplaceFees);
        var totalShipCost = orders.Sum(o => o.ShippingCost);
        var totalShipCharged = orders.Sum(o => o.ShippingChargedToBuyer);

        // Shrinkage: what stolen, lost and damaged copies cost, in the period they went missing (OccurredAt). A
        // voided write-off never counts; one with no cost counts as $0.
        var shrinkage = ctx.InventoryWriteOffs.AsNoTracking()
            .Where(w => _countShrinkage && w.VoidedAt == null
                        && (w.Reason == WriteOffReason.Stolen || w.Reason == WriteOffReason.Lost || w.Reason == WriteOffReason.Damaged)
                        && (!since.HasValue || w.OccurredAt >= since.Value))
            .Select(w => new { w.SiteId, w.Quantity, w.UnitCost })
            .ToList()
            .Where(w => siteIds is null || siteIds.Contains(w.SiteId))
            .ToList();
        var totalShrinkage = shrinkage.Sum(w => Inventory.ShrinkageMath.Loss(w.Quantity, w.UnitCost));
        var shrinkageUnits = shrinkage.Sum(w => w.Quantity);

        // What CardNexus gave back by itself. Only for orders whose copies went out of stock: the others' value isn't in the
        // proceeds either. A store-only amount, like shrinkage.
        var refunded = (from e in ctx.CardNexusRefundEntries.AsNoTracking()
                        where _countShrinkage && (!since.HasValue || e.CreatedAt >= since.Value)
                        join o in ctx.Orders.AsNoTracking() on e.OrderId equals o.Id
                        select new { e.Goods, e.Shipping, o.SiteId, StockOut = ctx.OrderLines.Any(l => l.OrderId == o.Id && l.StockRecordedAt != null) })
            .ToList()
            .Where(r => siteIds is null || siteIds.Contains(r.SiteId))
            .ToList();
        totalShipCharged -= refunded.Sum(r => r.Shipping);

        return new RealizedSummary(totalSold, totalProceeds, totalCost, byGame,
            totalFees, totalShipCost, totalShipCharged, bySite, totalShrinkage, shrinkageUnits, refunded.Where(r => r.StockOut).Sum(r => r.Goods));
    }

    public IReadOnlyList<MovementView> GetMovements(MovementFilter filter)
    {
        using var ctx = _dbContextFactory.CreateDbContext();
        var movements = ctx.Movements.AsNoTracking().ToList();
        var products = ctx.Products.AsNoTracking().ToDictionary(p => p.Id);

        IEnumerable<InventoryMovement> query = movements;

        if (filter.Type.HasValue)
            query = query.Where(m => m.Type == filter.Type.Value);
        if (filter.Since.HasValue)
            query = query.Where(m => m.Timestamp >= filter.Since.Value);

        // Movements whose product was since deleted are kept (audit ledger semantics) with a
        // placeholder name/blank game, rather than silently dropped.
        var joined = query
            .Select(m => (Movement: m, Product: products.GetValueOrDefault(m.ProductId)));

        if (!string.IsNullOrWhiteSpace(filter.ProductQuery))
        {
            // A name search naturally excludes nameless deleted-product rows.
            var q = filter.ProductQuery.Trim();
            joined = joined.Where(x => x.Product is not null && x.Product.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        return joined
            .OrderByDescending(x => x.Movement.Timestamp)
            .Take(filter.Take)
            .Select(x => new MovementView(x.Movement.Timestamp, x.Movement.Type,
                x.Product?.Name ?? "(deleted product)",
                x.Product?.Game, x.Movement.Quantity, x.Movement.UnitValue, x.Movement.Note))
            .ToList();
    }
}
