using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Sales;
using OmniCard.Collection.Sales.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Services.Ebay;
using OmniCard.Web.Services;
using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;
using static OmniCard.Tests.Services.CardNexus.CardNexusFixture;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>Shipping, cancelling and postponing CardNexus orders (issue #347), over a pretend CardNexus.</summary>
public sealed class CardNexusFulfillmentTests : IDisposable
{
    private static readonly AuditActor Clerk = new(null, "clerk");
    private const string Tracking = "6A12345678901";

    private readonly CardNexusFixture _f = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "omnicard-cnship-" + Guid.NewGuid().ToString("N"));
    private readonly Clock _clock = new();
    private readonly CardNexusOrderSync _sync;
    private readonly CardNexusFulfillment _ship;
    private readonly OrderService _orders;
    private readonly AnalyticsService _analytics;
    private readonly ReturnService _returns;
    private readonly int _shelf;

    // The pretend CardNexus.
    private readonly Dictionary<string, JsonObject> _sales = [];
    private readonly Dictionary<string, (HttpStatusCode, string)> _answers = [];
    private Func<string, (HttpStatusCode, string)?>? _refuse;
    /// <summary>Carries the call out, then answers this instead.</summary>
    private Func<string, (HttpStatusCode, string)?>? _loseAnswer;
    private int _labelsMade;
    private List<JsonObject>? _batch;
    private string _batchStatus = "processing";

    private sealed class Clock : TimeProvider
    {
        public DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
    }

    public CardNexusFulfillmentTests()
    {
        Directory.CreateDirectory(_dir);
        var data = Moq.Mock.Of<IDataPathService>(p => p.DataDirectory == _dir);
        var lanes = new Moq.Mock<ISalesSettingsService>();
        lanes.Setup(s => s.GetWorkflowLanes()).Returns([]);
        _sync = new CardNexusOrderSync(_f.Api, _f.Settings, new CardNexusOrderImporter(_f.Factory, NullLogger<CardNexusOrderImporter>.Instance),
            _f.Factory, _clock, NullLogger<CardNexusOrderSync>.Instance);
        _orders = new OrderService(_f.Factory, new ListingService(_f.Factory, lanes.Object), new FakeEbayListingService(), NullLogger<OrderService>.Instance);
        _returns = new ReturnService(_f.Factory, new StoreCreditService(_f.Factory), new GiftCardService(_f.Factory),
            new CounterSettingsService(data), new IntakeSettingsService(data));
        _ship = new CardNexusFulfillment(_f.Api, _sync, _f.Factory, _orders, lanes.Object, _returns, _clock, NullLogger<CardNexusFulfillment>.Instance);
        _analytics = new AnalyticsService(_f.Factory, Array.Empty<ICardGameService>());
        _f.Http.Respond = Answer;
        _f.Settings.Save(null, Key, WebhookSecret, true, 5);
        using var ctx = _f.Db();
        var shelf = new StorageContainer { Name = "Shelf", ContainerType = ContainerType.Box };
        ctx.StorageContainers.Add(shelf);
        ctx.SaveChanges();
        _shelf = shelf.Id;
    }

    public void Dispose()
    {
        _f.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private (HttpStatusCode, string) Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (!path.StartsWith("/v1/")) return (HttpStatusCode.OK, "the file"); // behind a signed link
        path = $"{request.Method} {path["/v1/".Length..]}";
        if (_refuse?.Invoke(path) is { } refusal) return refusal;
        var key = _f.Http.Sent[^1].IdempotencyKey;
        if (key is null || !_answers.TryGetValue(key, out var answer))
        {
            answer = Carry(path, _f.Http.Sent[^1].Body);
            if (key is not null && answer.Item1 == HttpStatusCode.OK) _answers[key] = answer;
        }
        return _loseAnswer?.Invoke(path) ?? answer;
    }

    private (HttpStatusCode, string) Carry(string path, string? json)
    {
        (HttpStatusCode, string) Ok(JsonNode node) => (HttpStatusCode.OK, node.ToJsonString());
        (HttpStatusCode, string) No(string code, int status) => ((HttpStatusCode)status, Error(code, status));
        var body = json is null ? null : JsonNode.Parse(json);
        switch (path)
        {
            case "GET sales":
                var list = _sales.Values.Select(s => { var c = (JsonObject)s.DeepClone(); c.Remove("cancellation"); c.Remove("shipping"); return (JsonNode)c; });
                return Ok(new JsonObject { ["data"] = new JsonArray(list.ToArray()), ["pagination"] = new JsonObject { ["nextCursor"] = null } });
            case "POST sales/ship-batches":
                if (_batch is not null) return No("BATCH_IN_PROGRESS", 409);
                _batch = body!["orders"]!.AsArray().Select(o => new JsonObject
                {
                    ["orderNumber"] = (string)o!["orderNumber"]!, ["outcome"] = "pending", ["trackingNumber"] = (string?)o["trackingNumber"],
                }).ToList();
                return Ok(new JsonObject { ["batch"] = Batch() });
            case "GET sales/ship-batches/b1":
                return Ok(new JsonObject
                {
                    ["batch"] = Batch(),
                    ["results"] = new JsonObject
                    {
                        ["data"] = new JsonArray(_batch!.Select(o => o.DeepClone()).ToArray()), ["pagination"] = new JsonObject { ["nextCursor"] = null },
                    },
                });
            case "POST sales/postpone":
                var day = (string)body!["shipsOn"]!;
                return Ok(new JsonObject
                {
                    ["data"] = new JsonArray(body["orderNumbers"]!.AsArray().Select(n =>
                    {
                        var sale = _sales[(string)n!];
                        var ok = sale["shipsOn"] is not null;
                        if (ok) sale["shipsOn"] = day;
                        return (JsonNode)new JsonObject
                        {
                            ["orderNumber"] = (string)n!, ["outcome"] = ok ? "postponed" : "not_preorder", ["shipsOn"] = ok ? day : null,
                            ["shipBy"] = ok ? day + "T22:00:00Z" : null,
                        };
                    }).ToArray()),
                });
        }
        var parts = path.Split(' ', '/'); // GET, sales, number, action…
        if (!_sales.TryGetValue(parts[2], out var s)) return No("NOT_FOUND", 404);
        switch (string.Join('/', parts.Skip(3)))
        {
            case "":
                return Ok(s);
            case "metadata":
                s["metadata"] = body!["metadata"]!.DeepClone();
                return Ok(s);
            case "shipping-options":
                return Ok(JsonNode.Parse("""
                    {"data":[{"methodId":"m1","carrier":{"code":"mr","name":"Mondial Relay"},"service":"Relay","deliveryType":"service_point",
                     "labelless":false,"dropOff":true,"signatureOnDelivery":false}],"computedWeightGrams":40,"customsRequired":true}
                    """)!);
            case "shipping-label":
                if ((string?)s["labelState"] == "created") return No("LABEL_ALREADY_EXISTS", 409);
                _labelsMade++;
                s["labelState"] = "created";
                s["shipping"] = new JsonObject { ["trackingNumber"] = "MR123456", ["carrier"] = "Mondial Relay" };
                return Ok(JsonNode.Parse("""{"trackingNumber":"MR123456","carrier":"Mondial Relay","service":"Relay","documentKind":"label","customsDocument":true}""")!);
            case "shipping-label/documents/label" or "packing-slip":
                return Ok(new JsonObject { ["url"] = $"https://files.cardnexus.test/{Guid.NewGuid():N}?signature=x", ["expiresAt"] = _clock.Now.AddMinutes(15) });
            case "mark-shipped":
                if ((string)s["status"]! != "pending_shipment") return No("INVALID_STATUS", 409);
                Shipped(s, (string?)body!["trackingNumber"]);
                return Ok(s);
            case "tracking":
                s["shipping"]!["trackingNumber"] = (string)body!["trackingNumber"]!;
                return Ok(s);
            case "accept-cancellation":
                if ((string)s["status"]! != "cancellation_requested") return No("INVALID_STATUS", 409);
                s["status"] = "cancelled_buyer";
                return Ok(s);
        }
        return No("NOT_FOUND", 404);
    }

    private JsonNode Batch() => new JsonObject { ["id"] = "b1", ["status"] = _batchStatus, ["counts"] = new JsonObject { ["total"] = _batch!.Count } };

    private void Shipped(JsonObject sale, string? tracking)
    {
        sale["status"] = "shipped";
        sale["shippedAt"] = _clock.Now;
        sale["shipping"] = new JsonObject { ["trackingNumber"] = tracking, ["carrier"] = tracking is null ? null : "Colissimo", ["trackingUrl"] = null };
    }

    private void Sell(string number, int? lot, int quantity = 1, bool managed = false, string service = "tracked", string? shipsOn = null)
    {
        JsonObject Money(decimal amount) => new() { ["amount"] = amount, ["currency"] = "EUR" };
        var at = _clock.Now.AddMinutes(-10);
        _sales[number] = new JsonObject
        {
            ["orderNumber"] = number, ["status"] = "pending_shipment", ["placedAt"] = at, ["updatedAt"] = at, ["shippedAt"] = null,
            ["shippingService"] = service, ["shipBy"] = at.AddDays(5), ["shipsOn"] = shipsOn, ["currency"] = "EUR",
            ["items"] = new JsonArray(new JsonObject
            {
                ["productId"] = 1, ["productName"] = "Sol Ring", ["condition"] = "NM", ["language"] = "en", ["finish"] = "Standard",
                ["quantity"] = quantity, ["unitPrice"] = Money(5m), ["lineTotal"] = Money(5m * quantity), ["customId"] = lot is null ? null : $"oc-card-{lot}",
            }),
            ["subtotal"] = Money(5m * quantity), ["shippingAmount"] = Money(2m), ["shippingManagedByCardNexus"] = managed,
            ["labelState"] = managed ? "none" : null, ["sellerFee"] = new JsonObject { ["percentage"] = 5, ["amount"] = Money(0.25m) },
            ["refunded"] = Money(0m), ["buyer"] = new JsonObject { ["id"] = "b1", ["username"] = "bella", ["country"] = "FR" },
            ["metadata"] = new JsonObject(), ["cancellation"] = null, ["shipping"] = null,
        };
    }

    private int SeedLot(int quantity = 1)
    {
        using var ctx = _f.Db();
        var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring", SetCode = "C21", GameCardId = "solring" };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = product.Id, Quantity = quantity, LocationId = _shelf, UnitCost = 2m };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    /// <summary>Brings the sales in and returns their OmniCard order ids, by number.</summary>
    private async Task<Dictionary<string, int>> Import()
    {
        Assert.Empty((await _sync.SyncNowAsync(_ => true))!.Errors);
        _clock.Now = _clock.Now.AddMinutes(1);
        using var ctx = _f.Db();
        return ctx.CardNexusOrders.ToDictionary(r => r.OrderNumber, r => r.OrderId!.Value);
    }

    private async Task<int> Order(int? lot = null, bool managed = false, string service = "tracked", int quantity = 1, string? shipsOn = null)
    {
        Sell("OR-1", lot ?? SeedLot(quantity), quantity, managed, service, shipsOn);
        return (await Import())["OR-1"];
    }

    private CardNexusOrder Row(string number = "OR-1")
    {
        using var ctx = _f.Db();
        return ctx.CardNexusOrders.AsNoTracking().Single(r => r.OrderNumber == number);
    }

    private Order Here(int id)
    {
        using var ctx = _f.Db();
        return ctx.Orders.AsNoTracking().Single(o => o.Id == id);
    }

    private int Calls(string action) => _f.Http.Sent.Count(s => s.Method == HttpMethod.Post && s.Url.EndsWith("/" + action));

    private List<string> Audited()
    {
        using var ctx = _f.Db();
        return ctx.AuditEvents.OrderBy(a => a.Id).Select(a => a.Summary + (a.Reason == null ? "" : $" [{a.Reason}]")).ToList();
    }

    // ── Labels ──

    [Fact]
    public async Task ALabel_IsMadeOnce_AndItsNumberGoesOnTheOrder()
    {
        var id = await Order(managed: true);
        var options = await _ship.OptionsAsync(id);
        Assert.True(options.CustomsRequired);
        await _ship.BuyLabelAsync(id, Assert.Single(options.Data).MethodId, Clerk);
        await _ship.BuyLabelAsync(id, "m1", Clerk); // a second click

        Assert.Equal((1, 1), (_labelsMade, Calls("shipping-label")));
        var row = Row();
        Assert.Equal(("created", "Relay", "label", true, null), (row.LabelState, row.LabelService, row.LabelDocumentKind, row.LabelHasCustoms, row.LabelRequestKey));
        var order = Here(id);
        Assert.Equal(("MR123456", "Mondial Relay", OrderStatus.Created), (order.TrackingNumber, order.Carrier, order.Status)); // until the carrier scans it
        Assert.Contains(Audited(), a => a.Contains("MR123456"));
    }

    [Fact]
    public async Task ALabelRequestWithoutAnAnswer_IsRepeatedWithTheSameKey_OrFoundOnCardNexus()
    {
        var id = await Order(managed: true);
        // Refused before anything was made: nobody can tell from here.
        _refuse = p => p.EndsWith("shipping-label") ? (HttpStatusCode.BadGateway, "") : null;
        await Assert.ThrowsAsync<OmniCard.CardNexus.CardNexusApiException>(() => _ship.BuyLabelAsync(id, "m1", Clerk));
        var key = Row().LabelRequestKey;
        Assert.NotNull(key);
        _refuse = null;
        _loseAnswer = p => p.EndsWith("shipping-label") ? (HttpStatusCode.BadGateway, "") : null; // made, but not heard
        await Assert.ThrowsAsync<OmniCard.CardNexus.CardNexusApiException>(() => _ship.BuyLabelAsync(id, "m1", Clerk));
        Assert.All(_f.Http.Sent.Where(s => s.Url.EndsWith("shipping-label")), s => Assert.Equal(key, s.IdempotencyKey));
        _loseAnswer = null;
        await _ship.BuyLabelAsync(id, "m1", Clerk);

        Assert.Equal(1, _labelsMade);
        Assert.Equal(("created", "MR123456"), (Row().LabelState, Here(id).TrackingNumber));
    }

    [Fact]
    public async Task ARefusedLabel_MayBeAskedForAnew()
    {
        var id = await Order(managed: true);
        _refuse = p => p.EndsWith("shipping-label") ? (HttpStatusCode.UnprocessableEntity, Error("LABEL_GENERATION_FAILED", 422)) : null;
        await Assert.ThrowsAsync<OmniCard.CardNexus.CardNexusApiException>(() => _ship.BuyLabelAsync(id, "m1", Clerk));
        Assert.Null(Row().LabelRequestKey);
        _refuse = null;
        await _ship.BuyLabelAsync(id, "m1", Clerk);
        Assert.Equal(2, _f.Http.Sent.Where(s => s.Url.EndsWith("shipping-label")).Select(s => s.IdempotencyKey).Distinct().Count());
    }

    [Fact]
    public async Task Documents_AreReadThroughAFreshLink_ThatIsNeverKept_AndGetsNoKey()
    {
        var id = await Order(managed: true);
        await _ship.BuyLabelAsync(id, "m1", Clerk);
        await _ship.DocumentAsync(id, "label");
        var (bytes, _) = await _ship.DocumentAsync(id, null);
        Assert.Equal("the file", System.Text.Encoding.UTF8.GetString(bytes));
        var files = _f.Http.Sent.Where(s => s.Url.StartsWith("https://files.")).ToList();
        Assert.Equal(2, files.Select(f => f.Url).Distinct().Count());
        Assert.All(files, f => Assert.Null(f.Authorization));
        using var ctx = _f.Db();
        var row = ctx.CardNexusOrders.Single();
        Assert.DoesNotContain(ctx.Entry(row).Properties, p => p.CurrentValue is string v && v.Contains("files.cardnexus.test"));
    }

    // ── Marking shipped ──

    [Fact]
    public async Task MarkShipped_TellsCardNexus_AndShipsHere()
    {
        var lot = SeedLot(3);
        var id = await Order(lot, quantity: 2);
        await _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest("6A12 3456 78901"), Clerk);

        Assert.Equal("shipped", (string)_sales["OR-1"]["status"]!);
        Assert.Equal(("shipped", Tracking), (Row().Status, Row().TrackingNumber));
        var order = Here(id);
        Assert.Equal((OrderStatus.Shipped, Tracking, "Colissimo"), (order.Status, order.TrackingNumber, order.Carrier));
        using var ctx = _f.Db();
        Assert.Equal(1, ctx.Lots.Single(l => l.Id == lot).Quantity);
        await _ship.RunAsync(); // nothing is left to tell
        Assert.Equal(1, Calls("mark-shipped"));
    }

    [Theory]
    [InlineData(null, 400)] // tracked shipping was paid for
    [InlineData("abc", 400)]
    [InlineData("12/34567", 400)]
    public async Task MarkShipped_ChecksTheNumberFirst(string? number, int status)
    {
        var id = await Order();
        var ex = await Assert.ThrowsAsync<CheckoutException>(() => _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest(number), Clerk));
        Assert.Equal((status, 0, OrderStatus.Created), (ex.StatusCode, Calls("mark-shipped"), Here(id).Status));
    }

    [Fact]
    public async Task AnUntrackedOrder_ShipsWithoutANumber_AndAManagedOneNeedsItsLabel()
    {
        var id = await Order(service: "untracked");
        await _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest(), Clerk);
        Assert.Equal(OrderStatus.Shipped, Here(id).Status);

        Sell("OR-2", null, managed: true);
        var managed = (await Import())["OR-2"];
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _ship.MarkShippedAsync(managed, new MarkCardNexusShippedRequest(Tracking), Clerk))).StatusCode);
        // Over €1,000 out of the EU: signed for instead of a label.
        await _ship.MarkShippedAsync(managed, new MarkCardNexusShippedRequest(Tracking, SignatureConfirmed: true), Clerk);
        Assert.Contains("\"signatureConfirmed\":true", _f.Http.Sent.Last(s => s.Url.EndsWith("mark-shipped")).Body);
    }

    [Fact]
    public async Task ALostAnswer_IsLookedUp_AndARealFailureShipsNothingHere()
    {
        var id = await Order();
        _refuse = p => p.EndsWith("mark-shipped") ? (HttpStatusCode.BadGateway, "") : null;
        await Assert.ThrowsAsync<OmniCard.CardNexus.CardNexusApiException>(() => _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest(Tracking), Clerk));
        Assert.Equal(OrderStatus.Created, Here(id).Status);
        _refuse = null;
        _loseAnswer = p => p.EndsWith("mark-shipped") ? (HttpStatusCode.BadGateway, "") : null;
        await _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest(Tracking), Clerk);
        Assert.Equal((OrderStatus.Shipped, "shipped"), (Here(id).Status, Row().Status));
    }

    // ── Refunds ──

    private async Task Refund(string number, decimal amount)
    {
        _sales[number]["refunded"] = new JsonObject { ["amount"] = amount, ["currency"] = "EUR" };
        _sales[number]["updatedAt"] = _clock.Now;
        await Import();
        await _ship.RunAsync();
    }

    private (decimal Profit, decimal Refunds, decimal Returns) Money()
    {
        var (realized, sales) = (_analytics.GetRealized(), new OmniCard.Web.Services.Reports.SalesReportService(_f.Factory, [], _clock).Sales(
            new(new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31), null, "channel", null), null));
        Assert.Equal(realized.NetProfit + realized.TotalShippingCharged, sales.Totals.Profit); // only that one counts shipping
        return (realized.NetProfit, realized.TotalMarketplaceRefunds, sales.Totals.Returns);
    }

    [Fact]
    public async Task ACardNexusRefund_ComesOffTheProfitOnce_AlsoWhenTheCopiesAreTakenBackLater()
    {
        var id = await Order(SeedLot(2), quantity: 2);
        await Refund("OR-1", 1m);
        Assert.Empty(_f.Db().CardNexusRefundEntries); // nothing is sold before it ships

        await _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest(Tracking), Clerk);
        var before = Money();
        Assert.Equal(0m, before.Refunds);
        await _ship.RunAsync();
        await _ship.RunAsync();
        Assert.Equal((before.Profit - 1m, 1m, 1m), Money());

        await Refund("OR-1", 5m);
        Assert.Equal((before.Profit - 5m, 5m, 5m), Money());

        // The copies come back after all: the same money, now with the return.
        var line = _f.Db().OrderLines.Single(l => l.OrderId == id).Id;
        _returns.Return(id, new ReturnRequest
            {
                Lines = [new ReturnLineRequest { OrderLineId = line, Quantity = 1, Restock = true, LocationId = _shelf }],
                Refunds = [new CounterPaymentRequest { Tender = "Other", Amount = 5m }],
            }, SiteAccess.Unrestricted, new Returner(null, "clerk", true));
        await _ship.RunAsync();
        Assert.Equal((before.Profit - 5m + 2m, 0m, 5m), Money()); // its cost is stock again
        Assert.Equal([1m, 4m, -5m], _f.Db().CardNexusRefundEntries.OrderBy(e => e.Id).Select(e => e.Goods).ToList());
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 0)] // the buyer paid CardNexus for shipping
    public async Task AFullRefund_TakesTheShippingBackToo_WhenItWasTheStores(bool managed, int shipping)
    {
        var id = await Order(managed: managed);
        if (managed) await _ship.BuyLabelAsync(id, "m1", Clerk);
        await _orders.SetStatusAsync(id, OrderStatus.Shipped);
        await Refund("OR-1", 7m);
        var entry = Assert.Single(_f.Db().CardNexusRefundEntries);
        Assert.Equal((5m, (decimal)shipping), (entry.Goods, entry.Shipping));
        Assert.Equal(0m, _analytics.GetRealized().TotalShippingCharged);
    }

    // ── Batches ──

    [Fact]
    public async Task ABatch_ShipsWhatCardNexusShipped_AndReportsTheRest()
    {
        Sell("OR-1", SeedLot());
        Sell("OR-2", SeedLot());
        Sell("OR-3", null, managed: true);
        var ids = await Import();
        var started = await _ship.StartBatchAsync([new(ids["OR-1"], Tracking), new(ids["OR-2"], "BAD-NUMBER"), new(ids["OR-3"])], Clerk);
        Assert.Equal(["waiting", "waiting", "failed"], ids.Values.Order().Select(id => started.Single(r => r.OrderId == id).State));
        Assert.Equal(2, _batch!.Count);

        await _ship.RunAsync();
        Assert.True(_ship.HasOpenBatches);
        Assert.Equal(OrderStatus.Created, Here(ids["OR-1"]).Status);
        await Assert.ThrowsAsync<CheckoutException>(() => _ship.MarkShippedAsync(ids["OR-1"], new MarkCardNexusShippedRequest(Tracking), Clerk)); // not twice

        _batch[0]["outcome"] = "shipped";
        _batch[0]["carrier"] = "Colissimo";
        _batch[1]["outcome"] = "failed";
        _batch[1]["code"] = "TRACKING_REGISTRATION_FAILED";
        _batchStatus = "completed";
        await _ship.RunAsync();
        await _ship.RunAsync();

        Assert.False(_ship.HasOpenBatches);
        Assert.Equal((OrderStatus.Shipped, Tracking), (Here(ids["OR-1"]).Status, Here(ids["OR-1"]).TrackingNumber));
        Assert.Equal(OrderStatus.Created, Here(ids["OR-2"]).Status);
        var status = _ship.BatchStatus([ids["OR-1"], ids["OR-2"]]);
        Assert.Equal("shipped", status.Single(r => r.OrderId == ids["OR-1"]).State);
        Assert.Contains("tracking number", status.Single(r => r.OrderId == ids["OR-2"]).Error);
        using var ctx = _f.Db();
        Assert.Single(ctx.Notifications, n => n.Kind == NotificationKinds.CardNexusShipFailed);
    }

    [Fact]
    public async Task ABatchCardNexusRefuses_SaysSo()
    {
        _batch = []; // another one is running
        var id = await Order();
        var result = Assert.Single(await _ship.StartBatchAsync([new(id, Tracking)], Clerk));
        Assert.Equal("failed", result.State);
        Assert.Contains("earlier batch", result.Error);
        Assert.Null(Row().ShipBatchId);
    }

    // ── By itself ──

    [Fact]
    public async Task AnOrderShippedInOmniCard_IsToldToCardNexus_Once()
    {
        var id = await Order();
        await _orders.SetStatusAsync(id, OrderStatus.Shipped);
        await _ship.RunAsync();
        Assert.Equal(0, Calls("mark-shipped")); // it has no number yet

        using (var ctx = _f.Db())
        {
            ctx.Orders.Single().TrackingNumber = Tracking;
            ctx.SaveChanges();
        }
        await _ship.RunAsync();
        await _ship.RunAsync();
        Assert.Equal(1, Calls("mark-shipped"));
        Assert.Equal(("shipped", null), (Row().Status, Row().ShipError));
    }

    [Fact]
    public async Task ARefusalToMarkShipped_IsKept_AndNotRepeated()
    {
        var id = await Order(service: "untracked");
        await _orders.SetStatusAsync(id, OrderStatus.Shipped);
        _refuse = p => p.EndsWith("mark-shipped") ? (HttpStatusCode.UnprocessableEntity, Error("SIGNATURE_REQUIRED", 422)) : null;
        await _ship.RunAsync();
        await _ship.RunAsync();
        Assert.Equal(1, Calls("mark-shipped"));
        Assert.Contains("signature", Row().ShipError);
        _refuse = null;
        await _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest(SignatureConfirmed: true), Clerk); // by hand
        Assert.Equal(("shipped", null), (Row().Status, Row().ShipError));
    }

    [Fact]
    public async Task AnUnreachableCardNexus_IsTriedAgainLater()
    {
        var id = await Order(service: "untracked");
        await _orders.SetStatusAsync(id, OrderStatus.Shipped);
        _refuse = p => p.EndsWith("mark-shipped") ? (HttpStatusCode.BadGateway, "") : null;
        await _ship.RunAsync();
        _refuse = null;
        await _ship.RunAsync();
        Assert.Equal("pending_shipment", Row().Status); // not yet
        _clock.Now = _clock.Now.AddMinutes(2);
        await _ship.RunAsync();
        Assert.Equal("shipped", Row().Status);
    }

    [Fact]
    public async Task WhatShipsOnCardNexus_ShipsHere_UnlessCopiesAreMissing_AndOnlyOnce()
    {
        Sell("OR-1", SeedLot(), managed: true);
        Sell("OR-2", null);
        var ids = await Import();
        foreach (var sale in _sales.Values)
        {
            Shipped(sale, "MR123456");
            sale["updatedAt"] = _clock.Now;
        }
        await Import();
        await _ship.RunAsync();
        Assert.Equal((OrderStatus.Shipped, OrderStatus.Created), (Here(ids["OR-1"]).Status, Here(ids["OR-2"]).Status));

        await _orders.SetStatusAsync(ids["OR-1"], OrderStatus.Packed); // somebody moved it back
        await _ship.RunAsync();
        Assert.Equal(OrderStatus.Packed, Here(ids["OR-1"]).Status);
    }

    // ── Tracking corrections ──

    [Fact]
    public async Task ACorrection_ChangesBothSides_AndNeedsAReason()
    {
        var id = await Order();
        var fix = new CorrectCardNexusTrackingRequest("6A99999999999", "typo");
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _ship.CorrectTrackingAsync(id, fix, Clerk))).StatusCode); // not shipped
        await _ship.MarkShippedAsync(id, new MarkCardNexusShippedRequest(Tracking), Clerk);
        Assert.Equal(400, (await Assert.ThrowsAsync<CheckoutException>(() => _ship.CorrectTrackingAsync(id, fix with { Reason = "other" }, Clerk))).StatusCode);

        // CardNexus doesn't honour a key here: a lost answer is looked up, not sent again.
        _loseAnswer = p => p.EndsWith("/tracking") ? (HttpStatusCode.BadGateway, "") : null;
        await _ship.CorrectTrackingAsync(id, fix, Clerk);
        Assert.Equal(1, Calls("tracking"));
        Assert.Equal(("6A99999999999", "6A99999999999"), (Row().TrackingNumber, Here(id).TrackingNumber));
        Assert.Contains(Audited(), a => a.Contains($"from {Tracking} to 6A99999999999"));
    }

    // ── Cancellations ──

    private async Task AskToCancel()
    {
        _sales["OR-1"]["status"] = "cancellation_requested";
        _sales["OR-1"]["cancellation"] = new JsonObject { ["reason"] = "changed_mind", ["autoAcceptAt"] = _clock.Now.AddDays(1) };
        _sales["OR-1"]["updatedAt"] = _clock.Now;
        await _sync.RefreshAsync(Row());
    }

    [Fact]
    public async Task AcceptingACancellation_FreesTheReservedCopies()
    {
        var lot = SeedLot(2);
        var id = await Order(lot, quantity: 2);
        Assert.Equal(409, (await Assert.ThrowsAsync<CheckoutException>(() => _ship.AcceptCancellationAsync(id, true, SiteAccess.Unrestricted, Clerk))).StatusCode);
        await AskToCancel();
        Assert.NotNull(Row().CancelAutoAcceptAt);
        Assert.Null(await _ship.AcceptCancellationAsync(id, true, SiteAccess.Unrestricted, Clerk));

        Assert.Equal(("cancelled_buyer", OrderStatus.Cancelled), (Row().Status, Here(id).Status));
        using var ctx = _f.Db();
        Assert.Equal(2, ctx.Lots.Single(l => l.Id == lot).Quantity);
        Assert.False(StockAvailability.CommittedCopies(ctx).ContainsKey(lot));
        Assert.Contains(Audited(), a => a.StartsWith("Cancellation of CardNexus order OR-1 accepted"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AcceptingACancellation_AfterTheStockLeft_TakesItBackWhenAsked(bool restock)
    {
        var lot = SeedLot(3);
        var id = await Order(lot, quantity: 2);
        await _orders.SetStatusAsync(id, OrderStatus.Shipped);
        Assert.Equal(10m, _analytics.GetRealized().TotalProceeds);
        await AskToCancel();
        await _ship.RunAsync();
        Assert.Equal(0, Calls("mark-shipped")); // someone has to decide first
        Assert.Null(await _ship.AcceptCancellationAsync(id, restock, SiteAccess.Unrestricted, Clerk));

        using var ctx = _f.Db();
        Assert.Equal(restock ? 3 : 1, ctx.Lots.Single(l => l.Id == lot).Quantity);
        var realized = _analytics.GetRealized();
        Assert.Equal(restock ? (0, 0m, 0m) : (2, 10m, 4m), (realized.TotalSold, realized.TotalProceeds, realized.TotalCost));
    }

    // ── Pre-orders ──

    [Fact]
    public async Task Postponing_MovesTheDates_AndKeepsTheReason()
    {
        Sell("OR-1", SeedLot(), shipsOn: "2027-01-15");
        Sell("OR-2", SeedLot());
        var ids = await Import();
        var results = await _ship.PostponeAsync([ids["OR-1"], ids["OR-2"]], new DateOnly(2027, 2, 1), "Distributor delay", Clerk);

        Assert.Equal(["postponed", "not_preorder"], results.OrderBy(r => r.OrderId).Select(r => r.Outcome));
        Assert.Equal((new DateOnly(2027, 2, 1), new DateTime(2027, 2, 1, 22, 0, 0)), (Row().ShipsOn, Row().ShipBy));
        Assert.Contains("2027-02-01", Here(ids["OR-1"]).Notes);
        Assert.Contains("\"shipsOn\":\"2027-02-01\"", _f.Http.Sent[^1].Body);
        Assert.Contains(Audited(), a => a.EndsWith("to 2027-02-01. [Distributor delay]"));
    }

    [Theory]
    [InlineData("2026-12-31")]
    [InlineData("2027-04-01")]
    public async Task ADateCardNexusWontTake_IsRefusedHere(string day)
    {
        var id = await Order(shipsOn: "2027-01-15");
        Assert.Equal(400, (await Assert.ThrowsAsync<CheckoutException>(() => _ship.PostponeAsync([id], DateOnly.Parse(day), null, Clerk))).StatusCode);
        Assert.Equal(0, Calls("postpone"));
    }
}
