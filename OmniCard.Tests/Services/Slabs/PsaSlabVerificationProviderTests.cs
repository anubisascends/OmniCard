using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Collection.Slabs;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Services.Ebay;

namespace OmniCard.Tests.Services.Slabs;

/// <summary>PSA's API with its replies made up here: what is sent, how a reply is read, and which failure is which.</summary>
public class PsaSlabVerificationProviderTests
{
    private const string Charizard = """
        {
          "PSACert": {
            "CertNumber": "12345678", "SpecID": 544027, "SpecNumber": "PK4", "LabelType": "LighthouseLabel",
            "ReverseBarCode": true, "Year": "1999", "Brand": "POKEMON GAME", "Category": "TCG Cards", "CardNumber": "4",
            "Subject": "CHARIZARD-HOLO", "Variety": "1ST EDITION", "IsPSADNA": false, "IsDualCert": false,
            "GradeDescription": "GEM MT", "CardGrade": "10", "TotalPopulation": 121, "TotalPopulationWithQualifier": 0,
            "PopulationHigher": 0, "ItemStatus": "Active"
          },
          "DNACert": null
        }
        """;

    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private readonly InMemoryCredentialStore _credentials = new();
    private readonly Psa _psa = new();

    private PsaSlabVerificationProvider Provider(string? token = "secret-token")
    {
        if (token is not null) _credentials.Set(PsaSlabVerificationProvider.TokenKey, token);
        return new PsaSlabVerificationProvider(_psa, _credentials, NullLogger<PsaSlabVerificationProvider>.Instance);
    }

    private static SlabVerificationResult? Read(string json, string cert = "12345678")
    {
        using var doc = JsonDocument.Parse(json);
        return PsaSlabVerificationProvider.ReadCert(doc.RootElement, cert, Now);
    }

