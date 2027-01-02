using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Notifications;
using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;
using static OmniCard.Tests.Services.CardNexus.CardNexusFixture;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>Balance, statements and buyers' offers (issue #348), over a pretend CardNexus.</summary>
public sealed class CardNexusMoneyTests : IDisposable
{
    private static readonly AuditActor Clerk = new(null, "clerk");

    private readonly CardNexusFixture _f = new();
    private readonly Clock _clock = new();
    private readonly CardNexusFinance _finance;
    private readonly CardNexusOffers _offers;

    // The pretend CardNexus.
    private readonly Dictionary<string, JsonObject> _made = [];
    private readonly HashSet<string> _forbidden = [];
    private decimal _available = 100m;
    private DateTime _balanceAt = new(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    private string _statementStatus = "completed";
    /// <summary>Happens on CardNexus just before the next answer to an offer.</summary>
    private Action? _meanwhile;
    private bool _loseAnswer, _offersDown;

    private sealed class Clock : TimeProvider
    {
        public DateTime Now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
    }

    public CardNexusMoneyTests()
    {
        _finance = new CardNexusFinance(_f.Api, _f.Settings, _f.Factory, _clock, NullLogger<CardNexusFinance>.Instance);
        _offers = new CardNexusOffers(_f.Api, _f.Settings, _f.Factory, _clock, NullLogger<CardNexusOffers>.Instance);
        _f.Http.Respond = Answer;
        _f.Settings.Save(null, Key, WebhookSecret, true, 5);
    }

    public void Dispose() => _f.Dispose();

    private static JsonObject Money(decimal amount) => new() { ["amount"] = amount, ["currency"] = "EUR" };

    private (HttpStatusCode, string) Answer(HttpRequestMessage request)
    {
        (HttpStatusCode, string) Ok(JsonNode node) => (HttpStatusCode.OK, node.ToJsonString());
        (HttpStatusCode, string) No(string code, int status, string data = "{}") => ((HttpStatusCode)status, Error(code, status, data: data));
        var url = request.RequestUri!;
        if (!url.AbsolutePath.StartsWith("/v1/")) return (HttpStatusCode.OK, "the file");
        var path = $"{request.Method} {url.AbsolutePath["/v1/".Length..]}";
        var scope = path.Contains("offers") ? "offers:read" : path.Contains("sales/") ? "sales:read" : "financial:read";
        if (_forbidden.Contains(scope)) return No("FORBIDDEN", 403, $$"""{"required":["{{scope}}"]}""");
        if (_offersDown && path.Contains("offers")) return (HttpStatusCode.BadGateway, "");
        switch (path)
        {
            case "GET account/balance":
                return Ok(new JsonObject { ["available"] = Money(_available), ["pending"] = Money(20m), ["updatedAt"] = _balanceAt });
            case "GET sales/stats":
                return Ok(new JsonObject
                {
                    ["currency"] = "EUR", ["awaitingShipment"] = new JsonObject { ["count"] = 2, ["value"] = Money(30m) },
                    ["shipped"] = new JsonObject { ["count"] = 1, ["value"] = Money(12.5m) }, ["actionRequired"] = 2, ["pendingFunds"] = Money(9m),
                    ["unreadConversations"] = new JsonObject(),
                });
            case "GET sales/report":
                return Ok(new JsonObject
                {
                    ["currency"] = "EUR", ["interval"] = "none",
                    ["period"] = new JsonObject { ["from"] = "2026-12-02", ["to"] = "2027-01-01", ["timeZone"] = "Europe/Paris" },
                    ["totals"] = new JsonObject
                    {
                        ["orders"] = 4, ["cards"] = 9, ["revenue"] = Money(90m), ["refunded"] = Money(5m), ["sellerFees"] = Money(4.5m),
                        ["net"] = Money(80.5m), ["itemSales"] = Money(80m), ["shipping"] = Money(10m), ["cancelledOrders"] = 1,
                    },
                });
            case "GET financial/monthly-reports":
                return Ok(new JsonObject
                {
                    ["data"] = new JsonArray(new JsonObject
                    {
                        ["id"] = "rep-12", ["period"] = new JsonObject { ["year"] = 2026, ["month"] = 12 }, ["status"] = _statementStatus,
                        ["sellerFees"] = Money(4.5m), ["orderCount"] = 4, ["purchaseCount"] = 0, ["hasInvoice"] = true, ["hasCsv"] = true,
                        ["createdAt"] = "2027-01-01T03:00:00Z",
                    }),
                    ["webUrl"] = "https://cardnexus.test",
                });
            case "GET financial/monthly-reports/rep-12/download":
                return _statementStatus == "completed"
                    ? Ok(new JsonObject { ["url"] = $"https://files.cardnexus.test/{Guid.NewGuid():N}", ["filename"] = "x", ["expiresAt"] = _clock.Now })
                    : No("REPORT_NOT_READY", 409);
            case "GET offers":
                var wanted = url.Query.TrimStart('?').Split('&').Where(p => p.StartsWith("status=")).Select(p => p[7..]).ToList();
                return Ok(new JsonObject
                {
                    ["data"] = new JsonArray(_made.Values.Where(o => wanted.Count == 0 || wanted.Contains((string)o["status"]!))
                        .Select(o => { var c = (JsonObject)o.DeepClone(); c.Remove("items"); c.Remove("proposals"); return (JsonNode)c; }).ToArray()),
                    ["pagination"] = new JsonObject { ["nextCursor"] = null },
                });
        }
        var parts = path.Split(' ', '/');
        if (parts[1] != "offers" || !_made.TryGetValue(parts[2], out var offer)) return No("NOT_FOUND", 404);
        if (parts.Length == 3) return Ok(offer);
        _meanwhile?.Invoke();
        _meanwhile = null;
        var body = JsonNode.Parse(_f.Http.Sent[^1].Body!)!;
        if (parts[3] != "cancel" && (string?)body["proposalId"] != (string?)offer["currentProposal"]!["id"]) return No("CONFLICT", 409);
        switch (parts[3])
        {
            case "accept":
                Close(offer, "accepted");
                offer["expiresAt"] = _clock.Now.AddHours(48);
                break;
            case "decline": Close(offer, "declined"); break;
            case "cancel": Close(offer, "cancelled"); break;
            case "counter": Propose(offer, "seller", (decimal)body["total"]!["amount"]!); break;
        }
        return _loseAnswer ? (HttpStatusCode.BadGateway, "") : Ok(offer);
    }

    private void Close(JsonObject offer, string status)
    {
        offer["status"] = status;
        offer["awaitingResponseFrom"] = null;
        offer["actions"] = new JsonArray();
        offer["updatedAt"] = _clock.Now = _clock.Now.AddSeconds(1);
    }

    private void Propose(JsonObject offer, string by, decimal total)
    {
        var id = $"p{offer["proposals"]!.AsArray().Count + 1}";
        var other = by == "buyer" ? "seller" : "buyer";
        offer["currentProposal"] = new JsonObject { ["id"] = id, ["authorRole"] = by, ["total"] = Money(total), ["createdAt"] = _clock.Now };
        offer["proposals"]!.AsArray().Add(new JsonObject
        {
            ["id"] = id, ["authorRole"] = by, ["total"] = Money(total), ["createdAt"] = _clock.Now, ["status"] = "pending",
            ["items"] = new JsonArray(new JsonObject { ["listingId"] = "line-1", ["offeredUnitPrice"] = Money(total / 2) }),
        });
        offer["status"] = id == "p1" ? "pending" : "countered";
        offer["awaitingResponseFrom"] = other;
        offer["actions"] = new JsonArray((by == "buyer" ? new[] { "accept", "decline", "counter", "cancel" } : ["cancel"])
            .Select(a => (JsonNode)new JsonObject { ["id"] = a, ["method"] = "POST", ["path"] = "/" }).ToArray());
        offer["updatedAt"] = _clock.Now = _clock.Now.AddSeconds(1);
    }

    private JsonObject Offer(string id = "o1", decimal total = 30m)
    {
        var offer = new JsonObject
        {
            ["id"] = id, ["status"] = "pending", ["viewerRole"] = "seller", ["buyer"] = new JsonObject { ["id"] = "b", ["username"] = "bella" },
            ["itemCount"] = 1, ["totalQuantity"] = 2, ["originalTotal"] = Money(40m), ["buyerProposalCount"] = 1, ["voidReason"] = null,
            ["createdAt"] = _clock.Now, ["updatedAt"] = _clock.Now, ["expiresAt"] = null, ["proposals"] = new JsonArray(),
            ["items"] = new JsonArray(new JsonObject
            {
                ["listingId"] = "line-1", ["productId"] = 1, ["productName"] = "Sol Ring", ["imageUrl"] = null, ["quantity"] = 2, ["originalUnitPrice"] = Money(20m),
            }),
        };
        Propose(offer, "buyer", total);
        return _made[id] = offer;
    }

    private CardNexusSettings Account => _f.Settings.Get(null)!;

    private CardNexusOffer Row(string id = "o1")
    {
        using var ctx = _f.Db();
        return ctx.CardNexusOffers.AsNoTracking().Include(o => o.Lines).Single(o => o.OfferId == id);
    }

    private List<string> Notified()
    {
        using var ctx = _f.Db();
        return ctx.Notifications.OrderBy(n => n.Id).Select(n => n.Kind).ToList();
    }

    private static JsonElement Webhook(string type, object data, string? role = null) =>
        JsonSerializer.SerializeToElement(new { type, eventId = Guid.NewGuid().ToString(), recipientRole = role, data });

    private int Posts(string action) => _f.Http.Sent.Count(s => s.Method == HttpMethod.Post && s.Url.EndsWith("/" + action));

    // ── Money ──

    [Fact]
    public async Task ASync_KeepsTheBalanceTheSalesUnderWayAndTheStatements()
    {
        Assert.Null(await _finance.SyncAsync(Account));
        Assert.Null(await _finance.SyncAsync(Account)); // changes, never adds
        using var ctx = _f.Db();
        var b = Assert.Single(ctx.CardNexusBalances);
        Assert.Equal((100m, 20m, "EUR", 2, 30m, 1, 12.5m, 9m),
            (b.Available, b.Pending, b.Currency, b.AwaitingShipmentCount, b.AwaitingShipmentValue, b.ShippedCount, b.ShippedValue, b.PendingFunds));
        var s = Assert.Single(ctx.CardNexusMonthlyReports);
        Assert.Equal((2026, 12, "completed", 4.5m, "EUR", 4, true), (s.Year, s.Month, s.Status, s.SellerFees, s.Currency, s.OrderCount, s.HasCsv));
        Assert.Equal((_clock.Now, null, null), (Account.LastFinanceSyncAt, Account.LastFinanceSyncError, Account.FinanceMissingScopes));
    }

    [Fact]
    public async Task ItRunsByItself_EverySixHours()
    {
        await _finance.RunDueAsync();
        var calls = _f.Http.Sent.Count;
        _clock.Now = _clock.Now.AddHours(5);
        await _finance.RunDueAsync();
        Assert.Equal(calls, _f.Http.Sent.Count);
        _clock.Now = _clock.Now.AddHours(1);
        await _finance.RunDueAsync();
        Assert.Equal(calls * 2, _f.Http.Sent.Count);
    }

    [Fact]
    public async Task ABalanceWebhook_BringsTheBalance_AndAnOlderOneChangesNothing()
    {
        Assert.True(_finance.Accept(Account, Webhook("balance.updated", new { available = new { amount = 7.5, currency = "EUR" }, pending = new { amount = 1, currency = "EUR" }, updatedAt = "2027-01-01T11:00:00Z" })));
        Assert.True(_finance.Accept(Account, Webhook("balance.updated", new { available = new { amount = 3, currency = "EUR" }, pending = new { amount = 0, currency = "EUR" }, updatedAt = "2027-01-01T10:30:00Z" })));
        Assert.True(_finance.Accept(Account, Webhook("balance.updated", new { nonsense = true })));
        Assert.False(_finance.Accept(Account, Webhook("order.created", new { })));
        using (var ctx = _f.Db()) Assert.Equal((7.5m, 1m), (ctx.CardNexusBalances.Single().Available, ctx.CardNexusBalances.Single().Pending));
        Assert.Empty(_f.Http.Sent);
        await _finance.SyncAsync(Account); // read at 10:00: older still
        using (var ctx = _f.Db()) Assert.Equal(7.5m, ctx.CardNexusBalances.Single().Available);
    }

    [Fact]
    public async Task WithoutTheFinancialScope_TheRestStillWorks_AndTheScopeIsNamed()
    {
        _forbidden.Add("financial:read");
        Assert.Null(await _finance.SyncAsync(Account));
        Assert.Equal(("financial:read", null), (Account.FinanceMissingScopes, Account.LastFinanceSyncError));
        using (var ctx = _f.Db())
            Assert.Equal((null, 2, 0), (ctx.CardNexusBalances.Single().Available, ctx.CardNexusBalances.Single().AwaitingShipmentCount, ctx.CardNexusMonthlyReports.Count()));
        Assert.Equal(4, (await _finance.ReportAsync(Account, "last_30_days", null, null)).Totals.Orders);
        _forbidden.Clear();
        await _finance.SyncAsync(Account);
        Assert.Null(Account.FinanceMissingScopes);
    }

    [Fact]
    public async Task APeriodsTotals_AreAskedForOnceIn5Minutes_AndACustomOneNeedsItsDays()
    {
        await _finance.ReportAsync(Account, "last_month", null, null);
        await _finance.ReportAsync(Account, "last_month", null, null);
        Assert.Single(_f.Http.Sent);
        _clock.Now = _clock.Now.AddMinutes(5);
        var report = await _finance.ReportAsync(Account, "last_month", null, null);
        Assert.Equal((2, 80.5m, 4.5m), (_f.Http.Sent.Count, report.Totals.Net.Amount, report.Totals.SellerFees.Amount));

        await _finance.ReportAsync(Account, "custom", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 24));
        Assert.Contains("period=custom&interval=none&from=2026-12-01&to=2026-12-24", _f.Http.Sent[^1].Url);
        await Assert.ThrowsAsync<CheckoutException>(() => _finance.ReportAsync(Account, "custom", null, null));
        await Assert.ThrowsAsync<CheckoutException>(() => _finance.ReportAsync(Account, "ever", null, null));
    }

