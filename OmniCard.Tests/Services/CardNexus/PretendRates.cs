using System.Net;
using System.Text;
using System.Web;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>The exchange rate service: every currency is worth <see cref="Rate"/> dollars.</summary>
internal sealed class PretendRates : HttpMessageHandler, IHttpClientFactory
{
    public decimal Rate { get; set; } = 1.1m;
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public List<string> Asked { get; } = [];
    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Asked.Add(request.RequestUri!.ToString());
        var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
        return Task.FromResult(new HttpResponseMessage(Status)
        {
            Content = new StringContent(FormattableString.Invariant(
                $$"""[{"date":"{{query["date"]}}","base":"{{query["base"]}}","quote":"USD","rate":{{Rate}}}]"""), Encoding.UTF8, "application/json"),
        });
    }
}
