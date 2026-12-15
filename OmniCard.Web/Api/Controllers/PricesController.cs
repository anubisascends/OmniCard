using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Pricing;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Price history of held items and the "movers" (<see cref="PriceHistoryService"/>). Market data, so a
/// series is readable by anyone who can see the collection; movers are limited to the copies of readable sites.</summary>
[ApiController]
[ApiAuth]
[Route("api/prices")]
[RequirePermission(Permissions.CollectionView)]
public sealed class PricesController(
    PriceHistoryService history, RequestSiteAccess siteAccess, IBulkPricingSettingsService bulkPricing) : ControllerBase
{
    /// <summary>The series of a store product (<paramref name="productId"/>) or of a printing
    /// (<paramref name="game"/> + <paramref name="cardId"/> + <paramref name="foil"/>).</summary>
    [HttpGet("history")]
    public ActionResult<PriceHistoryDto> History([FromQuery] int? productId, [FromQuery] string? game,
        [FromQuery] string? cardId, [FromQuery] bool foil = false)
    {
        PriceItemKey? key;
        if (productId is int id)
        {
            key = history.KeyOfProduct(id);
            if (key is null) return NotFound(new { error = "That product has no catalog price to follow." });
        }
        else
        {
            if (LocationsController.ParseGame(game) is not { } g || string.IsNullOrWhiteSpace(cardId))
                return BadRequest(new { error = "Give a productId, or a game and a cardId." });
            key = new PriceItemKey(PriceItemKind.Single, g, cardId.Trim(), foil);
        }

        var current = history.Current(key);
        return new PriceHistoryDto(key.Kind.ToString(), key.Game.ToString(), key.ItemId, key.Foil,
            history.History(key).Select(ToDto).ToList(), current is null ? null : ToDto(current));
    }

    /// <summary>Held items whose market moved at least <paramref name="minPercent"/> over the last
    /// <paramref name="days"/> days, biggest moves first. <paramref name="siteId"/> = the top bar's site.
    /// <paramref name="bulk"/>: <c>all</c>, <c>hide</c> (leave out cards bulk at both ends) or <c>left</c> (only
    /// cards that left bulk).</summary>
    [HttpGet("movers")]
    public ActionResult<IReadOnlyList<PriceMoverDto>> Movers([FromQuery] string? game, [FromQuery] int days = 7,
        [FromQuery] decimal minPercent = 10m, [FromQuery] decimal minPrice = 1m, [FromQuery] string? direction = null,
        [FromQuery] int limit = 100, [FromQuery] int? siteId = null, [FromQuery] string? bulk = null)
    {
        var parsedGame = LocationsController.ParseGame(game);
        if (game is not null && parsedGame is null) return BadRequest(new { error = $"Unknown game '{game}'" });
        var dir = PriceMoveDirection.Both;
        if (direction is not null && !Enum.TryParse(direction, ignoreCase: true, out dir))
            return BadRequest(new { error = $"Unknown direction '{direction}' (Both, Up or Down)" });
        var bulkMode = PriceMoversBulk.All;
        if (bulk is not null && (!Enum.TryParse(bulk, ignoreCase: true, out bulkMode) || !Enum.IsDefined(bulkMode)))
            return BadRequest(new { error = $"Unknown bulk mode '{bulk}' (All, Hide or Left)" });

        var query = new PriceMoversQuery
        {
            Game = parsedGame,
            Days = Math.Clamp(days, 1, 365),
            MinPercent = Math.Max(0m, minPercent),
            MinPrice = Math.Max(0m, minPrice),
            Direction = dir,
            Bulk = bulkMode,
            Limit = Math.Clamp(limit, 1, 1000),
        };
        return history.Movers(query, siteAccess.Current.ScopeTo(siteId), bulkPricing.Rules).Select(ToDto).ToList();
    }

    internal static PricePointDto ToDto(PricePoint p) => new(p.Date, p.Market, p.Low);

    internal static PriceMoverDto ToDto(PriceMover m) => new(
        m.Key.Kind.ToString(), m.Key.Game.ToString(), m.Key.ItemId, m.Key.Foil, m.ProductId, m.Name, m.SetCode,
        m.SetName, m.CollectorNumber, m.ImageUri, m.OldPrice, m.OldDate, m.NewPrice, m.NewDate, m.ChangePercent,
        m.Copies, m.ListedCopies, m.ListedPrice);
}
