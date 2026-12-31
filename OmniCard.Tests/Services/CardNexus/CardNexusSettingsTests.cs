using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Dashboard;
using static OmniCard.Tests.Services.CardNexus.CardNexusFixture;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>Settings ▸ CardNexus through its API: what is stored, what is shown, and what a test finds.</summary>
public sealed class CardNexusSettingsTests : IDisposable
{
    private readonly CardNexusFixture _f = new();
    private readonly CardNexusController _api;

    public CardNexusSettingsTests() => _api = new CardNexusController(_f.Settings)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { Request = { Scheme = "http", Host = new HostString("shop.example") } } },
    };

    public void Dispose() => _f.Dispose();

    private CardNexusSettingsDto Save(string? key = Key, string? secret = WebhookSecret, bool enabled = true, int polling = 5, int? siteId = null) =>
        _api.Save(new UpdateCardNexusSettingsRequest(key, secret, enabled, polling), siteId).Value!;

    private async Task<CardNexusConnectionTestResultDto> Test(int? siteId = null) => (await _api.Test(siteId)).Value!;

    private int AddSite(string name)
    {
        using var ctx = _f.Db();
        var site = new Site { Name = name };
        ctx.Sites.Add(site);
        ctx.SaveChanges();
        return site.Id;
    }

    [Fact]
    public void BeforeAnything_IsDisconnected_WithTheWebhookAddress()
    {
        var dto = _api.Get().Value!;
        Assert.Equal(("disconnected", false, false, 5), (dto.Connection, dto.HasApiKey, dto.HasWebhookSecret, dto.PollingIntervalMinutes));
        Assert.Equal("https://shop.example/api/webhooks/cardnexus", dto.WebhookUrl);
    }

    [Fact]
    public void Secrets_AreEncryptedInTheStore_AndOnlyShownMasked()
    {
        var saved = Save($"  {Key}\n");
        Assert.Equal(("cnk_live_••••1234", "whsec_••••9876"), (saved.MaskedApiKey, saved.MaskedWebhookSecret));
        Assert.True(saved.HasApiKey && saved.HasWebhookSecret);

        using var ctx = _f.Db();
        var row = Assert.Single(ctx.CardNexusSettings);
        foreach (var text in new[] { JsonSerializer.Serialize(row), JsonSerializer.Serialize(_api.Get().Value) })
        {
            Assert.DoesNotContain(Key, text);
            Assert.DoesNotContain(WebhookSecret, text);
        }
        var protector = new CardNexusSecretProtector(_f.Protection, NullLogger<CardNexusSecretProtector>.Instance);
        Assert.Equal(Key, protector.Unprotect(row.EncryptedApiKey));
        Assert.Equal(WebhookSecret, protector.Unprotect(row.EncryptedWebhookSecret));
        Assert.Contains("CardNexusSettings", DashboardSqlValidator.DeniedTables);
    }

    [Fact]
    public void ASecretThatIsntOne_IsRefused() =>
        Assert.IsType<BadRequestObjectResult>(_api.Save(new UpdateCardNexusSettingsRequest(null, "whsec_not base64", true, 5)).Result);

    [Theory]
    [InlineData("cnk_live_short", "cnk_live_••••")]
    [InlineData("abcdefghijklmnop", "••••mnop")]
    [InlineData(null, "••••")]
    public void Mask_ShowsLittleOrNothing(string? secret, string shown) => Assert.Equal(shown, CardNexusSecretProtector.Mask(secret));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("cnk_live_••••1234")]
    public async Task SavingWithoutSecrets_KeepsThem_AndWhatTheTestFound(string? blank)
    {
        _f.Http.Answer(HttpStatusCode.OK, Account);
        Save();
        await Test();

        var saved = Save(blank, blank, enabled: false, polling: 0);

        Assert.Equal((false, 0), (saved.IsEnabled, saved.PollingIntervalMinutes));
        Assert.Equal(("cnk_live_••••1234", "whsec_••••9876"), (saved.MaskedApiKey, saved.MaskedWebhookSecret));
        Assert.Equal(("connected", "EUR"), (saved.Connection, saved.SellerCurrency));
        await Test();
        Assert.Equal($"Bearer {Key}", _f.Http.Sent[^1].Authorization);
    }

    [Theory]
    [InlineData("two words", null, 5)]
    [InlineData("bad\r\nX-Header: 1", null, 5)]
    [InlineData("kéy", null, 5)]
    [InlineData(null, "two words", 5)]
    [InlineData(null, null, -1)]
    [InlineData(null, null, 241)]
    public void WhatCantBeRight_IsRefused_AndChangesNothing(string? key, string? secret, int polling)
    {
        Save();
        Assert.IsType<BadRequestObjectResult>(_api.Save(new UpdateCardNexusSettingsRequest(key, secret, false, polling)).Result);
        Assert.True(_api.Get().Value!.IsEnabled);
    }

    [Fact]
    public async Task ATest_KeepsWhoseAccountItIs()
    {
        _f.Http.Answer(HttpStatusCode.OK, Account);
        Save();
        var result = await Test();

        Assert.Equal((true, "ok", null), (result.Success, result.Status, result.Error));
        Assert.Equal(JsonSerializer.Serialize(_api.Get().Value), JsonSerializer.Serialize(result.Settings));
        var s = result.Settings;
        Assert.Equal(("connected", "65f3", "alphabay_cards", "EUR", true),
            (s.Connection, s.SellerAccountId, s.SellerUsername, s.SellerCurrency, s.ShippingManagedByCardNexus));
        Assert.Equal(["account:read", "inventory:read"], s.GrantedScopes);
        Assert.Contains("inventory:write", s.MissingScopes);
        Assert.DoesNotContain("inventory:read", s.MissingScopes);
        Assert.Equal(DateTimeKind.Utc, s.LastTestedAt!.Value.Kind);
    }

    [Fact]
    public void FullAccess_LacksNothing() => Assert.Empty(CardNexusScopes.Missing(["*"]));

    [Theory]
    [InlineData(401, "UNAUTHORIZED", "unauthorized")]
    [InlineData(403, "FORBIDDEN", "missingScope")]
    [InlineData(403, "API_ACCESS_DISABLED", "forbidden")]
    [InlineData(429, "TOO_MANY_REQUESTS", "rateLimited")]
    [InlineData(500, "INTERNAL_SERVER_ERROR", "failed")]
    public async Task ARefusedTest_SaysWhy(int status, string code, string expected)
    {
        _f.Http.Answer((HttpStatusCode)status, Error(code, status));
        Save();
        var result = await Test();
        Assert.Equal((false, expected, "error"), (result.Success, result.Status, result.Settings.Connection));
        Assert.Equal($"{code}: No. [req-1]", result.Error);
    }

    [Fact]
    public async Task WithoutAnAnswer_TheTestSaysUnreachable()
    {
        _f.Http.Fail();
        Save();
        Assert.Equal("unreachable", (await Test()).Status);
    }

    [Fact]
    public async Task WithoutAKey_ThereIsNothingToTest()
    {
        Assert.IsType<BadRequestObjectResult>((await _api.Test()).Result);
        Save(key: null);
        Assert.IsType<BadRequestObjectResult>((await _api.Test()).Result);
        Assert.Empty(_f.Http.Sent);
    }

    [Fact]
    public async Task ANewKey_ForgetsTheOldAccount_ButTheSameOneDoesnt()
    {
        _f.Http.Answer(HttpStatusCode.OK, Account);
        Save();
        await Test();
        Assert.Equal("connected", Save().Connection);
        var changed = Save("cnk_live_anotherAccount5555");
        Assert.Equal(("disconnected", null, null), (changed.Connection, changed.SellerAccountId, changed.LastTestedAt));
    }

    [Fact]
    public async Task AKeyChangedDuringTheTest_DoesntGetTheOldKeysAccount()
    {
        _f.Http.Answer(HttpStatusCode.OK, Account).BeforeAnswer = () => Save("cnk_live_anotherAccount5555");
        Save();
        Assert.IsType<BadRequestObjectResult>((await _api.Test()).Result);
        Assert.Null(_api.Get().Value!.SellerAccountId);
    }

    [Fact]
    public async Task AKeyThatCantBeDecrypted_AsksForItAgain()
    {
        Save();
        using (var ctx = _f.Db())
        {
            ctx.CardNexusSettings.Single().EncryptedApiKey = new EphemeralDataProtectionProvider().CreateProtector("x").Protect(Key);
            ctx.SaveChanges();
        }
        Assert.Equal("••••", _api.Get().Value!.MaskedApiKey);
        Assert.Equal("keyUnreadable", (await Test()).Status);
        Assert.Empty(_f.Http.Sent);
        Assert.Equal("cnk_live_••••1234", Save().MaskedApiKey);
    }

    [Fact]
    public void ASite_UsesTheStores_UntilItHasItsOwn()
    {
        var shop = AddSite("Shop");
        Assert.False(_api.Get(shop).Value!.UsesStoreSettings);
        Save();
        Assert.True(_api.Get(shop).Value!.UsesStoreSettings);
        Assert.False(_api.Get(shop).Value!.HasApiKey);

        var own = Save("cnk_live_shopAccount7777", null, siteId: shop);
        Assert.Equal((shop, "cnk_live_••••7777", false), (own.SiteId, own.MaskedApiKey, own.UsesStoreSettings));
        Assert.Equal("cnk_live_••••1234", _api.Get().Value!.MaskedApiKey);

        Assert.True(_api.Remove(shop).Value!.UsesStoreSettings);
        Assert.True(_api.Get().Value!.HasApiKey);
        Assert.IsType<NotFoundObjectResult>(_api.Save(new UpdateCardNexusSettingsRequest(Key, null, true, 5), 999).Result);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)] // the store's account is used there already
    public void DeletingASite_HandsItsAccountOn_UnlessOneIsUsedThere(bool storeHasOne, bool moves)
    {
        var shop = AddSite("Shop");
        if (storeHasOne) Save();
        Save("cnk_live_shopAccount7777", siteId: shop);

        Assert.True(new SiteService(_f.Factory, new SiteAccessService(_f.Factory)).Delete(shop, null));

        using var ctx = _f.Db();
        var row = Assert.Single(ctx.CardNexusSettings);
        Assert.Equal(moves ? Site.DefaultSiteId : null, row.SiteId);
    }
}
