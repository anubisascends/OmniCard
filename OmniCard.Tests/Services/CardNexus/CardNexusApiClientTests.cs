using System.Net;
using System.Text.Json;
using OmniCard.CardNexus;
using static OmniCard.Tests.Services.CardNexus.CardNexusFixture;

namespace OmniCard.Tests.Services.CardNexus;

public sealed class CardNexusApiClientTests : IDisposable
{
    private readonly CardNexusFixture _f = new();
    public void Dispose() => _f.Dispose();

    private Task<JsonElement> Send(HttpMethod method, bool honoursKey = false, string? key = null) =>
        _f.Api.SendAsync<JsonElement>(Key, method, "inventory", method == HttpMethod.Get ? null : new { quantity = 2 }, key, honoursKey);

    [Fact]
    public async Task Account_IsReadWithTheKey()
    {
        _f.Http.Answer(HttpStatusCode.OK, Account);
        var account = await _f.Api.GetAccountAsync(Key);

        Assert.Equal(("65f3", "alphabay_cards"), (account.Id, account.Username));
        Assert.Equal(new CardNexusSeller("EUR", true), account.Seller);
        Assert.Equal(["account:read", "inventory:read"], account.Scopes);
        var sent = Assert.Single(_f.Http.Sent);
        Assert.Equal((HttpMethod.Get, "https://cardnexus.test/v1/account/me", $"Bearer {Key}", null, null), sent);
    }

    [Fact]
    public async Task Account_OfABuyer_HasNoSeller()
    {
        _f.Http.Answer(HttpStatusCode.OK, """{"id":"1","username":"","seller":null,"scopes":["*"]}""");
        Assert.Null((await _f.Api.GetAccountAsync(Key)).Seller);
    }

    [Theory]
    [InlineData("<html>Sign in to the Wi-Fi</html>")]
    [InlineData("{}")]
    [InlineData("null")]
    public async Task AnAnswerThatIsntCardNexuss_IsAnError(string body)
    {
        _f.Http.Answer(HttpStatusCode.OK, body);
        var ex = await Assert.ThrowsAsync<CardNexusApiException>(() => _f.Api.GetAccountAsync(Key));
        Assert.Equal(CardNexusApiException.BadResponse, ex.Code);
    }

    [Fact]
    public async Task AnError_IsReadFromItsBody_AndNotRetried()
    {
        _f.Http.Answer(HttpStatusCode.Forbidden, Error("FORBIDDEN", 403, "Missing scopes", """{"required":["account:read"],"granted":[]}"""));
        var ex = await Assert.ThrowsAsync<CardNexusApiException>(() => _f.Api.GetAccountAsync(Key));

        Assert.Equal(("FORBIDDEN", HttpStatusCode.Forbidden, "Missing scopes", "req-1"), (ex.Code, ex.Status, ex.Message, ex.RequestId));
        Assert.Equal(["account:read"], ex.RequiredScopes);
        Assert.Single(_f.Http.Sent);
    }

