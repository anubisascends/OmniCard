using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.Locations;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Location types (Settings ▸ Location types), both editions. Anyone signed in reads them (location pickers and
/// editors offer them); changing them is admin-only, like departments. A location's own type is
/// <c>/api/locations/{id}/type</c>.</summary>
[Route("api/location-types")]
public sealed class LocationTypesController(LocationTypeService types) : ApiControllerBase
{
    [HttpGet]
    public ActionResult<IReadOnlyList<LocationTypeDto>> List() => Ok(types.List());

    [HttpPost]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<LocationTypeDto> Create([FromBody] LocationTypeSaveRequest request) =>
        LocationAdminResults.Run(() => types.Create(request));

    /// <summary>409 with <c>conflicts</c> when a location of the type holds a department being disallowed.</summary>
    [HttpPut("{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<LocationTypeDto> Update(int id, [FromBody] LocationTypeSaveRequest request) =>
        LocationAdminResults.Run(() => types.Update(id, request));

    [HttpDelete("{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public IActionResult Delete(int id) => LocationAdminResults.Run(() => types.Delete(id));
}

internal static class LocationAdminResults
{
    public static ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return action()!;
        }
        catch (LocationAdminException ex)
        {
            return Problem(ex);
        }
    }

    public static ActionResult Run(Action action)
    {
        try
        {
            action();
            return new NoContentResult();
        }
        catch (LocationAdminException ex)
        {
            return Problem(ex);
        }
    }

    private static ObjectResult Problem(LocationAdminException ex) =>
        new(new { error = ex.Message, conflicts = ex.Conflicts }) { StatusCode = ex.StatusCode };
}
