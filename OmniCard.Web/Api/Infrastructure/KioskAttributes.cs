using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using OmniCard.Shared.Kiosk;
using OmniCard.Web.Services.Kiosk;

namespace OmniCard.Web.Api.Infrastructure;

/// <summary>Requires an enrolled, unrevoked kiosk device (else 401 <c>not-enrolled</c>) and stashes it for the action
/// (<see cref="DeviceOf"/>).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class KioskDeviceAttribute : Attribute, IAsyncAuthorizationFilter
{
    private const string Item = "kiosk-device";

    public static KioskDevice DeviceOf(HttpContext http) => (KioskDevice)http.Items[Item]!;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var device = await KioskAuth.DeviceIdAsync(http) is int id
            ? http.RequestServices.GetRequiredService<KioskService>().GetActiveDevice(id)
            : null;
        if (device is null)
        {
            context.Result = new UnauthorizedObjectResult(new { error = "This device isn't set up as a kiosk.", code = "not-enrolled" });
            return;
        }
        http.Items[Item] = device;
    }
}

/// <summary>Requires a customer signed in on this kiosk (else 401 <c>signed-out</c>); goes with
/// <see cref="KioskDeviceAttribute"/>, which runs first. The action takes the customer from <see cref="SessionOf"/> only.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class KioskCustomerAttribute : Attribute, IAuthorizationFilter, IOrderedFilter
{
    private const string Item = "kiosk-customer";

    public int Order => 1;

    public static KioskCustomerSession SessionOf(HttpContext http) => (KioskCustomerSession)http.Items[Item]!;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var session = http.RequestServices.GetRequiredService<KioskCustomerService>()
            .Resolve(KioskDeviceAttribute.DeviceOf(http).Id, KioskCustomerCookie.Read(http));
        if (session is null)
        {
            context.Result = new UnauthorizedObjectResult(new { error = "You've been signed out.", code = "signed-out" });
            return;
        }
        http.Items[Item] = session;
    }
}

/// <summary>Nothing here may be kept by the browser or a proxy, errors included: it is one customer's data on a screen
/// others use next.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NoStoreAttribute : Attribute, IAuthorizationFilter, IOrderedFilter
{
    public int Order => int.MinValue;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        // Last, so nothing written on the way (the device cookie sliding) replaces it.
        context.HttpContext.Response.OnStarting(static state =>
        {
            var headers = ((HttpResponse)state).Headers;
            headers.CacheControl = "no-store";
            headers.Pragma = "no-cache";
            return Task.CompletedTask;
        }, context.HttpContext.Response);
    }
}

/// <summary>The cookie holding a signed-in kiosk customer's token: sent only to <c>/api/kiosk</c>, unreadable to scripts,
/// gone with the browser.</summary>
public static class KioskCustomerCookie
{
    public const string Name = "OmniCard.KioskCustomer";

    public static string? Read(HttpContext http) => http.Request.Cookies[Name];

    public static void Write(HttpContext http, string token) => http.Response.Cookies.Append(Name, token, Options(http));

    public static void Clear(HttpContext http) => http.Response.Cookies.Delete(Name, Options(http));

    private static CookieOptions Options(HttpContext http) => new()
    {
        Path = KioskAuth.CookiePath,
        HttpOnly = true,
        IsEssential = true,
        SameSite = SameSiteMode.Strict,
        Secure = http.Request.IsHttps,
    };
}
