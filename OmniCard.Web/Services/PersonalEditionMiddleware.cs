using System.Net;
using System.Security.Claims;
using OmniCard.Web.Data;

namespace OmniCard.Web.Services;

/// <summary>
/// OmniCard Personal has no sign-in: every request from this PC is its owner. That is only safe for
/// requests the owner's own browser makes to this app, so <see cref="Guard"/> (first in the pipeline)
/// refuses everything else, and <see cref="SignIn"/> (after authentication) then signs the request in.
/// <list type="bullet">
/// <item>The caller must be this PC (loopback address) and must have asked for this PC by name
/// (<c>localhost</c>, <c>127.0.0.1</c>, <c>[::1]</c>): a website that points its own domain at
/// 127.0.0.1 (DNS rebinding) sends its own host name and is refused.</item>
/// <item>A browser request on behalf of another page (an <c>Origin</c> that isn't this app, or
/// <c>Sec-Fetch-Site</c> cross-site / same-site on a write) is refused, so another site can't make the
/// owner's browser post forms, upload files or open the scan hub's WebSocket here. Cookies (SameSite) don't
/// help: Personal needs none.</item>
/// </list>
/// <c>Personal:AllowedOrigins</c> lists extra origins to trust; in Development the Vite dev server
/// (<see cref="ViteDevOrigin"/>) is trusted too. Phone/LAN access is not offered in v1.
/// </summary>
public sealed class PersonalEditionMiddleware
{
    public const string AllowedOriginsKey = "Personal:AllowedOrigins";
    public const string ViteDevOrigin = "http://localhost:5173";

    private readonly IReadOnlySet<string> _allowedOrigins;
    private readonly UserService _users;
    private readonly ILogger<PersonalEditionMiddleware> _logger;
    private ClaimsPrincipal? _owner;

    public PersonalEditionMiddleware(IConfiguration configuration, IHostEnvironment environment, UserService users,
        ILogger<PersonalEditionMiddleware> logger)
    {
        var configured = configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [];
        _allowedOrigins = (environment.IsDevelopment() ? [.. configured, ViteDevOrigin] : configured)
            .Select(o => o.Trim().TrimEnd('/'))
            .Where(o => o.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _users = users;
        _logger = logger;
    }

    /// <summary>Refuses requests that didn't come from the owner's browser on this PC (see the class
    /// summary). Runs before static files, so it covers the SPA, the API, the hubs and /mcp.</summary>
    public async Task Guard(HttpContext context, Func<Task> next)
    {
        var refusal = Refusal(context.Request, context.Connection.RemoteIpAddress, _allowedOrigins);
        if (refusal is not null)
        {
            _logger.LogWarning("Refused {Method} {Path} from {Remote}: {Reason}",
                context.Request.Method, context.Request.Path, context.Connection.RemoteIpAddress, refusal);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsync("OmniCard Personal only answers its own pages on this computer.");
            return;
        }
        await next();
    }

    /// <summary>Signs a request that carries no sign-in in as the owner (the built-in system account).</summary>
    public async Task SignIn(HttpContext context, Func<Task> next)
    {
        if (!AppAuthGate.IsAuthenticated(context))
        {
            _owner ??= await LoadOwnerAsync();
            if (_owner is not null)
                context.User = _owner;
        }
        await next();
    }

    private async Task<ClaimsPrincipal?> LoadOwnerAsync()
    {
        var owner = await _users.FindSystemUserAsync();
        return owner is null ? null : AppAuthGate.CreatePrincipal(owner);
    }

    /// <summary>Why <paramref name="request"/> must be refused, or null when it may proceed.</summary>
    public static string? Refusal(HttpRequest request, IPAddress? remoteAddress, IReadOnlySet<string> allowedOrigins)
    {
        // In-process test hosts leave the address unset; Kestrel and IIS always set it.
        if (remoteAddress is not null && !IPAddress.IsLoopback(remoteAddress))
            return "not from this computer";
        if (!IsLoopbackHost(request.Host.Host))
            return $"host '{request.Host.Host}' is not this computer";

        var origin = request.Headers.Origin.ToString();
        if (origin.Length > 0)
        {
            var own = $"{request.Scheme}://{request.Host.Value}";
            if (!string.Equals(origin.TrimEnd('/'), own, StringComparison.OrdinalIgnoreCase) && !allowedOrigins.Contains(origin.TrimEnd('/')))
                return $"origin '{origin}' is another site";
        }
        else if (!IsSafeMethod(request.Method))
        {
            var site = request.Headers["Sec-Fetch-Site"].ToString();
            if (site is "cross-site" or "same-site")
                return $"{site} {request.Method}";
        }
        return null;
    }

    public static bool IsLoopbackHost(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        return IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
    }

    private static bool IsSafeMethod(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
}
