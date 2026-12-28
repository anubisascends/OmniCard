using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Intake;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Kiosk;
using OmniCard.Web.Services.PublicBrowse;

namespace OmniCard.Web.Api.Controllers;

/// <summary>One page of a game's cards. Every value is checked here; anything unknown or out of bounds is a 400.</summary>
public sealed class PublicCardQuery
{
    public const int MaxPageSize = 60;
    public const int MaxSearchLength = 100;

    [Required, StringLength(40)] public string? Game { get; init; }
    [StringLength(MaxSearchLength)] public string? Q { get; init; }
    [StringLength(200)] public string? Set { get; init; }
    [StringLength(20)] public string? Condition { get; init; }
    [StringLength(100)] public string? Rarity { get; init; }
    [Range(0d, 1_000_000d)] public decimal? MinPrice { get; init; }
    [Range(0d, 1_000_000d)] public decimal? MaxPrice { get; init; }
    [StringLength(20)] public string? SortBy { get; init; }
    [StringLength(20)] public string? SortDirection { get; init; }
    /// <summary>The slabs instead of the raw cards; <see cref="Condition"/> is then a grade such as "PSA 10".</summary>
    public bool Graded { get; init; }
    [Range(1, 100_000)] public int Page { get; init; } = 1;
    [Range(1, MaxPageSize)] public int PageSize { get; init; } = 48;
}

/// <summary>
/// The public browsing page's API: the kiosk's cards for anyone, without signing in. Reading only: nothing under
/// <c>/api/public</c> may write (<see cref="PublicBrowseSecurity"/> refuses every other method), and answers are the
/// <c>Public*</c> DTOs, which hold nothing private. Everything is 404 while Settings ▸ Kiosk ▸ public browsing is off.
/// </summary>
[ServerEditionOnly]
[PublicBrowsingOn]
[ApiController]
[AllowAnonymous]
[Route("api/public/browse")]
public sealed class PublicBrowseController(PublicBrowseService browse) : ControllerBase
{
    [HttpGet("info"), HttpHead("info")]
    public ActionResult<PublicBrowseInfoDto> Info() => browse.GetInfo();

    [HttpGet("games"), HttpHead("games")]
    public ActionResult<IReadOnlyList<PublicGameDto>> Games() => Ok(browse.GetGames());

    [HttpGet("filters"), HttpHead("filters")]
    public ActionResult<BrowseFiltersDto> Filters([FromQuery, Required, StringLength(40)] string? game, [FromQuery] bool graded = false) =>
        ParseGame(game) is { } g ? browse.GetFilters(g, graded) : Invalid("game");

    [HttpGet("cards"), HttpHead("cards")]
    public ActionResult<PagedResult<PublicCardDto>> Cards([FromQuery] PublicCardQuery query)
    {
        if (ParseGame(query.Game) is not { } game) return Invalid("game");
        if (!query.Graded && !string.IsNullOrEmpty(query.Condition) && !IntakeSettings.Conditions.Contains(query.Condition, StringComparer.OrdinalIgnoreCase))
            return Invalid("condition");
        var sort = (query.SortBy?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            (null or "" or "name", null or "" or "asc") => "name",
            ("name", "desc") => "name-desc",
            ("price", null or "" or "asc") => "price-asc",
            ("price", "desc") => "price-desc",
            _ => null,
        };
        if (sort is null) return Invalid("sort");

        return browse.Search(game, query.Q,
            new KioskCardFilter(query.Set, query.Condition, query.Rarity, query.MinPrice, query.MaxPrice),
            sort, (query.Page - 1) * query.PageSize, query.PageSize, query.Graded);
    }

    /// <summary>The store's upcoming published events. Only reading: customers sign up at the kiosk or the counter.</summary>
    [HttpGet("events"), HttpHead("events")]
    public ActionResult<IReadOnlyList<PublicEventDto>> Events() => Ok(browse.GetEvents());

    /// <summary>By name only: <c>Enum.TryParse</c> would also take any number.</summary>
    private static CardGame? ParseGame(string? id) =>
        Enum.GetValues<CardGame>().Where(g => string.Equals(DtoMapping.GameId(g), id, StringComparison.OrdinalIgnoreCase))
            .Select(g => (CardGame?)g).FirstOrDefault();

    private ObjectResult Invalid(string parameter) =>
        Problem(statusCode: StatusCodes.Status400BadRequest, detail: $"Unknown value for '{parameter}'.");

    [AttributeUsage(AttributeTargets.Class)]
    private sealed class PublicBrowsingOnAttribute : Attribute, IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context)
        {
            if (!context.HttpContext.RequestServices.GetRequiredService<PublicBrowseService>().Enabled)
                context.Result = new NotFoundResult();
        }
    }
}
