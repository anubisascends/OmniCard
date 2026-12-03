using Microsoft.AspNetCore.Mvc;
using OmniCard.Shared.Games;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Helpers;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// "View on TCGplayer" for any card the SPA shows: <c>GET /api/tcgplayer/go?game=Mtg&amp;id=…</c> redirects
/// to the printing's TCGplayer product page (a name + set search when the catalog has no product id), so a
/// card menu or button only needs the game and catalog id it already has and can be a plain link opened
/// in a new tab. Catalog reference data only — no collection or site data is read.
/// </summary>
public sealed class TcgPlayerController(IEnumerable<ICardGameService> gameServices) : ApiControllerBase
{
    /// <param name="game">The game's enum name (<c>Mtg</c>, <c>OnePiece</c>, …) or number.</param>
    /// <param name="id">The catalog card id (<c>GameCardId</c>); optional when <paramref name="name"/> is given.</param>
    /// <param name="name">Card name, for the search fallback.</param>
    /// <param name="set">Set name, narrowing the search fallback.</param>
    /// <param name="etched">MTG: an etched foil, which TCGplayer lists as its own product.</param>
    [HttpGet("go")]
    public IActionResult Go(
        [FromQuery] string? game, [FromQuery] string? id, [FromQuery] string? name, [FromQuery] string? set,
        [FromQuery] bool etched = false)
    {
        if (LocationsController.ParseGame(game) is not { } g || !Enum.IsDefined(g))
            return BadRequest(new { error = "Unknown game." });
        if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(name))
            return BadRequest(new { error = "A card id or name is required." });

        var service = gameServices.FirstOrDefault(s => s.Game == g);
        return Redirect(TcgPlayerLink.Resolve(service, g, id, name, set, etched));
    }
}
