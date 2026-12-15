using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using OmniCard.Shared.Sales;

namespace OmniCard.Web.Services.Staff;

/// <summary>
/// The register cookie: a cookie scheme of its own (like <c>KioskAuth</c>), separate from the staff sign-in, naming
/// only the <see cref="RegisterDevice"/> this browser is. It signs nobody in; it only lets this browser show the PIN
/// pad, take PIN sign-ins and take a manager's PIN approval.
/// </summary>
public static class RegisterAuth
{
    public const string Scheme = "Register";

    /// <summary>A register stays one until it's revoked; the cookie slides, so a register in use never lapses.</summary>
    public static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(365);

    private const string DeviceClaim = "omnicard:register_device";

    public static void Configure(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = "OmniCard.Register";
        options.Cookie.Path = "/api";
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = CookieLifetime;
        options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    }

    /// <summary>The register id in the request's register cookie, or null when there is none.</summary>
    public static async Task<int?> DeviceIdAsync(HttpContext ctx)
    {
        var result = await ctx.AuthenticateAsync(Scheme);
        var raw = result.Succeeded ? result.Principal?.FindFirstValue(DeviceClaim) : null;
        return int.TryParse(raw, out var id) ? id : null;
    }

    public static Task SignInAsync(HttpContext ctx, RegisterDevice device)
    {
        var identity = new ClaimsIdentity([new Claim(DeviceClaim, device.Id.ToString()), new Claim(ClaimTypes.Name, device.Name)], Scheme);
        var props = new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.Add(CookieLifetime) };
        return ctx.SignInAsync(Scheme, new ClaimsPrincipal(identity), props);
    }

    public static Task SignOutAsync(HttpContext ctx) => ctx.SignOutAsync(Scheme);
}