    [Fact]
    public async Task AStatementsFile_IsReadThroughAFreshLink_ThatIsNeverKept()
    {
        await _finance.SyncAsync(Account);
        await _finance.StatementAsync(Account, "rep-12", "csv");
        var (bytes, _) = await _finance.StatementAsync(Account, "rep-12", "invoice");
        Assert.Equal("the file", System.Text.Encoding.UTF8.GetString(bytes));
        var files = _f.Http.Sent.Where(s => s.Url.StartsWith("https://files.")).ToList();
        Assert.Equal(2, files.Select(f => f.Url).Distinct().Count());
        Assert.All(files, f => Assert.Null(f.Authorization));
        _statementStatus = "generating";
        Assert.Equal("REPORT_NOT_READY", (await Assert.ThrowsAsync<CardNexusApiException>(() => _finance.StatementAsync(Account, "rep-12", "csv"))).Code);
    }

    [Fact]
    public async Task AnotherKey_ForgetsTheOtherAccountsMoneyAndOffers()
    {
        Offer();
        await _finance.SyncAsync(Account);
        await _offers.SyncAsync(Account);
        _f.Settings.Save(null, Key + "other", null, true, 5);
        using var ctx = _f.Db();
        Assert.Equal((0, 0, 0, 0), (ctx.CardNexusBalances.Count(), ctx.CardNexusMonthlyReports.Count(), ctx.CardNexusOffers.Count(), ctx.CardNexusOfferLines.Count()));
        Assert.Equal((null, null), (Account.LastFinanceSyncAt, Account.LastOfferSyncAt));
    }

