using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;

using OmniCard.Web.Services.Inventory;
using OmniCard.Shared.Slabs;

namespace OmniCard.Web.Api.Controllers;

/// <summary>The store's inventory: products (TCG sealed product and general retail — never singles), their lots,
/// and total valuation; receiving by barcode; and the sealed catalog (TCGplayer's sealed products) TCG products are
/// linked to for their market price.</summary>
public sealed class InventoryController(
    IInventoryService inventory,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    RequestSiteAccess siteAccess,
    ISealedCatalogService sealedCatalog,
    SealedCatalogLinkService sealedLinks,
    IUpcLookupService upcLookup,
    OmniCard.Web.Services.Purchasing.PurchasingService? purchasing = null,
    OmniCard.Web.Services.Sales.PreOrderService? preOrders = null,
    OmniCard.Web.Data.AppEdition? edition = null) : ApiControllerBase
{
    /// <summary>The <c>game</c> filter value for products with no game (general retail).</summary>
    public const string NoGame = "none";

    /// <summary>Products, optionally filtered by <paramref name="game"/> (a game id, or <c>none</c> for products with
    /// no game), packaging <paramref name="category"/>, <paramref name="retailCategory"/>, text <paramref name="q"/>
    /// (every word in the name, set, brand, SKU or a barcode) and <paramref name="lowStock"/> (at or below a reorder
    /// level in the sites in view). Singles are excluded by default (they live in the Collection); pass
    /// <c>category=Single</c> to include them. Quantities count lots in sites the user can read
    /// (<paramref name="siteId"/> narrows to one); a product whose lots are all in other sites is left out.</summary>
    [HttpGet("products")]
    [RequirePermission(Permissions.InventoryView)]
    public ActionResult<IReadOnlyList<ProductDto>> Products(
        [FromQuery] string? game, [FromQuery] string? category, [FromQuery] int? siteId = null,
        [FromQuery] string? retailCategory = null, [FromQuery] string? q = null, [FromQuery] bool lowStock = false)
    {
        var scope = siteAccess.Current.ScopeTo(siteId);
        var noGame = string.Equals(game?.Trim(), NoGame, StringComparison.OrdinalIgnoreCase);
        IEnumerable<(Product Product, int Quantity)> rows = inventory.GetProductsWithQuantity(
            noGame ? null : LocationsController.ParseGame(game), ParseCategory(category), scope);
        if (noGame)
            rows = rows.Where(x => x.Product.Game is null);
        if (!string.IsNullOrWhiteSpace(retailCategory))
        {
            if (ParseRetail(retailCategory) is not { } retail)
                return BadRequest(new { error = $"Unknown category '{retailCategory}'" });
            rows = rows.Where(x => x.Product.Category != ProductCategory.Single && x.Product.RetailCategory == retail);
        }
        if (lowStock)
        {
            // Reorder levels are part of purchasing, which OmniCard Personal doesn't have.
            if (edition?.IsPersonal == true) return NotFound(new { error = "Not available in this edition." });
            var low = (purchasing ?? new OmniCard.Web.Services.Purchasing.PurchasingService(dbFactory))
                .LowStock(scope).Select(r => r.ProductId).ToHashSet();
            rows = rows.Where(x => low.Contains(x.Product.Id));
        }

        var list = rows.ToList();
        Dictionary<int, List<string>> alternates;
        using (var ctx = dbFactory.CreateDbContext())
            alternates = ProductCodes.AlternatesOf(ctx, list.Select(x => x.Product.Id).ToList());
        if (!string.IsNullOrWhiteSpace(q))
            list = list.Where(x => MatchesText(x.Product, alternates.GetValueOrDefault(x.Product.Id), q)).ToList();
        return list.Select(x => DtoMapping.ToDto(x.Product, x.Quantity, alternates.GetValueOrDefault(x.Product.Id))).ToList();
    }

    /// <summary>Whether every word of <paramref name="q"/> is in the product's name, set, brand or SKU, or is one of
    /// its barcodes (leading zeros ignored).</summary>
    internal static bool MatchesText(Product product, IReadOnlyList<string>? alternates, string q)
    {
        foreach (var term in q.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            bool Has(string? field) => field?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
            var key = ProductCodes.KeyOf(term);
            bool IsCode(string? code) => !string.IsNullOrWhiteSpace(code) && key.Length > 0 && ProductCodes.KeyOf(code) == key;
            if (Has(product.Name) || Has(product.SetName) || Has(product.SetCode) || Has(product.Brand) || Has(product.Sku)
                || Has(product.Upc) || IsCode(product.Upc) || (alternates ?? []).Any(a => Has(a) || IsCode(a)))
                continue;
            return false;
        }
        return true;
    }

    /// <summary>
    /// What a code scanned or typed at Inventory ▸ Receive names (main barcode, other barcode or SKU, leading zeros
    /// ignored): the product, with its quantity in the sites in view, so the page opens Add lot; or none, so it opens
    /// New product with the barcode filled in. Only the store's own products are searched (fast: no catalog or
    /// barcode-database call; the New product dialog asks <c>catalog/upc/{code}</c> for details itself).
    /// </summary>
    [HttpGet("lookup")]
    [RequirePermission(Permissions.InventoryView)]
    public ActionResult<InventoryCodeLookupDto> LookupCode([FromQuery] string? code, [FromQuery] int? siteId = null)
    {
        var text = (code ?? "").Trim();
        if (text.Length == 0 || text.Length > ProductBarcode.MaxCodeLength)
            return BadRequest(new { error = "Scan or type a barcode or SKU." });
        var isBarcode = Barcodes.IsNumeric(text);
        var cleaned = isBarcode ? Barcodes.Digits(text)! : text;
        using var ctx = dbFactory.CreateDbContext();
        var matches = ProductCodes.Find(ctx, cleaned).Where(m => !IsHidden(m.Product.Id)).ToList();
        if (matches.Count == 0)
            return new InventoryCodeLookupDto(cleaned, isBarcode, null, null, []);

        var ids = matches.Select(m => m.Product.Id).ToList();
        var scope = siteAccess.Current.ScopeTo(siteId);
        var quantities = OmniCard.Collection.LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, scope)
            .Where(l => ids.Contains(l.ProductId))
            .GroupBy(l => l.ProductId)
            .Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.Key, x => x.Quantity);
        var alternates = ProductCodes.AlternatesOf(ctx, ids);
        ProductDto Dto(Product p) => DtoMapping.ToDto(p, quantities.GetValueOrDefault(p.Id), alternates.GetValueOrDefault(p.Id));
        return new InventoryCodeLookupDto(cleaned, isBarcode, Dto(matches[0].Product), matches[0].Kind.ToString(),
            matches.Skip(1).Select(m => Dto(m.Product)).ToList());
    }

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
        var cardNexus = ctx.CardNexusListings.AsNoTracking().Where(l => lotIds.Contains(l.LotId)).ToDictionary(l => l.LotId, OmniCard.Shared.CardNexus.CardNexusListingStatus.Of);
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
                CardNexusStatus = cardNexus.GetValueOrDefault(l.Id),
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
        SealedCatalogProduct? source = null;
        if (request.TcgplayerProductId is int linkId && (source = sealedCatalog.Get(linkId)) is null)
            return BadRequest(new { error = "That catalog product no longer exists. Search the catalog again." });
        if (ReadFields(request, source) is not { } fields)
            return BadRequest(new { error = _fieldError });
        if (fields.Category == ProductCategory.Single)
            return BadRequest(new { error = "Singles are managed in the Collection, not Inventory" });
        if (request.SellPrice is < 0)
            return BadRequest(new { error = "The shelf price can't be negative." });
        if (Duplicate(request.TcgplayerProductId, [fields.Upc, .. fields.Alternates], fields.Sku, exceptId: null) is { } duplicate)
            return duplicate;
        using (var check = dbFactory.CreateDbContext())
            if (DepartmentService.CheckForProduct(check, request.DepartmentId, currentId: null) is string departmentError)
                return BadRequest(new { error = departmentError });

        var product = new Product
        {
            Game = fields.Game,
            Category = fields.Category,
            RetailCategory = fields.Retail,
            Name = request.Name.Trim(),
            SetName = Blank(request.SetName),
            SetCode = Blank(request.SetCode),
            Upc = fields.Upc,
            Sku = fields.Sku,
            Brand = fields.Brand,
            IsTaxable = request.IsTaxable ?? true,
            LastMarketPrice = request.LastMarketPrice,
            SellPrice = request.SellPrice,
            // A shelf price typed in by hand is kept by reprices unless the user says otherwise.
            SellPriceLocked = request.SellPriceLocked ?? request.SellPrice is not null,
            DepartmentId = request.DepartmentId,
        };
        if (source is not null)
            SealedCatalogLinkService.Apply(product, source, fillBlanks: true);
        var created = inventory.CreateProduct(product);
        if (fields.Alternates.Count > 0)
        {
            using var ctx = dbFactory.CreateDbContext();
            ProductCodes.ReplaceAlternates(ctx, created.Id, fields.Alternates);
            ctx.SaveChanges();
        }
        return CreatedAtAction(nameof(Lots), new { id = created.Id }, DtoMapping.ToDto(created, 0, fields.Alternates));
    }

    /// <summary>The fields of a product save once read and checked: game (none allowed outside TCG sealed product;
    /// a catalog link brings its game), packaging type, retail category and cleaned codes.</summary>
    private sealed record ProductFields(CardGame? Game, ProductCategory Category, RetailCategory Retail, string? Upc,
        IReadOnlyList<string> Alternates, string? Sku, string? Brand);

    private string _fieldError = "";

    private ProductFields? ReadFields(ProductUpsertRequest request, SealedCatalogProduct? source,
        IReadOnlyList<string>? currentAlternates = null)
    {
        RetailCategory retail = RetailCategory.SealedTcg;
        if (!string.IsNullOrWhiteSpace(request.RetailCategory))
        {
            if (ParseRetail(request.RetailCategory) is not { } parsed)
                return Fail($"Unknown category '{request.RetailCategory}'");
            retail = parsed;
        }
        CardGame? game = null;
        if (!string.IsNullOrWhiteSpace(request.Game))
        {
            if (LocationsController.ParseGame(request.Game) is not { } parsedGame)
                return Fail($"Unknown game '{request.Game}'");
            game = parsedGame;
        }
        // The sealed catalog is per game: a linked product is that game's.
        game ??= source?.Game;
        if (game is null && RetailCategories.NeedsGame(retail))
            return Fail("Pick the game of a TCG sealed product, or choose another category (Supplies, Board games…) for a product of no game.");
        // The packaging type (box, pack, deck…) is TCG sealed product's: any other product is Other.
        var category = retail == RetailCategory.SealedTcg
            ? ParseCategory(request.Category) ?? ProductCategory.Box
            : ProductCategory.Other;

        var upc = Barcodes.Clean(request.Upc);
        if (upc is { Length: > ProductBarcode.MaxCodeLength })
            return Fail($"A barcode is at most {ProductBarcode.MaxCodeLength} characters.");
        var alternates = ProductCodes.CleanAlternates(request.AlternateBarcodes ?? currentAlternates, upc);
        if (alternates.Any(a => a.Length > ProductBarcode.MaxCodeLength))
            return Fail($"A barcode is at most {ProductBarcode.MaxCodeLength} characters.");
        var sku = Blank(request.Sku);
        if (sku is { Length: > Product.MaxSkuLength })
            return Fail($"A SKU is at most {Product.MaxSkuLength} characters.");
        var brand = Blank(request.Brand);
        if (brand is { Length: > Product.MaxBrandLength })
            return Fail($"A brand is at most {Product.MaxBrandLength} characters.");
        return new ProductFields(game, category, retail, upc, alternates, sku, brand);

        ProductFields? Fail(string error)
        {
            _fieldError = error;
            return null;
        }
    }

    [HttpPut("products/{id:int}")]
    [RequirePermission(Permissions.InventoryEdit)]
    public IActionResult UpdateProduct(int id, [FromBody] ProductUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { error = "Name is required" });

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
        var currentAlternates = ProductCodes.AlternatesOf(ctx, [id]).GetValueOrDefault(id) ?? [];
        if (ReadFields(request, source, currentAlternates) is not { } fields)
            return BadRequest(new { error = _fieldError });
        if (request.SellPrice is < 0)
            return BadRequest(new { error = "The shelf price can't be negative." });
        // Only a new link or code is checked, so a product saved before this rule can still be edited.
        var newLink = request.TcgplayerProductId != existing.TcgplayerProductId ? request.TcgplayerProductId : null;
        var newUpc = UpcChanged(existing.Upc, fields.Upc) ? fields.Upc : null;
        var currentKeys = currentAlternates.Select(ProductCodes.KeyOf).ToHashSet();
        var newAlternates = fields.Alternates.Where(a => !currentKeys.Contains(ProductCodes.KeyOf(a)));
        var newSku = !string.Equals(existing.Sku, fields.Sku, StringComparison.OrdinalIgnoreCase) ? fields.Sku : null;
        if (Duplicate(newLink, [newUpc, .. newAlternates], newSku, exceptId: id) is { } duplicate)
            return duplicate;
        if (DepartmentService.CheckForProduct(ctx, request.DepartmentId, existing.DepartmentId) is string departmentError)
            return BadRequest(new { error = departmentError });

        existing.Game = fields.Game;
        existing.Category = fields.Category;
        existing.RetailCategory = fields.Retail;
        existing.Name = request.Name.Trim();
        existing.SetName = Blank(request.SetName);
        existing.SetCode = Blank(request.SetCode);
        existing.Upc = fields.Upc;
        existing.Sku = fields.Sku;
        existing.Brand = fields.Brand;
        if (request.IsTaxable is bool taxable)
            existing.IsTaxable = taxable;
        ProductCodes.ReplaceAlternates(ctx, id, fields.Alternates);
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
        using (var ctx = dbFactory.CreateDbContext())
            if (OmniCard.Collection.Inventory.InTransitStock.HasProduct(ctx, id))
                return Conflict(new { error = "Copies of this product are on their way to another site. Receive or cancel the transfer first." });
        inventory.DeleteProduct(id);
        return NoContent();
    }

    [HttpPost("products/{id:int}/lots")]
    [RequirePermission(Permissions.InventoryCreate)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "LocationId")]
    public ActionResult<InventoryLotDto> AddLot(int id, [FromBody] LotUpsertRequest request)
    {
        if (CheckLot(request) is { } invalid)
            return invalid;
        if (IsHidden(id))
            return NotFound();

        int siteId;
        using (var ctx = dbFactory.CreateDbContext())
        {
            if (!ctx.Products.Any(p => p.Id == id))
                return NotFound();
            siteId = InventoryActions.SiteOf(ctx, request.LocationId);
        }

        var lot = inventory.AddLot(id, request.Quantity, request.UnitCost, request.LocationId, Blank(request.Source),
            ParseDate(request.AcquisitionDate), request.Note);
        // New stock: copies customers pre-ordered are set aside for them first (as when a purchase order is received).
        var allocated = preOrders?.AllocateReceived(id, siteId, lot.Id) ?? [];
        return DtoMapping.ToDto(lot) with { PreOrders = allocated };
    }

    /// <summary>A 400 for a lot that can't be saved: no copies, a negative cost or an unreadable or future date.</summary>
    private BadRequestObjectResult? CheckLot(LotUpsertRequest request)
    {
        if (request.Quantity <= 0)
            return BadRequest(new { error = "Quantity must be at least 1" });
        if (request.UnitCost is < 0)
            return BadRequest(new { error = "The unit cost can't be negative (enter 0 for a free copy)." });
        if (!string.IsNullOrWhiteSpace(request.AcquisitionDate))
        {
            if (ParseDate(request.AcquisitionDate) is not { } date)
                return BadRequest(new { error = "Enter the received date as a date." });
            if (date > DateTime.UtcNow.AddDays(1))
                return BadRequest(new { error = "The received date can't be in the future." });
        }
        if (request.Note is { Length: > 2000 })
            return BadRequest(new { error = "The note is at most 2000 characters." });
        return null;
    }

    /// <summary>A received date sent as <c>yyyy-MM-dd</c> (noon UTC, so it shows as that day in every time zone) or
    /// a full ISO date-time (as UTC). Null when blank or unreadable.</summary>
    internal static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var day))
            return day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
        return DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
            out var at) ? at : null;
    }

    [HttpPut("lots/{id:int}")]
    [RequirePermission(Permissions.InventoryEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "id", Location = "LocationId")]
    public IActionResult UpdateLot(int id, [FromBody] LotUpsertRequest request)
    {
        if (CheckLot(request) is { } invalid)
            return invalid;

        using var ctx = dbFactory.CreateDbContext();
        var lot = ctx.Lots.FirstOrDefault(l => l.Id == id);
        if (lot is null)
            return NotFound();

        if (lot.GradingCompany is not null && request.Quantity > 1)
            return Conflict(new { error = SlabRules.OneCopyMessage });

        lot.Quantity = request.Quantity;
        lot.UnitCost = request.UnitCost;
        lot.LocationId = request.LocationId;
        lot.Source = request.Source;
        if (ParseDate(request.AcquisitionDate) is { } received)
            lot.AcquisitionDate = received;
        if (request.Note is not null)
            lot.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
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
    /// title (with brand and picture) from a public barcode database and catalog products whose names match it.
    /// The barcode database knows supplies, board games and snacks too, so it's how a general retail product's
    /// details are filled in.</summary>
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
        return new UpcLookupDto(upc, [], found?.Title, similar) { Brand = found?.Brand, ImageUrl = found?.ImageUrl };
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
    private ActionResult? Duplicate(int? tcgplayerProductId, IReadOnlyList<string?> barcodes, string? sku, int? exceptId)
    {
        if (tcgplayerProductId is not null
            && sealedLinks.FindDuplicate(tcgplayerProductId, null, exceptId) is { } linked)
            return DuplicateConflict(new DuplicateProductException(linked, byBarcode: false));
        using var ctx = dbFactory.CreateDbContext();
        if (ProductCodes.FindClash(ctx, barcodes, sku, exceptId) is not { } clash)
            return null;
        var message = clash.Kind == ProductCodeKind.Sku
            ? $"\"{clash.Existing.Name}\" already has the SKU {clash.Code}. Each product needs its own SKU."
            : $"\"{clash.Existing.Name}\" already has the barcode {clash.Code}. Add a lot to it instead of making a second product.";
        return Conflict(new
        {
            error = message,
            duplicateProductId = clash.Existing.Id,
            duplicateName = clash.Existing.Name,
            duplicateGame = DtoMapping.GameId(clash.Existing.Game),
            duplicateField = clash.Kind == ProductCodeKind.Sku ? "sku" : "barcode",
        });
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
        Enum.TryParse<ProductCategory>(c, ignoreCase: true, out var cat) && Enum.IsDefined(cat) ? cat : null;

    private static RetailCategory? ParseRetail(string? c) =>
        !string.IsNullOrWhiteSpace(c) && !c.Trim().All(char.IsAsciiDigit)
        && Enum.TryParse<RetailCategory>(c, ignoreCase: true, out var cat) && Enum.IsDefined(cat) ? cat : null;
}
