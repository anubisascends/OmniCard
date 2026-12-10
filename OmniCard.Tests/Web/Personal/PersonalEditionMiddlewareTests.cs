using System.Net;
using Microsoft.AspNetCore.Http;
using OmniCard.Web.Data;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web.Personal;

public class PersonalEditionMiddlewareTests
{
    private static readonly IReadOnlySet<string> NoExtraOrigins = new HashSet<string>();

    private static HttpRequest Request(string method = "GET", string host = "localhost:5099", string? origin = null, string? fetchSite = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Scheme = "http";
        context.Request.Host = new HostString(host);
        if (origin is not null) context.Request.Headers.Origin = origin;
        if (fetchSite is not null) context.Request.Headers["Sec-Fetch-Site"] = fetchSite;
        return context.Request;
    }

    [Theory]
    [InlineData("localhost:5099")]
    [InlineData("127.0.0.1:5099")]
    [InlineData("[::1]:5099")]
    public void TheOwnersBrowser_OnThisPc_IsLetThrough(string host) =>
        Assert.Null(PersonalEditionMiddleware.Refusal(Request(host: host), IPAddress.Loopback, NoExtraOrigins));

    [Fact]
    public void AnotherComputer_IsRefused() =>
        Assert.NotNull(PersonalEditionMiddleware.Refusal(Request(), IPAddress.Parse("192.168.1.20"), NoExtraOrigins));

    [Theory]
    [InlineData("evil.example")]
    [InlineData("omnicard.local:5099")]
    [InlineData("192.168.1.5:5099")]
    public void AnotherHostName_IsRefused(string host) =>
        Assert.NotNull(PersonalEditionMiddleware.Refusal(Request(host: host), IPAddress.Loopback, NoExtraOrigins));

    [Fact]
    public void ThisAppsOwnOrigin_IsLetThrough() =>
        Assert.Null(PersonalEditionMiddleware.Refusal(Request("POST", origin: "http://localhost:5099"), IPAddress.Loopback, NoExtraOrigins));

    [Theory]
    [InlineData("POST", "https://evil.example")]
    [InlineData("GET", "https://evil.example")] // a WebSocket to the scan hub carries an Origin, CORS doesn't apply
    [InlineData("POST", "http://localhost:3000")] // another app on this PC
    [InlineData("POST", "null")]
    public void AnotherOrigin_IsRefused(string method, string origin) =>
        Assert.NotNull(PersonalEditionMiddleware.Refusal(Request(method, origin: origin), IPAddress.Loopback, NoExtraOrigins));

    [Fact]
    public void AnExtraTrustedOrigin_IsLetThrough() =>
        Assert.Null(PersonalEditionMiddleware.Refusal(Request("POST", origin: "http://localhost:5173/"), IPAddress.Loopback,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "http://localhost:5173" }));

    [Theory]
    [InlineData("cross-site")]
    [InlineData("same-site")]
    public void AWriteForAnotherSite_WithoutOrigin_IsRefused(string fetchSite) =>
        Assert.NotNull(PersonalEditionMiddleware.Refusal(Request("POST", fetchSite: fetchSite), IPAddress.Loopback, NoExtraOrigins));

    [Fact]
    public void ALinkFollowedFromAnotherSite_IsLetThrough() =>
        Assert.Null(PersonalEditionMiddleware.Refusal(Request("GET", fetchSite: "cross-site"), IPAddress.Loopback, NoExtraOrigins));

    [Fact]
    public void ALocalTool_WithoutBrowserHeaders_IsLetThrough() =>
        Assert.Null(PersonalEditionMiddleware.Refusal(Request("POST"), IPAddress.IPv6Loopback, NoExtraOrigins));

    [Fact]
    public void Personal_OffersEverythingButTheServerOnlyFeatures()
    {
        var personal = new AppEdition(Edition.Personal);
        var server = new AppEdition(Edition.Server);

        Assert.True(personal.Offers("collection.view"));
        Assert.False(personal.Offers("intake.buy"));
        Assert.False(personal.Offers("dashboard.sql"));
        Assert.True(server.Offers("intake.buy"));
    }
}
