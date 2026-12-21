using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Web.Services;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;
using OmniCard.Collection.Inventory;

namespace OmniCard.Tests.Web;

/// <summary>
/// Covers the writable binder-edit service used by the web companion. Same in-memory SQLite pattern
/// as the desktop service tests (keep the connection open for the fixture's lifetime).
/// </summary>
public class WebBinderCardServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly IDbContextFactory<OmniCardDbContext> _factory;
    private readonly WebBinderCardService _service;
    private readonly StorageContainerService _containers;
    private readonly int _binderId;

    public WebBinderCardServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();

        _factory = new MockFactory(_opts);
        _service = new WebBinderCardService(_factory, new StubDataPath());
        _containers = new StorageContainerService(_factory);
        _binderId = _containers.Create("Binder A", ContainerType.Binder).Id;
    }

    public void Dispose() => _conn.Dispose();

    private int AddLot(string name, int? page = null, int? slot = null, bool foil = false, string condition = "NM", int quantity = 1)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product
        {
            Game = CardGame.Pokemon,
            Category = ProductCategory.Single,
            GameCardId = name.Replace(" ", "").ToLowerInvariant(),
            Foil = foil,
            Name = name,
            SetCode = "SET",
            SetName = "Set Name",
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot
        {
            ProductId = product.Id,
            LocationId = _binderId,
            Page = page,
            Slot = slot,
            Condition = condition,
            Quantity = quantity,
        };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    [Fact]
    public void GetUnplacedBinderCards_ReturnsOnlyUnplacedInContainer()
    {
        AddLot("Placed Card", page: 1, slot: 0);
        var unplacedId = AddLot("Unplaced Card");

        var result = _service.GetUnplacedBinderCards(_binderId, null);

        Assert.Single(result);
        Assert.Equal(unplacedId, result[0].Id);
    }

    [Fact]
    public void GetUnplacedBinderCards_AppliesScryfallFilter()
    {
        AddLot("Charizard");
        AddLot("Blastoise");

        var result = _service.GetUnplacedBinderCards(_binderId, new FilterPreset { Query = "name:char" });

        Assert.Single(result);
        Assert.Equal("Charizard", result[0].Name);
    }

    [Fact]
    public void SplitStack_MovesCopiesToNewLooseLotInSameContainer()
    {
        var lotId = AddLot("Pikachu", page: 1, slot: 0, quantity: 3);

        var newLotId = _service.SplitStack(lotId, 1);

        Assert.NotEqual(0, newLotId);
        using var ctx = new OmniCardDbContext(_opts);
        var source = ctx.Lots.Single(l => l.Id == lotId);
        var split = ctx.Lots.Single(l => l.Id == newLotId);
        // Source keeps its slot and loses the split copies.
        Assert.Equal(2, source.Quantity);
        Assert.Equal(1, source.Page);
        Assert.Equal(0, source.Slot);
        // The new copies are loose (Unplaced pool) in the same binder, same identity/condition.
        Assert.Equal(1, split.Quantity);
        Assert.Equal(_binderId, split.LocationId);
        Assert.Null(split.Page);
        Assert.Null(split.Slot);
        Assert.Equal(source.ProductId, split.ProductId);
        Assert.Equal("NM", split.Condition);
    }

    [Fact]
    public void SplitStack_Throws_WhenQuantityIsNotLessThanTotal()
    {
        var lotId = AddLot("Snorlax", quantity: 2);
        Assert.Throws<ArgumentOutOfRangeException>(() => _service.SplitStack(lotId, 2));
    }

    [Fact]
    public void SplitStack_ReturnsZero_WhenLotMissing()
    {
        Assert.Equal(0, _service.SplitStack(9999, 1));
    }

    [Fact]
    public void SplitStack_Throws_WhenLotIsListedForSale()
    {
        var lotId = AddLot("Mewtwo", quantity: 2);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing
            {
                LotId = lotId,
                Channel = SalesChannel.Ebay,
                Status = ListingStatus.Listed,
                ListedPrice = 10m,
                Quantity = 1,
                ListedAt = new DateTime(2026, 1, 1),
            });
            ctx.SaveChanges();
        }

        Assert.Throws<InvalidOperationException>(() => _service.SplitStack(lotId, 1));
    }

    [Fact]
    public void SplitStackIntoSingles_OriginalKeepsOne_EachOtherCopyGetsItsOwnLooseLot()
    {
        var lotId = AddLot("Pikachu", page: 1, slot: 0, quantity: 4, condition: "LP");

        var newLotIds = _service.SplitStackIntoSingles(lotId);

        Assert.Equal(3, newLotIds!.Count);
        using var ctx = new OmniCardDbContext(_opts);
        var source = ctx.Lots.Single(l => l.Id == lotId);
        Assert.Equal((1, 1, 0), (source.Quantity, source.Page, source.Slot));
        var singles = ctx.Lots.Where(l => newLotIds.Contains(l.Id)).ToList();
        Assert.Equal(3, singles.Count);
        Assert.All(singles, s =>
        {
            Assert.Equal(1, s.Quantity);
            Assert.Equal(_binderId, s.LocationId);
            Assert.Null(s.Page);
            Assert.Equal(source.ProductId, s.ProductId);
            Assert.Equal("LP", s.Condition);
        });
        Assert.Equal(3, ctx.Movements.Count(m => m.Note == "Split from stack"));
    }

    [Fact]
    public void SplitStackIntoSingles_SingleCopy_NoChange_MissingLot_Null()
    {
        var lotId = AddLot("Snorlax", quantity: 1);
        Assert.Empty(_service.SplitStackIntoSingles(lotId)!);
        Assert.Null(_service.SplitStackIntoSingles(9999));
    }

    [Fact]
    public void SplitStackIntoSingles_Throws_WhenLotIsListedForSale()
    {
        var lotId = AddLot("Mewtwo", quantity: 3);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Listings.Add(new Listing
            {
                LotId = lotId,
                Channel = SalesChannel.Manual,
                Status = ListingStatus.Listed,
                ListedPrice = 10m,
                Quantity = 1,
                ListedAt = new DateTime(2026, 1, 1),
            });
            ctx.SaveChanges();
        }

        Assert.Throws<InvalidOperationException>(() => _service.SplitStackIntoSingles(lotId));
    }

    [Fact]
    public void MoveCardsToContainer_ClearsPlacementAndMoves()
    {
        var lotId = AddLot("Mover", page: 1, slot: 2);
        var targetId = _containers.Create("Box B", ContainerType.Box).Id;

        _service.MoveCardsToContainer([lotId], targetId);

        using var ctx = new OmniCardDbContext(_opts);
        var lot = ctx.Lots.Single(l => l.Id == lotId);
        Assert.Equal(targetId, lot.LocationId);
        Assert.Null(lot.Page);
        Assert.Null(lot.Slot);
    }

    [Fact]
    public void MoveCardsToContainer_IntoMismatchedGameDeckBox_Throws()
    {
        var lotId = AddLot("Pikachu"); // AddLot creates Pokémon products
        // A deck box locked to Magic must reject the Pokémon card.
        var deckBox = _containers.Create("MTG Deck", ContainerType.DeckBox, game: CardGame.Mtg);

        var ex = Assert.Throws<LocationGameMismatchException>(() =>
            _service.MoveCardsToContainer([lotId], deckBox.Id));
        Assert.Equal(CardGame.Mtg, ex.LocationGame);
        Assert.Equal(CardGame.Pokemon, ex.OffendingGame);

        // The lot stays put — nothing was moved.
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(_binderId, ctx.Lots.Single(l => l.Id == lotId).LocationId);
    }

    [Fact]
    public void MoveCardsToContainer_IntoMatchingGameDeckBox_Succeeds()
    {
        var lotId = AddLot("Charizard");
        var deckBox = _containers.Create("Pokémon Deck", ContainerType.DeckBox, game: CardGame.Pokemon);

        _service.MoveCardsToContainer([lotId], deckBox.Id);

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(deckBox.Id, ctx.Lots.Single(l => l.Id == lotId).LocationId);
    }

    [Fact]
    public void MoveQuantitiesToContainer_WholeAndPartialPicks()
    {
        var single = AddLot("Pikachu");
        var stack = AddLot("Raichu", quantity: 4);
        var deckBox = _containers.Create("Pokémon Deck", ContainerType.DeckBox, game: CardGame.Pokemon);

        var moved = _service.MoveQuantitiesToContainer([(single, 1), (stack, 3)], deckBox.Id);

        Assert.Equal(4, moved);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(deckBox.Id, ctx.Lots.Single(l => l.Id == single).LocationId);
        // The stack keeps one copy in the binder; three are split off into the deck box.
        var remainder = ctx.Lots.Single(l => l.Id == stack);
        Assert.Equal(_binderId, remainder.LocationId);
        Assert.Equal(1, remainder.Quantity);
        var split = ctx.Lots.Single(l => l.ProductId == remainder.ProductId && l.Id != stack);
        Assert.Equal(deckBox.Id, split.LocationId);
        Assert.Equal(3, split.Quantity);
        Assert.Equal(2, ctx.Movements.Count(m => m.Type == MovementType.Move));
    }

    [Fact]
    public void MoveQuantitiesToContainer_SkipsLotsAlreadyInTarget()
    {
        var deckBox = _containers.Create("Pokémon Deck", ContainerType.DeckBox, game: CardGame.Pokemon);
        var lotId = AddLot("Pikachu");
        _service.MoveCardsToContainer([lotId], deckBox.Id);

        Assert.Equal(0, _service.MoveQuantitiesToContainer([(lotId, 1)], deckBox.Id));
    }

    [Fact]
    public void MoveQuantitiesToContainer_MismatchedGame_MovesNothing()
    {
        var lotId = AddLot("Pikachu", quantity: 2);
        var deckBox = _containers.Create("MTG Deck", ContainerType.DeckBox, game: CardGame.Mtg);

        Assert.Throws<LocationGameMismatchException>(() =>
            _service.MoveQuantitiesToContainer([(lotId, 1)], deckBox.Id));

        using var ctx = new OmniCardDbContext(_opts);
        var lot = ctx.Lots.Single(l => l.Id == lotId);
        Assert.Equal(_binderId, lot.LocationId);
        Assert.Equal(2, lot.Quantity);
        Assert.Single(ctx.Lots);
    }

    [Fact]
    public void SetFoil_MovesLotToFoilProduct()
    {
        var lotId = AddLot("Foiler", foil: false);

        _service.SetFoil([lotId], true);

        using var ctx = new OmniCardDbContext(_opts);
        var lot = ctx.Lots.Include(l => l.Product).Single(l => l.Id == lotId);
        Assert.True(lot.Product.Foil);
    }

    [Fact]
    public void SetCondition_UpdatesLot()
    {
        var lotId = AddLot("Condish", condition: "NM");

        _service.SetCondition([lotId], "LP");

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal("LP", ctx.Lots.Single(l => l.Id == lotId).Condition);
    }

    [Fact]
    public void SetQuantity_Bulk_UpdatesEveryLot()
    {
        var a = AddLot("Bolt A");
        var b = AddLot("Bolt B");

        _service.SetQuantity([a, b], 4);

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(4, ctx.Lots.Single(l => l.Id == a).Quantity);
        Assert.Equal(4, ctx.Lots.Single(l => l.Id == b).Quantity);
    }

    [Fact]
    public void SetQuantity_Bulk_FloorsAtOne()
    {
        var lotId = AddLot("Clamp");

        _service.SetQuantity([lotId], 0);

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(1, ctx.Lots.Single(l => l.Id == lotId).Quantity);
    }

    [Fact]
    public void BulkUpdateField_SetsNoteAndPriceOnEveryLot()
    {
        var a = AddLot("Note A");
        var b = AddLot("Note B");

        _service.BulkUpdateField([a, b], c =>
        {
            c.Note = "picked for trade";
            c.PurchasePrice = 2.50m;
        });

        using var ctx = new OmniCardDbContext(_opts);
        foreach (var id in new[] { a, b })
        {
            var lot = ctx.Lots.Single(l => l.Id == id);
            Assert.Equal("picked for trade", lot.Note);
            Assert.Equal(2.50m, lot.UnitCost);
        }
    }

    [Fact]
    public void GetCollectionCards_ReturnsSelectedLotsAsCollectionCards()
    {
        var a = AddLot("Alpha");
        var b = AddLot("Bravo");
        AddLot("Charlie"); // not selected

        var result = _service.GetCollectionCards([a, b]);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, c => c.Id == a && c.Name == "Alpha");
        Assert.Contains(result, c => c.Id == b && c.Name == "Bravo");
        Assert.DoesNotContain(result, c => c.Name == "Charlie");
    }

    [Fact]
    public void GetCollectionCards_ExcludesNonSingleProductLots()
    {
        var single = AddLot("A Single");
        int sealedLotId;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var sealedProduct = new Product
            {
                Game = CardGame.Pokemon,
                Category = ProductCategory.Box, // sealed booster box, not a single card
                GameCardId = "booster-box",
                Name = "Booster Box",
                SetCode = "SET",
                SetName = "Set Name",
            };
            ctx.Products.Add(sealedProduct);
            ctx.SaveChanges();
            var lot = new InventoryLot { ProductId = sealedProduct.Id, LocationId = _binderId, Condition = "NM" };
            ctx.Lots.Add(lot);
            ctx.SaveChanges();
            sealedLotId = lot.Id;
        }

        var result = _service.GetCollectionCards([single, sealedLotId]);

        Assert.Single(result);
        Assert.Equal(single, result[0].Id);
    }

    [Fact]
    public void DeleteCollectionCard_RemovesLot()
    {
        var lotId = AddLot("Doomed");

        _service.DeleteCollectionCard(lotId);

        using var ctx = new OmniCardDbContext(_opts);
        Assert.False(ctx.Lots.Any(l => l.Id == lotId));
    }

    [Fact]
    public void AddMissingCardToSlot_PlacesCardAndSwapsOccupant()
    {
        var occupantId = AddLot("Occupant", page: 1, slot: 0);
        var match = new CardMatch
        {
            GameSpecificId = "newcard",
            Name = "New Card",
            SetCode = "SET",
            SetName = "Set Name",
            CollectorNumber = "42",
            Rarity = "Rare",
        };

        _service.AddMissingCardToSlot(match, CardGame.Pokemon, "NM", false, null, null, _binderId, 1, 0);

        using var ctx = new OmniCardDbContext(_opts);
        // Occupant displaced back to the unplaced pool.
        var occupant = ctx.Lots.Single(l => l.Id == occupantId);
        Assert.Null(occupant.Page);
        Assert.Null(occupant.Slot);
        // New card now occupies page 1, slot 0.
        var placed = ctx.Lots.Include(l => l.Product)
            .Single(l => l.LocationId == _binderId && l.Page == 1 && l.Slot == 0);
        Assert.Equal("New Card", placed.Product.Name);
        Assert.Null(placed.Language); // no language given ⇒ English (stored as null)
    }

    [Fact]
    public void AddMissingCardToSlot_StoresTheCopysLanguage()
    {
        var match = new CardMatch { GameSpecificId = "ja-card", Name = "Japanese Card", SetCode = "SET", CollectorNumber = "1" };

        var lotId = _service.AddMissingCardToSlot(match, CardGame.Mtg, "NM", false, null, null, _binderId, 2, 3, language: "japanese");

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal("ja", ctx.Lots.Single(l => l.Id == lotId).Language);
    }

    private int AddLotIn(int containerId, string name, int quantity = 1, string condition = "NM")
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = new Product
        {
            Game = CardGame.Pokemon,
            Category = ProductCategory.Single,
            GameCardId = name.Replace(" ", "").ToLowerInvariant(),
            Name = name,
            SetCode = "SET",
            SetName = "Set Name",
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        var lot = new InventoryLot
        {
            ProductId = product.Id,
            LocationId = containerId,
            Quantity = quantity,
            Condition = condition,
        };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    [Fact]
    public void PlaceOwnedCardInSlot_SingleCopy_MovesWholeLotIntoPocket()
    {
        var boxId = _containers.Create("Box B", ContainerType.Box).Id;
        var lotId = AddLotIn(boxId, "Solo", quantity: 1);

        _service.PlaceOwnedCardInSlot(lotId, _binderId, 2, 3);

        using var ctx = new OmniCardDbContext(_opts);
        var lot = ctx.Lots.Single(l => l.Id == lotId);
        Assert.Equal(_binderId, lot.LocationId);
        Assert.Equal(2, lot.Page);
        Assert.Equal(3, lot.Slot);
        // No extra lot was created for a whole-lot move.
        Assert.Equal(1, ctx.Lots.Count(l => l.Product.Name == "Solo"));
    }

    [Fact]
    public void PlaceOwnedCardInSlot_MultiCopy_SplitsOneCopyLeavingRemainder()
    {
        var boxId = _containers.Create("Box B", ContainerType.Box).Id;
        var lotId = AddLotIn(boxId, "Stack", quantity: 3);

        _service.PlaceOwnedCardInSlot(lotId, _binderId, 1, 0);

        using var ctx = new OmniCardDbContext(_opts);
        // Original lot keeps the remainder where it was.
        var source = ctx.Lots.Single(l => l.Id == lotId);
        Assert.Equal(2, source.Quantity);
        Assert.Equal(boxId, source.LocationId);
        Assert.Null(source.Page);
        // A new single-copy lot sits in the pocket.
        var placed = ctx.Lots.Include(l => l.Product)
            .Single(l => l.LocationId == _binderId && l.Page == 1 && l.Slot == 0);
        Assert.Equal("Stack", placed.Product.Name);
        Assert.Equal(1, placed.Quantity);
        Assert.NotEqual(lotId, placed.Id);
    }

    [Fact]
    public void PasteCopyToSlot_AddsNewCopyWithSameCardAndDetails()
    {
        var sourceId = AddLot("Pikachu", page: 1, slot: 0, foil: true, condition: "LP");
        using (var seed = new OmniCardDbContext(_opts))
        {
            var src = seed.Lots.Single(l => l.Id == sourceId);
            src.Language = "ja";
            src.UnitCost = 1.25m;
            seed.SaveChanges();
        }

        var newId = _service.PasteCopyToSlot(sourceId, _binderId, 1, 1);

        using var ctx = new OmniCardDbContext(_opts);
        var source = ctx.Lots.Single(l => l.Id == sourceId);
        var copy = ctx.Lots.Single(l => l.Id == newId);
        Assert.NotEqual(sourceId, newId);
        Assert.Equal(source.ProductId, copy.ProductId); // same printing + finish
        Assert.Equal("LP", copy.Condition);
        Assert.Equal("ja", copy.Language);
        Assert.Equal(1.25m, copy.UnitCost);
        Assert.Equal(1, copy.Quantity);
        Assert.Equal((1, 1), (copy.Page, copy.Slot));
        Assert.Equal((1, 0), (source.Page, source.Slot)); // the original stays put
        Assert.Equal(1, ctx.Movements.Count(m => m.LotId == newId && m.Type == MovementType.Acquire));
    }

    [Fact]
    public void PasteCopyToSlot_DisplacesOccupantToUnplaced()
    {
        var sourceId = AddLot("Pikachu", page: 1, slot: 0);
        var occupantId = AddLot("Occupant", page: 1, slot: 1);

        var newId = _service.PasteCopyToSlot(sourceId, _binderId, 1, 1);

        using var ctx = new OmniCardDbContext(_opts);
        var occupant = ctx.Lots.Single(l => l.Id == occupantId);
        Assert.Null(occupant.Page);
        Assert.Null(occupant.Slot);
        Assert.Equal(_binderId, occupant.LocationId);
        Assert.Equal(1, ctx.Lots.Single(l => l.Id == newId).Slot);
    }

    [Fact]
    public void PasteCopyToSlot_MissingSource_Throws()
        => Assert.Throws<InvalidOperationException>(() => _service.PasteCopyToSlot(9999, _binderId, 1, 0));

    [Fact]
    public void LastPlacedPocket_IsHighestPageThenSlot_NullWhenNonePlaced()
    {
        Assert.Null(_service.LastPlacedPocket(_binderId));
        AddLot("Unplaced");
        Assert.Null(_service.LastPlacedPocket(_binderId));

        AddLot("A", page: 2, slot: 8);
        AddLot("B", page: 3, slot: 1);
        AddLot("C", page: 3, slot: 4);
        AddLot("D", page: 1, slot: 8);

        Assert.Equal((3, 4), _service.LastPlacedPocket(_binderId));
    }

    [Fact]
    public void PlaceOwnedCardInSlot_DisplacesExistingOccupant()
    {
        var occupantId = AddLot("Occupant", page: 1, slot: 0);
        var boxId = _containers.Create("Box B", ContainerType.Box).Id;
        var incomingId = AddLotIn(boxId, "Incoming", quantity: 1);

        _service.PlaceOwnedCardInSlot(incomingId, _binderId, 1, 0);

        using var ctx = new OmniCardDbContext(_opts);
        var occupant = ctx.Lots.Single(l => l.Id == occupantId);
        Assert.Null(occupant.Page);
        Assert.Null(occupant.Slot);
        var incoming = ctx.Lots.Single(l => l.Id == incomingId);
        Assert.Equal(1, incoming.Page);
        Assert.Equal(0, incoming.Slot);
    }

    [Fact]
    public void PlaceOwnedCardInSlot_IntoMismatchedGameDeckBox_Throws()
    {
        var boxId = _containers.Create("Box B", ContainerType.Box).Id;
        var lotId = AddLotIn(boxId, "Pikachu"); // Pokémon
        var deckBox = _containers.Create("MTG Deck", ContainerType.DeckBox, game: CardGame.Mtg);

        Assert.Throws<LocationGameMismatchException>(() =>
            _service.PlaceOwnedCardInSlot(lotId, deckBox.Id, 1, 0));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(boxId, ctx.Lots.Single(l => l.Id == lotId).LocationId);
    }

    // --- Location audit reconcile -------------------------------------------------------------

    private CollectionCard ScanCard(string name, int quantity = 1, string condition = "NM", bool foil = false) =>
        new()
        {
            Game = CardGame.Pokemon,
            GameCardId = name.Replace(" ", "").ToLowerInvariant(),
            Name = name,
            SetCode = "SET",
            SetName = "Set Name",
            Number = "1",
            Condition = condition,
            IsFoil = foil,
            Quantity = quantity,
            ContainerId = _binderId,
        };

    [Fact]
    public void ReconcileLocationAudit_MatchesExistingCard_KeepsLot()
    {
        var lotId = AddLot("Pikachu");

        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Pikachu")]);

        Assert.Single(result.Matched);
        Assert.Empty(result.NotFound);
        Assert.Empty(result.Added);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.True(ctx.Lots.Any(l => l.Id == lotId)); // matched lot preserved
    }

    [Fact]
    public void ReconcileLocationAudit_ExpectedButNotScanned_DeletesLot()
    {
        var goneId = AddLot("Snorlax"); // present but won't be scanned

        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Pikachu")]);

        Assert.Single(result.NotFound);
        Assert.Equal("Snorlax", result.NotFound[0].Name);
        Assert.Single(result.Added);
        Assert.Equal("Pikachu", result.Added[0].Name);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.False(ctx.Lots.Any(l => l.Id == goneId)); // not-found lot deleted
    }

    [Fact]
    public void ReconcileLocationAudit_MissingAsShrinkage_RecordsAWriteOffPerLot_BeforeTheScanOverwritesIt()
    {
        var goneId = AddLot("Snorlax", condition: "LP");                     // not scanned at all
        var trimmedId = AddLotIn(_binderId, "Bulk Common", quantity: 3);     // 1 of 3 scanned, in another condition
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Single(l => l.Id == goneId).UnitCost = 4m;
            ctx.Lots.Single(l => l.Id == trimmedId).UnitCost = 0.5m;
            ctx.SaveChanges();
        }
        var who = new OmniCard.Web.Services.Inventory.InventoryActor(7, "auditor");

        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Bulk Common", condition: "MP", quantity: 1)],
            missingAs: new WebBinderCardService.AuditMissingAs(WriteOffReason.Stolen, "Not found in a location audit", who, _ => 9m));

        Assert.Equal((2, 5m), (result.ShrinkageRecords, result.ShrinkageCost));   // 1 × 4 + 2 × 0.50
        using var check = new OmniCardDbContext(_opts);
        var rows = check.InventoryWriteOffs.OrderBy(w => w.Id).ToList();
        Assert.All(rows, w => Assert.Equal((WriteOffReason.Stolen, "auditor", 7, 9m), (w.Reason, w.CreatedByName, w.CreatedByUserId, w.UnitMarket)));
        Assert.Equal(1, rows.Single(w => w.LotId == goneId).Quantity);
        var trimmed = rows.Single(w => w.LotId == trimmedId);
        Assert.Equal(2, trimmed.Quantity);
        Assert.Contains("\"condition\":\"NM\"", trimmed.LotSnapshot);                // the copies as they were, not as scanned
        Assert.False(check.Lots.Any(l => l.Id == goneId));
        Assert.Equal(1, check.Lots.Single(l => l.Id == trimmedId).Quantity);
        Assert.Equal(2, check.Movements.Count(m => m.Type == MovementType.WriteOff && m.WriteOffId != null));
        Assert.Equal(2, check.AuditEvents.Count(e => e.Kind == OmniCard.Shared.Security.AuditKinds.WriteOff));
    }

    [Fact]
    public void ReconcileLocationAudit_WithoutMissingAs_RecordsNothing()
    {
        AddLot("Snorlax");
        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Pikachu")]);
        Assert.Equal(0, result.ShrinkageRecords);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Empty(ctx.InventoryWriteOffs);
    }

    [Fact]
    public void ReconcileLocationAudit_ScannedButAbsent_AddsLot()
    {
        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Charizard")]);

        Assert.Single(result.Added);
        Assert.Equal("Charizard", result.Added[0].Name);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.True(ctx.Lots.Include(l => l.Product).Any(l => l.LocationId == _binderId && l.Product.Name == "Charizard"));
    }

    [Fact]
    public void ReconcileLocationAudit_ConditionAndFoilDiffer_OverwritesFromScan()
    {
        var lotId = AddLot("Mewtwo", foil: false, condition: "NM");

        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Mewtwo", condition: "LP", foil: true)]);

        Assert.Single(result.Matched);
        Assert.Equal(1, result.UpdatedCount);
        using var ctx = new OmniCardDbContext(_opts);
        var lot = ctx.Lots.Include(l => l.Product).Single(l => l.Id == lotId);
        Assert.Equal("LP", lot.Condition);
        Assert.True(lot.Product.Foil); // reassigned to the foil-variant product
    }

    [Fact]
    public void ReconcileLocationAudit_FewerScannedThanExpected_TrimsQuantity()
    {
        var lotId = AddLotIn(_binderId, "Bulk Common", quantity: 3);

        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Bulk Common", quantity: 1)]);

        Assert.Single(result.Matched);
        Assert.Equal(1, result.Matched[0].Quantity);
        Assert.Single(result.NotFound);
        Assert.Equal(2, result.NotFound[0].Quantity);
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(1, ctx.Lots.Single(l => l.Id == lotId).Quantity);
    }

    [Fact]
    public void ReconcileLocationAudit_MoreScannedThanExpected_AddsSurplus()
    {
        AddLotIn(_binderId, "Rare Hit", quantity: 1);

        var result = _service.ReconcileLocationAudit(_binderId, [ScanCard("Rare Hit", quantity: 3)]);

        Assert.Single(result.Matched);
        Assert.Equal(1, result.Matched[0].Quantity);
        Assert.Single(result.Added);
        Assert.Equal(2, result.Added[0].Quantity); // surplus copies added
        using var ctx = new OmniCardDbContext(_opts);
        // Location now holds exactly what was scanned: 1 kept + 2 added = 3.
        Assert.Equal(3, ctx.Lots.Where(l => l.LocationId == _binderId && l.Product.Name == "Rare Hit").Sum(l => l.Quantity));
    }

    [Fact]
    public void ReconcileLocationAudit_DuplicateScans_CreateSeparateLotsNotOneStack()
    {
        // Regression: a location counts lots, not summed quantity (GetCardCount), and the normal scan
        // commit creates one lot per scanned card. Auditing N single-copy scans into an empty location
        // must therefore leave N lots — not collapse duplicates into fewer quantity>1 stacks.
        var scans = new List<CollectionCard>();
        for (var i = 0; i < 5; i++) scans.Add(ScanCard("Island")); // 5 copies of one card
        scans.Add(ScanCard("Forest")); // + 1 distinct

        var result = _service.ReconcileLocationAudit(_binderId, scans);

        Assert.Equal(6, result.Added.Sum(l => l.Quantity)); // 6 physical copies added
        using var ctx = new OmniCardDbContext(_opts);
        // 6 separate lots (5 Island + 1 Forest), so GetCardCount-style lot counting reports 6.
        Assert.Equal(6, ctx.Lots.Count(l => l.LocationId == _binderId && l.Product.Category == ProductCategory.Single));
    }

    [Fact]
    public void ReconcileLocationAudit_OnlyTouchesTargetLocation()
    {
        var otherBox = _containers.Create("Other Box", ContainerType.Box).Id;
        var otherLotId = AddLotIn(otherBox, "Elsewhere", quantity: 1);

        _service.ReconcileLocationAudit(_binderId, [ScanCard("Pikachu")]);

        using var ctx = new OmniCardDbContext(_opts);
        Assert.True(ctx.Lots.Any(l => l.Id == otherLotId)); // a different location is untouched
    }

    [Fact]
    public void ReconcileLocationAudit_IntoMismatchedGameDeckBox_Throws()
    {
        var deckBox = _containers.Create("MTG Deck", ContainerType.DeckBox, game: CardGame.Mtg);

        // ScanCard builds Pokémon cards; the Magic-locked deck box must reject them.
        Assert.Throws<LocationGameMismatchException>(() =>
            _service.ReconcileLocationAudit(deckBox.Id, [ScanCard("Pikachu")]));
    }

    private sealed class MockFactory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }

    private sealed class StubDataPath : IDataPathService
    {
        public string DataDirectory => Path.GetTempPath();
        public string ScansDirectory => Path.GetTempPath();
        public string TempScansDirectory => Path.GetTempPath();
        public string SymbolsCacheDirectory => Path.GetTempPath();
        public string LogsDirectory => Path.GetTempPath();
        public string TradesDirectory => Path.GetTempPath();
        public string? PendingDataDirectory => null;
        public bool IsMigrationPending => false;
        public void SetPendingDataDirectory(string path) { }
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}