    [Fact]
    public async Task AnErrorPage_StillGivesTheStatus()
    {
        _f.Http.Answer(HttpStatusCode.NotFound, "<html>");
        var ex = await Assert.ThrowsAsync<CardNexusApiException>(() => _f.Api.GetAccountAsync(Key));
        Assert.Equal((CardNexusApiException.BadResponse, HttpStatusCode.NotFound), (ex.Code, ex.Status));
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")] // a refused call did nothing, so any may be sent again
    public async Task ARateLimit_IsWaitedForAndTriedAgain(string method)
    {
        _f.Http.Answer(HttpStatusCode.TooManyRequests, Error("TOO_MANY_REQUESTS", 429), "0").Answer(HttpStatusCode.OK, "{}");
        await Send(new HttpMethod(method));
        Assert.Equal(2, _f.Http.Sent.Count);
    }

    [Fact]
    public async Task RetryAfter_IsHonoured()
    {
        _f.Http.Answer(HttpStatusCode.TooManyRequests, Error("TOO_MANY_REQUESTS", 429), "1").Answer(HttpStatusCode.OK, "{}");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Send(HttpMethod.Get);
        Assert.True(watch.Elapsed >= TimeSpan.FromMilliseconds(900), $"waited {watch.Elapsed}");
    }

    [Fact]
    public async Task ALongWait_IsLeftToTheCaller()
    {
        _f.Http.Answer(HttpStatusCode.TooManyRequests, Error("TOO_MANY_REQUESTS", 429), "1800");
        var ex = await Assert.ThrowsAsync<CardNexusApiException>(() => Send(HttpMethod.Get));
        Assert.Equal(TimeSpan.FromMinutes(30), ex.RetryAfter);
        Assert.Single(_f.Http.Sent);
    }

    [Fact]
    public async Task ARateLimitThatStays_GivesUp()
    {
        _f.Http.Answer(HttpStatusCode.TooManyRequests, Error("TOO_MANY_REQUESTS", 429));
        var ex = await Assert.ThrowsAsync<CardNexusApiException>(() => Send(HttpMethod.Get));
        Assert.Equal("TOO_MANY_REQUESTS", ex.Code);
        Assert.Equal(4, _f.Http.Sent.Count);
    }

    [Theory]
    [InlineData("GET", false, 2)]
    [InlineData("POST", true, 2)]
    [InlineData("POST", false, 1)] // the endpoint may have done it: twice would be worse than an error
    [InlineData("PATCH", false, 1)]
    public async Task AfterALostConnection_OnlyWhatIsSafeIsRepeated(string method, bool honoursKey, int sent)
    {
        _f.Http.Fail().Answer(HttpStatusCode.OK, "{}");
        var call = Send(new HttpMethod(method), honoursKey);
        if (sent == 1) Assert.Equal(CardNexusApiException.Unreachable, (await Assert.ThrowsAsync<CardNexusApiException>(() => call)).Code);
        else await call;
        Assert.Equal(sent, _f.Http.Sent.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, null, true, 2)]
    [InlineData(HttpStatusCode.BadGateway, null, false, 1)]
    [InlineData(HttpStatusCode.Conflict, "0", true, 2)] // the first try is still running
    [InlineData(HttpStatusCode.Conflict, null, true, 1)] // a real conflict
    public async Task ARefusedWrite_IsRepeatedOnlyWhenSafe(HttpStatusCode status, string? retryAfter, bool honoursKey, int sent)
    {
        _f.Http.Answer(status, Error("X", (int)status), retryAfter).Answer(HttpStatusCode.OK, "{}");
        var call = Send(HttpMethod.Post, honoursKey);
        if (sent == 1) await Assert.ThrowsAsync<CardNexusApiException>(() => call);
        else await call;
        Assert.Equal(sent, _f.Http.Sent.Count);
    }

    [Fact]
    public async Task Retries_KeepTheIdempotencyKeyAndBody_AndEachCallGetsItsOwn()
    {
        _f.Http.Answer(HttpStatusCode.ServiceUnavailable, "{}").Answer(HttpStatusCode.OK, "{}");
        await Send(HttpMethod.Post, honoursKey: true);
        await Send(HttpMethod.Patch);
        await Send(HttpMethod.Post, key: "order-7");

        var keys = _f.Http.Sent.Select(s => s.IdempotencyKey).ToList();
        Assert.All(_f.Http.Sent, s => Assert.Equal("""{"quantity":2}""", s.Body));
        Assert.NotNull(keys[0]);
        Assert.Equal(keys[0], keys[1]);
        Assert.NotNull(keys[2]);
        Assert.NotEqual(keys[0], keys[2]);
        Assert.Equal("order-7", keys[3]);
    }

    [Fact]
    public async Task ACancelledCall_IsCancelled_NotUnreachable()
    {
        using var stop = new CancellationTokenSource();
        _f.Http.BeforeAnswer = stop.Cancel;
        _f.Http.Fail();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _f.Api.GetAccountAsync(Key, stop.Token));
    }
}
