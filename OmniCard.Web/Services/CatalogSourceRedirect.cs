namespace OmniCard.Web.Services;

/// <summary>
/// Sends the server's requests for a catalog source to another address: <c>CatalogSources:TcgCsv</c> =
/// <c>http://127.0.0.1:5057</c> makes every <c>https://tcgcsv.com/…</c> request go to that host instead,
/// same path and query. It exists for the browser tests, which update a catalog from a local stub of
/// TCGCSV (fixture JSON in <c>ClientApp/e2e/data/tcgcsv</c>) so they never reach the internet. Unset (the
/// normal case) it is not installed at all.
/// </summary>
public sealed class CatalogSourceRedirect(IReadOnlyDictionary<string, Uri> targets) : DelegatingHandler
{
    public const string SectionKey = "CatalogSources";

    /// <summary>The setting names under <see cref="SectionKey"/> and the hosts they replace.</summary>
    public static readonly IReadOnlyDictionary<string, string> Hosts =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["TcgCsv"] = "tcgcsv.com", ["Psa"] = "api.psacard.com",
            ["GoogleApi"] = "www.googleapis.com", ["GoogleToken"] = "oauth2.googleapis.com",
        };

    /// <summary>The configured redirects by host, or none. A value that isn't an absolute http(s) URL is an
    /// error: a test that meant to stay offline must not quietly reach the real source.</summary>
    public static IReadOnlyDictionary<string, Uri> Read(IConfiguration configuration)
    {
        var targets = new Dictionary<string, Uri>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, host) in Hosts)
        {
            var value = configuration[$"{SectionKey}:{name}"];
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                throw new InvalidOperationException($"{SectionKey}:{name} must be an http(s) address, not '{value}'.");
            targets[host] = uri;
        }
        return targets;
    }

    /// <summary>Where <paramref name="request"/> really goes: the target's scheme, host and port (and any
    /// base path) in front of the original path and query.</summary>
    public static Uri Rewrite(Uri request, Uri target)
    {
        var basePath = target.AbsolutePath.TrimEnd('/');
        return new UriBuilder(target.Scheme, target.Host, target.Port, basePath + request.AbsolutePath)
        {
            Query = request.Query.TrimStart('?'),
        }.Uri;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is { IsAbsoluteUri: true } uri && targets.TryGetValue(uri.Host, out var target))
            request.RequestUri = Rewrite(uri, target);
        return base.SendAsync(request, cancellationToken);
    }
}
