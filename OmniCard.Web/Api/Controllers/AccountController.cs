using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// The Account page: any signed-in user reads and edits their OWN details here (no permission needed).
/// Managing other accounts stays admin-only on <see cref="UsersController"/>. The password change lives on
/// <see cref="AuthController"/> (<c>/api/auth/change-password</c>).
/// </summary>
[CounterSurface]
public sealed class AccountController(UserService users, UserPreferenceService preferences, OmniCard.Web.Data.AppEdition edition) : ApiControllerBase
{
    /// <summary>Sets (or replaces) the signed-in user's counter PIN; needs their password. Server only.</summary>
    [HttpPut("pin")]
    public async Task<IActionResult> SetPin([FromBody] SetPinRequest request)
    {
        if (edition.IsPersonal) return NotFound(new { error = "Not available in this edition." });
        if (AppAuthGate.CurrentUserId(HttpContext) is not int id)
            return Unauthorized(new { error = "Not authenticated." });
        try
        {
            if (!await users.SetOwnPinAsync(id, request.CurrentPassword, request.Pin))
                return BadRequest(new { error = "Current password is incorrect." });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return NoContent();
    }

    /// <summary>Removes the signed-in user's counter PIN.</summary>
    [HttpDelete("pin")]
    public async Task<IActionResult> ClearPin()
    {
        if (edition.IsPersonal) return NotFound(new { error = "Not available in this edition." });
        if (AppAuthGate.CurrentUserId(HttpContext) is not int id)
            return Unauthorized(new { error = "Not authenticated." });
        await users.ClearPinAsync(id);
        return NoContent();
    }

    /// <summary>The signed-in user's remembered UI settings (key → value; values are the SPA's own JSON).</summary>
    [HttpGet("preferences")]
    public async Task<ActionResult<Dictionary<string, string>>> GetPreferences()
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is not int id)
            return Unauthorized(new { error = "Not authenticated." });
        return await preferences.GetAllAsync(id);
    }

    /// <summary>Remember one UI setting for the signed-in user. A blank value forgets it.</summary>
    [HttpPut("preferences/{key}")]
    public async Task<IActionResult> SetPreference(string key, [FromBody] SetPreferenceRequest request)
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is not int id)
            return Unauthorized(new { error = "Not authenticated." });
        if (!UserPreferenceService.IsValidKey(key))
            return BadRequest(new { error = "Invalid preference key." });
        try
        {
            await preferences.SetAsync(id, key, request.Value);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return NoContent();
    }

    [HttpGet]
    public async Task<ActionResult<AccountDto>> Get()
    {
        var user = AppAuthGate.CurrentUserId(HttpContext) is int id ? await users.FindByIdAsync(id) : null;
        if (user is null)
            return Unauthorized(new { error = "Not authenticated." });
        return new AccountDto(user.Id, user.Username, user.Email, user.IsAdmin || user.IsSystem, user.CreatedAt) { HasPin = user.PinHash is not null };
    }

    [HttpPut("email")]
    public async Task<ActionResult<AccountDto>> ChangeEmail([FromBody] ChangeEmailRequest request)
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is not int id)
            return Unauthorized(new { error = "Not authenticated." });

        try
        {
            if (!await users.ChangeOwnEmailAsync(id, request.CurrentPassword, request.Email))
                return BadRequest(new { error = "Current password is incorrect." });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        return await Get();
    }
}