    // ── Offers ──

    [Fact]
    public async Task AnOffer_ComesInWithItsItems_AndIsToldOnce()
    {
        Offer();
        Assert.Null(await _offers.SyncAsync(Account));
        Assert.Null(await _offers.SyncAsync(Account));
        var row = Row();
        Assert.Equal(("pending", "bella", "p1", "buyer", 30m, 40m, "EUR", "seller"),
            (row.Status, row.BuyerUsername, row.ProposalId, row.ProposalBy, row.OfferedAmount, row.OriginalAmount, row.Currency, row.AwaitingResponseFrom));
        var line = Assert.Single(row.Lines);
        Assert.Equal(("line-1", "Sol Ring", 2, 20m, 15m), (line.ListingId, line.ProductName, line.Quantity, line.OriginalUnitPrice, line.OfferedUnitPrice));
        Assert.Equal([NotificationKinds.CardNexusOfferReceived], Notified());
        Assert.Single(_f.Http.Sent, s => s.Url.EndsWith("offers/o1")); // the items are read again only for another proposal
    }

    [Fact]
    public async Task AnOfferThatClosedOnCardNexus_IsClosedHere()
    {
        var offer = Offer();
        Offer("o2");
        await _offers.SyncAsync(Account);
        Close(offer, "voided");
        offer["voidReason"] = "listing_changed";
        _made.Remove("o2");
        await _offers.SyncAsync(Account);
        Assert.Equal(("voided", "listing_changed", ""), (Row().Status, Row().VoidReason, Row().Actions));
        Assert.Equal(("voided", ""), (Row("o2").Status, Row("o2").Actions));
    }

