using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Services;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.Staff;
using OmniCard.Shared.Security;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// User management for the Administration ▸ Users tab. Every endpoint requires an admin (the built-in
/// Admin account is always an admin). Accounts never get an admin-chosen password: creation and
/// "require password reset" issue a one-time setup key the user redeems at sign-in. Self-service password
/// change lives on <see cref="AuthController"/> so any signed-in user can reach it.
/// </summary>
[ServerEditionOnly]
[ApiAuth(RequireAdmin = true)]
public sealed class UsersController(UserService users, PermissionService permissions,
    SiteAccessService siteAccess, SiteService sites, SavedViewService savedViews,
    Microsoft.EntityFrameworkCore.IDbContextFactory<OmniCard.Data.OmniCardDbContext> dbFactory) : ApiControllerBase
{
    private static UserDto ToDto(User u) =>
        new(u.Id, u.Username, u.IsSystem, u.IsAdmin, u.CreatedAt, u.RoleId, u.Overrides.Grant, u.Overrides.Deny,
            u.Email, u.SetupKeyHash is not null || string.IsNullOrEmpty(u.PasswordHash))
        {
            HasPin = u.PinHash is not null,
        };

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> List()
    {
        var list = await users.ListAsync();
        return Ok(list.Select(ToDto).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create([FromBody] CreateUserRequest request)
    {
        try
        {
            var user = await users.CreateAsync(request.Username, request.SetupKey, request.IsAdmin,
                request.RoleId, ToOverrides(request.Grant, request.Deny), request.Email);
            return ToDto(user);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<UserDto>> Update(int id, [FromBody] UpdateUserRequest request)
    {
        try
        {
            var user = await users.UpdateUserAsync(id, request.RoleId,
                ToOverrides(request.Grant, request.Deny), request.IsAdmin, request.Email);
            if (user is null)
                return NotFound(new { error = "User not found." });
            // Apply immediately: the user's next request re-resolves their permissions from the DB.
            permissions.Invalidate(id);
            siteAccess.Invalidate(id); // role/admin changes alter which sites they see
            return ToDto(user);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var ok = await users.DeleteAsync(id);
        if (!ok)
            return BadRequest(new { error = "That user can't be deleted." });
        permissions.Invalidate(id);
        sites.RemovePrincipal(SitePrincipalType.User, id);
        savedViews.RemoveUser(id);
        return NoContent();
    }

    /// <summary>Clears a user's counter PIN (forgotten, or seen by someone else); they set a new one on Account.</summary>
    [HttpDelete("{id:int}/pin")]
    public async Task<IActionResult> ClearPin(int id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null || !await users.ClearPinAsync(id))
            return NotFound(new { error = "User not found." });
        if (user.PinHash is not null)
            AuditLog.Write(dbFactory, AuditKinds.PinCleared,
                new AuditActor(AppAuthGate.CurrentUserId(HttpContext), AppAuthGate.CurrentUsername(HttpContext) ?? ""),
                $"{AppAuthGate.CurrentUsername(HttpContext)} cleared {user.Username}'s PIN.");
        return NoContent();
    }

    private static PermissionOverrides ToOverrides(IReadOnlyList<string>? grant, IReadOnlyList<string>? deny) =>
        new() { Grant = grant?.ToList() ?? [], Deny = deny?.ToList() ?? [] };

    /// <summary>Void the user's password; they must enter <see cref="RequirePasswordResetRequest.SetupKey"/>
    /// (given to them by the admin) at their next sign-in and choose a new one.</summary>
    [HttpPost("{id:int}/require-password-reset")]
    public async Task<IActionResult> RequirePasswordReset(int id, [FromBody] RequirePasswordResetRequest request)
    {
        try
        {
            var ok = await users.RequirePasswordResetAsync(id, request.SetupKey);
            if (!ok)
                return NotFound(new { error = "User not found." });
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
