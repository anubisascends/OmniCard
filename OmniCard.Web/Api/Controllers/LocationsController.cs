using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Locations;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Storage-location overview tiles + create/rename/delete (the web equivalent of the
/// desktop Manage Storage Locations dialog). Writes go to the SQL Server unified store.
///
/// <para>Every location belongs to a <see cref="Site"/> (a major physical location such as a home).
/// Listing only returns locations in sites the user can read; changing a location needs write access
/// to its site (enforced by <see cref="RequireSiteAccessAttribute"/> on top of the section permission).</para></summary>
public sealed class LocationsController(
    ICollectionQueryService queryService,
    IStorageContainerService containers,
    IDeckTypeService deckTypes,
    IDeckLegalityService deckLegality,
    IPriceSheetService priceSheets,
    IPriceSheetPdfExporter priceSheetPdf,
    SiteService sites,
    RequestSiteAccess siteAccess,
    SavedViewService savedViews,
    DeckBoxSyncService deckSync,
    DeckReturnService deckReturns,
    IDeckReturnPdfExporter deckReturnPdf,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IEnumerable<ICardGameService> gameServices,
    LocationBulkService bulk,
    PermissionService permissions,
    StorageLaneService laneService,
    TagRuleService tagRules,
    LocationMergeService merges,
    LocationTypeService locationTypes) : ApiControllerBase
{
    private readonly IReadOnlyDictionary<CardGame, ICardGameService> _gameServices = gameServices.ToDictionary(s => s.Game);

    /// <summary>Printable price-sheet PDF for a location's cards.</summary>
    [HttpGet("{id:int}/pricesheet.pdf")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public IActionResult PriceSheet(int id)
    {
        var container = containers.GetAll().FirstOrDefault(c => c.Id == id);
        if (container is null) return NotFound();
        var report = priceSheets.BuildReport(id, container.Name);
        var bytes = TempFile.Produce(".pdf", p => priceSheetPdf.Export(report, p));
        return File(bytes, "application/pdf", $"pricesheet-{container.Name}.pdf");
    }

    /// <summary>Locations in the sites the user can read (optionally one game and/or one site) with
    /// card counts and valuations. <paramref name="siteId"/> omitted = all readable sites.</summary>
    [HttpGet]
    [RequirePermission(Permissions.LocationsView)]
    public async Task<ActionResult<IReadOnlyList<LocationSummaryDto>>> Get(
        [FromQuery] string? game, [FromQuery] int? siteId = null)
    {
        var gameFilter = ParseGame(game);
        var summaries = await queryService.GetLocationOverviewsAsync(gameFilter);
        return ToSiteScopedDtos(summaries, siteAccess.Current, sites.GetAll(), siteId);
    }

    /// <summary>One location's overview tile. Its cards come from
    /// <c>GET /api/collection?containerId={id}</c>, its store products from <c>GET {id}/products</c>. 404 when its site isn't readable.</summary>
    [HttpGet("{id:int}")]
    [RequirePermission(Permissions.LocationsView)]
    public async Task<ActionResult<LocationSummaryDto>> GetOne(int id)
    {
        var summaries = await queryService.GetLocationOverviewsAsync();
        var match = ToSiteScopedDtos(summaries.Where(s => s.Container.Id == id), siteAccess.Current, sites.GetAll(), null);
        return match.Count == 0 ? NotFound() : match[0];
    }

    /// <summary>The store products (sealed and general retail) in a location, by department and name.</summary>
    [HttpGet("{id:int}/products")]
    [RequirePermission(Permissions.InventoryView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public ActionResult<IReadOnlyList<LocationProductDto>> Products(int id)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ProductsIn(ctx, id);
    }

    /// <summary>One row per product and lane for <see cref="Products"/>.</summary>
    internal static List<LocationProductDto> ProductsIn(OmniCardDbContext ctx, int locationId) =>
        ctx.Lots.AsNoTracking().Include(l => l.Product)
            .Where(l => l.LocationId == locationId && l.Quantity > 0 && l.Product.Category != ProductCategory.Single)
            .AsEnumerable()
            .GroupBy(l => (l.ProductId, Lane: StorageLane.NameKey(l.Section)))
            .Select(g =>
            {
                var product = g.First().Product;
                var lane = g.First().Section;
                return (Department: LocationDepartments.Of(product), Row: new LocationProductDto(
                    product.Id, product.Name, LocationDepartments.Of(product).ToString(),
                    product.Game is { } game ? DtoMapping.GameId(game) : null, product.SetName, product.Brand,
                    string.IsNullOrWhiteSpace(lane) ? null : lane, g.Sum(l => l.Quantity),
                    g.Any(l => l.UnitCost != null) ? g.Sum(l => (l.UnitCost ?? 0m) * l.Quantity) : null,
                    product.LastMarketPrice, product.SellPrice));
            })
            .OrderBy(x => x.Department)
            .ThenBy(x => x.Row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Row.Lane, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Row)
            .ToList();

    /// <summary>Runs a collection search (<paramref name="q"/>, the same syntax as the Collection page) and
    /// returns how many matching cards each location holds — only locations with at least one match.
    /// Scoped like the collection search: the optional game, sites the user can read, and
    /// <paramref name="siteId"/> when given. Cards with no location aren't counted.</summary>
    [HttpGet("search-matches")]
    [RequirePermission(Permissions.LocationsView)]
    public ActionResult<IReadOnlyList<LocationSearchMatchDto>> SearchMatches(
        [FromQuery] string? game, [FromQuery] string? q, [FromQuery] int? siteId = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        return CountSearchMatches(ctx, q ?? "", ParseGame(game), siteAccess.Current.ScopeTo(siteId), _gameServices);
    }

    /// <summary>Matching card rows per location for <see cref="SearchMatches"/>.</summary>
    internal static List<LocationSearchMatchDto> CountSearchMatches(
        OmniCardDbContext ctx, string q, CardGame? game, IReadOnlyCollection<int>? siteIds,
        IReadOnlyDictionary<CardGame, ICardGameService>? gameServices = null) =>
        CollectionQueryBuilder.BuildFilteredQuery(ctx, q, game, null, null, gameServices, siteIds)
            .Where(c => c.ContainerId != null)
            .GroupBy(c => c.ContainerId!.Value)
            .Select(g => new { LocationId = g.Key, Count = g.Count() })
            .AsEnumerable()
            .Select(m => new LocationSearchMatchDto(m.LocationId, m.Count))
            .ToList();

    /// <summary>Maps overview tiles to DTOs carrying their site (id, name, whether the user can write
    /// to it), dropping any the user can't read and — when <paramref name="siteId"/> is given — any
    /// outside that site. Shared with the MCP <c>list_locations</c> tool.</summary>
    internal static List<LocationSummaryDto> ToSiteScopedDtos(
        IEnumerable<LocationTileSummary> summaries, SiteAccess access, IReadOnlyList<Site> allSites, int? siteId)
    {
        var names = allSites.ToDictionary(s => s.Id, s => s.Name);
        return summaries
            .Where(s => access.CanRead(s.Container.SiteId))
            .Where(s => siteId is null || s.Container.SiteId == siteId)
            .Select(s => DtoMapping.ToDto(s) with
            {
                SiteId = s.Container.SiteId,
                SiteName = names.GetValueOrDefault(s.Container.SiteId),
                CanWrite = access.CanWrite(s.Container.SiteId),
            })
            .ToList();
    }

    internal static CardGame? ParseGame(string? game) =>
        string.IsNullOrWhiteSpace(game) ? null
        : Enum.TryParse<CardGame>(game, ignoreCase: true, out var g) ? g
        : null;

    // --- writes ---

    /// <summary>Whether a location name is free for <paramref name="game"/> (blank = no fixed game) in
    /// <paramref name="siteId"/> (default: the default site) — names are unique per name (case-insensitive) +
    /// game + site, and the Bulk location is a no-game one in the default site. With
    /// <paramref name="excludeId"/> (a rename) that location is ignored and its own game and site are used.
    /// Backs the live add/rename validation.</summary>
    [HttpGet("name-available")]
    [RequirePermission(Permissions.LocationsView)]
    public ActionResult<NameAvailableDto> NameAvailable([FromQuery] string name, [FromQuery] string? game,
        [FromQuery] int? siteId, [FromQuery] int? excludeId)
    {
        var parsed = ParseGame(game);
        if (excludeId is int id && containers.GetAll().FirstOrDefault(c => c.Id == id) is { } renaming)
            (parsed, siteId) = (renaming.Game, renaming.SiteId);
        return new NameAvailableDto(!containers.NameExists(name ?? "", parsed, siteId, excludeId));
    }

    /// <summary>Create a new location in <c>req.SiteId</c> (default: the default site), optionally fixed
    /// to a game with default sets. 409 if the name is taken, 400 for an invalid/Bulk type, an unknown
    /// game, a deck box without a game or an unknown site, 403 without write access to the site. The name
    /// need only be unique for that game (no game counts as its own) within the site.</summary>
    [HttpPost]
    [RequirePermission(Permissions.LocationsCreate)]
    public ActionResult<LocationSummaryDto> Create([FromBody] CreateLocationRequest req)
    {
        var siteId = req.SiteId ?? Site.DefaultSiteId;
        var site = sites.Get(siteId);
        if (site is null || !siteAccess.Current.CanRead(siteId))
            return BadRequest(new { error = "Unknown site." });
        if (!siteAccess.Current.CanWrite(siteId))
            return RequireSiteAccessAttribute.Forbidden();

        var name = (req.Name ?? "").Trim();
        if (name.Length == 0)
            return BadRequest(new { error = "Name is required." });
        ContainerType type;
        LocationTypeDefinition? definition = null;
        if (req.TypeId is int typeId)
        {
            definition = locationTypes.Find(typeId);
            if (definition is null || !definition.IsActive || definition.Kind == ContainerType.Bulk)
                return BadRequest(new { error = "That location type isn't available. Reload and pick another." });
            type = definition.Kind;
        }
        else if (!Enum.TryParse(req.Type, ignoreCase: true, out type) || type == ContainerType.Bulk)
            return BadRequest(new { error = $"Invalid location type '{req.Type}'." });

        // Any type may be fixed to a game; a deck box must be.
        var game = ParseGame(req.Game);
        if (!string.IsNullOrWhiteSpace(req.Game) && game is null)
            return BadRequest(new { error = $"Unknown game '{req.Game}'." });
        if (type == ContainerType.DeckBox)
        {
            if (game is null)
                return BadRequest(new { error = "A deck box must be assigned a game." });
            if (req.DeckTypeId is int dt && !DeckTypeBelongsToGame(dt, game.Value))
                return BadRequest(new { error = "The selected deck type doesn't belong to that game." });
        }
        if (DefaultSetsTooLong(req.DefaultSets))
            return BadRequest(new { error = "Too many default sets." });

        StorageContainer created;
        try
        {
            created = containers.Create(name, type, req.SlotsPerPage, game,
                type == ContainerType.DeckBox ? req.DeckTypeId : null, siteId, req.DefaultSets, definition?.Id);
        }
        catch (LocationNameTakenException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        return DtoMapping.ToDto(new LocationTileSummary
        {
            Container = created,
            LocationTypeName = definition?.Name ?? locationTypes.Find(LocationTypes.IdOf(type))?.Name,
            DeckTypeName = created.DeckTypeId is int id ? deckTypes.GetById(id)?.Name : null,
        }) with { SiteId = siteId, SiteName = site.Name, CanWrite = true };
    }

    /// <summary>The location types on offer, each with whether this location can have it (not when it doesn't take what's
    /// in the location now), why not, and what the change would clear.</summary>
    [HttpGet("{id:int}/available-types")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public ActionResult<IReadOnlyList<AvailableLocationTypeDto>> AvailableTypes(int id) =>
        LocationAdminResults.Run(() => locationTypes.Available(id));

    /// <summary>Gives the location another type. 409 when what's in it isn't allowed there, or when it would clear
    /// something and <c>ConfirmClear</c> isn't set.</summary>
    [HttpPut("{id:int}/type")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult SetType(int id, [FromBody] SetLocationTypeRequest req) =>
        LocationAdminResults.Run(() => locationTypes.SetType(id, req));

    /// <summary>Move a location — with all of its cards — to another site. Needs write access to both
    /// the current and the target site. 400 for Bulk (always in the default site) or an unknown site; 409
    /// when the target site already has a location of the same name and game.</summary>
    [HttpPut("{id:int}/site")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult SetSite(int id, [FromBody] SetLocationSiteRequest req)
    {
        if (sites.Get(req.SiteId) is null || !siteAccess.Current.CanRead(req.SiteId))
            return BadRequest(new { error = "Unknown site." });
        if (!siteAccess.Current.CanWrite(req.SiteId))
            return RequireSiteAccessAttribute.Forbidden();
        try
        {
            containers.SetSite(id, req.SiteId);
        }
        catch (LocationNameTakenException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return NoContent();
    }

    /// <summary>Assign/reassign a deck box's game system and deck type. 400 if not a deck box or the
    /// game/deck type is invalid; 409 if the box already holds cards from a different game.</summary>
    [HttpPut("{id:int}/deck-box")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult SetDeckBox(int id, [FromBody] SetDeckBoxRequest req)
    {
        var game = ParseGame(req.Game);
        if (game is null)
            return BadRequest(new { error = "A valid game is required." });
        if (req.DeckTypeId is int dt && !DeckTypeBelongsToGame(dt, game.Value))
            return BadRequest(new { error = "The selected deck type doesn't belong to that game." });
        try
        {
            containers.SetDeckBox(id, game.Value, req.DeckTypeId);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        return NoContent();
    }

    /// <summary>Fix a location to one game (null = any game) and set the sets its card searches start on.
    /// The game is enforced on every card-in path; the sets are only a search default. 400 for Bulk, for
    /// clearing a deck box's game or an unknown game; 409 if the location holds cards of another game.</summary>
    [HttpPut("{id:int}/card-filter")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult SetCardFilter(int id, [FromBody] SetLocationCardFilterRequest req)
    {
        var container = containers.GetAll().FirstOrDefault(c => c.Id == id);
        if (container is null) return NotFound();
        var game = ParseGame(req.Game);
        if (!string.IsNullOrWhiteSpace(req.Game) && game is null)
            return BadRequest(new { error = $"Unknown game '{req.Game}'." });
        if (container.IsSystem)
            return BadRequest(new { error = "Bulk holds every game, so it can't be given a game or sets." });
        if (container.ContainerType == ContainerType.DeckBox && game is null)
            return BadRequest(new { error = "A deck box must be assigned a game." });
        if (DefaultSetsTooLong(req.DefaultSets))
            return BadRequest(new { error = "Too many default sets." });
        try
        {
            containers.SetCardFilter(id, game, req.DefaultSets);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        return NoContent();
    }

    // --- lanes (boxes / display cases) ---

    /// <summary>The location's lanes in order with their card counts — one virtual lane (id 0) for a location
    /// without lanes, plus the free-text sections its cards already carry (the editor offers lanes from them).</summary>
    [HttpGet("{id:int}/lanes")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public ActionResult<LocationLanesDto> GetLanes(int id)
    {
        if (containers.GetAll().FirstOrDefault(c => c.Id == id) is null) return NotFound();
        return LanesDto(id);
    }

    /// <summary>Replace the location's lanes (count, order, names, game, default sets, rules) in one go,
    /// re-filing its cards: renamed lanes keep their cards, a removed lane's cards go where
    /// <c>Moves</c> says. 400 for a bad edit, 409 when a lane's game doesn't fit its cards or the location's
    /// resulting game clashes with another location's name.</summary>
    [HttpPut("{id:int}/lanes")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public ActionResult<LocationLanesDto> SetLanes(int id, [FromBody] SetLocationLanesRequest req)
    {
        if (containers.GetAll().FirstOrDefault(c => c.Id == id) is null) return NotFound();
        var specs = new List<LaneSpec>(req.Lanes.Count);
        foreach (var lane in req.Lanes)
        {
            var game = ParseGame(lane.Game);
            if (!string.IsNullOrWhiteSpace(lane.Game) && game is null)
                return BadRequest(new { error = $"Unknown game '{lane.Game}'." });
            var rule = string.IsNullOrWhiteSpace(lane.RuleQuery) ? null : lane.RuleQuery.Trim();
            if (rule is not null)
            {
                if (game is null)
                    return BadRequest(new { error = $"Lane \"{lane.Name}\" needs a game for its rule." });
                if (tagRules.Validate(game.Value, rule) is [var problem, ..])
                    return BadRequest(new { error = $"Lane \"{lane.Name}\": {problem}" });
            }
            specs.Add(new LaneSpec(lane.Id, lane.Name ?? "", game, lane.DefaultSets, rule));
        }
        var moves = new Dictionary<int, int>();
        foreach (var move in req.Moves ?? [])
            moves[move.FromLaneId] = move.ToIndex;
        try
        {
            laneService.SetLanes(id, specs, moves);
        }
        catch (LocationRuleException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (LocationNameTakenException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return LanesDto(id);
    }

    /// <summary>Moves a lane out to a location of its own in the same site (name default "Box Lane"), with the
    /// lane's game, sets and cards; a box left with one lane goes back to having none. Returns the new location.
    /// 400 for a bad request, 409 when the name is taken for that game in the site.</summary>
    [HttpPost("{id:int}/lanes/{laneId:int}/split")]
    [RequirePermission(Permissions.LocationsCreate)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public ActionResult<LocationSummaryDto> SplitLane(int id, int laneId, [FromBody] SplitLaneRequest req)
    {
        if (containers.GetAll().FirstOrDefault(c => c.Id == id) is null) return NotFound();
        StorageContainer created;
        try
        {
            created = laneService.SplitOut(id, laneId, req.Name);
        }
        catch (LocationNameTakenException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (LocationRuleException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return DtoMapping.ToDto(new LocationTileSummary { Container = created })
            with { SiteId = created.SiteId, SiteName = sites.Get(created.SiteId)?.Name, CanWrite = true };
    }

    // --- merge ---

    /// <summary>What merging the boxes / display cases would do: the merged lanes with their cards, the locations
    /// deleted and everything that would point at the kept one instead. Changes nothing. 400 for a bad request,
    /// 409 when a card doesn't fit its new lane's game or the merged name is taken.</summary>
    [HttpPost("merge/preview")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "LocationIds")]
    public async Task<ActionResult<MergeLocationsPreviewDto>> MergePreview([FromBody] MergeLocationsRequest req) =>
        await DenyLocationDelete() ?? Merge(() => merges.Preview(req));

    /// <summary>Merges the locations into <c>KeepId</c> and deletes the others. Irreversible (split a lane out to
    /// undo part of it). Needs permission to delete locations too.</summary>
    [HttpPost("merge")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "LocationIds")]
    public async Task<ActionResult<MergeLocationsPreviewDto>> MergeApply([FromBody] MergeLocationsRequest req)
    {
        if (await DenyLocationDelete() is { } denied) return denied;
        return Merge(() => merges.Apply(req));
    }

    private ActionResult<MergeLocationsPreviewDto> Merge(Func<MergeLocationsPreviewDto> action)
    {
        try
        {
            return action();
        }
        catch (LocationMergeService.LocationMergeException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (LocationRuleException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (LocationNameTakenException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    /// <summary>A merge deletes locations, so it also needs <c>locations.delete</c>.</summary>
    private async Task<ActionResult?> DenyLocationDelete()
    {
        var userId = AppAuthGate.CurrentUserId(HttpContext);
        return userId is int id && await permissions.HasPermissionAsync(id, Permissions.LocationsDelete)
            ? null
            : StatusCode(StatusCodes.Status403Forbidden, new { error = "Merging deletes locations, which needs permission to delete locations." });
    }

    private LocationLanesDto LanesDto(int id)
    {
        var lanes = laneService.GetLanes(id);
        var counts = laneService.CountBySection(id);
        var byKey = counts.ToDictionary(c => StorageLane.NameKey(c.Section), c => c.Count);
        var multi = lanes.Count >= 2;
        return new LocationLanesDto
        {
            Lanes = lanes.Select(l => DtoMapping.ToDto(l,
                multi ? byKey.GetValueOrDefault(StorageLane.NameKey(l.Name)) : counts.Sum(c => c.Count))).ToList(),
            LegacySections = multi
                ? []
                : counts.Where(c => c.Section.Length > 0).OrderBy(c => c.Section, StringComparer.OrdinalIgnoreCase)
                    .Select(c => new LegacySectionDto(c.Section, c.Count)).ToList(),
        };
    }

    private static bool DefaultSetsTooLong(IEnumerable<string>? sets) =>
        StorageContainer.JoinSetCodes(sets) is { Length: > StorageContainer.MaxDefaultSetsLength };

    /// <summary>Deck boxes with no game assigned yet (legacy), each with the game inferred from the
    /// cards inside. Backs the "assign game" prompt on the Locations page.</summary>
    [HttpGet("deck-boxes/needs-game")]
    [RequirePermission(Permissions.LocationsView)]
    public ActionResult<IReadOnlyList<DeckBoxNeedsGameDto>> DeckBoxesNeedingGame() =>
        containers.GetDeckBoxesMissingGame().Select(DtoMapping.ToDto).ToList();

    /// <summary>Advisory deck-legality check for a deck box against its deck type's rules.</summary>
    [HttpGet("{id:int}/deck-legality")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public ActionResult<DeckLegalityDto> DeckLegality(int id) =>
        DtoMapping.ToDto(deckLegality.Check(id));

    // --- deck box link + sync ---

    /// <summary>Link a deck box to a Moxfield/Archidekt deck URL, or unlink it (blank URL). 400 when the URL
    /// isn't a supported deck site for the box's game or the location isn't a deck box.</summary>
    [HttpPut("{id:int}/deck-link")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult SetDeckLink(int id, [FromBody] SetDeckLinkRequest req) =>
        GuardDeckSync(() =>
        {
            deckSync.SetLink(id, req.Url);
            return NoContent();
        });

    /// <summary>Fetch the linked deck and diff it against the box: cards to add (with owned copies found
    /// elsewhere), cards to remove. Changes nothing.</summary>
    [HttpPost("{id:int}/deck-sync/preview")]
    [RequirePermission(Permissions.CollectionEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public async Task<ActionResult<DeckSyncPreviewDto>> DeckSyncPreview(int id)
    {
        try
        {
            return await deckSync.PreviewAsync(id, siteAccess.Current);
        }
        catch (DeckBoxSyncService.DeckSyncException ex)
        {
            return DeckSyncError(ex);
        }
    }

    /// <summary>Apply the user's sync choices: move copies in, move/sideboard removed cards, and replace the
    /// box's "not in collection" list.</summary>
    [HttpPost("{id:int}/deck-sync/apply")]
    [RequirePermission(Permissions.CollectionEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public ActionResult<DeckSyncResultDto> DeckSyncApply(int id, [FromBody] DeckSyncApplyRequest req) =>
        GuardDeckSync(() => Ok(deckSync.Apply(id, req, siteAccess.Current, User.Identity?.Name)));

    // --- deck deconstruct / return to where it came from ---

    /// <summary>What deconstructing the deck box (no <see cref="DeckReturnRequest.Lots"/>) or returning some of
    /// its cards would do: where each copy goes and which can't go back where they came from. Changes nothing.</summary>
    [HttpPost("{id:int}/deck-return/preview")]
    [RequirePermission(Permissions.CollectionEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public ActionResult<DeckReturnPreviewDto> DeckReturnPreview(int id, [FromBody] DeckReturnRequest req) =>
        GuardDeckReturn(() => Ok(deckReturns.Preview(id, req, siteAccess.Current)));

    /// <summary>Sends the copies back where they came from and saves a put-back report (printable at
    /// <c>deck-return/reports/{reportId}.pdf</c>).</summary>
    [HttpPost("{id:int}/deck-return/apply")]
    [RequirePermission(Permissions.CollectionEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public ActionResult<DeckReturnResultDto> DeckReturnApply(int id, [FromBody] DeckReturnRequest req) =>
        GuardDeckReturn(() => Ok(deckReturns.Apply(id, req, siteAccess.Current, User.Identity?.Name)));

    /// <summary>The deck box's saved put-back reports, newest first.</summary>
    [HttpGet("{id:int}/deck-return/reports")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public ActionResult<IReadOnlyList<DeckReturnReportSummaryDto>> DeckReturnReports(int id) =>
        Ok(deckReturns.Reports(id));

    /// <summary>A saved put-back report's lines.</summary>
    [HttpGet("{id:int}/deck-return/reports/{reportId:int}")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public ActionResult<IReadOnlyList<DeckReturnLineDto>> DeckReturnReport(int id, int reportId) =>
        deckReturns.Report(id, reportId) is { } found
            ? Ok(found.Lines.Select(DeckReturnService.ToDto).ToList())
            : NotFound();

    /// <summary>A saved put-back report as a printable PDF.</summary>
    [HttpGet("{id:int}/deck-return/reports/{reportId:int}.pdf")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public IActionResult DeckReturnReportPdf(int id, int reportId)
    {
        if (deckReturns.Report(id, reportId) is not { } found) return NotFound();
        var bytes = TempFile.Produce(".pdf", p => deckReturnPdf.Export(found.Report, found.Lines, p));
        return File(bytes, "application/pdf", $"put-back-{DecklistController.SafeFileName(found.Report.DeckBoxName)}.pdf");
    }

    private ActionResult GuardDeckReturn(Func<ActionResult> action)
    {
        try
        {
            return action();
        }
        catch (DeckReturnService.DeckReturnException ex)
        {
            return ex.NotFound ? NotFound(new { error = ex.Message }) : BadRequest(new { error = ex.Message });
        }
        catch (LocationRuleException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    /// <summary>"Find a copy": owned cards of the box's game, by name, that could be moved into it.</summary>
    [HttpGet("{id:int}/deck-sync/search")]
    [RequirePermission(Permissions.CollectionEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public ActionResult<IReadOnlyList<DeckSyncSourceDto>> DeckSyncSearch(int id, [FromQuery] string? q) =>
        GuardDeckSync(() => Ok(deckSync.Search(id, q, siteAccess.Current)));

    /// <summary>The cards the last sync marked "not in collection".</summary>
    [HttpGet("{id:int}/deck-sync/not-in-collection")]
    [RequirePermission(Permissions.LocationsView)]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "id")]
    public ActionResult<IReadOnlyList<DeckBoxMissingCardDto>> DeckNotInCollection(int id) =>
        Ok(deckSync.GetNotInCollection(id));

    /// <summary>Drop one card from the "not in collection" list.</summary>
    [HttpDelete("{id:int}/deck-sync/not-in-collection")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult RemoveDeckNotInCollection(int id, [FromQuery] string cardName)
    {
        deckSync.RemoveNotInCollection(id, cardName ?? "");
        return NoContent();
    }

    private ActionResult GuardDeckSync(Func<ActionResult> action)
    {
        try
        {
            return action();
        }
        catch (DeckBoxSyncService.DeckSyncException ex)
        {
            return DeckSyncError(ex);
        }
        catch (LocationRuleException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    private ActionResult DeckSyncError(DeckBoxSyncService.DeckSyncException ex) =>
        ex.NotFound ? NotFound(new { error = ex.Message }) : BadRequest(new { error = ex.Message });

    private bool DeckTypeBelongsToGame(int deckTypeId, CardGame game) =>
        deckTypes.GetById(deckTypeId) is { } dt && dt.Game == game;

    /// <summary>Rename a location. 409 if another location of the same game in the same site has the name.</summary>
    [HttpPut("{id:int}")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult Rename(int id, [FromBody] RenameRequest req)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length == 0)
            return BadRequest(new { error = "Name is required." });
        try
        {
            containers.Rename(id, name);
        }
        catch (LocationNameTakenException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        return NoContent();
    }

    /// <summary>Delete a location; <paramref name="moveToBulk"/> keeps its cards (moved to Bulk) or
    /// deletes them.</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission(Permissions.LocationsDelete)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult Delete(int id, [FromQuery] bool moveToBulk = true)
    {
        containers.Delete(id, moveToBulk);
        // The location's own views cascade; defaults pointing at shared all-locations views don't.
        savedViews.RemoveLocation(id);
        return NoContent();
    }

    [HttpPut("{id:int}/always-available")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult SetAlwaysAvailable(int id, [FromBody] BoolValueRequest req)
    {
        containers.SetAlwaysAvailable(id, req.Value);
        return NoContent();
    }

    [HttpPut("{id:int}/exclude-deck-check")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "id")]
    public IActionResult SetExcludeFromDeckCheck(int id, [FromBody] BoolValueRequest req)
    {
        containers.SetExcludeFromDeckCheck(id, req.Value);
        return NoContent();
    }

    /// <summary>Ignore (or stop ignoring) several locations when lists and decklist checks look for cards —
    /// the bulk form of <see cref="SetExcludeFromDeckCheck"/>. Needs write access to every location's site.</summary>
    [HttpPut("ignore-for-lists")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "Ids")]
    public IActionResult SetIgnoredForLists([FromBody] LocationsBoolRequest req) =>
        Bulk(() => Ok(bulk.SetIgnoredForLists(req.Ids, req.Value)));

    // --- bulk edits (Locations page ▸ Select). All or nothing; 422 lists the locations that can't take it. ---

    /// <summary>Change the game and/or default sets of several locations.</summary>
    [HttpPut("bulk/card-filter")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "Ids")]
    public ActionResult<LocationBulkResultDto> BulkSetCardFilter([FromBody] BulkLocationCardFilterRequest req) =>
        Bulk(() => Ok(bulk.SetCardFilter(req)));

    /// <summary>Move several locations, with their cards, to one site. Needs write access to the target too.</summary>
    [HttpPut("bulk/site")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "Ids")]
    public ActionResult<LocationBulkResultDto> BulkSetSite([FromBody] BulkLocationSiteRequest req)
    {
        if (sites.Get(req.SiteId) is null || !siteAccess.Current.CanRead(req.SiteId))
            return BadRequest(new { error = "Unknown site." });
        if (!siteAccess.Current.CanWrite(req.SiteId))
            return RequireSiteAccessAttribute.Forbidden();
        return Bulk(() => Ok(bulk.SetSite(req.Ids, req.SiteId)));
    }

    /// <summary>Set or unset always-available on several locations (Bulk is left alone).</summary>
    [HttpPut("bulk/always-available")]
    [RequirePermission(Permissions.LocationsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "Ids")]
    public ActionResult<LocationBulkResultDto> BulkSetAlwaysAvailable([FromBody] LocationsBoolRequest req) =>
        Bulk(() => Ok(bulk.SetAlwaysAvailable(req.Ids, req.Value)));

    /// <summary>What deleting several locations would do: every game's cards, sealed lots, listings, open
    /// orders, kiosk holds and list lines per location, plus the fingerprint the delete must send back.</summary>
    [HttpPost("bulk/delete/preview")]
    [RequirePermission(Permissions.LocationsDelete)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "Ids")]
    public async Task<ActionResult<BulkLocationDeletePreviewDto>> BulkDeletePreview([FromBody] BulkLocationDeletePreviewRequest req)
    {
        if (!req.MoveCardsToBulk && await DenyCardDelete() is { } denied) return denied;
        return Bulk(() => Ok(bulk.PreviewDelete(req.Ids, req.MoveCardsToBulk)));
    }

    /// <summary>Delete several locations after a preview. 409 when anything changed since that preview;
    /// deleting the cards too also needs <c>collection.delete</c>.</summary>
    [HttpPost("bulk/delete")]
    [RequirePermission(Permissions.LocationsDelete)]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "Ids")]
    public async Task<ActionResult<BulkLocationDeleteResultDto>> BulkDelete([FromBody] BulkLocationDeleteRequest req)
    {
        if (!req.MoveCardsToBulk && await DenyCardDelete() is { } denied) return denied;
        return Bulk(() => Ok(bulk.Delete(req, User.Identity?.Name)));
    }

    /// <summary>Deleting a location's cards is a collection delete as well as a location delete.</summary>
    private async Task<ActionResult?> DenyCardDelete()
    {
        var userId = AppAuthGate.CurrentUserId(HttpContext);
        return userId is int id && await permissions.HasPermissionAsync(id, Permissions.CollectionDelete)
            ? null
            : StatusCode(StatusCodes.Status403Forbidden,
                new { error = "Deleting the cards too needs permission to delete cards. Move them to Bulk instead." });
    }

    private ActionResult Bulk(Func<ActionResult> action)
    {
        try
        {
            return action();
        }
        catch (LocationBulkService.LocationBulkException ex)
        {
            return ex.Kind switch
            {
                LocationBulkService.ErrorKind.NotFound => NotFound(new { error = ex.Message }),
                LocationBulkService.ErrorKind.Stale => Conflict(new { error = ex.Message }),
                LocationBulkService.ErrorKind.Failures => UnprocessableEntity(new { error = ex.Message, failures = ex.Failures }),
                _ => BadRequest(new { error = ex.Message }),
            };
        }
    }
}
