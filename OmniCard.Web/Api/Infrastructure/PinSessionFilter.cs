using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Api.Infrastructure;

/// <summary>Marks a controller or action as part of the counter's surface: reachable by a PIN sign-in.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class CounterSurfaceAttribute : Attribute;

/// <summary>
/// A PIN sign-in (made at a register) reaches only the counter: actions marked <see cref="CounterSurfaceAttribute"/>.
/// Anything else answers 403 with code <c>pinSession</c> (sign in with a password for it). A PIN sign-in whose
/// register has been revoked is signed out (401). Password sign-ins pass untouched.
/// </summary>
public sealed class PinSessionFilter(RegisterDeviceService registers) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (!AppAuthGate.IsPinSession(http)) return;

        if (registers.Active(AppAuthGate.PinRegisterId(http)) is null)
        {
            await AppAuthGate.SignOutAsync(http);
            context.Result = new UnauthorizedObjectResult(new { error = "This browser is no longer a register. Sign in again." });
            return;
        }
        if (context.ActionDescriptor.EndpointMetadata.OfType<CounterSurfaceAttribute>().Any())
            return;
        // The sign-in endpoints themselves (status, logout) aren't API controllers of the app.
        if (context.ActionDescriptor.RouteValues.TryGetValue("controller", out var c) && c == "Auth")
            return;
        context.Result = new ObjectResult(new { error = "Signed in with a PIN, you can only use the counter. Sign in with your password for this.", code = "pinSession" })
        {
            StatusCode = 403,
        };
    }
}
