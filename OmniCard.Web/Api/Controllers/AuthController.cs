using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Settings;
using OmniCard.Web.Services;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Data;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Per-user login for the SPA. Deliberately NOT gated (it must be reachable while logged out). All
/// other API controllers derive from <see cref="ApiControllerBase"/> and require a signed-in user.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(
    UserService users,
    PermissionService permissions,
    AppEdition edition,
    RegisterDeviceService registers,
    StaffApprovalService approvals,
    OmniCard.Web.Services.Sales.CounterSettingsService counterSettings) : ControllerBase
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
            Edition: edition.Edition.ToString())
        {
            PinSession = AppAuthGate.IsPinSession(HttpContext),
            Register = await RegisterInfoAsync(),
        };
    }

    // ── Registers: PIN sign-in ───────────────────────────────────────────────────────────────────────

    /// <summary>The lock screen of a register: its name and who can sign in here with a PIN (people with a PIN who may
    /// ring up sales). 404 when this browser isn't a register.</summary>
    [HttpGet("register")]
    public async Task<ActionResult<RegisterLockDto>> Register()
    {
        if (await RegisterInfoAsync() is not { } register)
            return NotFound(new { error = "This browser isn't a register." });
        var cashiers = await approvals.PeopleWithAsync(OmniCard.Shared.Security.Permissions.SalesCounterSell);
        return new RegisterLockDto(register, cashiers.Select(p => new PinPersonDto(p.Id, p.Name)).ToList());
    }

    /// <summary>Signs in with a PIN, at a register only. The sign-in reaches only the counter.</summary>
    [HttpPost("pin-login")]
    public async Task<ActionResult<AuthStatusDto>> PinLogin([FromBody] PinLoginRequest request)
    {
        if (edition.IsPersonal) return NotFound(new { error = "Not available in this edition." });
        var device = registers.Active(await RegisterAuth.DeviceIdAsync(HttpContext));
        if (device is null)
            return StatusCode(403, new { error = "PINs work only on a register." });
        var check = users.CheckPin(request.UserId, request.Pin, DateTime.UtcNow);
        switch (check.Result)
        {
            case PinResult.NoPin:
                return BadRequest(new { error = "That person has no PIN. Sign in with a password." });
            case PinResult.Locked:
                return BadRequest(new { error = $"Too many wrong PINs. Try again in {PinPolicy.LockFor.TotalMinutes:0} minutes, or sign in with a password.", locked = true });
            case PinResult.Wrong:
                return BadRequest(new { error = $"Wrong PIN. {check.AttemptsLeft} tries left." });
        }
        var user = check.User!;
        if (!await permissions.HasPermissionAsync(user.Id, OmniCard.Shared.Security.Permissions.SalesCounterSell))
            return StatusCode(403, new { error = "You can't ring up sales, so a PIN can't sign you in." });

        await AppAuthGate.SignInWithPinAsync(HttpContext, user, device.Id);
        var perms = (await permissions.GetEffectiveAsync(user.Id)).OrderBy(p => p).ToList();
        return new AuthStatusDto(true, true, user.Username, user.IsAdmin || user.IsSystem, perms, edition.Edition.ToString())
        {
            PinSession = true,
            Register = ToInfo(device),
        };
    }

    private async Task<RegisterInfoDto?> RegisterInfoAsync()
    {
        if (edition.IsPersonal) return null;
        return registers.Active(await RegisterAuth.DeviceIdAsync(HttpContext)) is { } device ? ToInfo(device) : null;
    }

    private RegisterInfoDto ToInfo(OmniCard.Shared.Sales.RegisterDevice device) =>
        new(device.Id, device.Name, device.SiteId, counterSettings.Get().IdleLockMinutes);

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
        return new AuthStatusDto(!edition.IsPersonal, true, user.Username, user.IsAdmin || user.IsSystem, perms, edition.Edition.ToString())
        {
            Register = await RegisterInfoAsync(),
        };
    }

    [HttpPost("logout")]
    public async Task<ActionResult<AuthStatusDto>> Logout()
    {
        await AppAuthGate.SignOutAsync(HttpContext);
        return new AuthStatusDto(!edition.IsPersonal, false, Edition: edition.Edition.ToString()) { Register = await RegisterInfoAsync() };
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
