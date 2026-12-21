using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Collection.Sales.Ebay;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;

namespace OmniCard.Tests.Services.Ebay;

/// <summary>eBay orders → OmniCard orders (issue #308): made once, matched to the listed lot, clamped to free copies,
/// cancelled and refunded with eBay, fees following eBay until someone types their own.</summary>
public sealed class EbayOrderImporterTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly EbayOrderImporter _importer;

    public EbayOrderImporterTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Database.EnsureCreated();
        _importer = new EbayOrderImporter(new TestDbContextFactory(_opts), NullLogger<EbayOrderImporter>.Instance);
    }

    public void Dispose() => _conn.Dispose();

    private OmniCardDbContext Ctx() => new(_opts);

    private int SeedLot(int quantity = 1, bool ebayListing = false, string itemId = "1100")
    {
        using var ctx = Ctx();
        var product = new Product
        {
            Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring", SetCode = "C21", SetName = "Commander 2021",
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = product.Id, Quantity = quantity };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        if (ebayListing)
        {
            ctx.EbayListings.Add(new EbayListing
            {
                LotId = lot.Id, EbayItemId = itemId, Status = EbayListingStatus.Active, CreatedAt = Now.AddDays(-3),
            });
            ctx.Listings.Add(new Listing
            {
                LotId = lot.Id, Channel = SalesChannel.Ebay, Status = ListingStatus.Listed, ListedPrice = 5m,
                Quantity = quantity, ListedAt = Now.AddDays(-3),
            });
            ctx.SaveChanges();
        }
        return lot.Id;
    }

    private static EbayOrderSnapshot Order(string id, int lotId, int quantity = 1, decimal cost = 5m, string? username = "buyer1",
        DateTime? modified = null, string? cancel = null, decimal refund = 0, decimal fee = 0.75m, string? sku = null) => new()
    {
        OrderId = id,
        CreationDate = Now.AddHours(-1),
        LastModifiedDate = modified ?? Now.AddHours(-1),
        FulfillmentStatus = "NOT_STARTED",
        PaymentStatus = "PAID",
        CancelState = cancel,
        PriceSubtotal = cost,
        DeliveryCost = 1.25m,
        Total = cost + 1.25m,
        TotalMarketplaceFee = fee,
        TotalDueSeller = cost + 1.25m - fee,
        RefundTotal = refund,
        ShipByDate = Now.AddDays(2),
        ShipToName = "Pat Buyer",
        ShipToAddress = "1 Main St\nSpringfield, IL 62701\nUS",
        Buyer = new EbayBuyerSnapshot
        {
            Username = username, FullName = "Pat Buyer", Email = "pat@example.test", AddressLine1 = "1 Main St",
            City = "Springfield", State = "IL", PostalCode = "62701", Country = "US",
        },
        Lines = [new EbayLineSnapshot
        {
            LineItemId = id + "-L1", LegacyItemId = "1100", Sku = sku ?? $"omnicard-{lotId}", Title = "Sol Ring",
            Quantity = quantity, LineItemCost = cost, Total = cost,
        }],
    };

    [Fact]
    public void NewOrder_BecomesOneCreatedEbayOrder_WithTheListedLot_AndANotification()
    {
        var lotId = SeedLot(quantity: 2);
        var result = _importer.Apply([Order("01-111", lotId)], Now);

        Assert.Equal(1, result.Created);
        using var ctx = Ctx();
        var order = Assert.Single(ctx.Orders.ToList());
        Assert.Equal(SalesChannel.Ebay, order.Channel);
        Assert.Equal(OrderStatus.Created, order.Status);
        Assert.Equal("01-111", order.OrderNumber);
        Assert.Equal(1.25m, order.ShippingChargedToBuyer);
        Assert.Equal(0.75m, order.MarketplaceFees);
        var line = Assert.Single(ctx.OrderLines.ToList());
        Assert.Equal(lotId, line.LotId);
        Assert.Equal(1, line.Quantity);
        Assert.Equal(5m, line.UnitSalePrice);
        Assert.False(line.Taxable);

        var customer = ctx.Customers.Single(c => c.Id == order.CustomerId);
        Assert.Equal("buyer1", customer.EbayUsername);
        Assert.Equal("Pat Buyer", customer.Name);

        var note = Assert.Single(ctx.Notifications.ToList());
        Assert.Equal(NotificationKinds.EbayOrderReceived, note.Kind);
        Assert.Equal(EbayOrderImporter.OrderLink(order.Id), note.Link);
        var row = ctx.EbayOrders.Include(o => o.Lines).Single();
        Assert.Equal(order.Id, row.OrderId);
        Assert.Equal(line.Id, Assert.Single(row.Lines).OrderLineId);
    }

    [Fact]
    public void SameOrderTwice_MakesOneOrder()
    {
        var lotId = SeedLot(quantity: 3);
        _importer.Apply([Order("01-222", lotId)], Now);
        var second = _importer.Apply([Order("01-222", lotId, modified: Now)], Now.AddMinutes(5));

        Assert.Equal(0, second.Created);
        Assert.Equal(1, second.Updated);
        using var ctx = Ctx();
        Assert.Single(ctx.Orders.ToList());
        Assert.Single(ctx.OrderLines.ToList());
        Assert.Single(ctx.EbayOrders.ToList());
        Assert.Single(ctx.Customers.ToList());
        Assert.Single(ctx.Notifications.ToList());
    }

    [Fact]
    public void MoreCopiesThanFree_IsClampedAndFlagged()
    {
        var lotId = SeedLot(quantity: 1);
        _importer.Apply([Order("01-333", lotId, quantity: 3, cost: 15m)], Now);

        using var ctx = Ctx();
        var line = Assert.Single(ctx.OrderLines.ToList());
        Assert.Equal(1, line.Quantity);
        Assert.Equal(5m, line.UnitSalePrice);
        Assert.Equal(2, ctx.EbayOrderLines.Single().UnmatchedQuantity);
        Assert.Contains(ctx.Notifications.ToList(), n => n.Kind == NotificationKinds.EbayUnmatched && n.IsWarning);
    }

    [Fact]
    public void UnknownSku_MakesALinelessOrderThatStillCountsItsValue()
    {
        var lotId = SeedLot();
        _importer.Apply([Order("01-444", lotId, sku: "someone-else-1")], Now);

        using var ctx = Ctx();
        var order = Assert.Single(ctx.Orders.ToList());
        Assert.Empty(ctx.OrderLines.ToList());
        Assert.Equal(1, order.ImportedItemCount);
        Assert.Equal(5m, order.ImportedProductValue);
    }

    [Fact]
    public void ListingItemId_FindsTheLot_WhenTheSkuIsMissing()
    {
        var lotId = SeedLot(ebayListing: true, itemId: "1100");
        _importer.Apply([Order("01-555", lotId, sku: "")], Now);

        using var ctx = Ctx();
        Assert.Equal(lotId, Assert.Single(ctx.OrderLines.ToList()).LotId);
    }

    [Fact]
    public void LastListedCopySold_MarksTheEbayListingSold()
    {
        var lotId = SeedLot(quantity: 1, ebayListing: true);
        _importer.Apply([Order("01-666", lotId)], Now);

        using var ctx = Ctx();
        var listing = ctx.EbayListings.Single();
        Assert.Equal(EbayListingStatus.Sold, listing.Status);
        Assert.Equal("buyer1", listing.BuyerUsername);
        Assert.Equal(5m, listing.SoldPrice);
    }

    [Fact]
    public void CopiesLeftOnTheListing_KeepItLive()
    {
        var lotId = SeedLot(quantity: 3, ebayListing: true);
        _importer.Apply([Order("01-667", lotId)], Now);

        using var ctx = Ctx();
        Assert.Equal(EbayListingStatus.Active, ctx.EbayListings.Single().Status);
    }

    [Fact]
    public void Cancellation_BeforeShipping_CancelsTheOrder()
    {
        var lotId = SeedLot();
        _importer.Apply([Order("01-777", lotId)], Now);
        var result = _importer.Apply([Order("01-777", lotId, modified: Now, cancel: "CANCELED", refund: 6.25m)], Now.AddMinutes(1));

        Assert.Equal(1, result.Cancelled);
        using var ctx = Ctx();
        Assert.Equal(OrderStatus.Cancelled, ctx.Orders.Single().Status);
        var kinds = ctx.Notifications.Select(n => n.Kind).ToList();
        Assert.Contains(NotificationKinds.EbayOrderCancelled, kinds);
        // The cancellation's refund isn't announced separately.
        Assert.DoesNotContain(NotificationKinds.EbayRefund, kinds);
    }

    [Fact]
    public void Cancellation_AfterStockWentOut_OnlyWarns()
    {
        var lotId = SeedLot(quantity: 2);
        _importer.Apply([Order("01-778", lotId)], Now);
        using (var ctx = Ctx())
        {
            var order = ctx.Orders.Single();
            order.Status = OrderStatus.Shipped;
            ctx.OrderLines.Single().StockRecordedAt = Now;
            ctx.SaveChanges();
        }
        _importer.Apply([Order("01-778", lotId, modified: Now, cancel: "CANCELED")], Now.AddMinutes(1));

        using var check = Ctx();
        Assert.Equal(OrderStatus.Shipped, check.Orders.Single().Status);
        Assert.Contains(check.Notifications.ToList(), n => n.Kind == NotificationKinds.EbayOrderCancelledAfterShip);
    }

    [Fact]
    public void CancelledBeforeFirstSeen_MakesNoOrder()
    {
        var lotId = SeedLot();
        var result = _importer.Apply([Order("01-779", lotId, cancel: "CANCELED")], Now);

        Assert.Equal(0, result.Created);
        using var ctx = Ctx();
        Assert.Empty(ctx.Orders.ToList());
        Assert.True(ctx.EbayOrders.Single().CancelHandled);
    }

    [Fact]
    public void Refund_IsAnnouncedOnce()
    {
        var lotId = SeedLot();
        _importer.Apply([Order("01-888", lotId)], Now);
        _importer.Apply([Order("01-888", lotId, modified: Now, refund: 2m)], Now.AddMinutes(1));
        _importer.Apply([Order("01-888", lotId, modified: Now.AddMinutes(1), refund: 2m)], Now.AddMinutes(2));

        using var ctx = Ctx();
        Assert.Single(ctx.Notifications.Where(n => n.Kind == NotificationKinds.EbayRefund).ToList());
    }

    [Fact]
    public void StaleSnapshot_ChangesNothing()
    {
        var lotId = SeedLot();
        _importer.Apply([Order("01-999", lotId, modified: Now, fee: 0.75m)], Now);
        _importer.Apply([Order("01-999", lotId, modified: Now.AddHours(-2), fee: 9m)], Now.AddMinutes(1));

        using var ctx = Ctx();
        Assert.Equal(0.75m, ctx.EbayOrders.Single().TotalMarketplaceFee);
        Assert.Equal(0.75m, ctx.Orders.Single().MarketplaceFees);
    }

    [Fact]
    public void Fees_FollowEbay_UntilEditedByHand()
    {
        var lotId = SeedLot();
        _importer.Apply([Order("02-100", lotId, fee: 0.75m)], Now);
        _importer.Apply([Order("02-100", lotId, modified: Now, fee: 0.80m)], Now.AddMinutes(1));
        using (var ctx = Ctx())
        {
            Assert.Equal(0.80m, ctx.Orders.Single().MarketplaceFees);
            ctx.Orders.Single().MarketplaceFees = 2m; // typed by hand
            ctx.SaveChanges();
        }
        _importer.Apply([Order("02-100", lotId, modified: Now.AddMinutes(1), fee: 0.90m)], Now.AddMinutes(2));

        using var check = Ctx();
        Assert.Equal(2m, check.Orders.Single().MarketplaceFees);
    }

    [Fact]
    public void TwoOrdersFromOneBuyer_ShareOneCustomer()
    {
        var lotId = SeedLot(quantity: 5);
        _importer.Apply([Order("03-1", lotId), Order("03-2", lotId, username: "BUYER1")], Now);

        using var ctx = Ctx();
        Assert.Single(ctx.Customers.ToList());
        Assert.Equal(2, ctx.Orders.Count());
    }

    [Fact]
    public void LotIdFromSku_ReadsOnlyOmniCardSkus()
    {
        Assert.Equal(42, EbayOrderImporter.LotIdFromSku("omnicard-42"));
        Assert.Null(EbayOrderImporter.LotIdFromSku("omnicard-"));
        Assert.Null(EbayOrderImporter.LotIdFromSku("other-42"));
        Assert.Null(EbayOrderImporter.LotIdFromSku(null));
    }
}
