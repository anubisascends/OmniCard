using System.Net;
using Microsoft.Extensions.Configuration;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

public class CatalogSourceRedirectTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    [Fact]
    public void Read_NothingSet_RedirectsNothing() =>
        Assert.Empty(CatalogSourceRedirect.Read(Config()));

    [Fact]
    public void Read_TcgCsv_MapsTheTcgCsvHost()
    {
        var targets = CatalogSourceRedirect.Read(Config(("CatalogSources:TcgCsv", "http://127.0.0.1:5057")));
        Assert.Equal(new Uri("http://127.0.0.1:5057"), Assert.Single(targets, t => t.Key == "tcgcsv.com").Value);
    }

    [Fact]
    public void Read_Psa_MapsPsasApi() =>
        Assert.Equal("api.psacard.com",
            Assert.Single(CatalogSourceRedirect.Read(Config(("CatalogSources:Psa", "http://127.0.0.1:5057")))).Key);

    [Theory]
    [InlineData("127.0.0.1:5057")]
    [InlineData("ftp://127.0.0.1")]
    [InlineData("not a url")]
    public void Read_NotAnHttpAddress_Throws(string value) =>
        Assert.Throws<InvalidOperationException>(() =>
            CatalogSourceRedirect.Read(Config(("CatalogSources:TcgCsv", value))));

    [Theory]
    [InlineData("http://127.0.0.1:5057", "http://127.0.0.1:5057/tcgplayer/3/groups")]
    [InlineData("http://127.0.0.1:5057/", "http://127.0.0.1:5057/tcgplayer/3/groups")]
    [InlineData("http://stub.local/tcgcsv/", "http://stub.local/tcgcsv/tcgplayer/3/groups")]
    public void Rewrite_KeepsPathAndQuery(string target, string expected) =>
        Assert.Equal(new Uri(expected + "?x=1"),
            CatalogSourceRedirect.Rewrite(new Uri("https://tcgcsv.com/tcgplayer/3/groups?x=1"), new Uri(target)));

    [Fact]
    public async Task Send_OnlyTheRedirectedHostMoves()
    {
        var seen = new List<Uri>();
        var handler = new CatalogSourceRedirect(new Dictionary<string, Uri>(StringComparer.OrdinalIgnoreCase)
        {
            ["tcgcsv.com"] = new("http://127.0.0.1:5057"),
        })
        {
            InnerHandler = new Recorder(seen),
        };
        using var client = new HttpClient(handler);

        await client.GetAsync("https://tcgcsv.com/tcgplayer/3/23237/products");
        await client.GetAsync("https://api.scryfall.com/sets");

        Assert.Equal(
            [new Uri("http://127.0.0.1:5057/tcgplayer/3/23237/products"), new Uri("https://api.scryfall.com/sets")],
            seen);
    }

    private sealed class Recorder(List<Uri> seen) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            seen.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