    [Fact]
    public async Task Verify_AsksWithTheToken_AndReadsTheCertificate()
    {
        _psa.Reply(HttpStatusCode.OK, Charizard);

        var cert = (await Provider().VerifyCertAsync("12345678", default))!;

        var sent = Assert.Single(_psa.Requests);
        Assert.Equal("https://api.psacard.com/publicapi/cert/GetByCertNumber/12345678", sent.Url);
        Assert.Equal("bearer secret-token", sent.Authorization);
        Assert.Equal("OmniCard/1.0", sent.UserAgent);
        Assert.Equal((GradingCompany.Psa, "12345678", "10", "GEM MT 10"), (cert.Company, cert.CertNumber, cert.Grade, cert.GradeDescription));
        Assert.Equal(("CHARIZARD-HOLO", "POKEMON GAME", "1999", "4", "1ST EDITION"), (cert.CardName, cert.SetName, cert.Year, cert.CardNumber, cert.Variety));
        Assert.Equal((544027, 121, 0, "Active", "LighthouseLabel"), (cert.SpecId, cert.TotalPopulation, cert.PopulationHigher, cert.ItemStatus, cert.LabelType));
        Assert.False(cert.HasStatusWarning);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, SlabVerificationError.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, SlabVerificationError.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests, SlabVerificationError.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, SlabVerificationError.Unavailable)]
    public async Task Verify_SaysWhatWentWrong(HttpStatusCode status, SlabVerificationError expected)
    {
        _psa.Reply(status, "{}");
        var ex = await Assert.ThrowsAsync<SlabVerificationException>(() => Provider().VerifyCertAsync("12345678", default));
        Assert.Equal(expected, ex.Error);
        Assert.DoesNotContain("secret-token", ex.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"Message":"Authorization has been denied for this request."}""", "HTTP 401: Authorization has been denied for this request.")]
    [InlineData(HttpStatusCode.Forbidden, """{"ServerMessage":"No access for secret-token"}""", "HTTP 403: No access for •••")]
    [InlineData(HttpStatusCode.TooManyRequests, "\"API calls quota exceeded!\"", "HTTP 429: API calls quota exceeded!")]
    [InlineData(HttpStatusCode.InternalServerError, "", "HTTP 500")]
    public async Task Verify_ARefusal_CarriesWhatPsaAnswered_WithoutTheToken(HttpStatusCode status, string body, string detail)
    {
        _psa.Reply(status, body);
        Assert.Equal(detail, (await Assert.ThrowsAsync<SlabVerificationException>(() => Provider().VerifyCertAsync("12345678", default))).Detail);
    }

    [Fact]
    public async Task Verify_AWebPageInsteadOfTheApi_IsBlocked_NotABadToken()
    {
        _psa.Reply(HttpStatusCode.Forbidden, "<html>Attention Required!</html>", "text/html");
        var ex = await Assert.ThrowsAsync<SlabVerificationException>(() => Provider().VerifyCertAsync("12345678", default));
        Assert.Equal((SlabVerificationError.Blocked, "HTTP 403 (a web page, not PSA's API)"), (ex.Error, ex.Detail));
    }

    [Theory]
    [InlineData("abc-123")]
    [InlineData("  abc-123\r\n")]
    [InlineData("\"abc-123\"")]
    [InlineData("bearer  abc-123")]
    [InlineData("\"Bearer abc-123\"")]
    [InlineData("Authorization: Bearer abc-123")]
    public async Task ASavedToken_IsSentWithoutWhatWasPastedAroundIt(string saved)
    {
        _psa.Reply(HttpStatusCode.OK, Charizard);
        await Provider(saved).VerifyCertAsync("12345678", default);
        Assert.Equal("bearer abc-123", Assert.Single(_psa.Requests).Authorization);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("Bearer ")]
    [InlineData("\"\"")]
    public void CleanToken_WithNoTokenInIt_IsEmpty(string? pasted) =>
        Assert.Equal("", PsaSlabVerificationProvider.CleanToken(pasted));

    [Fact]
    public async Task Verify_ANetworkFailureOrNonsense_IsUnavailable()
    {
        _psa.Fail(new HttpRequestException("no route"));
        Assert.Equal(SlabVerificationError.Unavailable,
            (await Assert.ThrowsAsync<SlabVerificationException>(() => Provider().VerifyCertAsync("12345678", default))).Error);
        _psa.Reply(HttpStatusCode.OK, "<html>maintenance</html>");
        Assert.Equal(SlabVerificationError.Unavailable,
            (await Assert.ThrowsAsync<SlabVerificationException>(() => Provider().VerifyCertAsync("12345678", default))).Error);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.NoContent, "")]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.OK, """{"IsValidRequest":true,"ServerMessage":"No data found"}""")]
    [InlineData(HttpStatusCode.OK, """{"PSACert":{"CertNumber":null},"DNACert":null}""")]
    public async Task Verify_AnUnknownCertificate_IsNull(HttpStatusCode status, string body)
    {
        _psa.Reply(status, body);
        Assert.Null(await Provider().VerifyCertAsync("12345678", default));
    }

    [Fact]
    public async Task WithoutAToken_NothingIsSent()
    {
        var psa = Provider(token: null);
        Assert.False(psa.IsConfigured);
        Assert.Equal(SlabVerificationError.NotConfigured,
            (await Assert.ThrowsAsync<SlabVerificationException>(() => psa.VerifyCertAsync("12345678", default))).Error);
        Assert.Empty(_psa.Requests);
    }

    [Theory]
    [InlineData("GEM MT 10", "GEM MT", "10", "GEM MT 10")]
    [InlineData("10", "GEM MT", "10", "GEM MT 10")]
    [InlineData("MINT 9.5", null, "9.5", "MINT 9.5")]
    [InlineData("8", null, "8", "8")]
    [InlineData("AUTHENTIC", "Authentic Altered", "AUTHENTIC", "Authentic Altered")]
    public void ReadCert_SplitsTheGradeFromItsWording(string cardGrade, string? wording, string grade, string description)
    {
        var cert = Read(JsonSerializer.Serialize(new { PSACert = new { CertNumber = "1", CardGrade = cardGrade, GradeDescription = wording } }))!;
        Assert.Equal((grade, description), (cert.Grade, cert.GradeDescription));
    }

    [Fact]
    public void ReadCert_AnAutographCertificate_IsAuthentic()
    {
        var cert = Read("""{"PSACert":null,"DNACert":{"CertNumber":"9","ItemDescription":"SIGNED CARD","AuthenticationResult":"Authentic","SignatureGrade":"9"}}""")!;
        Assert.Equal(("Authentic", "SIGNED CARD", "9", true), (cert.Grade, cert.CardName, cert.AutographGrade, cert.IsPsaDna));
    }

    [Fact]
    public void ReadCert_AQuotaMessageInA200_IsTheRateLimit() =>
        Assert.Equal(SlabVerificationError.RateLimited, Assert.Throws<SlabVerificationException>(() =>
            Read("""{"IsValidRequest":false,"ServerMessage":"API calls quota exceeded"}""")).Error);

    [Fact]
    public async Task Images_ComeFrontFirst_HttpsOnly()
    {
        _psa.Reply(HttpStatusCode.OK, """
            [{"IsFrontImage":false,"ImageURL":"https://img.example/back.jpg"},
             {"IsFrontImage":true,"ImageURL":"https://img.example/front.jpg"},
             {"IsFrontImage":true,"ImageURL":"javascript:alert(1)"},{"ImageURL":"http://img.example/plain.jpg"}]
            """);
        Assert.Equal(["https://img.example/front.jpg", "https://img.example/back.jpg"], await Provider().GetImageUrlsAsync("12345678", default));
        Assert.EndsWith("/GetImagesByCertNumber/12345678", Assert.Single(_psa.Requests).Url);
    }

    private sealed class Psa : HttpMessageHandler, IHttpClientFactory
    {
        private Func<HttpResponseMessage> _next = () => new HttpResponseMessage(HttpStatusCode.OK);
        public List<(string Url, string? Authorization, string UserAgent)> Requests { get; } = [];
        public void Reply(HttpStatusCode status, string body, string contentType = "application/json") =>
            _next = () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, contentType) };
        public void Fail(Exception ex) => _next = () => throw ex;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), request.Headers.UserAgent.ToString()));
            return Task.FromResult(_next());
        }
    }
}
