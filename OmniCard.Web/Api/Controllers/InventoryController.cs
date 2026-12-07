using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Sealed-product inventory: products (non-single), their lots, and total valuation.</summary>
public sealed class InventoryController(
    IInventoryService inventory,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    /// <summary>Products, optionally filtered by game/category. Singles are excluded by default
    /// (they live in the Collection); pass <c>category=Single</c> to include them. Quantities count lots in
    /// sites the user can read (<paramref name="siteId"/> narrows to one); a product whose lots are all in
    /// other sites is left out.</summary>
    [HttpGet("products")]
    [RequirePermission(Permissions.InventoryView)]
    public ActionResult<IReadOnlyList<ProductDto>> Products(
        [FromQuery] string? game, [FromQuery] string? category, [FromQuery] int? siteId = null) =>
        inventory.GetProductsWithQuantity(LocationsController.ParseGame(game), ParseCategory(category),
                siteAccess.Current.ScopeTo(siteId))
            .Select(x => DtoMapping.ToDto(x.Product, x.Quantity))
            .ToList();

    /// <summary>A product's lots in readable sites (<paramref name="siteId"/> narrows to one), each with its
    /// location and site name.</summary>
    [HttpGet("products/{id:int}/lots")]
    [RequirePermission(Permissions.InventoryView)]
    public ActionResult<IReadOnlyList<InventoryLotDto>> Lots(int id, [FromQuery] int? siteId = null)
    {
        var lots = inventory.GetLots(id, siteAccess.Current.ScopeTo(siteId));
        using var ctx = dbFactory.CreateDbContext();
        var locationIds = lots.Where(l => l.LocationId != null).Select(l => l.LocationId!.Value).Distinct().ToList();
        var locations = ctx.StorageContainers.AsNoTracking()
            .Where(c => locationIds.Contains(c.Id))
            .ToDictionary(c => c.Id, c => new { c.Name, c.SiteId });
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        return lots.Select(l =>
        {
            var location = l.LocationId is int lid ? locations.GetValueOrDefault(lid) : null;
            return DtoMapping.ToDto(l) with
            {
                LocationName = location?.Name,
                SiteName = siteNames.GetValueOrDefault(location?.SiteId ?? Site.DefaultSiteId),
            };
        }).ToList();
    }

    /// <summary>Units, cost and market value of the lots in readable sites (<paramref name="siteId"/> narrows
    /// to one).</summary>
    [HttpGet("valuation")]
    [RequirePermission(Permissions.InventoryView)]
    public ActionResult<InventoryValuationDto> Valuation(
        [FromQuery] string? game, [FromQuery] string? category, [FromQuery] int? siteId = null) =>
        DtoMapping.ToDto(inventory.GetValuation(LocationsController.ParseGame(game), ParseCategory(category),
            siteAccess.Current.ScopeTo(siteId)));

    /// <summary>The sites holding a product's lots (a lot with no location is in the default site).</summary>
    private IReadOnlyList<int> SitesOfProduct(int productId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var lotIds = ctx.Lots.AsNoTracking().Where(l => l.ProductId == productId).Select(l => l.Id).ToList();
        return siteAccess.SitesOfLots(lotIds);
    }

    /// <summary>A product the user can't see: it has lots, and every one is in a site they can't read. A
    /// product with no lots is shared by every site.</summary>
    private bool IsHidden(int productId)
    {
        if (siteAccess.Current.IsUnrestricted) return false;
        var sites = SitesOfProduct(productId);
        return sites.Count > 0 && !sites.Any(siteAccess.Current.CanRead);
    }

    // --- writes ---

    [HttpPost("products")]
    [RequirePermission(Permissions.InventoryCreate)]
    public ActionResult<ProductDto> CreateProduct([FromBody] ProductUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { error = "Name is required" });
        if (LocationsController.ParseGame(request.Game) is not { } game)
            return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        var category = ParseCategory(request.Category) ?? ProductCategory.Box;
        if (category == ProductCategory.Single)
            return BadRequest(new { error = "Singles are managed in the Collection, not Inventory" });

        var created = inventory.CreateProduct(new Product
        {
            Game = game,
            Category = category,
            Name = request.Name.Trim(),
            SetName = request.SetName,
            SetCode = request.SetCode,
            Upc = request.Upc,
            LastMarketPrice = request.LastMarketPrice,
        });
        return CreatedAtAction(nameof(Lots), new { id = created.Id }, DtoMapping.ToDto(created, 0));
    }

    [HttpPut("products/{id:int}")]
    [RequirePermission(Permissions.InventoryEdit)]
    public IActionResult UpdateProduct(int id, [FromBody] ProductUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { error = "Name is required" });
        if (LocationsController.ParseGame(request.Game) is not { } game)
            return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        var category = ParseCategory(request.Category) ?? ProductCategory.Box;

        if (IsHidden(id))
            return NotFound();

        // Load-then-patch so the SQL Server RowVersion concurrency token is honored.
        using var ctx = dbFactory.CreateDbContext();
        var existing = ctx.Products.FirstOrDefault(p => p.Id == id);
        if (existing is null)
            return NotFound();
        if (existing.Category == ProductCategory.Single)
            return BadRequest(new { error = "Singles are managed in the Collection, not Inventory" });

        existing.Game = game;
        existing.Category = category;
        existing.Name = request.Name.Trim();
        existing.SetName = request.SetName;
        existing.SetCode = request.SetCode;
        existing.Upc = request.Upc;
        existing.LastMarketPrice = request.LastMarketPrice;
        ctx.SaveChanges();
        return NoContent();
    }

    /// <summary>Deletes the product and every lot of it, so the user needs write access to every site
    /// holding one.</summary>
    [HttpDelete("products/{id:int}")]
    [RequirePermission(Permissions.InventoryDelete)]
    public IActionResult DeleteProduct(int id)
    {
        if (!siteAccess.Current.IsUnrestricted
            && RequireSiteAccessAttribute.Check(siteAccess.Current, SitesOfProduct(id), SiteAccessLevel.Write) is { } denied)
            return IsHidden(id) ? NotFound() : denied;
        inventory.DeleteProduct(id);
        return NoContent();
    }

    [HttpPost("products/{id:int}/lots")]
    [RequirePermission(Permissions.InventoryCreate)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "LocationId")]
    public ActionResult<InventoryLotDto> AddLot(int id, [FromBody] LotUpsertRequest request)
    {
        if (request.Quantity <= 0)
            return BadRequest(new { error = "Quantity must be at least 1" });
        if (IsHidden(id))
            return NotFound();

        using (var ctx = dbFactory.CreateDbContext())
        {
            if (!ctx.Products.Any(p => p.Id == id))
                return NotFound();
        }

        var lot = inventory.AddLot(id, request.Quantity, request.UnitCost, request.LocationId, request.Source);
        return DtoMapping.ToDto(lot);
    }

    [HttpPut("lots/{id:int}")]
    [RequirePermission(Permissions.InventoryEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "id", Location = "LocationId")]
    public IActionResult UpdateLot(int id, [FromBody] LotUpsertRequest request)
    {
        if (request.Quantity <= 0)
            return BadRequest(new { error = "Quantity must be at least 1" });

        using var ctx = dbFactory.CreateDbContext();
        var lot = ctx.Lots.FirstOrDefault(l => l.Id == id);
        if (lot is null)
            return NotFound();

        lot.Quantity = request.Quantity;
        lot.UnitCost = request.UnitCost;
        lot.LocationId = request.LocationId;
        lot.Source = request.Source;
        ctx.SaveChanges();
        return NoContent();
    }

    [HttpDelete("lots/{id:int}")]
    [RequirePermission(Permissions.InventoryDelete)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "id")]
    public IActionResult DeleteLot(int id)
    {
        inventory.DeleteLot(id);
        return NoContent();
    }

    private static ProductCategory? ParseCategory(string? c) =>
        Enum.TryParse<ProductCategory>(c, ignoreCase: true, out var cat) ? cat : null;
}
