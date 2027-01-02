using System.Net;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Collection.Sales.CardNexus;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.CardNexus;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>CardNexus sales in another currency count at the rate of the day they were made.</summary>
public sealed class CardNexusExchangeTests : IDisposable
{
    private static readonly DateTime Sold = new(2026, 12, 30, 9, 0, 0, DateTimeKind.Utc);
    private readonly CardNexusFixture _f = new();
    private readonly Clock _clock = new();
    private readonly PretendRates _rates = new();
    private readonly CardNexusOrderImporter _importer;
    private readonly CardNexusExchange _exchange;

    public CardNexusExchangeTests()
    {
        _importer = new CardNexusOrderImporter(_f.Factory, NullLogger<CardNexusOrderImporter>.Instance);
        _exchange = new CardNexusExchange(_rates, new ConfigurationBuilder().Build(), _f.Factory, _clock, NullLogger<CardNexusExchange>.Instance);
    }

    public void Dispose() => _f.Dispose();

    [Fact]
    public async Task ASaleInEuros_CountsInDollars_AtTheRateOfItsDay_AndStaysAtIt()
    {
        Import(Sale());
        Assert.Equal((10m, 2m, 0.5m), Counted()); // not known yet: as they are
        await _exchange.RunAsync();
        Assert.Equal((11m, 2.2m, 0.55m), Counted());
        Assert.Equal("https://api.frankfurter.dev/v2/rates?base=EUR&quotes=USD&date=2026-12-30", Assert.Single(_rates.Asked));

        // Another day's rate changes nothing, and what CardNexus corrects later is converted too.
        _rates.Rate = 2m;
        await _exchange.RunAsync();
        Import(Sale(fee: 1m, minutes: 5));
        Assert.Equal((11m, 2.2m, 1.1m), Counted());
        Assert.Single(_rates.Asked);
    }

    [Fact]
    public async Task WithoutARate_TheSaleStillComesIn_AndIsConvertedLater()
    {
        _rates.Status = HttpStatusCode.ServiceUnavailable;
        Import(Sale());
        await _exchange.RunAsync();
        await _exchange.RunAsync();
        Assert.Single(_rates.Asked); // not every 15 seconds
        Assert.Equal((10m, 2m, 0.5m), Counted());

        _rates.Status = HttpStatusCode.OK;
        _clock.Now = _clock.Now.AddMinutes(16);
        await _exchange.RunAsync();
        Assert.Equal((11m, 2.2m, 0.55m), Counted());
    }

    [Fact]
    public async Task AmountsSomebodyTyped_AreLeftAlone()
    {
        Import(Sale());
        using (var ctx = _f.Db())
        {
            ctx.Orders.Single().MarketplaceFees = 3m;
            ctx.OrderLines.Single().UnitSalePrice = 12m;
            ctx.SaveChanges();
        }
        await _exchange.RunAsync();
        Assert.Equal((12m, 2.2m, 3m), Counted());
    }

    [Fact]
    public async Task ASaleInDollars_NeedsNoRate()
    {
        Import(Sale(currency: "USD"));
        await _exchange.RunAsync();
        Assert.Empty(_rates.Asked);
        Assert.Equal((10m, 2m, 0.5m), Counted());
    }

    [Fact]
    public async Task AFullRefund_LeavesNothing_WhateverTheRateIsByThen()
    {
        Import(Sale());
        await _exchange.RunAsync();
        using (var ctx = _f.Db())
        {
            ctx.Orders.Single().Status = OrderStatus.Shipped;
            ctx.SaveChanges();
        }
        _rates.Rate = 2m;
        Import(Sale(refunded: 12m, minutes: 5));
        using (var ctx = _f.Db()) CardNexusRefundLedger.Settle(ctx, _clock.Now);
        var entry = Assert.Single(_f.Db().CardNexusRefundEntries);
        Assert.Equal((11m, 2.2m), (entry.Goods, entry.Shipping));
    }

    [Fact]
    public async Task TodaysRate_IsReadOnceADay_AndTheLastOneServesAWeek()
    {
        Assert.Equal(1m, await _exchange.TodayAsync("USD"));
        Assert.Empty(_rates.Asked);
        Assert.Equal(1.1m, await _exchange.TodayAsync("EUR"));
        _rates.Rate = 1.2m;
        Assert.Equal(1.1m, await _exchange.TodayAsync("EUR"));
        Assert.EndsWith("date=2026-12-31", Assert.Single(_rates.Asked));
        _clock.Now = _clock.Now.AddDays(1);
        Assert.Equal(1.2m, await _exchange.TodayAsync("EUR"));

        _rates.Status = HttpStatusCode.ServiceUnavailable;
        _clock.Now = _clock.Now.AddDays(7);
        Assert.Equal(1.2m, await _exchange.TodayAsync("EUR"));
        _clock.Now = _clock.Now.AddDays(1);
        Assert.Null(await _exchange.TodayAsync("EUR"));
    }

    [Theory]
    [InlineData(10, 1.0603, 9.43)]
    [InlineData(10, 1, 10)]
    [InlineData(0.01, 1.35, 0.01)]
    public void AStorePrice_IsDividedByTheRate_AndNeverNothing(decimal price, decimal rate, decimal expected) =>
        Assert.Equal(expected, CardNexusExchange.FromStore(price, rate));

    /// <summary>Agreeing to a price takes its own permission, not just editing listings.</summary>
    [Fact]
    public void AnsweringAnOffer_TakesItsOwnPermission()
    {
        var gate = typeof(CardNexusOffersController).GetMethod(nameof(CardNexusOffersController.Answer))!.GetCustomAttributesData()
            .Single(a => a.AttributeType == typeof(RequirePermissionAttribute));
        Assert.Contains(Permissions.SalesListingsOffers, gate.ConstructorArguments.SelectMany(a => a.Value is IEnumerable<CustomAttributeTypedArgument> many ? many : [a]).Select(a => a.Value as string));
    }

    private (decimal Price, decimal Shipping, decimal Fees) Counted()
    {
        using var ctx = _f.Db();
        var order = ctx.Orders.AsNoTracking().Single();
        return (ctx.OrderLines.AsNoTracking().Single().UnitSalePrice, order.ShippingChargedToBuyer, order.MarketplaceFees);
    }

    private void Import(CardNexusSale sale) => Assert.Empty(_importer.Apply([sale], null, _clock.Now).Failed);

    private int? _lot;
    private CardNexusSale Sale(string currency = "EUR", decimal fee = 0.5m, decimal refunded = 0m, int minutes = 0)
    {
        if (_lot is null)
        {
            using var ctx = _f.Db();
            var lot = new InventoryLot { Product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring" }, Quantity = 1 };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            _lot = lot.Id;
        }
        string Money(decimal v) => FormattableString.Invariant($$"""{ "currency":"{{currency}}", "amount":{{v}} }""");
        return System.Text.Json.JsonSerializer.Deserialize<CardNexusSale>($$"""
            {"orderNumber":"OR-1","status":"pending_shipment","placedAt":"{{Sold:O}}","updatedAt":"{{Sold.AddMinutes(minutes):O}}","currency":"{{currency}}",
             "items":[{"productName":"Sol Ring","quantity":1,"unitPrice":{{Money(10m)}},"customId":"oc-card-{{_lot}}"}],
             "subtotal":{{Money(10m)}},"shippingAmount":{{Money(2m)}},"shippingManagedByCardNexus":false,
             "sellerFee":{"percentage":5,"amount":{{Money(fee)}} },"refunded":{{Money(refunded)}},"buyer":{"id":"b1","username":"bella","country":"FR"} }
            """, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
    }
}
