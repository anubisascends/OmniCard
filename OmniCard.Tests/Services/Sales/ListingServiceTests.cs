using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Storage;
using OmniCard.Collection.Sales;

namespace OmniCard.Tests.Services.Sales;

public class ListingServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;

    public ListingServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Database.EnsureCreated();
    }

    public void Dispose() => _conn.Dispose();

    [Fact]
    public void Listing_RoundTrips_ThroughModel()
    {
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing
            {
                LotId = 5,
                Channel = SalesChannel.TcgPlayer,
                Status = ListingStatus.Listed,
                ListedPrice = 1.25m,
                Quantity = 1,
                OriginalLocationId = 3,
                ListedAt = new DateTime(2026, 1, 1),
            });
            ctx.SaveChanges();
        }

        using (var ctx = new OmniCardDbContext(_opts))
        {
            var listing = Assert.Single(ctx.Listings.ToList());
            Assert.Equal(SalesChannel.TcgPlayer, listing.Channel);
            Assert.Equal(ListingStatus.Listed, listing.Status);
            Assert.Equal(1.25m, listing.ListedPrice);
        }
    }

    [Fact]
    public void GetPickList_ProjectsSetCode()
    {
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var p = new Product
            {
                Game = CardGame.Mtg,
                Category = ProductCategory.Single,
                Name = "Sazh Katzroy",
                SetCode = "FIN",
                SetName = "Final Fantasy",
            };
            ctx.Products.Add(p);
            ctx.SaveChanges();
            var lot = new InventoryLot { ProductId = p.Id, Quantity = 1, LocationId = null };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            ctx.Listings.Add(new Listing
            {
                LotId = lot.Id,
                Channel = SalesChannel.Manual,
                Status = ListingStatus.Listed,
                ListedPrice = 1m,
                Quantity = 1,
                ListedAt = new DateTime(2026, 1, 1),
            });
            ctx.SaveChanges();
        }

        var entry = Assert.Single(CreateService().GetPickList(CardGame.Mtg));
        Assert.Equal("FIN", entry.SetCode);
        Assert.Equal("Final Fantasy", entry.SetName);
    }

    private static (int lotId, int locId) SeedLot(DbContextOptions<OmniCardDbContext> opts, int? locationId = 7)
    {
        using var ctx = new OmniCardDbContext(opts);
        var p = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring" };
        ctx.Products.Add(p);
        ctx.SaveChanges();
        // InventoryLot.LocationId is FK-constrained to StorageContainers.Id, so a
        // StorageContainer row must exist first (schema added after this brief was
        // drafted); seed one with the requested id to satisfy the constraint.
        if (locationId is int locId)
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = locId, Name = $"Location {locId}" });
            ctx.SaveChanges();
        }
        var lot = new InventoryLot { ProductId = p.Id, Quantity = 1, LocationId = locationId };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return (lot.Id, locationId ?? 0);
    }

    private ListingService CreateService()
        => new(new MockFactory(_opts), new StubSalesSettings());

    private sealed class MockFactory(DbContextOptions<OmniCardDbContext> o)
        : IDbContextFactory<OmniCardDbContext>
    { public OmniCardDbContext CreateDbContext() => new(o); }

    private sealed class StubSalesSettings : ISalesSettingsService
    {
        public int? ForSaleLocationId { get; private set; } = 99;
        public void SetForSaleLocationId(int? id) => ForSaleLocationId = id;
        public Dictionary<int, int> SiteForSale { get; } = new();
        public IReadOnlyDictionary<int, int> SiteForSaleLocationIds => SiteForSale;
        public void SetSiteForSaleLocation(int siteId, int? locationId) { if (locationId is int id) SiteForSale[siteId] = id; else SiteForSale.Remove(siteId); }
        public bool RepointForSaleLocation(int fromId, int toId) => false;
        public void MoveSiteForSaleLocation(int fromSiteId, int toSiteId) { }
        public bool MovePickedToForSaleLocation { get; private set; } = true;
        public void SetMovePickedToForSaleLocation(bool move) => MovePickedToForSaleLocation = move;
        public bool OrderSearchAllGames => false;
        public void SetOrderSearchAllGames(bool allGames) { }
        public CompanyProfile GetCompany() => new();
        public void SaveCompany(CompanyProfile company) { }
        public ReceiptSettings GetReceipt() => new();
        public void SaveReceipt(ReceiptSettings receipt) { }
        public string SetLogo(string sourcePath) => "company-logo.png";
        public double? OrdersEditorWidth => null;
        public void SetOrdersEditorWidth(double width) { }
        public bool OrdersEditorCollapsed => false;
        public void SetOrdersEditorCollapsed(bool collapsed) { }
        public System.Collections.Generic.IReadOnlyList<WorkflowLane> GetWorkflowLanes() => WorkflowLane.Defaults();
        public void SaveWorkflowLanes(System.Collections.Generic.IEnumerable<WorkflowLane> lanes) { }
    }

    [Theory]
    // An eBay sale comes out of the listing itself: 3 listed, 1 sold there, 4 copies left in the lot → 2 still listed.
    [InlineData(5, 3, 1, 4, ListingStatus.Listed, 2)]
    // The last listed copies went: Sold, even with unlisted copies left in the lot.
    [InlineData(5, 2, 2, 3, ListingStatus.Sold, 2)]
    // Fewer copies left than listed: the listing never covers more than the lot.
    [InlineData(3, 3, 1, 1, ListingStatus.Listed, 1)]
    public void MarkSold_FromTheListing_ShrinksItBySoldCopies(
        int lotQuantity, int listed, int sold, int left, ListingStatus status, int stays)
    {
        var (lotId, _) = SeedLot(_opts, locationId: null);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Single(l => l.Id == lotId).Quantity = lotQuantity;
            ctx.Listings.Add(new Listing
            {
                LotId = lotId, Channel = SalesChannel.Ebay, Status = ListingStatus.Listed, ListedPrice = 1m, Quantity = listed,
                ListedAt = new DateTime(2026, 1, 1),
            });
            ctx.SaveChanges();
            ctx.Lots.Single(l => l.Id == lotId).Quantity = left; // the sale took its copies out
            ctx.SaveChanges();
        }

        CreateService().MarkSold(lotId, orderLineId: 9, fromListing: sold);

        using var check = new OmniCardDbContext(_opts);
        var listing = check.Listings.Single();
        Assert.Equal(status, listing.Status);
        Assert.Equal(stays, listing.Quantity);
    }

    [Fact]
    public void ListForSale_CreatesListedListing_WithLocationSnapshot()
    {
        var (lotId, _) = SeedLot(_opts, locationId: 7);
        var count = CreateService().ListForSale([lotId], SalesChannel.TcgPlayer, 1.50m, 1);
        Assert.Equal(1, count);
        using var ctx = new OmniCardDbContext(_opts);
        var listing = Assert.Single(ctx.Listings.ToList());
        Assert.Equal(ListingStatus.Listed, listing.Status);
        Assert.Equal(7, listing.OriginalLocationId);
        Assert.Equal(1.50m, listing.ListedPrice);
    }

    [Fact]
    public void ListForSale_SkipsLotWithActiveListing()
    {
        var (lotId, _) = SeedLot(_opts);
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);
        var second = svc.ListForSale([lotId], SalesChannel.Manual, 2m, 1);
        Assert.Equal(0, second);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Single(ctx.Listings.ToList());
    }

    [Fact]
    public void Unlist_CancelsActiveListing()
    {
        var (lotId, _) = SeedLot(_opts);
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);
        svc.Unlist([lotId]);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(ListingStatus.Cancelled, Assert.Single(ctx.Listings.ToList()).Status);
    }

    [Fact]
    public void Unlist_PickedListing_RestoresLocationAndRecordsMoveMovement()
    {
        int originalLocationId = 7;
        int forSaleLocationId = 99; // Also the default from StubSalesSettings
        int lotId;

        // Seed the original location, for-sale location, product, and lot
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring" };
            ctx.Products.Add(product);
            ctx.SaveChanges();

            ctx.StorageContainers.Add(new StorageContainer { Id = originalLocationId, Name = "Original Location" });
            ctx.StorageContainers.Add(new StorageContainer { Id = forSaleLocationId, Name = "For Sale Location" });
            ctx.SaveChanges();

            // Lot is currently at the for-sale location (because it's picked)
            var lot = new InventoryLot { ProductId = product.Id, Quantity = 1, LocationId = forSaleLocationId };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            lotId = lot.Id;

            // Create a listing with status Picked, with OriginalLocationId set to the original container
            var listing = new Listing
            {
                LotId = lot.Id,
                Channel = SalesChannel.Manual,
                Status = ListingStatus.Picked,
                ListedPrice = 1.50m,
                Quantity = 1,
                OriginalLocationId = originalLocationId,
                ListedAt = new DateTime(2026, 1, 1),
            };
            ctx.Listings.Add(listing);
            ctx.SaveChanges();
        }

        // Call Unlist
        CreateService().Unlist([lotId]);

        // Verify
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var listing = Assert.Single(ctx.Listings.ToList());
            Assert.Equal(ListingStatus.Cancelled, listing.Status);

            var lot = Assert.Single(ctx.Lots.ToList());
            Assert.Equal(originalLocationId, lot.LocationId);

            var movement = Assert.Single(ctx.Movements.Where(m => m.LotId == lotId).ToList());
            Assert.Equal(MovementType.Move, movement.Type);
        }
    }

    [Fact]
    public void MarkPicked_MovesLotToForSaleLocation_AndRecordsMovement()
    {
        var (lotId, _) = SeedLot(_opts, locationId: 7);
        // For-Sale location (Id 99, the StubSalesSettings default) must exist as a
        // StorageContainer row, since InventoryLot.LocationId is FK-constrained.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = 99, Name = "For Sale Location" });
            ctx.SaveChanges();
        }
        var svc = CreateService(); // StubSalesSettings.ForSaleLocationId = 99
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);

        var count = svc.MarkPicked([lotId]);

        Assert.Equal(1, count);
        using var ctx2 = new OmniCardDbContext(_opts);
        var listing = Assert.Single(ctx2.Listings.ToList());
        Assert.Equal(ListingStatus.Picked, listing.Status);
        Assert.NotNull(listing.PickedAt);
        Assert.Equal(99, ctx2.Lots.Single(l => l.Id == lotId).LocationId);
        Assert.Contains(ctx2.Movements.ToList(), m => m.Type == MovementType.Move && m.LotId == lotId);
    }

    [Fact]
    public void MarkPicked_WhenMoveDisabled_FlipsStatusButLeavesLotInPlace()
    {
        var (lotId, originalLocationId) = SeedLot(_opts, locationId: 7);
        var settings = new StubSalesSettings();
        settings.SetMovePickedToForSaleLocation(false);
        // No For-Sale location container is seeded and none is required when moving is off.
        var svc = new ListingService(new MockFactory(_opts), settings);
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);

        var count = svc.MarkPicked([lotId]);

        Assert.Equal(1, count);
        using var ctx = new OmniCardDbContext(_opts);
        var listing = Assert.Single(ctx.Listings.ToList());
        Assert.Equal(ListingStatus.Picked, listing.Status);
        Assert.NotNull(listing.PickedAt);
        // Card stays put; no relocation movement recorded.
        Assert.Equal(originalLocationId, ctx.Lots.Single(l => l.Id == lotId).LocationId);
        Assert.DoesNotContain(ctx.Movements.ToList(), m => m.Type == MovementType.Move && m.LotId == lotId);
    }

    [Fact]
    public void MarkPicked_WhenMoveDisabled_DoesNotRequireForSaleLocation()
    {
        var (lotId, _) = SeedLot(_opts, locationId: 7);
        var settings = new StubSalesSettings();
        settings.SetForSaleLocationId(null);
        settings.SetMovePickedToForSaleLocation(false);
        var svc = new ListingService(new MockFactory(_opts), settings);
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);

        var count = svc.MarkPicked([lotId]); // must not throw despite no location configured

        Assert.Equal(1, count);
    }

    [Fact]
    public void MarkPicked_Throws_WhenNoForSaleLocationConfigured()
    {
        var (lotId, _) = SeedLot(_opts);
        var settings = new StubSalesSettings();
        settings.SetForSaleLocationId(null);
        var svc = new ListingService(new MockFactory(_opts), settings);
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);
        Assert.Throws<InvalidOperationException>(() => svc.MarkPicked([lotId]));
    }

    [Fact]
    public void MarkPicked_ThrowsInvalidOperation_WhenForSaleContainerMissing()
    {
        // StubSalesSettings.ForSaleLocationId defaults to 99, but no StorageContainer with
        // that id is seeded here — MarkPicked must detect this and throw before mutating
        // anything, rather than let SaveChanges FK-violate.
        var (lotId, originalLocationId) = SeedLot(_opts, locationId: 7);
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);

        Assert.Throws<InvalidOperationException>(() => svc.MarkPicked([lotId]));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(originalLocationId, ctx.Lots.Single(l => l.Id == lotId).LocationId);
        Assert.Equal(ListingStatus.Listed, ctx.Listings.Single().Status);
    }

    [Fact]
    public void Unlist_PickedListing_WithDeletedOriginalContainer_RestoresToNull()
    {
        int forSaleLocationId = 99; // Also the default from StubSalesSettings
        int lotId;

        // Seed only the For-Sale container the lot currently sits in — deliberately do NOT
        // seed a container for OriginalLocationId, simulating a container deleted after the
        // listing was created.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var product = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring" };
            ctx.Products.Add(product);
            ctx.SaveChanges();

            ctx.StorageContainers.Add(new StorageContainer { Id = forSaleLocationId, Name = "For Sale Location" });
            ctx.SaveChanges();

            var lot = new InventoryLot { ProductId = product.Id, Quantity = 1, LocationId = forSaleLocationId };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            lotId = lot.Id;

            var listing = new Listing
            {
                LotId = lot.Id,
                Channel = SalesChannel.Manual,
                Status = ListingStatus.Picked,
                ListedPrice = 1.50m,
                Quantity = 1,
                OriginalLocationId = 7, // no StorageContainer with id 7 exists
                ListedAt = new DateTime(2026, 1, 1),
            };
            ctx.Listings.Add(listing);
            ctx.SaveChanges();
        }

        var ex = Record.Exception(() => CreateService().Unlist([lotId]));
        Assert.Null(ex);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            var listing = Assert.Single(ctx.Listings.ToList());
            Assert.Equal(ListingStatus.Cancelled, listing.Status);

            var lot = Assert.Single(ctx.Lots.ToList());
            Assert.Null(lot.LocationId);

            var movement = Assert.Single(ctx.Movements.Where(m => m.LotId == lotId).ToList());
            Assert.Equal(MovementType.Move, movement.Type);
        }
    }

    [Fact]
    public void GetPickList_ReturnsListedNotPicked_GroupedByLocation()
    {
        var (lotId, _) = SeedLot(_opts, locationId: null);
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 3.25m, 1);

        var pick = svc.GetPickList(CardGame.Mtg);

        var entry = Assert.Single(pick);
        Assert.Equal(lotId, entry.LotId);
        Assert.Equal("Sol Ring", entry.Name);
        Assert.Equal(3.25m, entry.ListedPrice);
    }

    [Fact]
    public void GetPickList_ExcludesPicked()
    {
        var (lotId, _) = SeedLot(_opts, locationId: 7);
        // MarkPicked moves the lot to the "For Sale" location (Id 99, the
        // StubSalesSettings default), which is FK-constrained to StorageContainers.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = 99, Name = "For Sale Location" });
            ctx.SaveChanges();
        }
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);
        svc.MarkPicked([lotId]);
        Assert.Empty(svc.GetPickList());
    }

    [Fact]
    public void GetPickList_OrdersByLocationName_AcrossMultipleLocations()
    {
        // Seed in an order that contradicts alphabetical LocationName order (Location 8
        // gets the lower lotId since it's seeded first) so the assertion only passes if
        // the orderby-before-select on sc.Name is actually applied by EF.
        var (lotId8, _) = SeedLot(_opts, locationId: 8);
        var (lotId7, _) = SeedLot(_opts, locationId: 7);
        var svc = CreateService();
        svc.ListForSale([lotId8, lotId7], SalesChannel.Manual, 1m, 1);

        var pick = svc.GetPickList(CardGame.Mtg);

        Assert.Equal(2, pick.Count);
        Assert.Equal("Location 7", pick[0].LocationName);
        Assert.Equal("Location 8", pick[1].LocationName);
    }

    [Fact]
    public void GetPickList_FiltersByGame_ExcludesOtherGame()
    {
        var (mtgLotId, _) = SeedLot(_opts, locationId: 7);

        int onePieceLotId;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var product = new Product { Game = CardGame.OnePiece, Category = ProductCategory.Single, Name = "OP Card" };
            ctx.Products.Add(product);
            ctx.SaveChanges();

            ctx.StorageContainers.Add(new StorageContainer { Id = 8, Name = "Location 8" });
            ctx.SaveChanges();

            var lot = new InventoryLot { ProductId = product.Id, Quantity = 1, LocationId = 8 };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            onePieceLotId = lot.Id;
        }

        var svc = CreateService();
        svc.ListForSale([mtgLotId, onePieceLotId], SalesChannel.Manual, 1m, 1);

        var pick = svc.GetPickList(CardGame.Mtg);

        var entry = Assert.Single(pick);
        Assert.Equal("Sol Ring", entry.Name);
        Assert.DoesNotContain(pick, e => e.Name == "OP Card");
    }

    [Fact]
    public void GetActiveListingStatusByLot_ReportsListedAndPicked()
    {
        var a = SeedLot(_opts, locationId: 7).lotId;
        var b = SeedLot(_opts, locationId: 8).lotId;
        // MarkPicked moves the lot to the "For Sale" location (Id 99, the
        // StubSalesSettings default), which is FK-constrained to StorageContainers.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = 99, Name = "For Sale Location" });
            ctx.SaveChanges();
        }
        var svc = CreateService();
        svc.ListForSale([a, b], SalesChannel.Manual, 1m, 1);
        svc.MarkPicked([b]);

        var map = svc.GetActiveListingStatusByLot([a, b]);
        Assert.Equal(ListingStatus.Listed, map[a]);
        Assert.Equal(ListingStatus.Picked, map[b]);
    }

    [Fact]
    public void GetActiveListings_ReturnsListedAndPicked()
    {
        var a = SeedLot(_opts).lotId;
        var b = SeedLot(_opts, locationId: 8).lotId;
        // MarkPicked moves lot b to the "For Sale" location (Id 99, the
        // StubSalesSettings default), which is FK-constrained to StorageContainers.
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = 99, Name = "For Sale Location" });
            ctx.SaveChanges();
        }
        var svc = CreateService();
        svc.ListForSale([a, b], SalesChannel.Manual, 2m, 1);
        svc.MarkPicked([b]);

        var active = svc.GetActiveListings();
        Assert.Equal(2, active.Count);
        Assert.Contains(active, x => x.LotId == a && x.Status == ListingStatus.Listed);
        Assert.Contains(active, x => x.LotId == b && x.Status == ListingStatus.Picked);
    }

    [Fact]
    public void GetActiveListings_ExcludesLotOnOpenOrderLine()
    {
        var (lotId, _) = SeedLot(_opts);
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 2m, 1);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            var order = new Order { CustomerId = 1, Status = OrderStatus.Created, OrderNumber = "ORD-1" };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            ctx.OrderLines.Add(new OrderLine
            {
                OrderId = order.Id,
                LotId = lotId,
                NameSnapshot = "Sol Ring",
                Quantity = 1,
                UnitSalePrice = 2m,
            });
            ctx.SaveChanges();
        }

        Assert.DoesNotContain(svc.GetActiveListings(), x => x.LotId == lotId);
    }

    [Fact]
    public void GetActiveListings_IncludesLotOnCancelledOrderLine()
    {
        var (lotId, _) = SeedLot(_opts);
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 2m, 1);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            var order = new Order { CustomerId = 1, Status = OrderStatus.Cancelled, OrderNumber = "ORD-2" };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            ctx.OrderLines.Add(new OrderLine
            {
                OrderId = order.Id,
                LotId = lotId,
                NameSnapshot = "Sol Ring",
                Quantity = 1,
                UnitSalePrice = 2m,
            });
            ctx.SaveChanges();
        }

        Assert.Contains(svc.GetActiveListings(), x => x.LotId == lotId);
    }

    [Fact]
    public void MarkSold_SetsListingSoldWithOrderLine()
    {
        var lotId = SeedLot(_opts).lotId;
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 2m, 1);
        using (var sale = new OmniCardDbContext(_opts))
        {
            sale.Lots.Remove(sale.Lots.Single(l => l.Id == lotId));   // the sale took the last copy
            sale.SaveChanges();
        }

        svc.MarkSold(lotId, orderLineId: 77);

        using var ctx = new OmniCardDbContext(_opts);
        var listing = ctx.Listings.Single(l => l.LotId == lotId);
        Assert.Equal(ListingStatus.Sold, listing.Status);
        Assert.Equal(77, listing.OrderLineId);
    }

    [Theory]
    [InlineData(4, 4, 3, 3)]   // whole stack listed, one sold: the listing shrinks to the three left
    [InlineData(4, 1, 3, 1)]   // one of four listed, an unlisted copy sold: the listing stays as it was
    [InlineData(4, 2, 1, 1)]   // two listed, three sold: one copy left, so the listing covers one
    public void MarkSold_CopiesLeft_KeepsTheListingActive_CoveringNoMoreThanAreLeft(
        int stack, int listed, int left, int expectedListed)
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: stack, locationId: 7);
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 2m, listed);
        using (var sale = new OmniCardDbContext(_opts))
        {
            sale.Lots.Single(l => l.Id == lotId).Quantity = left;
            sale.SaveChanges();
        }

        svc.MarkSold(lotId, orderLineId: 77);

        using var ctx = new OmniCardDbContext(_opts);
        var listing = ctx.Listings.Single(l => l.LotId == lotId);
        Assert.Equal(ListingStatus.Listed, listing.Status);
        Assert.Equal(expectedListed, listing.Quantity);
        Assert.Null(listing.OrderLineId);
    }

    [Fact]
    public void UpdateListing_ChangesPriceChannelQuantityAndNote()
    {
        var lotId = SeedLot(_opts).lotId;
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);
        var listingId = CreateService().GetListingDetails().Single().Id;

        svc.UpdateListing(listingId, 4.25m, SalesChannel.Ebay, 3, "price matched to eBay");

        using var ctx = new OmniCardDbContext(_opts);
        var listing = ctx.Listings.Single(l => l.Id == listingId);
        Assert.Equal(4.25m, listing.ListedPrice);
        Assert.Equal(SalesChannel.Ebay, listing.Channel);
        Assert.Equal(3, listing.Quantity);
        Assert.Equal("price matched to eBay", listing.Note);
    }

    [Fact]
    public void UpdateListing_OnPickedListing_ChangesPriceWithoutTouchingStatusOrLocation()
    {
        var (lotId, _) = SeedLot(_opts, locationId: 7);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = 99, Name = "For Sale" });
            ctx.SaveChanges();
        }
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);
        svc.MarkPicked([lotId]);
        var listingId = svc.GetListingDetails().Single().Id;

        svc.UpdateListing(listingId, 9.99m, SalesChannel.Manual, 1, null);

        using var ctx2 = new OmniCardDbContext(_opts);
        var listing = ctx2.Listings.Single(l => l.Id == listingId);
        Assert.Equal(9.99m, listing.ListedPrice);
        Assert.Equal(ListingStatus.Picked, listing.Status);
        var lot = ctx2.Lots.Single(l => l.Id == lotId);
        Assert.Equal(99, lot.LocationId);
    }

    [Fact]
    public void UpdateListing_UnknownListingId_Throws()
    {
        var svc = CreateService();
        Assert.Throws<InvalidOperationException>(() => svc.UpdateListing(999, 1m, SalesChannel.Manual, 1, null));
    }

    [Fact]
    public void GetListingDetails_ProjectsListingIdAndProperties()
    {
        var lotId = SeedLot(_opts).lotId;
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.TcgPlayer, 2.50m, 4, "test note");

        var detail = Assert.Single(svc.GetListingDetails());
        Assert.Equal(lotId, detail.LotId);
        Assert.Equal(SalesChannel.TcgPlayer, detail.Channel);
        Assert.Equal(ListingStatus.Listed, detail.Status);
        Assert.Equal(2.50m, detail.ListedPrice);
        Assert.Equal(4, detail.Quantity);
        Assert.Equal("test note", detail.Note);
    }

    [Fact]
    public void GetListingDetails_ExcludesCancelledAndSold()
    {
        var lotId = SeedLot(_opts).lotId;
        var svc = CreateService();
        svc.ListForSale([lotId], SalesChannel.Manual, 1m, 1);
        svc.Unlist([lotId]);

        Assert.Empty(svc.GetListingDetails());
    }

    /// <summary>Seeds a single lot with an explicit quantity (SeedLot only ever makes qty-1 lots).</summary>
    private static int SeedLotWithQuantity(DbContextOptions<OmniCardDbContext> opts, int quantity, int locationId)
    {
        using var ctx = new OmniCardDbContext(opts);
        var p = new Product { Game = CardGame.Mtg, Category = ProductCategory.Single, Name = "Sol Ring" };
        ctx.Products.Add(p);
        ctx.StorageContainers.Add(new StorageContainer { Id = locationId, Name = $"Location {locationId}" });
        ctx.SaveChanges();
        var lot = new InventoryLot { ProductId = p.Id, Quantity = quantity, LocationId = locationId, Condition = "NM" };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    [Fact]
    public void ListForSaleSplitting_WholeStack_ListsExistingLot_WithoutSplitting()
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: 3, locationId: 7);
        var listedLotId = CreateService().ListForSaleSplitting(lotId, SalesChannel.Manual, 2m, 3);

        Assert.Equal(lotId, listedLotId);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Single(ctx.Lots.ToList()); // no new lot
        var listing = Assert.Single(ctx.Listings.ToList());
        Assert.Equal(lotId, listing.LotId);
        Assert.Equal(3, listing.Quantity);
    }

    [Fact]
    public void ListForSaleSplitting_PartialStack_SplitsOffNewLot_AndListsOnlyThat()
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: 4, locationId: 7);
        var listedLotId = CreateService().ListForSaleSplitting(lotId, SalesChannel.TcgPlayer, 1.5m, 1, "one of four");

        Assert.NotEqual(lotId, listedLotId);
        using var ctx = new OmniCardDbContext(_opts);
        var source = ctx.Lots.Single(l => l.Id == lotId);
        var split = ctx.Lots.Single(l => l.Id == listedLotId);
        Assert.Equal(3, source.Quantity);
        Assert.Equal(1, split.Quantity);
        Assert.Equal(7, split.LocationId); // same location as the source
        // Only the split lot is listed.
        var listing = Assert.Single(ctx.Listings.ToList());
        Assert.Equal(listedLotId, listing.LotId);
        Assert.Equal(1, listing.Quantity);
        Assert.Equal("one of four", listing.Note);
        Assert.Contains(ctx.Movements.ToList(), m => m.LotId == listedLotId && m.Type == MovementType.Move);
    }

    [Fact]
    public void ListForSaleSplitting_ThenMarkPicked_MovesOnlyTheSplitLot()
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: 4, locationId: 7);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = 99, Name = "For Sale" });
            ctx.SaveChanges();
        }
        var svc = CreateService();
        var splitLotId = svc.ListForSaleSplitting(lotId, SalesChannel.Manual, 1m, 1);

        svc.MarkPicked([splitLotId]);

        using var ctx2 = new OmniCardDbContext(_opts);
        Assert.Equal(99, ctx2.Lots.Single(l => l.Id == splitLotId).LocationId); // moved to for-sale
        Assert.Equal(7, ctx2.Lots.Single(l => l.Id == lotId).LocationId); // remainder untouched
        Assert.Equal(3, ctx2.Lots.Single(l => l.Id == lotId).Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void ListForSaleSplitting_QuantityOutOfRange_Throws(int quantity)
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: 4, locationId: 7);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateService().ListForSaleSplitting(lotId, SalesChannel.Manual, 1m, quantity));
    }

    [Fact]
    public void ListForSaleSplitting_SealedLot_ListsItsUnits()
    {
        int lotId;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var box = new Product { Game = CardGame.Mtg, Category = ProductCategory.Box, Name = "Duskmourn Play Booster Box" };
            ctx.Products.Add(box);
            ctx.SaveChanges();
            var lot = new InventoryLot { ProductId = box.Id, Quantity = 6 };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            lotId = lot.Id;
        }

        var listedLotId = CreateService().ListForSaleSplitting(lotId, SalesChannel.TcgPlayer, 120m, 2);

        using var check = new OmniCardDbContext(_opts);
        Assert.NotEqual(lotId, listedLotId);
        Assert.Equal(4, check.Lots.Single(l => l.Id == lotId).Quantity);
        Assert.Equal(2, check.Listings.Single(l => l.LotId == listedLotId).Quantity);
    }

    [Fact]
    public void ListForSaleSplitting_LeavesCopiesOnOpenOrders_Unlisted()
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: 4, locationId: 7);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var customer = new Customer { Name = "Ada" };
            ctx.Customers.Add(customer);
            ctx.SaveChanges();
            var order = new Order { CustomerId = customer.Id, Status = OrderStatus.Created };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            ctx.OrderLines.Add(new OrderLine { OrderId = order.Id, LotId = lotId, Quantity = 3, NameSnapshot = "Sol Ring" });
            ctx.SaveChanges();
        }

        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateService().ListForSaleSplitting(lotId, SalesChannel.Manual, 1m, 2));
        Assert.NotEqual(0, CreateService().ListForSaleSplitting(lotId, SalesChannel.Manual, 1m, 1));
        using var check = new OmniCardDbContext(_opts);
        Assert.Equal(3, check.Lots.Single(l => l.Id == lotId).Quantity);   // the order's copies stay put
    }

    [Fact]
    public void ListForSaleSplitting_UnknownLot_ReturnsZero()
    {
        Assert.Equal(0, CreateService().ListForSaleSplitting(999, SalesChannel.Manual, 1m, 1));
    }

    [Fact]
    public void ListForSaleSplitting_AlreadyListedLot_Throws_AndDoesNotDuplicate()
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: 4, locationId: 7);
        var svc = CreateService();
        svc.ListForSaleSplitting(lotId, SalesChannel.Manual, 2m, 4); // whole stack → lists the existing lot

        Assert.Throws<InvalidOperationException>(
            () => svc.ListForSaleSplitting(lotId, SalesChannel.Manual, 2m, 1));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Single(ctx.Listings.ToList()); // no second listing
        Assert.Single(ctx.Lots.ToList());     // no split lot carved off
    }

    [Fact]
    public void ListForSaleSplitting_PickedLot_Throws()
    {
        var lotId = SeedLotWithQuantity(_opts, quantity: 2, locationId: 7);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.StorageContainers.Add(new StorageContainer { Id = 99, Name = "For Sale" });
            ctx.SaveChanges();
        }
        var svc = CreateService();
        svc.ListForSaleSplitting(lotId, SalesChannel.Manual, 2m, 2);
        svc.MarkPicked([lotId]); // now Picked and moved to the for-sale location

        Assert.Throws<InvalidOperationException>(
            () => svc.ListForSaleSplitting(lotId, SalesChannel.Manual, 2m, 1));

        using var ctx2 = new OmniCardDbContext(_opts);
        Assert.Single(ctx2.Listings.ToList());
    }
}
