using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Settings;
using OmniCard.Web.Services;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Data;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Per-user login for the SPA. Deliberately NOT gated (it must be reachable while logged out). All
/// other API controllers derive from <see cref="ApiControllerBase"/> and require a signed-in user.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(UserService users, PermissionService permissions, AppEdition edition) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<AuthStatusDto>> Status()
    {
        var authed = AppAuthGate.IsAuthenticated(HttpContext);
        // Effective permissions are resolved fresh (from PermissionService) so the SPA's nav/buttons
        // reflect admin changes without a re-login. Admins get the full catalog.
        var userId = AppAuthGate.CurrentUserId(HttpContext);
        var perms = authed && userId is int id
            ? (await permissions.GetEffectiveAsync(id)).OrderBy(p => p).ToList()
            : [];
        return new AuthStatusDto(
            // Personal signs every request on this PC in as its owner (PersonalEditionMiddleware).
            AuthRequired: !edition.IsPersonal,
            Authenticated: authed,
            Username: AppAuthGate.CurrentUsername(HttpContext),
            IsAdmin: AppAuthGate.IsAdmin(HttpContext),
            Permissions: perms,
            Edition: edition.Edition.ToString());
    }

    /// <summary>Sign-in step 1: given the username or email, say whether to ask for the password or for
    /// the admin-issued setup key (new account / required reset).</summary>
    [HttpPost("sign-in-step")]
    public async Task<ActionResult<SignInStepDto>> GetSignInStep([FromBody] SignInStepRequest request)
    {
        var step = await users.GetSignInStepAsync(request.Login);
        return new SignInStepDto(step switch
        {
            SignInStep.SetupKey => "setupKey",
            SignInStep.Locked => "locked",
            _ => "password",
        });
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthStatusDto>> Login([FromBody] LoginRequest request)
    {
        var user = await users.AuthenticateAsync(request.Username, request.Password);
        if (user is null)
            return Unauthorized(new { error = "Incorrect username or password." });

        return await SignInAsync(user, request.RememberMe);
    }

    /// <summary>Sign-in step 2 for a new account or a required reset: check the setup key, set the new
    /// password, and sign in.</summary>
    [HttpPost("complete-setup")]
    public async Task<ActionResult<AuthStatusDto>> CompleteSetup([FromBody] CompleteSetupRequest request)
    {
        SetupKeyOutcome outcome;
        try
        {
            outcome = await users.CompleteSetupAsync(request.Login, request.SetupKey, request.NewPassword);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }

        return outcome.Result switch
        {
            SetupKeyResult.Ok => await SignInAsync(outcome.User!, request.RememberMe),
            SetupKeyResult.Locked => BadRequest(new
            {
                error = "Too many incorrect setup keys. Ask an administrator for a new one.",
                locked = true,
            }),
            SetupKeyResult.NotPending => BadRequest(new { error = "This account already has a password. Sign in with it instead." }),
            _ => BadRequest(new
            {
                error = outcome.AttemptsLeft > 0
                    ? $"That setup key is incorrect. {outcome.AttemptsLeft} attempt(s) left."
                    : "That setup key is incorrect.",
            }),
        };
    }

    private async Task<ActionResult<AuthStatusDto>> SignInAsync(User user, bool rememberMe)
    {
        await AppAuthGate.SignInAsync(HttpContext, user, rememberMe);
        var perms = (await permissions.GetEffectiveAsync(user.Id)).OrderBy(p => p).ToList();
        return new AuthStatusDto(!edition.IsPersonal, true, user.Username, user.IsAdmin || user.IsSystem, perms, edition.Edition.ToString());
    }

    [HttpPost("logout")]
    public async Task<ActionResult<AuthStatusDto>> Logout()
    {
        await AppAuthGate.SignOutAsync(HttpContext);
        return new AuthStatusDto(!edition.IsPersonal, false, Edition: edition.Edition.ToString());
    }

    /// <summary>Self-service password change for the signed-in user (requires the current password).</summary>
    [HttpPost("change-password")]
    [ApiAuth]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userId = AppAuthGate.CurrentUserId(HttpContext);
        if (userId is null)
            return Unauthorized(new { error = "Not authenticated." });

        try
        {
            var ok = await users.ChangePasswordAsync(userId.Value, request.CurrentPassword, request.NewPassword);
            if (!ok)
                return BadRequest(new { error = "Current password is incorrect." });
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
