using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;

using OmniCard.Web.Services.Inventory;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Sealed-product inventory: products (non-single), their lots, and total valuation; and the
/// sealed catalog (TCGplayer's sealed products) products are linked to for their market price.</summary>
public sealed class InventoryController(
    IInventoryService inventory,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    RequestSiteAccess siteAccess,
    ISealedCatalogService sealedCatalog,
    SealedCatalogLinkService sealedLinks,
    IUpcLookupService upcLookup) : ApiControllerBase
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
        var lotIds = lots.Select(l => l.Id).ToList();
        var listings = ctx.Listings.AsNoTracking()
            .Where(l => lotIds.Contains(l.LotId) && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
            .AsEnumerable()
            .GroupBy(l => l.LotId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Id).First());
        return lots.Select(l =>
        {
            var location = l.LocationId is int lid ? locations.GetValueOrDefault(lid) : null;
            var listing = listings.GetValueOrDefault(l.Id);
            return DtoMapping.ToDto(l) with
            {
                LocationName = location?.Name,
                SiteName = siteNames.GetValueOrDefault(location?.SiteId ?? Site.DefaultSiteId),
                ListingChannel = listing?.Channel.ToString(),
                ListingStatus = listing?.Status.ToString(),
                ListedPrice = listing?.ListedPrice,
                ListedQuantity = listing?.Quantity,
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

        SealedCatalogProduct? source = null;
        if (request.TcgplayerProductId is int linkId && (source = sealedCatalog.Get(linkId)) is null)
            return BadRequest(new { error = "That catalog product no longer exists. Search the catalog again." });
        if (request.SellPrice is < 0)
            return BadRequest(new { error = "The shelf price can't be negative." });
        if (Duplicate(request.TcgplayerProductId, request.Upc, exceptId: null) is { } duplicate)
            return duplicate;
        using (var check = dbFactory.CreateDbContext())
            if (DepartmentService.CheckForProduct(check, request.DepartmentId, currentId: null) is string departmentError)
                return BadRequest(new { error = departmentError });

        var product = new Product
        {
            Game = game,
            Category = category,
            Name = request.Name.Trim(),
            SetName = Blank(request.SetName),
            SetCode = Blank(request.SetCode),
            Upc = Blank(request.Upc),
            LastMarketPrice = request.LastMarketPrice,
            SellPrice = request.SellPrice,
            // A shelf price typed in by hand is kept by reprices unless the user says otherwise.
            SellPriceLocked = request.SellPriceLocked ?? request.SellPrice is not null,
            DepartmentId = request.DepartmentId,
        };
        if (source is not null)
            SealedCatalogLinkService.Apply(product, source, fillBlanks: true);
        var created = inventory.CreateProduct(product);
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

        SealedCatalogProduct? source = null;
        if (request.TcgplayerProductId is int linkId && linkId != existing.TcgplayerProductId
            && (source = sealedCatalog.Get(linkId)) is null)
            return BadRequest(new { error = "That catalog product no longer exists. Search the catalog again." });
        if (request.SellPrice is < 0)
            return BadRequest(new { error = "The shelf price can't be negative." });
        // Only a new link or barcode is checked, so a product saved before this rule can still be edited.
        var newLink = request.TcgplayerProductId != existing.TcgplayerProductId ? request.TcgplayerProductId : null;
        var newUpc = UpcChanged(existing.Upc, request.Upc) ? request.Upc : null;
        if (Duplicate(newLink, newUpc, exceptId: id) is { } duplicate)
            return duplicate;
        if (DepartmentService.CheckForProduct(ctx, request.DepartmentId, existing.DepartmentId) is string departmentError)
            return BadRequest(new { error = departmentError });

        existing.Game = game;
        existing.Category = category;
        existing.Name = request.Name.Trim();
        existing.SetName = Blank(request.SetName);
        existing.SetCode = Blank(request.SetCode);
        existing.Upc = Blank(request.Upc);
        if (request.SellPriceLocked is bool locked)
            existing.SellPriceLocked = locked && request.SellPrice is not null;
        else if (request.SellPrice != existing.SellPrice)
            existing.SellPriceLocked = request.SellPrice is not null;
        existing.SellPrice = request.SellPrice;
        existing.DepartmentId = request.DepartmentId;
        if (request.TcgplayerProductId is null)
        {
            existing.TcgplayerProductId = null;
            existing.LastMarketPrice = request.LastMarketPrice;
        }
        else if (source is not null)
        {
            // Newly linked (or relinked): the catalog's price and picture.
            SealedCatalogLinkService.Apply(existing, source, fillBlanks: true);
        }
        // Still linked to the same product: the catalog keeps owning the market price.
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

    // --- sealed catalog ---

    /// <summary>Sealed catalog products matching every word of <paramref name="q"/> (or a barcode), newest
    /// release first; <paramref name="game"/> narrows to one game.</summary>
    [HttpGet("catalog")]
    [RequirePermission(Permissions.InventoryView)]
    public ActionResult<IReadOnlyList<SealedCatalogProductDto>> SearchCatalog(
        [FromQuery] string? game, [FromQuery] string? q, [FromQuery] int take = 25) =>
        sealedCatalog.Search(LocationsController.ParseGame(game), q ?? "", take).Select(DtoMapping.ToDto).ToList();

    /// <summary>A scanned or typed barcode: the catalog products carrying it; when none does, the product
    /// title from a public barcode database and catalog products whose names match it.</summary>
    [HttpGet("catalog/upc/{code}")]
    [RequirePermission(Permissions.InventoryView)]
    public async Task<ActionResult<UpcLookupDto>> LookupUpc(string code, [FromQuery] string? game, CancellationToken ct)
    {
        var upc = OmniCard.CardMatching.Sealed.SealedCatalogService.NormalizeUpc(code);
        if (upc is null || upc.Length < 6)
            return BadRequest(new { error = "Enter the barcode's digits." });
        var gameFilter = LocationsController.ParseGame(game);
        var exact = sealedCatalog.FindByUpc(upc).Where(p => gameFilter is null || p.Game == gameFilter).ToList();
        if (exact.Count > 0)
            return new UpcLookupDto(upc, exact.Select(DtoMapping.ToDto).ToList(), null, []);

        var found = await upcLookup.LookupAsync(upc, ct);
        var similar = found?.Title is { } title
            ? SimilarByTitle(title, gameFilter)
            : [];
        return new UpcLookupDto(upc, [], found?.Title, similar);
    }

    // The barcode database's title rarely matches TCGplayer's word for word: rank the game's catalog by
    // word overlap instead of requiring every word.
    private IReadOnlyList<SealedCatalogProductDto> SimilarByTitle(string title, OmniCard.Shared.Cards.CardGame? game)
    {
        var words = SealedCatalogLinkService.Words(title);
        if (words.Count == 0) return [];
        var games = game is { } g ? [g] : Enum.GetValues<OmniCard.Shared.Cards.CardGame>().Where(sealedCatalog.Supports);
        return games.SelectMany(sealedCatalog.All)
            .Select(p => (Product: p, Score: SealedCatalogLinkService.Similarity(words, SealedCatalogLinkService.Words(p.Name))))
            .Where(x => x.Score >= 0.4)
            .OrderByDescending(x => x.Score)
            .Take(10)
            .Select(x => DtoMapping.ToDto(x.Product))
            .ToList();
    }

    /// <summary>Links a product to a catalog product (null unlinks): the catalog's price and picture, and its
    /// set details and barcode where the product has none.</summary>
    [HttpPut("products/{id:int}/link")]
    [RequirePermission(Permissions.InventoryEdit)]
    public ActionResult<ProductDto> Link(int id, [FromBody] LinkProductRequest request)
    {
        if (IsHidden(id))
            return NotFound();
        try
        {
            var product = sealedLinks.Link(id, request.TcgplayerProductId);
            return product is null ? NotFound() : DtoMapping.ToDto(product, QuantityOf(id));
        }
        catch (KeyNotFoundException)
        {
            return BadRequest(new { error = "That catalog product no longer exists. Search the catalog again." });
        }
        catch (DuplicateProductException ex)
        {
            return DuplicateConflict(ex);
        }
    }

    /// <summary>A 409 naming the product that already is this item (same catalog product or barcode), else
    /// null. The body carries its id, name and game so the page can open it.</summary>
    private ActionResult? Duplicate(int? tcgplayerProductId, string? upc, int? exceptId)
    {
        if (sealedLinks.FindDuplicate(tcgplayerProductId, upc, exceptId) is not { } existing)
            return null;
        var byBarcode = tcgplayerProductId is not int id || existing.TcgplayerProductId != id;
        return DuplicateConflict(new DuplicateProductException(existing, byBarcode));
    }

    private ConflictObjectResult DuplicateConflict(DuplicateProductException ex) => Conflict(new
    {
        error = ex.Message,
        duplicateProductId = ex.Existing.Id,
        duplicateName = ex.Existing.Name,
        duplicateGame = DtoMapping.GameId(ex.Existing.Game),
    });

    private static bool UpcChanged(string? stored, string? requested)
    {
        static string Key(string? u) => string.IsNullOrWhiteSpace(u) ? "" : OmniCard.CardMatching.Sealed.SealedCatalogService.UpcKey(u);
        return Key(stored) != Key(requested);
    }

    /// <summary>The catalog product each unlinked product (that the user can see) most likely is.</summary>
    [HttpGet("link-suggestions")]
    [RequirePermission(Permissions.InventoryEdit)]
    public ActionResult<IReadOnlyList<SealedLinkSuggestionDto>> LinkSuggestions([FromQuery] string? game)
    {
        var gameFilter = LocationsController.ParseGame(game);
        var visible = inventory.GetProductsWithQuantity(gameFilter, null, siteAccess.Current.ScopeTo(null))
            .Where(x => x.Product.Category != ProductCategory.Single && x.Product.TcgplayerProductId is null)
            .ToDictionary(x => x.Product.Id, x => x.Product);
        if (visible.Count == 0) return Array.Empty<SealedLinkSuggestionDto>();
        return sealedLinks.Suggest(gameFilter, visible.Keys.ToList())
            .Select(s => new SealedLinkSuggestionDto(s.ProductId, visible[s.ProductId].Name, visible[s.ProductId].SetCode,
                DtoMapping.ToDto(s.Candidate), Math.Round(s.Score, 3), s.ByUpc))
            .OrderBy(s => s.ProductName)
            .ToList();
    }

    /// <summary>Links several products at once (the accepted suggestions). Products the user can't see or
    /// that are gone are skipped.</summary>
    [HttpPost("link-bulk")]
    [RequirePermission(Permissions.InventoryEdit)]
    public ActionResult<BulkLinkResult> LinkBulk([FromBody] BulkLinkRequest request)
    {
        var linked = 0;
        foreach (var item in request.Links.DistinctBy(l => l.ProductId))
        {
            if (IsHidden(item.ProductId)) continue;
            try
            {
                if (sealedLinks.Link(item.ProductId, item.TcgplayerProductId) is not null) linked++;
            }
            catch (KeyNotFoundException)
            {
                // The catalog was refreshed in between and the product is gone: skip it.
            }
            catch (DuplicateProductException)
            {
                // Another product already is that item (maybe linked earlier in this batch): skip it.
            }
        }
        return new BulkLinkResult(linked);
    }

    private int QuantityOf(int productId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var readable = siteAccess.Current.ScopeTo(null);
        var lots = ctx.Lots.AsNoTracking().Where(l => l.ProductId == productId);
        return OmniCard.Collection.LotSiteScope.Apply(lots, ctx, readable).Sum(l => (int?)l.Quantity) ?? 0;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ProductCategory? ParseCategory(string? c) =>
        Enum.TryParse<ProductCategory>(c, ignoreCase: true, out var cat) ? cat : null;
}