    [Fact]
    public async Task AWebhookForTheSeller_HasTheOffersReadSoon_AndAgainAfterAFailure()
    {
        _f.Settings.Save(null, null, null, true, 0); // no polling
        Offer();
        await _offers.RunDueAsync();
        Assert.Empty(_f.Http.Sent);
        Assert.False(_offers.Accept(Account, Webhook("offer.created", new { offerId = "o1" }, "buyer"))); // the account's own offer to someone
        Assert.True(_offers.Accept(Account, Webhook("offer.created", new { offerId = "o1" }, "seller")));
        _offersDown = true;
        await _offers.RunDueAsync();
        Assert.NotNull(Account.LastOfferSyncError);
        _offersDown = false;
        var calls = _f.Http.Sent.Count;
        await _offers.RunDueAsync(); // not at once
        Assert.Equal(calls, _f.Http.Sent.Count);
        _clock.Now = _clock.Now.AddMinutes(2);
        await _offers.RunDueAsync();
        Assert.Equal(("pending", null, null), (Row().Status, Account.OfferSyncRequestedAt, Account.LastOfferSyncError));
    }

    [Fact]
    public async Task WithoutTheOfferScope_ItIsNamed_AndNotRetriedForever()
    {
        _forbidden.Add("offers:read");
        _offers.Accept(Account, Webhook("offer.created", new { offerId = "o1" }, "seller"));
        Assert.Null(await _offers.SyncAsync(Account));
        Assert.Equal(("offers:read", null, null), (Account.OfferMissingScopes, Account.LastOfferSyncError, Account.OfferSyncRequestedAt));
    }

