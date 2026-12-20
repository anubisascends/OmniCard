using Microsoft.AspNetCore.Mvc;
using OmniCard.Web.Services;
using OmniCard.Collection.Inventory;
using OmniCard.Shared.Binder;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Write API for the binder editor (the SPA's binder edit mode). Every endpoint maps to a command on
/// the desktop <c>BinderViewModel</c>; all writes go through the writable inventory.db services
/// registered in <c>Program.cs</c>. Gated by the site-wide passphrase (<see cref="ApiAuthAttribute"/>),
/// same as every other SPA API — the legacy binder-only <c>BinderEditGate</c> is retired.
/// Live eBay actions are intentionally out of scope here.
///
/// <para>Site-scoped: reads need read access to the binder's site, every write needs write access to
/// the site of the binder and of any card it touches (<see cref="RequireSiteAccessAttribute"/>).</para>
/// </summary>
[ApiController]
[Route("api/binder")]
[ApiAuth]
[RequirePermission(Permissions.BinderEdit)]
public sealed class BinderEditController : ControllerBase
{
    private readonly IStorageContainerService _containers;
    private readonly WebBinderCardService _binderCards;
    private readonly ITagService _tags;
    private readonly IListingService _listings;
    private readonly ICardService _cardService;
    private readonly BinderStateBuilder _state;
    private readonly RequestSiteAccess _siteAccess;
    private readonly TagRuleService _tagRules;
    private readonly BinderDividerService _dividers;
    private readonly OmniCard.Web.Services.CustomerHolds.CustomerHoldService? _holds;

    public BinderEditController(
        IStorageContainerService containers,
        WebBinderCardService binderCards,
        ITagService tags,
        IListingService listings,
        ICardService cardService,
        BinderStateBuilder state,
        RequestSiteAccess siteAccess,
        TagRuleService tagRules,
        BinderDividerService dividers,
        OmniCard.Web.Services.CustomerHolds.CustomerHoldService? holds = null)
    {
        _holds = holds;
        _dividers = dividers;
        _siteAccess = siteAccess;
        _tagRules = tagRules;
        _containers = containers;
        _binderCards = binderCards;
        _tags = tags;
        _listings = listings;
        _cardService = cardService;
        _state = state;
    }

    // ---------------------------------------------------------------- Read: spread + unplaced pool

    [HttpGet("state")]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "containerId")]
    public IActionResult State(int containerId, int spreadIndex = 0)
        => Ok(_state.BuildState(containerId, spreadIndex));

    [HttpGet("unplaced")]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "containerId")]
    public IActionResult Unplaced(int containerId, string? filter = null)
        => Ok(new { cards = _state.BuildUnplaced(containerId, filter) });

    [HttpGet("sheets")]
    [RequireSiteAccess(SiteAccessLevel.Read, Location = "containerId")]
    public IActionResult Sheets(int containerId)
        => Ok(new { sheets = _containers.GetSheets(containerId) });

    // ---------------------------------------------------------------- Arrangement

    public sealed record AssignRequest(int LotId, int ContainerId, int Page, int Slot);

    [HttpPost("assign")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotId", Location = "ContainerId")]
    public IActionResult Assign([FromBody] AssignRequest r)
    {
        _containers.AssignCardToSlot(r.LotId, r.ContainerId, r.Page, r.Slot);
        return Ok(new { status = "ok" });
    }

    public sealed record UnassignRequest(int LotId);

    [HttpPost("unassign")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotId")]
    public IActionResult Unassign([FromBody] UnassignRequest r)
    {
        _containers.UnassignFromPage(r.LotId);
        return Ok(new { status = "ok" });
    }

    public sealed record LayoutRequest(int ContainerId, int SlotsPerPage, int Columns);

    [HttpPost("layout")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult Layout([FromBody] LayoutRequest r)
    {
        if (r.SlotsPerPage <= 0 || r.Columns <= 0)
            return BadRequest(new { error = "Slots per page and columns must be positive." });
        _containers.SetSlotsPerPage(r.ContainerId, r.SlotsPerPage);
        _containers.SetColumns(r.ContainerId, r.Columns);
        return Ok(new { status = "ok" });
    }

    // ---------------------------------------------------------------- Pages

    public sealed record AddPageRequest(int ContainerId, string? Mode);

    [HttpPost("page/add")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult AddPage([FromBody] AddPageRequest r)
    {
        var doubleSided = !string.Equals(r.Mode, "single", StringComparison.OrdinalIgnoreCase);
        _containers.AddBinderSheet(r.ContainerId, doubleSided);
        var totalPages = _containers.GetBinderLayout(r.ContainerId).TotalPages;
        // Jump to the spread containing the new last page (mirrors BinderViewModel.AddPage).
        return Ok(new { status = "ok", spreadIndex = totalPages / 2 });
    }

    public sealed record InsertPageRequest(int ContainerId, int InsertIndex, bool DoubleSided);

    [HttpPost("page/insert")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult InsertPage([FromBody] InsertPageRequest r)
    {
        _containers.InsertBinderSheet(r.ContainerId, r.InsertIndex, r.DoubleSided);
        var sheets = _containers.GetSheets(r.ContainerId);
        var totalPages = _containers.GetBinderLayout(r.ContainerId).TotalPages;
        var insertedFirstPage = r.InsertIndex < sheets.Count ? sheets[r.InsertIndex].FirstPage : totalPages;
        var spreadIndex = insertedFirstPage <= 1 ? 0 : insertedFirstPage / 2;
        return Ok(new { status = "ok", spreadIndex });
    }

    public sealed record MovePageRequest(int ContainerId, int FromPage, int ToIndex);

    [HttpPost("page/move")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult MovePage([FromBody] MovePageRequest r)
    {
        _containers.MoveBinderSheet(r.ContainerId, r.FromPage, r.ToIndex);
        var sheets = _containers.GetSheets(r.ContainerId);
        var landedFirstPage = r.ToIndex < sheets.Count ? sheets[r.ToIndex].FirstPage : sheets[^1].FirstPage;
        var spreadIndex = landedFirstPage <= 1 ? 0 : landedFirstPage / 2;
        return Ok(new { status = "ok", spreadIndex });
    }

    public sealed record RemovePageRequest(int ContainerId, int Page);

    [HttpPost("page/remove")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult RemovePage([FromBody] RemovePageRequest r)
    {
        try
        {
            _containers.RemoveBinderSheet(r.ContainerId, r.Page);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return Ok(new { status = "ok" });
    }

    public sealed record ShiftPageRequest(int ContainerId, int Page, int DeltaPages, string Scope);

    [HttpPost("page/shift")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult ShiftPage([FromBody] ShiftPageRequest r)
    {
        if (!Enum.TryParse<BinderShiftScope>(r.Scope, ignoreCase: true, out var scope))
            return BadRequest(new { error = $"Unknown shift scope '{r.Scope}'." });
        try
        {
            _containers.ShiftPage(r.ContainerId, r.Page, r.DeltaPages, scope);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return Ok(new { status = "ok" });
    }

    // ---------------------------------------------------------------- Dividers (section bookmarks)

    public sealed record AddDividerRequest(int ContainerId, int Page, string Name, string? Color);

    /// <summary>Adds a named divider in front of <c>Page</c>. Dividers never touch a card.</summary>
    [HttpPost("divider/add")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult AddDivider([FromBody] AddDividerRequest r)
        => DividerAction(() => ToDto(_dividers.Add(r.ContainerId, r.Page, r.Name, r.Color)));

    public sealed record UpdateDividerRequest(int ContainerId, int Id, string? Name, string? Color, int? Page);

    /// <summary>Renames, recolors or moves a divider (null fields are kept; an empty color clears it).</summary>
    [HttpPost("divider/update")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult UpdateDivider([FromBody] UpdateDividerRequest r)
        => DividerAction(() => ToDto(_dividers.Update(r.ContainerId, r.Id, r.Name, r.Color, r.Page)));

    public sealed record RemoveDividerRequest(int ContainerId, int Id);

    [HttpPost("divider/remove")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult RemoveDivider([FromBody] RemoveDividerRequest r)
    {
        _dividers.Remove(r.ContainerId, r.Id);
        return Ok(new { status = "ok" });
    }

    private IActionResult DividerAction(Func<BinderDividerDto> action)
    {
        try { return Ok(action()); }
        catch (KeyNotFoundException ex) { return NotFound(new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    private static BinderDividerDto ToDto(BinderDivider d) => new(d.Id, d.Page, d.Name, d.Color);

    // ---------------------------------------------------------------- Card actions

    public sealed record IdsRequest(List<int> Ids);

    public sealed record MoveLocationRequest(List<int> Ids, int ContainerId, string? Section);

    [HttpPost("card/move-location")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids", Location = "ContainerId")]
    public IActionResult MoveLocation([FromBody] MoveLocationRequest r)
    {
        _binderCards.MoveCardsToContainer(r.Ids, r.ContainerId, r.Section);
        return Ok(new { status = "ok" });
    }

    public sealed record ListRequest(List<int> Ids, string Channel, decimal Price, int Quantity);

    [HttpPost("card/list")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids")]
    public IActionResult ListForSale([FromBody] ListRequest r)
    {
        if (!Enum.TryParse<SalesChannel>(r.Channel, ignoreCase: true, out var channel) || !SalesChannels.IsListingChannel(channel))
            return BadRequest(new { error = $"Unknown sales channel '{r.Channel}'." });
        if (r.Quantity <= 0 || r.Price < 0)
            return BadRequest(new { error = "Quantity must be positive and price non-negative." });
        _listings.ListForSale(r.Ids, channel, r.Price, r.Quantity);
        return Ok(new { status = "ok" });
    }

    [HttpPost("card/unlist")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids")]
    public IActionResult Unlist([FromBody] IdsRequest r)
    {
        _listings.Unlist(r.Ids);
        return Ok(new { status = "ok" });
    }

    [HttpPost("card/mark-picked")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids")]
    public IActionResult MarkPicked([FromBody] IdsRequest r)
    {
        try { _listings.MarkPicked(r.Ids); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
        return Ok(new { status = "ok" });
    }

    public sealed record ConditionRequest(List<int> Ids, string Value);

    [HttpPost("card/condition")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids")]
    public IActionResult SetCondition([FromBody] ConditionRequest r)
    {
        _binderCards.SetCondition(r.Ids, r.Value);
        return Ok(new { status = "ok" });
    }

    public sealed record FoilRequest(List<int> Ids, bool IsFoil);

    [HttpPost("card/foil")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids")]
    public IActionResult SetFoil([FromBody] FoilRequest r)
    {
        _binderCards.SetFoil(r.Ids, r.IsFoil);
        return Ok(new { status = "ok" });
    }

    [HttpPost("card/delete")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids")]
    public IActionResult Delete([FromBody] IdsRequest r)
    {
        foreach (var id in r.Ids)
            _binderCards.DeleteCollectionCard(id);
        return Ok(new { status = "ok" });
    }

    public sealed record TagRequest(List<int> Ids, string Tag, bool Apply);

    [HttpPost("card/tags")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Ids")]
    public IActionResult Tags([FromBody] TagRequest r)
    {
        var name = r.Tag.Trim();
        if (name.Length == 0)
            return BadRequest(new { error = "Tag name is required." });
        if (r.Apply) _tags.AddTagToLots(r.Ids, name);
        else _tags.RemoveTagFromLots(r.Ids, name);
        return Ok(new { status = "ok" });
    }

    public sealed record UpdateCardRequest(int Id, string Condition, bool IsFoil, string? FoilType, decimal? PurchasePrice);

    [HttpPost("card/update")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "Id")]
    public IActionResult UpdateCard([FromBody] UpdateCardRequest r)
    {
        // Load the current DTO (identity + placement) and apply only the editor-editable fields, so
        // the card keeps its page/slot/location and catalog identity.
        var card = _binderCards.GetCollectionCards([r.Id]).FirstOrDefault();
        if (card is null)
            return NotFound(new { error = "Card not found." });

        card.Condition = string.IsNullOrWhiteSpace(r.Condition) ? "NM" : r.Condition;
        card.IsFoil = r.IsFoil;
        card.FoilType = r.IsFoil ? r.FoilType : null;
        card.PurchasePrice = r.PurchasePrice;
        _binderCards.UpdateCollectionCard(card);
        return Ok(new { status = "ok" });
    }

    public sealed record PlaceOwnedRequest(int LotId, int ContainerId, int Page, int Slot);

    /// <summary>Relocate an owned card straight into a binder pocket (the "Add card ▸ from your
    /// collection" flow). One copy is split off a stack; a displaced occupant returns to the pool.</summary>
    [HttpPost("card/place-owned")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotId", Location = "ContainerId")]
    public IActionResult PlaceOwned([FromBody] PlaceOwnedRequest r)
    {
        try { _binderCards.PlaceOwnedCardInSlot(r.LotId, r.ContainerId, r.Page, r.Slot); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
        return Ok(new { status = "ok" });
    }

    // Game is the CardGame enum *name* ("Mtg", "OnePiece", …) to match the rest of the SPA API.
    public sealed record AddMissingRequest(
        int ContainerId, int Page, int Slot,
        string Game, string GameSpecificId, string Name, string SetCode, string SetName,
        string CollectorNumber, string Rarity, string? ImageUri,
        string Condition, bool IsFoil, string? FoilType, decimal? PurchasePrice, string? Language = null);

    /// <summary>Place a card chosen from the game catalog straight into a binder pocket (the "Add card
    /// ▸ from the catalog" flow), creating a new loose lot. Displaces any current occupant to the pool.</summary>
    [HttpPost("card/add-missing")]
    [RequireSiteAccess(SiteAccessLevel.Write, Location = "ContainerId")]
    public IActionResult AddMissing([FromBody] AddMissingRequest r)
    {
        if (!Enum.TryParse<CardGame>(r.Game, ignoreCase: true, out var game))
            return BadRequest(new { error = $"Unknown game '{r.Game}'." });
        var match = new CardMatch
        {
            GameSpecificId = r.GameSpecificId,
            Name = r.Name,
            SetCode = r.SetCode,
            SetName = r.SetName,
            CollectorNumber = r.CollectorNumber,
            Rarity = r.Rarity,
            ImageUri = r.ImageUri,
        };
        var foilType = r.IsFoil ? (r.FoilType ?? FoilTypes.BasicFoilType(game)) : null;
        var lotId = _binderCards.AddMissingCardToSlot(match, game,
            string.IsNullOrWhiteSpace(r.Condition) ? "NM" : r.Condition,
            r.IsFoil, foilType, r.PurchasePrice, r.ContainerId, r.Page, r.Slot, r.Language);
        _tagRules.ApplyToNewLots([lotId]);
        return Ok(new { status = "ok", customerHolds = _holds?.MatchNewLots([lotId], _siteAccess.Current) ?? [] });
    }

    public sealed record PasteRequest(int SourceLotId, int ContainerId, int Page, int Slot);

    /// <summary>Paste a copied card into a binder pocket (the editor's Ctrl+C / Ctrl+V): a new copy of the
    /// source lot's card, finish, condition and language. Displaces any current occupant to the pool.</summary>
    [HttpPost("card/paste")]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "SourceLotId", Location = "ContainerId")]
    public IActionResult Paste([FromBody] PasteRequest r)
    {
        int lotId;
        try { lotId = _binderCards.PasteCopyToSlot(r.SourceLotId, r.ContainerId, r.Page, r.Slot); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
        _tagRules.ApplyToNewLots([lotId]);
        return Ok(new { status = "ok", customerHolds = _holds?.MatchNewLots([lotId], _siteAccess.Current) ?? [] });
    }

    /// <summary>Whether one catalog printing matches a search query — the binder editor's foil rule
    /// ("cards matching this are foil"), checked when a printing is picked. Runs the rule scoped to the
    /// printing's exact set + collector number through the game's own search, so every field and
    /// operator the catalog search knows works here too.</summary>
    [HttpGet("foil-rule/check")]
    public IActionResult FoilRuleCheck(string game, string? rule, string? id, string? set = null, string? cn = null)
    {
        if (LocationsController.ParseGame(game) is not { } parsedGame)
            return BadRequest(new { error = $"Unknown game '{game}'" });
        if (string.IsNullOrWhiteSpace(rule) || string.IsNullOrWhiteSpace(id))
            return Ok(new { matches = false });
        var matches = PrintingMatches(_cardService.GetGameService(parsedGame), rule, id, set, cn);
        return Ok(new { matches });
    }

    internal static bool PrintingMatches(ICardGameService svc, string rule, string id, string? set, string? cn)
    {
        // The rule is grouped so its own `or`s stay inside; quotes keep codes like "OP01-001" in one token.
        var query = $"({rule.Trim()})";
        if (!string.IsNullOrWhiteSpace(set)) query += $" set=\"{set.Replace("\"", "")}\"";
        if (!string.IsNullOrWhiteSpace(cn)) query += $" cn=\"{cn.Replace("\"", "")}\"";
        return svc.SearchCards(query, 500).Any(m => m.GameSpecificId == id);
    }

    // ---------------------------------------------------------------- Pickers / lookups

    [HttpGet("locations")]
    public IActionResult Locations()
    {
        // Move targets: only locations in sites the user can write to.
        var containers = _containers.GetAll()
            .Where(c => _siteAccess.Current.CanWrite(c.SiteId))
            .Select(c => new
            {
                c.Id,
                c.Name,
                Type = c.ContainerType.ToString(),
                NeedsSection = c.ContainerType == ContainerType.Box,
            })
            .ToList();
        return Ok(new { locations = containers });
    }

    [HttpGet("catalog/search")]
    public IActionResult CatalogSearch(int game, string? query, string? set, string? cn, int max = 20)
    {
        CardGame g = (CardGame)game;
        ICardGameService svc;
        try { svc = _cardService.GetGameService(g); }
        catch { return BadRequest(new { error = $"Game {game} is not available." }); }

        // Compose the same set:/cn: tokens the desktop ManualAdd dialog uses.
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(query)) parts.Add(query.Trim());
        if (!string.IsNullOrWhiteSpace(set)) parts.Add($"set:{set.Trim()}");
        if (!string.IsNullOrWhiteSpace(cn)) parts.Add($"cn:{cn.Trim()}");
        var composed = string.Join(' ', parts);
        if (composed.Length == 0)
            return Ok(new { results = Array.Empty<object>() });

        var results = svc.SearchCards(composed, max).Select(m => new
        {
            m.GameSpecificId,
            m.Name,
            m.SetCode,
            m.SetName,
            m.CollectorNumber,
            m.Rarity,
            m.ImageUri,
        });
        return Ok(new { results });
    }

    [HttpGet("foil-types")]
    public IActionResult FoilTypesFor(int game)
        => Ok(new { foilTypes = FoilTypes.ForGame((CardGame)game) });

    [HttpGet("games")]
    public IActionResult Games()
        => Ok(new { games = _cardService.AvailableGames.Select(g => new { Id = (int)g, Name = g.ToString() }) });
}
