using OmniCard.Shared.Pricing;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

public class InventoryService(IDbContextFactory<OmniCardDbContext> dbContextFactory, IBulkPricingSettingsService? bulk = null)
    : IInventoryService
{
    public List<Product> GetProducts(CardGame? game = null, ProductCategory? category = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var query = ctx.Products.AsNoTracking().AsQueryable();
        if (game.HasValue) query = query.Where(p => p.Game == game.Value);
        if (category.HasValue) query = query.Where(p => p.Category == category.Value);
        return query.OrderBy(p => p.Name).ToList();
    }

    public List<(Product Product, int Quantity)> GetProductsWithQuantity(CardGame? game, ProductCategory? category,
        IReadOnlyCollection<int>? siteIds, bool excludeSingles = true)
    {
        var products = GetProducts(game, category);
        if (category is null && excludeSingles)
            products = products.Where(p => p.Category != ProductCategory.Single).ToList();

        var ids = products.Select(p => p.Id).ToList();
        using var ctx = dbContextFactory.CreateDbContext();
        var withLots = ctx.Lots.AsNoTracking()
            .Where(l => ids.Contains(l.ProductId))
            .Select(l => l.ProductId)
            .Distinct()
            .ToHashSet();
        var qtyInScope = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Where(l => ids.Contains(l.ProductId))
            .GroupBy(l => l.ProductId)
            .Select(gr => new { ProductId = gr.Key, Qty = gr.Sum(l => l.Quantity) })
            .ToDictionary(x => x.ProductId, x => x.Qty);

        return products
            .Where(p => !withLots.Contains(p.Id) || qtyInScope.ContainsKey(p.Id))
            .Select(p => (p, qtyInScope.GetValueOrDefault(p.Id)))
            .ToList();
    }

    public Product? FindProductByUpc(string upc)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        return ProductCodes.Find(ctx, upc).FirstOrDefault()?.Product;
    }

    public Product CreateProduct(Product product)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        ctx.Products.Add(product);
        ctx.SaveChanges();
        return product;
    }

    public void UpdateProduct(Product product)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        ctx.Products.Update(product);
        ctx.SaveChanges();
    }

    public void DeleteProduct(int productId)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var product = ctx.Products.Find(productId);
        if (product is null) return;

        var movements = ctx.Movements.Where(m => m.ProductId == productId);
        ctx.Movements.RemoveRange(movements);

        // Lots cascade-delete via the FK, but EF still needs to know about them
        // when the tracked product is removed in the same context.
        ctx.Products.Remove(product);
        ctx.SaveChanges();
    }

    public List<InventoryLot> GetLots(int productId, IReadOnlyCollection<int>? siteIds = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        return LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Where(l => l.ProductId == productId)
            .OrderBy(l => l.AcquisitionDate)
            .ToList();
    }

    public InventoryLot AddLot(int productId, int quantity, decimal? unitCost, int? locationId, string? source,
        DateTime? acquisitionDate = null, string? note = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var lot = new InventoryLot
        {
            ProductId = productId,
            Quantity = quantity,
            UnitCost = unitCost,
            LocationId = locationId,
            Source = source,
            AcquisitionDate = acquisitionDate ?? DateTime.UtcNow,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();

        // The Acquire movement timestamp always reflects "now" (when the entry was recorded),
        // independent of the lot's (possibly backdated) AcquisitionDate.
        ctx.Movements.Add(new InventoryMovement
        {
            ProductId = productId,
            LotId = lot.Id,
            Type = MovementType.Acquire,
            Quantity = quantity,
            UnitValue = unitCost,
        });
        ctx.SaveChanges();

        return lot;
    }

    public void UpdateLot(InventoryLot lot)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        ctx.Lots.Update(lot);
        ctx.SaveChanges();
    }

    public void DeleteLot(int lotId)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var lot = ctx.Lots.Find(lotId);
        if (lot is null) return;

        // Explicit cleanup, defense-in-depth: see CardService.DeleteCollectionCard for rationale
        // (a dev db renamed in place from an older schema may not enforce the cascade-delete FK).
        ctx.EbayListings.RemoveRange(ctx.EbayListings.Where(l => l.LotId == lotId));
        ctx.FlagResolutions.RemoveRange(ctx.FlagResolutions.Where(f => f.LotId == lotId));
        ctx.Lots.Remove(lot);
        ctx.SaveChanges();
    }

    public void OpenUnits(int lotId, int quantity, string? note)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var lot = ctx.Lots.Find(lotId);
        if (lot is null) return;
        if (quantity <= 0 || quantity > lot.Quantity)
            throw new InvalidOperationException($"Cannot open {quantity} units; only {lot.Quantity} available.");

        var productId = lot.ProductId;
        lot.Quantity -= quantity;

        if (lot.Quantity <= 0)
        {
            // Explicit cleanup, defense-in-depth: see CardService.DeleteCollectionCard for rationale.
            ctx.EbayListings.RemoveRange(ctx.EbayListings.Where(l => l.LotId == lotId));
            ctx.FlagResolutions.RemoveRange(ctx.FlagResolutions.Where(f => f.LotId == lotId));
            ctx.Lots.Remove(lot);
        }

        ctx.Movements.Add(new InventoryMovement
        {
            ProductId = productId,
            LotId = lotId,
            Type = MovementType.Open,
            Quantity = quantity,
            Note = note,
        });

        ctx.SaveChanges();
    }

    public IReadOnlyList<InventoryMovement> GetMovements(int productId)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        return ctx.Movements.AsNoTracking()
            .Where(m => m.ProductId == productId)
            .OrderBy(m => m.Timestamp)
            .ToList();
    }

    public InventoryValuation GetValuation(CardGame? game = null, ProductCategory? category = null,
        IReadOnlyCollection<int>? siteIds = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var query = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Include(l => l.Product).Where(l => !l.IsTraded).AsQueryable();
        if (game.HasValue) query = query.Where(l => l.Product.Game == game.Value);
        if (category.HasValue) query = query.Where(l => l.Product.Category == category.Value);

        var lots = query.ToList();
        // Copies on their way between two sites in view are in no lot, but still owned.
        var inTransit = InTransitStock.AsLots(ctx, siteIds)
            .Where(l => (game is null || l.Product.Game == game) && (category is null || l.Product.Category == category)).ToList();
        lots.AddRange(inTransit);
        var totalUnits = lots.Sum(l => l.Quantity);
        var totalCost = lots.Sum(l => l.Quantity * (l.UnitCost ?? 0m));
        // Singles use the manually/live-set Product.MarketPrice (bulk singles at the bulk rate); sealed
        // products (Task 1, Phase 3) use the persisted eBay-derived Product.LastMarketPrice.
        var bulkRules = bulk?.Rules ?? BulkRules.None;
        var totalMarket = lots.Sum(l => l.Quantity * (l.Product.Category == ProductCategory.Single
            ? bulkRules.UnitValue(l.Product.RequiredGame(), l.Product.Foil, l.Product.FoilType, l.Product.MarketPrice, l.GradingCompany is not null)
            : (l.Product.LastMarketPrice ?? 0m)));

        return new InventoryValuation(totalUnits, totalCost, totalMarket, inTransit.Sum(l => l.Quantity));
    }
}