    [Theory]
    [InlineData("accept", "accepted")]
    [InlineData("decline", "declined")]
    [InlineData("cancel", "cancelled")]
    public async Task AnAnswer_NamesTheProposalSeen_AndIsAudited(string action, string status)
    {
        Offer();
        await _offers.SyncAsync(Account);
        await _offers.AnswerAsync(Row().Id, action, "p1", null, Clerk);
        Assert.Equal((status, null, ""), (Row().Status, Row().AwaitingResponseFrom, Row().Actions));
        var body = _f.Http.Sent.Single(s => s.Method == HttpMethod.Post).Body;
        Assert.Equal(action == "cancel" ? "{}" : """{"proposalId":"p1"}""", body);
        using var ctx = _f.Db();
        Assert.Contains("bella", Assert.Single(ctx.AuditEvents).Summary);
        Assert.Equal(action == "accept", Row().ExpiresAt is not null);
    }

    [Fact]
    public async Task ACounterOffer_StaysWithinCardNexussBounds_AndTheBuyersYesIsTold()
    {
        var offer = Offer();
        await _offers.SyncAsync(Account);
        foreach (var bad in new decimal?[] { null, 0m, 23.99m, 40.01m, 30.001m })
            Assert.Equal(400, (await Assert.ThrowsAsync<CheckoutException>(() => _offers.AnswerAsync(Row().Id, "counter", "p1", bad, Clerk))).StatusCode);
        Assert.Equal(0, Posts("counter"));
        await _offers.AnswerAsync(Row().Id, "counter", "p1", 36m, Clerk);
        Assert.Equal("""{"proposalId":"p1","total":{"amount":36,"currency":"EUR"}}""", _f.Http.Sent.Single(s => s.Method == HttpMethod.Post).Body);
        Assert.Equal(("countered", "p2", "seller", 36m, "buyer"), (Row().Status, Row().ProposalId, Row().ProposalBy, Row().OfferedAmount, Row().AwaitingResponseFrom));
        Assert.Equal(18m, Row().Lines.Single().OfferedUnitPrice);

        Close(offer, "accepted");
        await _offers.SyncAsync(Account);
        await _offers.SyncAsync(Account);
        Assert.Equal([NotificationKinds.CardNexusOfferReceived, NotificationKinds.CardNexusOfferAccepted], Notified());
    }

