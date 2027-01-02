using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardNexus;
using OmniCard.Collection.Sales.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Data;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CardNexus;
using static OmniCard.Tests.Services.CardNexus.CardNexusFixture;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>CardNexus sales → OmniCard orders (issue #345), by poll and by webhook, over a pretend CardNexus.</summary>
public sealed class CardNexusOrderSyncTests : IDisposable
{
    private readonly CardNexusFixture _f = new();
    private readonly Clock _clock = new();
    private readonly CardNexusOrderSync _sync;
    private readonly Dictionary<string, JsonObject> _sales = [];
    private int _pageSize = 100;
    private Func<HttpRequestMessage, (HttpStatusCode, string)?>? _refuse;

    private sealed class Clock : TimeProvider
    {
        public DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
    }

    public CardNexusOrderSyncTests()
    {
        _sync = new CardNexusOrderSync(_f.Api, _f.Settings, new CardNexusOrderImporter(_f.Factory, NullLogger<CardNexusOrderImporter>.Instance),
            _f.Factory, _clock, NullLogger<CardNexusOrderSync>.Instance);
        _f.Http.Respond = Answer;
        _f.Settings.Save(null, Key, WebhookSecret, true, 5);
    }

    public void Dispose() => _f.Dispose();

    // ── The pretend CardNexus ──

    private (HttpStatusCode, string) Answer(HttpRequestMessage request)
    {
        if (_refuse?.Invoke(request) is { } refusal) return refusal;
        var parts = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries); // v1, sales, number, metadata
        if (parts.Length > 2)
        {
            if (!_sales.TryGetValue(parts[2], out var sale)) return (HttpStatusCode.NotFound, Error("NOT_FOUND", 404));
            if (request.Method == HttpMethod.Patch)
                sale["metadata"] = JsonNode.Parse(_f.Http.Sent[^1].Body!)!["metadata"]!.DeepClone();
            return (HttpStatusCode.OK, sale.ToJsonString());
        }
        var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
        var from = query["placedFrom"] is { } f ? DateTime.Parse(f).ToUniversalTime() : DateTime.MinValue;
        var matching = _sales.Values
            .Where(s => query["needsAction"] != "true" || CardNexusSaleStatus.NeedsAction.Contains((string)s["status"]!))
            .Where(s => s["placedAt"]!.GetValue<DateTime>() >= from)
            .OrderByDescending(s => s["placedAt"]!.GetValue<DateTime>()).ToList();
        var skip = int.Parse(query["cursor"] ?? "0");
        var page = matching.Skip(skip).Take(_pageSize).Select(s =>
        {
            var copy = (JsonObject)s.DeepClone();
            copy.Remove("cancellation"); // the list leaves it out
            return (JsonNode)copy;
        }).ToArray();
        var more = skip + _pageSize < matching.Count;
        return (HttpStatusCode.OK, new JsonObject
        {
            ["data"] = new JsonArray(page),
            ["pagination"] = new JsonObject { ["nextCursor"] = more ? (skip + _pageSize).ToString() : null },
        }.ToJsonString());
    }

    private JsonObject Sell(string number, string? customId, int quantity = 1, decimal price = 5m, string status = "pending_shipment",
        DateTime? placed = null, bool managed = false, string buyer = "bella", string email = "relay-1@buyers.cardnexus.test")
    {
        JsonObject Money(decimal amount) => new() { ["amount"] = amount, ["currency"] = "EUR" };
        var at = placed ?? _clock.Now.AddMinutes(-10);
        return _sales[number] = new JsonObject
        {
            ["orderNumber"] = number, ["status"] = status, ["placedAt"] = at, ["updatedAt"] = at, ["shippedAt"] = null,
            ["deliveredAt"] = null, ["completedAt"] = null, ["shippingService"] = "tracked", ["webUrl"] = $"https://cardnexus.com/orders/{number}",
            ["shipBy"] = at.AddDays(5), ["shipsOn"] = null, ["untrackedCloseAt"] = null, ["currency"] = "EUR",
            ["items"] = new JsonArray(new JsonObject
            {
                ["productId"] = 1, ["productName"] = "Sol Ring", ["condition"] = "NM", ["language"] = "en", ["finish"] = "Standard",
                ["quantity"] = quantity, ["unitPrice"] = Money(price), ["lineTotal"] = Money(price * quantity),
                ["inventoryId"] = "inv1", ["customId"] = customId,
            }),
            ["subtotal"] = Money(price * quantity), ["shippingAmount"] = Money(2m), ["shippingManagedByCardNexus"] = managed,
            ["sellerFee"] = new JsonObject { ["percentage"] = 5, ["amount"] = Money(0.25m) },
            ["payout"] = new JsonObject { ["amount"] = Money(6.75m), ["eligibleAt"] = null, ["paidOutAt"] = null },
            ["refunded"] = Money(0m),
            ["buyer"] = new JsonObject { ["id"] = "b1", ["username"] = buyer, ["country"] = "FR" },
            ["shippingAddress"] = new JsonObject
            {
                ["recipientName"] = "Bella Martin", ["line1"] = "1 Rue X", ["line2"] = null, ["city"] = "Lyon", ["state"] = null,
                ["postalCode"] = "69001", ["countryCode"] = "FR", ["phone"] = null,
            },
            ["importVat"] = new JsonObject { ["scheme"] = "ioss", ["number"] = "IM123" }, ["buyerContactEmail"] = email,
            ["metadata"] = new JsonObject(), ["cancellation"] = null,
        };
    }

    private void Change(string number, Action<JsonObject> change)
    {
        change(_sales[number]);
        _sales[number]["updatedAt"] = _clock.Now;
    }

    private int SeedLot(int quantity = 1)
    {
        using var ctx = _f.Db();
        var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring", SetCode = "C21" };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = product.Id, Quantity = quantity };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private async Task<CardNexusSyncReport> Sync()
    {
        var report = (await _sync.SyncNowAsync(_ => true))!;
        _clock.Now = _clock.Now.AddMinutes(5);
        return report;
    }

    private List<string> Notices()
    {
        using var ctx = _f.Db();
        return ctx.Notifications.OrderBy(n => n.Id).Select(n => n.Kind).ToList();
    }

    // ── Orders ──

    [Fact]
    public async Task ASale_BecomesAnOrderThatReservesItsCopies_AndIsStamped()
    {
        var lot = SeedLot(3);
        Sell("OR-1", $"oc-card-{lot}", quantity: 2);
        var report = await Sync();

        Assert.Empty(report.Errors);
        Assert.Equal((1, 0, 0), (report.Orders.Created, report.Orders.Cancelled, report.Orders.UnlinkedCopies));
        using var ctx = _f.Db();
        var order = Assert.Single(ctx.Orders);
        Assert.Equal((SalesChannel.CardNexus, OrderStatus.Created, "OR-1"), (order.Channel, order.Status, order.OrderNumber));
        Assert.Equal((2m, 0.25m), (order.ShippingChargedToBuyer, order.MarketplaceFees));
        var line = Assert.Single(ctx.OrderLines);
        Assert.Equal((lot, 2, 5m, false), (line.LotId, line.Quantity, line.UnitSalePrice, line.Taxable));
        Assert.Equal(2, OmniCard.Collection.Sales.StockAvailability.CommittedCopies(ctx)[lot]);

        var row = ctx.CardNexusOrders.Include(o => o.Lines).Single();
        Assert.Equal((order.Id, "EUR", 10m, 2m, 0.25m, 6.75m), (row.OrderId, row.Currency, row.Subtotal, row.ShippingAmount, row.SellerFee, row.PayoutAmount));
        Assert.Equal(("ioss", "IM123", "tracked", "relay-1@buyers.cardnexus.test"), (row.ImportVatScheme, row.ImportVatNumber, row.ShippingService, row.BuyerContactEmail));
        Assert.Equal(line.Id, Assert.Single(row.Lines).OrderLineId);
        Assert.NotNull(row.StampedAt);
        var metadata = _sales["OR-1"]["metadata"]!;
        Assert.Equal((order.Id.ToString(), "synced"), ((string)metadata["internal_order_ref"]!, (string)metadata["fulfillment_stage"]!));
        Assert.Equal([NotificationKinds.CardNexusOrderReceived], Notices());
    }

    [Fact]
    public async Task TheSameSaleAgain_ChangesNothing()
    {
        Sell("OR-1", $"oc-card-{SeedLot()}");
        await Sync();
        await Sync();
        using var ctx = _f.Db();
        Assert.Single(ctx.Orders);
        Assert.Single(ctx.OrderLines);
        Assert.Single(ctx.Customers);
        Assert.Single(Notices());
        Assert.Single(_f.Http.Sent, s => s.Method == HttpMethod.Patch);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("their-own-sku")]
    [InlineData("oc-card-99999")]
    public async Task AnItemOmniCardCantPlace_StillMakesTheOrder_Unlinked(string? customId)
    {
        Sell("OR-1", customId, quantity: 2);
        Assert.Equal(2, (await Sync()).Orders.UnlinkedCopies);
        using var ctx = _f.Db();
        var order = Assert.Single(ctx.Orders);
        Assert.Empty(ctx.OrderLines);
        Assert.Equal((2, 10m), (order.ImportedItemCount, order.ImportedProductValue));
        Assert.Equal(2, ctx.CardNexusOrderLines.Single().UnlinkedQuantity);
        Assert.Contains(NotificationKinds.CardNexusUnlinked, Notices());
    }

    [Fact]
    public async Task CopiesAlreadyPromised_AreUnlinked()
    {
        var lot = SeedLot(3);
        Sell("OR-1", $"oc-inv-{lot}", quantity: 2, placed: _clock.Now.AddHours(-2));
        Sell("OR-2", $"oc-inv-{lot}", quantity: 2);
        Assert.Equal(1, (await Sync()).Orders.UnlinkedCopies);
        using var ctx = _f.Db();
        Assert.Equal([2, 1], ctx.OrderLines.OrderBy(l => l.Id).Select(l => l.Quantity).ToList());
    }

    [Fact]
    public async Task ShippingPaidToCardNexus_IsntTheStoresIncome()
    {
        Sell("OR-1", null, managed: true);
        await Sync();
        using var ctx = _f.Db();
        Assert.Equal(0m, ctx.Orders.Single().ShippingChargedToBuyer);
        Assert.Equal(2m, ctx.CardNexusOrders.Single().ShippingAmount);
    }

    [Fact]
    public async Task ASiteWithItsOwnAccount_GetsItsOrders()
    {
        int site;
        using (var ctx = _f.Db())
        {
            var shop = new Site { Name = "Shop" };
            ctx.Sites.Add(shop);
            ctx.SaveChanges();
            site = shop.Id;
        }
        _f.Settings.Remove(null);
        _f.Settings.Save(site, Key, null, true, 5);
        Sell("OR-1", null);
        await Sync();
        using (var after = _f.Db())
        {
            Assert.Equal(site, after.Orders.Single().SiteId);
            Assert.Equal(site, after.CardNexusOrders.Single().AccountSiteId);
        }
        // Deleting the site hands its account on, and the orders with it.
        Assert.True(new SiteService(_f.Factory, new SiteAccessService(_f.Factory)).Delete(site, null));
        using var last = _f.Db();
        Assert.Equal(Site.DefaultSiteId, last.CardNexusOrders.Single().AccountSiteId);
    }

    // ── Which sales are read ──

    [Fact]
    public async Task TheFirstSync_TakesOnlyWhatIsStillToShip_LaterOnesEverythingNew()
    {
        Sell("OR-old", null, placed: _clock.Now.AddDays(-40));
        Sell("OR-gone", null, status: "shipped", placed: _clock.Now.AddDays(-2));
        Sell("OR-dispute", null, status: "dispute_open", placed: _clock.Now.AddDays(-20));
        await Sync();
        Sell("OR-quick", null, status: "shipped", placed: _clock.Now.AddMinutes(-1));
        await Sync();
        using var ctx = _f.Db();
        Assert.Equal(["OR-old", "OR-quick"], ctx.Orders.Select(o => o.OrderNumber!).ToList().Order());
    }

    [Fact]
    public async Task EveryPageIsRead_WithTheSameFilters()
    {
        _pageSize = 2;
        for (var i = 1; i <= 5; i++) Sell($"OR-{i}", null, placed: _clock.Now.AddHours(-i));
        Assert.Equal(5, (await Sync()).Orders.Created);
        var lists = _f.Http.Sent.Where(s => s.Url.Contains("/sales?")).ToList();
        Assert.Equal(3, lists.Count);
        Assert.All(lists, l => Assert.Contains("needsAction=true", l.Url));
    }

    [Fact]
    public async Task AFailedSync_KeepsItsPlace_AndSaysWhy()
    {
        await Sync();
        var through = _f.Settings.Get(null)!.OrdersPlacedThrough;
        Assert.NotNull(through);
        Sell("OR-1", null);
        _refuse = r => r.RequestUri!.Query.Contains("placedFrom") ? (HttpStatusCode.Forbidden, Error("FORBIDDEN", 403, data: """{"required":["sales:read"]}""")) : null;
        var report = await Sync();
        Assert.Contains("sales:read", Assert.Single(report.Errors));
        var state = _f.Settings.Get(null)!;
        Assert.Equal(through, state.OrdersPlacedThrough);
        Assert.Contains("sales:read", state.LastOrderSyncError);

        _refuse = null;
        Assert.Equal(1, (await Sync()).Orders.Created);
        Assert.Null(_f.Settings.Get(null)!.LastOrderSyncError);
    }

    [Fact]
    public async Task AKeyThatMayNotWrite_StillBringsTheOrdersIn()
    {
        Sell("OR-1", null);
        _refuse = r => r.Method == HttpMethod.Patch ? (HttpStatusCode.Forbidden, Error("FORBIDDEN", 403, data: """{"required":["sales:write"]}""")) : null;
        var report = await Sync();
        Assert.Equal(1, report.Orders.Created);
        Assert.Contains("sales:write", Assert.Single(report.Errors));
        _refuse = null;
        await Sync();
        using var ctx = _f.Db();
        Assert.NotNull(ctx.CardNexusOrders.Single().StampedAt);
    }

    [Fact]
    public async Task Polling_FollowsTheInterval_AndStopsWhenOff()
    {
        await _sync.RunDueAsync();
        Assert.NotEmpty(_f.Http.Sent);
        _f.Http.Sent.Clear();
        _clock.Now = _clock.Now.AddMinutes(4);
        await _sync.RunDueAsync();
        Assert.Empty(_f.Http.Sent);
        _clock.Now = _clock.Now.AddMinutes(1);
        await _sync.RunDueAsync();
        Assert.NotEmpty(_f.Http.Sent);

        _f.Http.Sent.Clear();
        _clock.Now = _clock.Now.AddDays(1);
        _f.Settings.Save(null, null, null, true, 0);
        await _sync.RunDueAsync();
        _f.Settings.Save(null, null, null, false, 5);
        await _sync.RunDueAsync();
        Assert.Empty(_f.Http.Sent);
        Assert.Null(await _sync.SyncNowAsync(_ => true));
    }

    [Fact]
    public void AnotherKey_ReadsFromTheStartAgain()
    {
        using (var ctx = _f.Db())
            ctx.CardNexusSettings.ExecuteUpdate(s => s.SetProperty(x => x.OrdersPlacedThrough, _clock.Now));
        _f.Settings.Save(null, "cnk_live_another0000000", null, true, 5);
        Assert.Null(_f.Settings.Get(null)!.OrdersPlacedThrough);
    }

    // ── Changes ──

    [Fact]
    public async Task ACancelledSale_FreesItsCopies()
    {
        var lot = SeedLot();
        Sell("OR-1", $"oc-card-{lot}");
        await Sync();
        Change("OR-1", s =>
        {
            s["status"] = "cancelled_buyer";
            s["cancellation"] = new JsonObject { ["cancelledBy"] = "buyer", ["reason"] = "changed_mind", ["reasonText"] = null };
        });
        // In no list any more: it's read by its number.
        Assert.Equal(1, (await Sync()).Orders.Cancelled);
        await Sync();
        using var ctx = _f.Db();
        Assert.Equal(OrderStatus.Cancelled, ctx.Orders.Single().Status);
        Assert.Empty(OmniCard.Collection.Sales.StockAvailability.CommittedCopies(ctx));
        Assert.Equal("changed_mind", ctx.CardNexusOrders.Single().CancelReason);
        Assert.Equal([NotificationKinds.CardNexusOrderReceived, NotificationKinds.CardNexusOrderCancelled], Notices());
    }

    [Fact]
    public async Task ACancellationAfterShipping_OnlyWarns()
    {
        Sell("OR-1", null);
        await Sync();
        using (var ctx = _f.Db()) ctx.Orders.ExecuteUpdate(o => o.SetProperty(x => x.Status, OrderStatus.Shipped));
        Change("OR-1", s => s["status"] = "cancelled_seller");
        await Sync();
        using var after = _f.Db();
        Assert.Equal(OrderStatus.Shipped, after.Orders.Single().Status);
        Assert.Equal(NotificationKinds.CardNexusOrderCancelledAfterShip, Notices()[^1]);
    }

    [Fact]
    public async Task ACancellationRequest_CarriesItsDeadline_AndWarnsOnce()
    {
        Sell("OR-1", null);
        await Sync();
        var deadline = _clock.Now.AddHours(48);
        Change("OR-1", s =>
        {
            s["status"] = "cancellation_requested";
            s["cancellation"] = new JsonObject { ["cancelledBy"] = "buyer", ["reason"] = "changed_mind", ["autoAcceptAt"] = deadline };
        });
        await Sync();
        await Sync();
        using var ctx = _f.Db();
        Assert.Equal(deadline, ctx.CardNexusOrders.Single().CancelAutoAcceptAt);
        Assert.Equal(OrderStatus.Created, ctx.Orders.Single().Status);
        Assert.Single(Notices(), k => k == NotificationKinds.CardNexusCancellationRequested);
    }

    [Fact]
    public async Task MoneyAndDeadlineFollowCardNexus_UntilSomeoneTypesTheirOwn()
    {
        Sell("OR-1", null);
        await Sync();
        var shipBy = new DateTime(2027, 1, 20, 0, 0, 0, DateTimeKind.Utc);
        Change("OR-1", s => { s["sellerFee"]!["amount"]!["amount"] = 0.5m; s["shipBy"] = shipBy; });
        await Sync();
        using (var ctx = _f.Db())
        {
            var order = ctx.Orders.Single();
            Assert.Equal((0.5m, "CardNexus: ship by 2027-01-20"), (order.MarketplaceFees, order.Notes));
            order.MarketplaceFees = 9m;
            order.Notes = "Call first";
            ctx.SaveChanges();
        }
        Change("OR-1", s => { s["sellerFee"]!["amount"]!["amount"] = 0.75m; s["refunded"]!["amount"] = 1m; s["shipBy"] = shipBy.AddDays(1); });
        await Sync();
        using var after = _f.Db();
        Assert.Equal((9m, "Call first"), (after.Orders.Single().MarketplaceFees, after.Orders.Single().Notes));
        Assert.Equal(NotificationKinds.CardNexusRefund, Notices()[^1]);
    }

    [Fact]
    public async Task ASaleTheAccountDoesntKnow_IsAskedAboutOnce()
    {
        Sell("OR-1", null);
        await Sync();
        _sales.Clear();
        await Sync();
        _f.Http.Sent.Clear();
        await Sync();
        Assert.DoesNotContain(_f.Http.Sent, s => s.Url.EndsWith("OR-1"));
    }

    [Fact]
    public async Task DeletingTheOrder_DoesntBringItBack()
    {
        Sell("OR-1", null);
        await Sync();
        using (var ctx = _f.Db()) ctx.Orders.ExecuteDelete();
        await Sync();
        using var after = _f.Db();
        Assert.Empty(after.Orders);
    }

    // ── Buyers ──

    [Fact]
    public async Task ARepeatBuyer_IsOneCustomer_WithTheLatestAddress_AndTheirOwnNameAndEmailKept()
    {
        Sell("OR-1", null, placed: _clock.Now.AddDays(-3));
        await Sync();
        using (var ctx = _f.Db())
        {
            var c = ctx.Customers.Single();
            Assert.Equal(("bella", "Bella Martin", "1 Rue X", "relay-1@buyers.cardnexus.test"), (c.CardNexusBuyerUsername, c.Name, c.AddressLine1, c.Email));
            c.Name = "Bella M. (VIP)";
            c.City = "Lyon 1er";
            ctx.SaveChanges();
        }
        // The same sale again doesn't undo what staff corrected.
        Change("OR-1", _ => { });
        await Sync();
        using (var ctx = _f.Db()) Assert.Equal("Lyon 1er", ctx.Customers.Single().City);

        Sell("OR-2", null, buyer: "BELLA", email: "relay-2@buyers.cardnexus.test")["shippingAddress"]!["line1"] = "2 Rue Y";
        await Sync();
        using (var ctx = _f.Db())
        {
            var c = Assert.Single(ctx.Customers);
            Assert.Equal(("Bella M. (VIP)", "2 Rue Y", "relay-2@buyers.cardnexus.test"), (c.Name, c.AddressLine1, c.Email));
            Assert.Equal(2, ctx.Orders.Count(o => o.CustomerId == c.Id));
            c.Email = "bella@example.test";
            ctx.SaveChanges();
        }
        Sell("OR-3", null, email: "relay-3@buyers.cardnexus.test");
        await Sync();
        using var after = _f.Db();
        Assert.Equal("bella@example.test", after.Customers.Single().Email);
    }

    // ── Webhooks ──

    private async Task<IActionResult> Deliver(object payload, string secret = WebhookSecret, TimeSpan age = default, string? tamper = null)
    {
        var body = JsonSerializer.Serialize(payload);
        var timestamp = new DateTimeOffset(_clock.Now - age).ToUnixTimeSeconds().ToString();
        var http = new DefaultHttpContext();
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(tamper ?? body));
        http.Request.Headers[CardNexusWebhookVerifier.IdHeader] = "msg_1";
        http.Request.Headers[CardNexusWebhookVerifier.TimestampHeader] = timestamp;
        http.Request.Headers[CardNexusWebhookVerifier.SignatureHeader] =
            "v1,AAAA " + CardNexusWebhookVerifier.Sign(CardNexusWebhookVerifier.KeyOf(secret)!, "msg_1", timestamp, Encoding.UTF8.GetBytes(body));
        var worker = new CardNexusOrderPollingService(_sync, new AppEdition(Edition.Server), NullLogger<CardNexusOrderPollingService>.Instance);
        return await new CardNexusWebhooksController(_f.Settings, _sync, worker, new CardNexusStockSignal(),
            new CardNexusOffers(_f.Api, _f.Settings, _f.Factory, _clock, NullLogger<CardNexusOffers>.Instance),
            new CardNexusFinance(_f.Api, _f.Settings, _f.Factory, _clock, NullLogger<CardNexusFinance>.Instance), _clock, NullLogger<CardNexusWebhooksController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        }.Receive(default);
    }

    private static object Event(string number, string id = "e1", string type = "order.created", string role = "seller") =>
        new { type, eventId = id, timestamp = "2026-12-31T12:00:00.000Z", recipientRole = role, data = new { orderNumber = number } };

    private int Events()
    {
        using var ctx = _f.Db();
        return ctx.CardNexusWebhookEvents.Count();
    }

    [Fact]
    public async Task AWebhook_BringsTheOrderIn_WithPollingOff()
    {
        _f.Settings.Save(null, null, null, true, 0);
        Sell("OR-1", null);
        Assert.IsType<OkResult>(await Deliver(Event("OR-1")));
        Assert.IsType<OkResult>(await Deliver(Event("OR-1"))); // sent again
        Assert.Equal(1, Events());
        await _sync.RunDueAsync();
        using (var ctx = _f.Db())
        {
            Assert.Equal("OR-1", ctx.Orders.Single().OrderNumber);
            Assert.NotNull(ctx.CardNexusWebhookEvents.Single().ProcessedAt);
        }
        _f.Http.Sent.Clear();
        await _sync.RunDueAsync();
        Assert.Empty(_f.Http.Sent);

        Change("OR-1", s => s["status"] = "cancelled_auto");
        await Deliver(Event("OR-1", "e2", "order.status.changed"));
        await _sync.RunDueAsync();
        using var after = _f.Db();
        Assert.Equal(OrderStatus.Cancelled, after.Orders.Single().Status);
    }

    [Fact]
    public async Task OwnPurchasesAndOtherEvents_AreAcceptedAndIgnored()
    {
        Assert.IsType<OkResult>(await Deliver(Event("OR-1", role: "buyer")));
        Assert.IsType<OkResult>(await Deliver(Event("OR-1", type: "optimizer.run.completed")));
        Assert.IsType<OkResult>(await Deliver(new { type = "order.created", eventId = "e1", recipientRole = "seller" }));
        Assert.Equal(0, Events());
        Assert.NotNull(_f.Settings.Get(null)!.LastWebhookAt);
    }

    [Fact]
    public async Task AWebhookThatDoesntCheckOut_IsRefused()
    {
        Assert.IsType<BadRequestResult>(await Deliver(Event("OR-1"), secret: "whsec_AAAAAAAAAAAAAAAA"));
        Assert.IsType<BadRequestResult>(await Deliver(Event("OR-1"), tamper: JsonSerializer.Serialize(Event("OR-2"))));
        Assert.IsType<BadRequestResult>(await Deliver(Event("OR-1"), age: TimeSpan.FromMinutes(6)));
        Assert.IsType<BadRequestResult>(await Deliver(Event("OR-1"), age: TimeSpan.FromMinutes(-6)));
        Assert.Equal(0, Events());
        Assert.IsType<OkResult>(await Deliver(Event("OR-1"), age: TimeSpan.FromMinutes(4)));
        _f.Settings.Remove(null);
        Assert.IsType<NotFoundResult>(await Deliver(Event("OR-1")));
    }

    [Fact]
    public async Task AWebhookWhoseOrderCantBeRead_IsTriedAgain()
    {
        _f.Settings.Save(null, null, null, true, 0);
        Sell("OR-1", null);
        await Deliver(Event("OR-1"));
        _refuse = _ => (HttpStatusCode.BadRequest, Error("BROKEN", 400));
        await _sync.RunDueAsync();
        _refuse = null;
        await _sync.RunDueAsync(); // not yet
        using (var ctx = _f.Db()) Assert.Empty(ctx.Orders);
        _clock.Now = _clock.Now.AddMinutes(1);
        await _sync.RunDueAsync();
        using var after = _f.Db();
        Assert.Single(after.Orders);
    }

    /// <summary>The example of https://docs.svix.com/receiving/verifying-payloads/how-manual.</summary>
    [Fact]
    public void Signature_MatchesSvixsOwnExample() => Assert.True(CardNexusWebhookVerifier.IsSignedWith(
        "whsec_plJ3nmyCDGBKInavdOK15jsl", "msg_loFOjxBNrRLzqYUf", "1731705121",
        """{"event_type":"ping","data":{"success":true}}"""u8, "v1,rAvfW3dJ/X/qxhsaXPOyyCGmRKsaKWcsNccKXlIktD0="));
}
