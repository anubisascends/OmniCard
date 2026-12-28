using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Slabs;
using OmniCard.Shared.Slabs;
using OmniCard.Tests.Fakes;
using OmniCard.Tests.Services.Slabs;
using OmniCard.Tests.Web.BuyLists;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Slabs;

namespace OmniCard.Tests.Web.Slabs;

/// <summary>The token never leaves the server and is encrypted on disk; look-up failures get their own answers.</summary>
public sealed class SlabsControllerTests : IDisposable
{
    private const string Token = "psa-token-ABCD1234";
    private readonly BuyListFixture _f = new();
    private readonly SlabTestData _data = new();
    private readonly FakeSlabProvider _psa = new();
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly WebCredentialStore _credentials;
    private readonly SlabsController _api;

    public SlabsControllerTests()
    {
        _credentials = new WebCredentialStore(_data, _protection);
        var verification = new SlabVerificationService(_f.Factory, [_psa], _data.Settings);
        _api = new SlabsController(verification, new SlabService(_f.Factory, verification, _f.Commits, TagRuleServices.Create(_f.Factory)),
            _data.Settings, _credentials, _f.Factory, [],
            new RequestSiteAccess(new HttpContextAccessor(), new SiteAccessService(_f.Factory), _f.Factory));
    }

    public void Dispose()
    {
        _f.Dispose();
        _data.Dispose();
    }

    [Fact]
    public void Token_IsEncryptedOnDisk_AndOnlyItsEndIsEverShown()
    {
        var saved = _api.SaveToken(new SlabTokenRequest($"  Bearer {Token}\n")).Value!;
        Assert.Equal((true, "••••••••1234"), (saved.Configured, saved.MaskedToken));
        Assert.Equal(saved, _api.GetSettings().Value);

        var files = Directory.GetFiles(_data.DataDirectory, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        Assert.All(files, f => Assert.DoesNotContain(Token, File.ReadAllText(f)));
        Assert.Equal(Token, new WebCredentialStore(_data, _protection).Get(PsaSlabVerificationProvider.TokenKey));

        Assert.Equal((false, null), (_api.DeleteToken().Value!.Configured, _api.GetSettings().Value!.MaskedToken));
        Assert.Null(_credentials.Get(PsaSlabVerificationProvider.TokenKey));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Bearer ")]
    [InlineData("two words")]
    [InlineData("bad\r\nX-Header: 1")]
    [InlineData("tokën-tokën-tokën")]
    public void Token_ThatCantBeOne_IsRefused(string token)
    {
        Assert.IsType<BadRequestObjectResult>(_api.SaveToken(new SlabTokenRequest(token)).Result);
        Assert.False(_api.GetSettings().Value!.Configured);
    }

    [Fact]
    public void AShortToken_ShowsNoneOfIt() =>
        Assert.Equal("••••••••", _api.SaveToken(new SlabTokenRequest("short")).Value!.MaskedToken);

    [Theory]
    [InlineData(null, "ok")]
    [InlineData(SlabVerificationError.Unauthorized, "unauthorized")]
    [InlineData(SlabVerificationError.Blocked, "blocked")]
    [InlineData(SlabVerificationError.RateLimited, "rateLimited")]
    [InlineData(SlabVerificationError.NotConfigured, "notConfigured")]
    [InlineData(SlabVerificationError.Unavailable, "unavailable")]
    public async Task Test_ReportsHowItWent(SlabVerificationError? error, string status)
    {
        if (error is { } e) _psa.Error = new SlabVerificationException(e, "why");
        Assert.Equal(status, (await _api.Test(default)).Value!.Status);
    }

    [Theory]
    [InlineData(SlabVerificationError.NotConfigured, 409)]
    [InlineData(SlabVerificationError.RateLimited, 429)]
    [InlineData(SlabVerificationError.Unauthorized, 502)] // never 401: the browser would think it is signed out
    [InlineData(SlabVerificationError.Blocked, 502)]
    [InlineData(SlabVerificationError.Unavailable, 502)]
    public async Task Verify_AFailure_HasItsOwnStatus(SlabVerificationError error, int status)
    {
        _psa.Error = new SlabVerificationException(error, "why");
        var result = await _api.Verify(new VerifySlabRequest { Company = "PSA", Code = "12345678" }, default);
        Assert.Equal(status, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task Verify_ReadsTheQrCode_AndPointsAtTheSlabAlreadyHere()
    {
        _psa.Certs["12345678"] = new SlabVerificationResult { CertNumber = "12345678", Grade = "10", CardName = "SOL RING", ItemStatus = "Deactivated" };
        var code = new VerifySlabRequest { Company = "PSA", Code = "https://www.psacard.com/cert/12345678" };
        var first = (await _api.Verify(code, default)).Value!;
        Assert.Equal(("12345678", true, false, null), (first.CertNumber, first.Found, first.FromCache, first.ExistingLotId));
        Assert.True(first.Cert!.StatusWarning);

        var added = Assert.IsType<AddSlabResultDto>(Assert.IsType<OkObjectResult>(_api.Add(new AddSlabRequest
        {
            ContainerId = _f.Box("Case"), Company = "PSA", CertNumber = "12345678", Game = "Mtg", Name = "Sol Ring",
        }).Result).Value);
        var again = (await _api.Verify(code, default)).Value!;
        Assert.Equal((true, added.LotId, "Sol Ring"), (again.FromCache, again.ExistingLotId, again.ExistingName));

        var unknown = (await _api.Verify(new VerifySlabRequest { Company = "PSA", Code = "99999999" }, default)).Value!;
        Assert.False(unknown.Found);
        Assert.IsType<BadRequestObjectResult>((await _api.Verify(new VerifySlabRequest { Company = "PSA", Code = "nope" }, default)).Result);
    }
}