    [Fact]
    public async Task AStaleProposal_IsNeverAnswered_AndTheNewOneIsShown()
    {
        var offer = Offer();
        await _offers.SyncAsync(Account);
        // Another amount is on the table by now.
        Propose(offer, "buyer", 26m);
        await Assert.ThrowsAsync<CardNexusOfferChangedException>(() => _offers.AnswerAsync(Row().Id, "accept", "p1", null, Clerk));
        Assert.Equal((0, "p2", 26m), (Posts("accept"), Row().ProposalId, Row().OfferedAmount));

        // It changes between the look and the answer: CardNexus's 409.
        _meanwhile = () => Propose(offer, "buyer", 28m);
        await Assert.ThrowsAsync<CardNexusOfferChangedException>(() => _offers.AnswerAsync(Row().Id, "accept", "p2", null, Clerk));
        Assert.Equal((1, "p3", 28m, "countered"), (Posts("accept"), Row().ProposalId, Row().OfferedAmount, Row().Status));
        Assert.Equal("countered", (string)offer["status"]!);
        Assert.Empty(_f.Db().AuditEvents);
    }

    [Fact]
    public async Task ALostAnswer_IsLookedUp_InsteadOfGivenAgain()
    {
        Offer();
        await _offers.SyncAsync(Account);
        _loseAnswer = true;
        await _offers.AnswerAsync(Row().Id, "accept", "p1", null, Clerk);
        Assert.Equal("accepted", Row().Status);
        Assert.Single(_f.Http.Sent.Where(s => s.Method == HttpMethod.Post).Select(s => s.IdempotencyKey).Distinct());
        Assert.Single(_f.Db().AuditEvents);
    }
}
