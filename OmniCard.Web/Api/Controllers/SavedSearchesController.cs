using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Search;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// The query builder's kept searches: named ones (personal, or shared by an administrator) and each user's
/// recent ones, per search box kind (<c>context</c>) and game. Rules live in <see cref="SavedSearchService"/>.
/// </summary>
[Route("api/saved-searches")]
public sealed class SavedSearchesController(SavedSearchService searches) : ApiControllerBase
{
    private int? UserId => AppAuthGate.CurrentUserId(HttpContext);
    private bool IsAdmin => AppAuthGate.IsAdmin(HttpContext);

    [HttpGet]
    public IActionResult List([FromQuery] string context, [FromQuery] string? game) =>
        Run(userId => Ok(searches.List(userId, IsAdmin, context, game)));

    [HttpPost]
    public IActionResult Save([FromBody] SaveSearchRequest request) =>
        Run(userId => Ok(searches.Save(userId, IsAdmin, request)));

    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] UpdateSavedSearchRequest request) =>
        Run(userId => Ok(searches.Update(id, userId, IsAdmin, request)));

    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id) =>
        Run(userId =>
        {
            searches.Delete(id, userId, IsAdmin);
            return NoContent();
        });

    /// <summary>Remember a search the user just applied from the query builder.</summary>
    [HttpPost("recent")]
    public IActionResult RecordRecent([FromBody] RecentSearchRequest request) =>
        Run(userId =>
        {
            searches.RecordRecent(userId, request);
            return NoContent();
        });

    /// <summary>Forget the user's recent searches for a box kind + game.</summary>
    [HttpDelete("recent")]
    public IActionResult ClearRecent([FromQuery] string context, [FromQuery] string? game) =>
        Run(userId =>
        {
            searches.ClearRecent(userId, context, game);
            return NoContent();
        });

    private IActionResult Run(Func<int, IActionResult> action)
    {
        if (UserId is not { } userId)
            return Unauthorized(new { error = "Not authenticated. Please sign in." });
        try
        {
            return action(userId);
        }
        catch (SavedSearchException ex)
        {
            return ex.Kind switch
            {
                SavedSearchErrorKind.NotFound => NotFound(new { error = ex.Message }),
                SavedSearchErrorKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }),
                _ => BadRequest(new { error = ex.Message }),
            };
        }
        catch (SavedViewException ex) // an unknown game
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
