using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.CardNexus;
using OmniCard.Collection.Sales;
using OmniCard.Collection.Sales.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Services.CardNexus;
using OmniCard.Web.Services.Ebay;
using OmniCard.Web.Services.Sales;
using static OmniCard.Tests.Services.CardNexus.CardNexusFixture;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>Stock → CardNexus lines (issue #346) over a pretend CardNexus.</summary>
public sealed class CardNexusStockSyncTests : IDisposable
{
    private readonly CardNexusFixture _f = new();
    private readonly PretendCardNexus _nexus;
    private readonly Clock _clock = new();
    private readonly CardNexusOrderSync _orders;
    private readonly CardNexusStockSync _sync;
    private readonly SellableStockService _stock;
    private readonly PretendRates _rates = new() { Rate = 1m };
    private readonly string _dir = Directory.CreateTempSubdirectory("omnicard-cn").FullName;

    private sealed class Clock : TimeProvider
    {
        public DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    public CardNexusStockSyncTests()
    {
        _nexus = new PretendCardNexus(_f.Http, () => _clock.Now);
        _f.Http.Respond = _nexus.Answer;
        _orders = new CardNexusOrderSync(_f.Api, _f.Settings, new CardNexusOrderImporter(_f.Factory, NullLogger<CardNexusOrderImporter>.Instance),
            _f.Factory, _clock, NullLogger<CardNexusOrderSync>.Instance);
        _stock = new SellableStockService(_f.Factory);
        var paths = new Mock<IDataPathService>();
        paths.Setup(p => p.DataDirectory).Returns(_dir);
        _sync = new CardNexusStockSync(_f.Api, _f.Settings, _orders, _stock, new CounterSettingsService(paths.Object), [], new CardNexusStockSignal(),
            new CardNexusExchange(_rates, new ConfigurationBuilder().Build(), _f.Factory, _clock, NullLogger<CardNexusExchange>.Instance), _f.Factory, _clock, NullLogger<CardNexusStockSync>.Instance);
        _f.Settings.Save(null, Key, null, true, 5);
    }

    public void Dispose()
    {
        _f.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private int Lot(int quantity, decimal? price = 20m, int? tcgplayerId = 1002, ProductCategory category = ProductCategory.Box, Action<InventoryLot, Product>? change = null)
    {
        using var ctx = _f.Db();
        var product = new Product
        {
            Game = CardGame.Pokemon, Category = category, Name = "Box", SellPrice = price,
            TcgplayerProductId = tcgplayerId, GameCardId = tcgplayerId?.ToString(),
        };
        var lot = new InventoryLot { Product = product, Quantity = quantity };
        change?.Invoke(lot, product);
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private string List(int lotId, decimal? price = null)
    {
        using var ctx = _f.Db();
        var single = ctx.Lots.Include(l => l.Product).Single(l => l.Id == lotId).Product.Category == ProductCategory.Single;
        var row = new CardNexusListing { LotId = lotId, CustomId = CardNexusCustomId.For(lotId, single), Price = price, CreatedAt = _clock.Now };
        ctx.CardNexusListings.Add(row);
        ctx.SaveChanges();
        return row.CustomId;
    }

    /// <summary>Runs until nothing is left to do.</summary>
    private async Task Run(int runs = 6)
    {
        for (var i = 0; i < runs && await _sync.RunAsync(); i++) { }
    }

    private void SetQuantity(int lotId, int quantity)
    {
        using var ctx = _f.Db();
        ctx.Lots.Where(l => l.Id == lotId).ExecuteUpdate(s => s.SetProperty(l => l.Quantity, quantity));
    }

    private CardNexusListing Row(int lotId)
    {
        using var ctx = _f.Db();
        return ctx.CardNexusListings.AsNoTracking().Single(l => l.LotId == lotId);
    }

    private void Later(TimeSpan time) => _clock.Now += time;

    // ── The usual ──

    [Fact]
    public async Task ACopy_IsListedWithItsPriceAndIdentity_OnceOnly()
    {
        var sealedLot = Lot(3);
        var card = Lot(2, category: ProductCategory.Single, tcgplayerId: 1001, change: (l, p) => { p.Foil = true; l.Condition = "LP"; l.Language = "ja"; });
        var box = List(sealedLot);
        var single = List(card, 7.5m);
        Assert.Equal(("oc-inv-" + sealedLot, "oc-card-" + card), (box, single));
        await Run();
        await Run();

        Assert.Equal((3, 20m), (_nexus[box]!.Quantity, _nexus[box]!.Price));
        Assert.Equal((2, 7.5m), (_nexus[single]!.Quantity, _nexus[single]!.Price));
        var data = _nexus[single]!.Data;
        Assert.Equal((51001, "Foil", "LP", "ja"), ((int)data["productId"]!, (string)data["finish"]!, (string)data["condition"]!, (string)data["language"]!));
        Assert.Single(_nexus.Writes);
        Assert.Equal((_nexus[box]!.Id, 3, "listed"), (Row(sealedLot).InventoryLineId, Row(sealedLot).LastSyncedQuantity, CardNexusListingStatus.Of(Row(sealedLot))));
    }

    [Fact]
    public async Task ASlab_IsListedAsGraded_AndOneCardNexusDoesntTakeIsSaid()
    {
        var psa = Lot(1, category: ProductCategory.Single, change: (l, _) => { l.GradingCompany = GradingCompany.Bgs; l.Grade = "9.5"; l.CertNumber = "123"; });
        var sgc = Lot(1, category: ProductCategory.Single, change: (l, _) => { l.GradingCompany = GradingCompany.Sgc; l.Grade = "10"; });
        var id = List(psa, 100m);
        List(sgc, 100m);
        await Run();
        var data = _nexus[id]!.Data;
        Assert.Equal(("Beckett", "9.5", "123"), ((string)data["graded"]!["gradingService"]!, (string)data["graded"]!["grade"]!, (string)data["graded"]!["certification"]!));
        Assert.Null(data["condition"]);
        Assert.Equal(CardNexusListingError.Grade, Row(sgc).ErrorCode);
    }

    [Fact]
    public async Task StockThatChanges_IsSentAsADifference()
    {
        var lot = Lot(5);
        var id = List(lot);
        await Run();
        SetQuantity(lot, 3);
        await Run();
        Assert.Equal(-2, (int)_nexus.Writes[^1]["items"]![0]!["quantity"]!["adjust"]!);
        SetQuantity(lot, 6);
        await Run();
        Assert.Equal(3, (int)_nexus.Writes[^1]["items"]![0]!["quantity"]!["adjust"]!);
        Assert.Equal(6, _nexus[id]!.Quantity);
    }

    [Fact]
    public async Task TheLastCopy_TakesTheLineOff_AndACopyThatComesBackListsItAgain()
    {
        var lot = Lot(1);
        var id = List(lot);
        await Run();
        using (var ctx = _f.Db())
        {
            // Held for a customer: not free to sell.
            var customer = new Customer { Name = "Ada" };
            ctx.Customers.Add(customer);
            ctx.SaveChanges();
            var order = new Order { CustomerId = customer.Id, Channel = SalesChannel.Counter, Status = OrderStatus.Created };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, LotId = lot, Quantity = 1 });
            ctx.SaveChanges();
        }
        await Run();
        Assert.Null(_nexus[id]);
        Assert.Equal("soldOut", CardNexusListingStatus.Of(Row(lot)));
        using (var ctx = _f.Db()) ctx.Orders.ExecuteUpdate(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));
        await Run();
        Assert.Equal(1, _nexus[id]!.Quantity);
    }

    [Fact]
    public async Task QuantitiesGoIn50s_NewLinesIn200s()
    {
        var lots = Enumerable.Range(0, 230).Select(_ => Lot(5)).ToList();
        foreach (var lot in lots) List(lot);
        await Run();
        Assert.Equal([200, 30], _nexus.Writes.Select(w => w["lines"]!.AsArray().Count));
        using (var ctx = _f.Db()) ctx.Lots.ExecuteUpdate(s => s.SetProperty(l => l.Quantity, 4));
        _f.Http.Sent.Clear();
        await Run();
        Assert.Equal([50, 50, 50, 50, 30], _nexus.Writes.Select(w => w["items"]!.AsArray().Count));
        Assert.All(_nexus.Lines, l => Assert.Equal(4, l.Quantity));
    }

    [Fact]
    public async Task APriceChange_ChangesOnlyThePrice()
    {
        var lot = Lot(2);
        var id = List(lot);
        await Run();
        using (var ctx = _f.Db()) ctx.Products.ExecuteUpdate(s => s.SetProperty(p => p.SellPrice, 25m));
        Later(TimeSpan.FromHours(2));
        await Run();
        Assert.Equal((2, 25m), (_nexus[id]!.Quantity, _nexus[id]!.Price));
        Assert.Null(_nexus.Writes[^1]["items"]![0]!["quantity"]);
    }

    [Fact]
    public async Task ACopyThatBecomesAnotherOne_GetsANewLine()
    {
        var lot = Lot(1, category: ProductCategory.Single, change: (l, _) => l.Condition = "NM");
        var id = List(lot, 5m);
        await Run();
        var first = _nexus[id]!.Id;
        using (var ctx = _f.Db()) ctx.Lots.ExecuteUpdate(s => s.SetProperty(l => l.Condition, "HP"));
        await Run();
        Assert.NotEqual(first, _nexus[id]!.Id);
        Assert.Equal("HP", (string)_nexus[id]!.Data["condition"]!);
    }

    [Fact]
    public async Task Delisting_RemovesTheLineThenTheRow_AndSoDoesDeletingTheLot()
    {
        var (a, b) = (Lot(1), Lot(1));
        List(a);
        List(b);
        await Run();
        using (var ctx = _f.Db())
        {
            ctx.CardNexusListings.Where(l => l.LotId == a).ExecuteUpdate(s => s.SetProperty(l => l.IsListed, false));
            ctx.Lots.Where(l => l.Id == b).ExecuteDelete();
        }
        await Run();
        await Run();
        Assert.Empty(_nexus.Lines);
        using var after = _f.Db();
        Assert.Empty(after.CardNexusListings);
    }

    // ── Sales there ──

    [Fact]
    public async Task ASaleThere_LowersTheStock_AndSendsNothingBack()
    {
        var lot = Lot(3);
        var id = List(lot);
        await Run();
        var writes = _nexus.Writes.Count;
        _nexus.Sell("OR-1", id, 2);
        await _orders.SyncNowAsync(_ => true);
        await Run();
        Assert.Equal((1, writes), (_nexus[id]!.Quantity, _nexus.Writes.Count));
        Assert.Equal(1, _stock.Available(lot));

        // Cancelled: its copies are back on both sides.
        _nexus[id]!.Quantity += 2;
        _nexus.Sales["OR-1"]["status"] = "cancelled_by_buyer";
        Later(TimeSpan.FromMinutes(1));
        _nexus.Sales["OR-1"]["updatedAt"] = _clock.Now;
        await _orders.SyncNowAsync(_ => true);
        await Run();
        Assert.Equal((3, writes), (_nexus[id]!.Quantity, _nexus.Writes.Count));
    }

    [Fact]
    public async Task ASaleNotSeenYet_AndOneAtTheRegister_DontUndoEachOther()
    {
        var lot = Lot(5);
        var id = List(lot);
        await Run();
        _nexus.Sell("OR-1", id, 1);
        SetQuantity(lot, 3);
        await Run();
        Assert.Equal(2, _nexus[id]!.Quantity);
        await _orders.SyncNowAsync(_ => true);
        await Run();
        Assert.Equal((2, 2), (_nexus[id]!.Quantity, _stock.Available(lot)));
    }

    [Fact]
    public async Task CopiesThatVanishedThere_ArentOfferedAgain_UntilTheirOrderIsIn()
    {
        var lot = Lot(3);
        var id = List(lot);
        await Run();
        // An order that isn't paid yet: CardNexus took the copies, OmniCard doesn't hear of it.
        _nexus.Sell("OR-1", id, 2, status: "pending_payment");
        SetQuantity(lot, 2);
        await Run();
        // Taking one off would have left none: the line is read again instead.
        Assert.Equal(1, _nexus[id]!.Quantity);
        Assert.NotNull(Row(lot).SettleUntil);
        _nexus.Sales["OR-1"]["status"] = "pending_shipment";
        Later(TimeSpan.FromMinutes(1));
        _nexus.Sales["OR-1"]["updatedAt"] = _clock.Now;
        await _orders.SyncNowAsync(_ => true);
        await Run();
        // Both copies are promised.
        Assert.Null(_nexus[id]);
        Assert.Equal(0, _stock.Available(lot));
    }

    // ── When it goes wrong ──

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChangeWithoutAnAnswer_IsMadeOnce(bool carriedOut)
    {
        var lot = Lot(5);
        var id = List(lot);
        await Run();
        SetQuantity(lot, 3);
        (HttpStatusCode, string)? Down(HttpRequestMessage r) =>
            r.RequestUri!.AbsolutePath.EndsWith("update") ? (HttpStatusCode.BadGateway, "<html>") : null;
        if (carriedOut) _nexus.LoseAnswer = Down;
        else _nexus.Refuse = Down;
        await Run();
        Assert.NotNull(_f.Settings.Get(null)!.LastStockSyncError);
        _nexus.LoseAnswer = _nexus.Refuse = null;
        SetQuantity(lot, 2);
        Later(TimeSpan.FromMinutes(2));
        await Run();
        Assert.Equal((2, 2), (_nexus[id]!.Quantity, Row(lot).LastSyncedQuantity));
        Assert.Null(_f.Settings.Get(null)!.LastStockSyncError);
    }

    [Fact]
    public async Task ACallNoLongerRemembered_IsntRepeated_TheLineIsRead()
    {
        var lot = Lot(5);
        var id = List(lot);
        await Run();
        SetQuantity(lot, 3);
        _nexus.LoseAnswer = r => r.RequestUri!.AbsolutePath.EndsWith("update") ? (HttpStatusCode.BadGateway, "") : null;
        await Run();
        _nexus.LoseAnswer = null;
        Later(TimeSpan.FromHours(30));
        await Run();
        Assert.Equal((3, 3), (_nexus[id]!.Quantity, Row(lot).LastSyncedQuantity));
    }

    [Fact]
    public async Task AnotherCurrency_IsSaid_AndRightedByAskingTheAccount()
    {
        var lot = Lot(1);
        var id = List(lot);
        await _f.Settings.TestAsync(null);
        _nexus.Currency = "GBP";
        await Run(1);
        Assert.Equal("CURRENCY_MISMATCH", Row(lot).ErrorCode);
        Assert.Contains("GBP", Row(lot).Error);
        await Run();
        Assert.Equal((1, "GBP"), (_nexus[id]!.Quantity, Row(lot).ListedCurrency));
        Assert.Null(Row(lot).ErrorCode);
    }

    [Fact]
    public async Task OmniCardsPrice_IsConverted_AndFollowsTheRate_ATypedOneStays()
    {
        _rates.Rate = 1.1m;
        var (follows, typed) = (Lot(1), Lot(1));
        var (id, typedId) = (List(follows), List(typed, price: 20m));
        await Run();
        Assert.Equal((18.18m, 20m), (_nexus[id]!.Price, _nexus[typedId]!.Price));

        _rates.Rate = 1.25m;
        Later(TimeSpan.FromHours(13));
        await Run();
        Assert.Equal((16m, 20m), (_nexus[id]!.Price, _nexus[typedId]!.Price));
    }

    [Fact]
    public async Task WithoutARate_NothingIsOfferedAtTheWrongPrice_AndStockStillFollows()
    {
        var old = Lot(3);
        var oldId = List(old);
        await Run();
        // No rate any more, and none known from before (a restart, or another currency).
        _rates.Status = HttpStatusCode.ServiceUnavailable;
        Later(TimeSpan.FromDays(9));
        using (var ctx = _f.Db()) ctx.CardNexusListings.ExecuteUpdate(s => s.SetProperty(l => l.TargetCurrency, (string?)null));
        SetQuantity(old, 2);
        var (added, typed) = (Lot(1), Lot(1));
        var (addedId, typedId) = (List(added), List(typed, price: 5m));
        await Run();
        Assert.Equal((2, 20m), (_nexus[oldId]!.Quantity, _nexus[oldId]!.Price));
        Assert.Null(_nexus[addedId]);
        Assert.Equal(CardNexusListingError.NoRate, Row(added).ErrorCode);
        Assert.Equal(5m, _nexus[typedId]!.Price);

        // A full replacement would send the copy without a price to 0.
        _sync.RequestReconcile(_f.Settings.Active().Single(), "me");
        await Run();
        Assert.Null(_nexus.Import);
        using (var ctx = _f.Db()) Assert.Contains("exchange rate", ctx.CardNexusBulkJobs.Single().Error);

        _rates.Status = HttpStatusCode.OK;
        _rates.Rate = 2m;
        Later(TimeSpan.FromMinutes(16));
        await Run();
        Assert.Equal((10m, 10m), (_nexus[oldId]!.Price, _nexus[addedId]!.Price));
        Assert.Null(Row(added).ErrorCode);
    }

    [Fact]
    public async Task ARefusedLine_DoesntStopTheOthers_AndWaits()
    {
        var (early, fine) = (Lot(1), Lot(1));
        _nexus.RefuseLine["oc-inv-" + early] = "UNRELEASED_SEALED_PRO_ONLY";
        List(early);
        var id = List(fine);
        await Run();
        await Run();
        Assert.NotNull(_nexus[id]);
        Assert.Equal("UNRELEASED_SEALED_PRO_ONLY", Row(early).ErrorCode);
        Assert.Contains("Pro", Row(early).Error);
        Assert.Single(_nexus.Writes);
    }

    [Fact]
    public async Task AWholeCallRefusedForOneLine_IsSentLineByLine()
    {
        var (early, fine) = (Lot(1), Lot(1));
        _nexus.Refuse = r => r.RequestUri!.AbsolutePath == "/v1/inventory" && r.Method == HttpMethod.Post && _f.Http.Sent[^1].Body!.Contains($"oc-inv-{early}\"")
            ? (HttpStatusCode.Forbidden, Error("UNRELEASED_SEALED_PRO_ONLY", 403)) : null;
        List(early);
        var id = List(fine);
        await Run();
        await Run();
        Assert.NotNull(_nexus[id]);
        Assert.Equal("UNRELEASED_SEALED_PRO_ONLY", Row(early).ErrorCode);
    }

    [Fact]
    public async Task WhatCantBeListed_SaysWhy()
    {
        var noId = Lot(1, tcgplayerId: null);
        var unknown = Lot(1, tcgplayerId: 4242);
        var noPrice = Lot(1, price: null);
        var noFinish = Lot(1, category: ProductCategory.Single, change: (_, p) => { p.Foil = true; p.FoilType = "Reverse Holofoil"; });
        foreach (var lot in new[] { noId, unknown, noPrice }) List(lot);
        List(noFinish, 1m);
        await Run();
        Assert.Equal(["NO_PRODUCT_ID", "UNKNOWN_PRODUCT", "NO_PRICE", "NO_FINISH"], new[] { noId, unknown, noPrice, noFinish }.Select(l => Row(l).ErrorCode));
        Assert.Empty(_nexus.Lines);
    }

    [Fact]
    public async Task ARefusedKey_IsTheAccountsError_NotTheCopies()
    {
        var lot = Lot(1);
        List(lot);
        await _f.Settings.TestAsync(null);
        _nexus.Refuse = r => r.Method == HttpMethod.Post && r.RequestUri!.AbsolutePath == "/v1/inventory"
            ? (HttpStatusCode.Forbidden, Error("FORBIDDEN", 403, data: """{"required":["inventory:write"]}""")) : null;
        await Run();
        Assert.Contains("inventory:write", _f.Settings.Get(null)!.LastStockSyncError);
        Assert.Null(Row(lot).ErrorCode);
        _f.Http.Sent.Clear();
        await Run();
        Assert.Empty(_f.Http.Sent);
    }

    // ── Another account, or none ──

    [Fact]
    public async Task RemovingTheConnection_KeepsTheListings_AndConnectingAgainFindsTheirLines()
    {
        var lot = Lot(4);
        var id = List(lot, 9m);
        await Run();
        _f.Settings.Remove(null);
        Assert.Equal("notConnected", CardNexusListingStatus.Of(Row(lot)));
        SetQuantity(lot, 2);
        _f.Settings.Save(null, Key, null, true, 5);
        await Run();
        Assert.Equal((2, 9m), (_nexus[id]!.Quantity, _nexus[id]!.Price));
        Assert.Single(_nexus.Lines);
    }

    [Fact]
    public async Task Linking_TakesOverLinesWithOmniCardsIds_AtTheirPrice()
    {
        var lot = Lot(2);
        _nexus.Add("oc-inv-" + lot, 5, 33m);
        _nexus.Add("oc-inv-99999", 1, 1m);
        _nexus.Add("oc-card-" + lot, 1, 1m);
        _nexus.Add("theirs", 1, 1m);
        Assert.Equal((1, 2), await _sync.LinkAsync(_f.Settings.Get(null)!));
        await Run();
        Assert.Equal((2, 33m), (_nexus["oc-inv-" + lot]!.Quantity, _nexus["oc-inv-" + lot]!.Price));
        Assert.Equal(33m, Row(lot).Price);
    }

    // ── Reconciliation ──

    private CardNexusBulkJob Job()
    {
        using var ctx = _f.Db();
        return ctx.CardNexusBulkJobs.AsNoTracking().OrderByDescending(j => j.Id).First();
    }

    [Fact]
    public async Task AReconciliation_ReplacesEverything_AndReportsRefusedRows()
    {
        var (a, b, c) = (Lot(4), Lot(2), Lot(1));
        var (idA, idB, _) = (List(a), List(b), List(c));
        await Run();
        _nexus[idA]!.Quantity = 9;       // changed by hand there
        _nexus.Add("theirs", 7, 1m);
        _sync.RequestReconcile(_f.Settings.Get(null)!, "Ada");
        await _sync.RunAsync();
        Assert.Equal([4, 2, 1], _nexus.Import!.Select(r => (int)r!["quantity"]!));
        Assert.Equal((CardNexusBulkJobStatus.Processing, 3), (Job().Status, Job().Total));

        // Stock sold meanwhile waits for the end: CardNexus takes no changes now.
        SetQuantity(a, 3);
        await _sync.RunAsync();
        Assert.Equal(CardNexusBulkJobStatus.Processing, Job().Status);
        _nexus.RowErrors.Add(new JsonObject { ["row"] = 1, ["code"] = "INVALID_FINISH", ["message"] = "No such finish." });
        _nexus.FinishImport();
        await Run();
        Assert.Equal((CardNexusBulkJobStatus.Completed, 2, 1, "Ada"), (Job().Status, Job().Succeeded, Job().Failed, Job().StartedBy));
        Assert.Equal([new CardNexusJobRowError(b, "INVALID_FINISH", "No such finish.")], JsonSerializer.Deserialize<List<CardNexusJobRowError>>(Job().ErrorsJson!)!);
        Assert.Equal((3, 0), (_nexus[idA]!.Quantity, _nexus["theirs"]!.Quantity));
        Assert.Equal("INVALID_FINISH", Row(b).ErrorCode);
        // Tried again later, and by itself right.
        Later(TimeSpan.FromHours(2));
        await Run();
        Assert.Equal(2, _nexus[idB]!.Quantity);
        using var ctx = _f.Db();
        Assert.Empty(ctx.Notifications);
    }

    [Fact]
    public async Task ASaleDuringAReconciliation_IsntPutUpAgain()
    {
        var lot = Lot(4);
        var id = List(lot);
        await Run();
        _sync.RequestReconcile(_f.Settings.Get(null)!, "Ada");
        await _sync.RunAsync();
        _nexus.Sell("OR-1", id, 1);  // before the file overwrites the line
        _nexus.FinishImport();
        Assert.Equal(4, _nexus[id]!.Quantity);
        await Run();
        Assert.Equal((3, 3), (_nexus[id]!.Quantity, _stock.Available(lot)));
    }

    [Fact]
    public async Task ANightlyReconciliation_RunsOnceANight_AndWarnsWhenItFails()
    {
        List(Lot(1));
        _f.Settings.Save(null, null, null, true, 5, nightlyReconcile: true);
        await Run();
        using (var ctx = _f.Db()) Assert.Empty(ctx.CardNexusBulkJobs);
        _clock.Now = new DateTime(2027, 1, 1, 3, 5, 0, DateTimeKind.Utc);
        await _sync.RunAsync();
        Assert.True(Job().IsNightly);
        _nexus.JobStatus = "failed";
        await Run();
        Assert.Equal((CardNexusBulkJobStatus.Failed, "The file is broken."), (Job().Status, Job().Error));
        using var after = _f.Db();
        Assert.Single(after.CardNexusBulkJobs);
        Assert.Equal(NotificationKinds.CardNexusReconcileFailed, after.Notifications.Single().Kind);
    }

    [Fact]
    public async Task NothingToSell_IsNeverSent()
    {
        List(Lot(0));
        _nexus.Add("theirs", 7, 1m);
        _sync.RequestReconcile(_f.Settings.Get(null)!, "Ada");
        await Run();
        Assert.Null(_nexus.Import);
        Assert.Equal(CardNexusBulkJobStatus.Failed, Job().Status);
    }

    // ── Webhooks ──

    [Theory]
    [InlineData("order", true)]
    [InlineData("order_cancelled", true)]
    [InlineData("edit", false)]
    [InlineData("import", false)]
    [InlineData("listing", false)]
    public async Task AStockWebhook_ReadsTheOrders_OnlyWhenAnOrderCausedIt(string reason, bool acts)
    {
        var lot = Lot(2);
        var id = List(lot);
        await Run();
        await _orders.RunDueAsync();
        _nexus.Sell("OR-1", id);
        using var payload = JsonDocument.Parse($$$"""{"eventId":"e1","type":"inventory.quantity.changed","data":{"reason":"{{{reason}}}","changes":[]}}""");
        Assert.Equal(acts, _orders.Accept(_f.Settings.Get(null)!, payload.RootElement));
        await _orders.RunDueAsync();
        Assert.Equal(acts ? 1 : 2, _stock.Available(lot));
    }

    // ── eBay ──

    [Theory]
    [InlineData(1, true)]
    [InlineData(1, false)]
    public async Task ACopySoldThere_LeavesEbay_OrStaffAreTold(int quantity, bool ebayWorks)
    {
        var lot = Lot(quantity);
        var id = List(lot);
        await Run();
        using (var ctx = _f.Db())
        {
            ctx.Listings.Add(new Listing { LotId = lot, Channel = SalesChannel.Ebay, Status = ListingStatus.Listed, ListedPrice = 5m });
            ctx.EbayListings.Add(new EbayListing { LotId = lot, EbayItemId = "1", Status = EbayListingStatus.Active, ListedPrice = 5m });
            ctx.SaveChanges();
        }
        var ebay = new Mock<IEbayListingService>();
        ebay.Setup(e => e.EndListingAsync(It.IsAny<EbayListing>())).ReturnsAsync(ebayWorks);
        var ender = new ListingEnder(_f.Factory, new ListingService(_f.Factory, Mock.Of<ISalesSettingsService>()), ebay.Object, Mock.Of<ICardService>());
        var guard = new CardNexusEbayGuard(_stock, ender, ebay.Object, _f.Factory, _clock, NullLogger<CardNexusEbayGuard>.Instance);
        await guard.RunAsync();
        ebay.VerifyNoOtherCalls();

        _nexus.Sell("OR-1", id);
        await _orders.SyncNowAsync(_ => true);
        await guard.RunAsync();
        await guard.RunAsync();
        ebay.Verify(e => e.EndListingAsync(It.IsAny<EbayListing>()), Times.Once);
        using var after = _f.Db();
        Assert.Equal(ebayWorks ? 0 : 1, after.Notifications.Count(n => n.Kind == NotificationKinds.CardNexusEbayNotEnded));
    }

    [Theory]
    [InlineData(false, null, "Standard,Foil", "Standard")]
    [InlineData(true, null, "Standard,Foil", "Foil")]
    [InlineData(true, "Holofoil", "Holofoil,Reverse Holo", "Holofoil")]
    [InlineData(true, "Reverse Holofoil", "Holofoil,Reverse Holo", "Reverse Holo")]
    [InlineData(true, "Reverse Holofoil", "Standard,Foil", null)]
    [InlineData(true, "Etched", "Standard,Foil", null)]
    [InlineData(true, "Etched", "Etched", "Etched")]
    [InlineData(true, "Premium", "Standard,Foil", "Foil")]
    [InlineData(true, "Confetti", "Standard,Foil,Etched", "Foil")]
    [InlineData(true, "Cold Foil", "Rainbow Foil,Cold Foil", "Cold Foil")]
    [InlineData(false, null, "Foil,Etched", null)]
    public void Finishes_AreMatched(bool foil, string? type, string offered, string? expected) =>
        Assert.Equal(expected, CardNexusStockMapping.Finish(offered.Split(','), [], foil, type));
}
