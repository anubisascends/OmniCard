using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace OmniCard.Web.Services.PublicBrowse;

/// <summary>
/// The guard around everything the public browsing page serves to the internet:
/// <list type="bullet">
/// <item><c>/api/public/**</c>: GET and HEAD only, always anonymous (cookies and credentials are dropped, so an answer can
/// never depend on who asks), rate limited per client address, and errors without any detail;</item>
/// <item><c>/browse</c> and <c>/api/public/**</c>: Content-Security-Policy and the other security headers;</item>
/// <item><c>/card-images</c>: only names the image cache itself makes reach the file system.</item>
/// </list>
/// </summary>
public static partial class PublicBrowseSecurity
{
    public const string PagePath = "/browse";
    public const string ApiPath = "/api/public";
    /// <summary>Requests one client address may make to <see cref="ApiPath"/> in any minute.</summary>
    public const string RequestsPerMinuteKey = "PublicBrowse:RequestsPerMinute";
    public const int DefaultRequestsPerMinute = 120;

    private const string ShellFile = "/app/browse.html";
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>Styles are inline because the UI library writes its own style tags; card art may come from the games' CDNs.</summary>
    internal const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https:; font-src 'self'; "
        + "connect-src 'self'; object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public static IServiceCollection AddPublicBrowse(this IServiceCollection services)
    {
        services.AddSingleton<PublicBrowseService>();
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var permits = Math.Max(1, configuration.GetValue(RequestsPerMinuteKey, DefaultRequestsPerMinute));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetSlidingWindowLimiter(ClientKey(context.Connection.RemoteIpAddress), _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = permits,
                    Window = Window,
                    SegmentsPerWindow = 6,
                    QueueLimit = 0,
                }));
            options.OnRejected = async (rejected, _) =>
            {
                var wait = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : Window;
                rejected.HttpContext.Response.Headers.RetryAfter =
                    Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                await Problem(rejected.HttpContext, StatusCodes.Status429TooManyRequests);
            };
        });
        return services;
    }

    /// <summary>Call before authentication and static files.</summary>
    public static void UsePublicBrowse(this WebApplication app)
    {
        app.Use((context, next) => Guard(context, next, app.Logger));
        app.UseWhen(context => context.Request.Path.StartsWithSegments(ApiPath), branch => branch.UseRateLimiter());
    }

    private static async Task Guard(HttpContext context, RequestDelegate next, ILogger logger)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments(CardImageCacheService.RequestPath))
        {
            if (!IsCardImagePath(path.Value!))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            context.Response.Headers.XContentTypeOptions = "nosniff";
        }

        var isApi = path.StartsWithSegments(ApiPath);
        if (!isApi && !path.StartsWithSegments(PagePath) && !path.Equals(ShellFile, StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        SetHeaders(context.Response.Headers);
        if (!isApi)
        {
            await next(context);
            return;
        }

        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.Headers.Allow = "GET, HEAD";
            await Problem(context, StatusCodes.Status405MethodNotAllowed);
            return;
        }
        context.Request.Headers.Remove("Cookie");
        context.Request.Headers.Remove("Authorization");

        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The visitor left.
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            logger.LogError(ex, "Public browsing request failed: {Path} q={Query}", LogText(path.Value), LogText(context.Request.Query["q"]));
            context.Response.Clear();
            SetHeaders(context.Response.Headers);
            await Problem(context, StatusCodes.Status500InternalServerError);
        }
    }

    private static void SetHeaders(IHeaderDictionary headers)
    {
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    }

    /// <summary>A status and its standard title: never what went wrong inside.</summary>
    private static Task Problem(HttpContext context, int statusCode) =>
        Results.Problem(statusCode: statusCode).ExecuteAsync(context);

    /// <summary>Who a request counts for. A home IPv6 connection owns a whole /64, so that counts as one.</summary>
    internal static string ClientKey(IPAddress? address)
    {
        if (address is null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8))
            : address.ToString();
    }

    /// <summary>Visitor text made safe for a log line: no line breaks or other control characters, and not endless.</summary>
    internal static string LogText(string? text)
    {
        var clean = new string((text ?? "").Take(200).Where(c => !char.IsControl(c) && c is not ('\u2028' or '\u2029')).ToArray());
        return clean;
    }

    /// <summary>Exactly the addresses <see cref="CardImageCacheService.RelativePath"/> makes: game / hash . image type.</summary>
    internal static bool IsCardImagePath(string path) => CardImagePath().IsMatch(path);

    [GeneratedRegex(@"\A/card-images/[A-Za-z0-9_-]{1,40}/[A-Za-z0-9_-]{1,80}\.(jpg|jpeg|png|webp|gif)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CardImagePath();
}
