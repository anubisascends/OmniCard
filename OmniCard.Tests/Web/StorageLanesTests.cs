using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Lists;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Services;

namespace OmniCard.Tests.Web;

/// <summary>Covers box lanes: editing a location's lanes (1 ↔ N, rename, remove, game per lane) re-files its
/// copies and deck origins, and every card-in path files a copy in a lane through <see cref="LanePlacer"/> —
/// a chosen lane strictly, a carried-over one leniently, none automatically — so a copy of a multi-lane
/// location is never laneless.</summary>
public class StorageLanesTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly StorageLaneService _lanes;
    private readonly StorageContainerService _containers;
    private readonly WebBinderCardService _cards;
    private readonly DeckReturnService _returns;
    private readonly int _boxId;
    private readonly int _deckId;

    public StorageLanesTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Database.EnsureCreated();
            ctx.StorageContainers.Add(new StorageContainer { Name = "Bulk", ContainerType = ContainerType.Bulk, IsSystem = true });
            ctx.SaveChanges();
        }
        var factory = new Factory(_opts);
        _lanes = new StorageLaneService(factory);
        _containers = new StorageContainerService(factory);
        _cards = new WebBinderCardService(factory, new StubDataPath());
        _returns = new DeckReturnService(factory, new ListService(factory, new RecordingCardService(new ConfigurableGameService())),
            NullLogger<DeckReturnService>.Instance);
        _boxId = _containers.Create("Red Box", ContainerType.Box).Id;
        _deckId = _containers.Create("Commander", ContainerType.DeckBox, game: CardGame.Mtg).Id;
    }

    public void Dispose() => _conn.Dispose();

    private int Lot(string name, int? locationId, CardGame game = CardGame.Mtg, string? section = null, int quantity = 1,
        string setCode = "SET")
    {
        using var ctx = new OmniCardDbContext(_opts);
        var product = ctx.Products.FirstOrDefault(p => p.Name == name && p.Game == game);
        if (product is null)
        {
            product = new Product
            {
                Game = game, Category = ProductCategory.Single, Name = name, SetCode = setCode, CollectorNumber = "1",
                GameCardId = name.Replace(" ", "").ToLowerInvariant(),
            };
            ctx.Products.Add(product);
            ctx.SaveChanges();
        }
        var lot = new InventoryLot
        {
            ProductId = product.Id, LocationId = locationId, Quantity = quantity, Condition = "NM", Section = section,
        };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        return lot.Id;
    }

    private InventoryLot Get(int lotId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.Lots.AsNoTracking().First(l => l.Id == lotId);
    }

    private StorageContainer Box(int? id = null)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.StorageContainers.AsNoTracking().First(c => c.Id == (id ?? _boxId));
    }

    private int RowCount(int containerId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.StorageLanes.Count(l => l.ContainerId == containerId);
    }

    /// <summary>Splits the box into lanes named <paramref name="names"/>; the first keeps the box's own copies.</summary>
    private IReadOnlyList<StorageLane> Split(params string[] names) =>
        _lanes.SetLanes(_boxId, names.Select((n, i) => new LaneSpec(i == 0 ? 0 : null, n)).ToList());

    private static List<LaneSpec> Specs(IReadOnlyList<StorageLane> lanes) =>
        lanes.Select(l => new LaneSpec(l.Id, l.Name, l.Game, l.DefaultSetCodes, l.RuleQuery)).ToList();

    // --- editing lanes ---

    [Fact]
    public void ALocationWithoutLanes_HasOneVirtualLane_WithTheLocationsGameAndSets()
    {
        _containers.SetCardFilter(_boxId, CardGame.Mtg, ["mh3"]);

        var lane = Assert.Single(_lanes.GetLanes(_boxId));

        Assert.Equal((0, "1", CardGame.Mtg, "mh3"), (lane.Id, lane.Name, lane.Game, lane.DefaultSets));
        Assert.Equal(0, RowCount(_boxId));
    }

    [Fact]
    public void SplittingIntoLanes_FilesExistingCopiesInTheLaneThatKeepsTheVirtualId_AndDerivesTheGame()
    {
        _containers.SetCardFilter(_boxId, CardGame.Mtg, ["mh3"]);
        var lot = Lot("Sol Ring", _boxId);

        var lanes = _lanes.SetLanes(_boxId,
        [
            new LaneSpec(null, "1", CardGame.Mtg),
            new LaneSpec(0, "2", CardGame.Mtg, ["mh3"]),
        ]);

        Assert.Equal(["1", "2"], lanes.Select(l => l.Name));
        Assert.Equal("2", Get(lot).Section);
        var box = Box();
        Assert.Equal(CardGame.Mtg, box.Game);
        Assert.Null(box.DefaultSets);
        Assert.Equal("mh3", lanes[1].DefaultSets);
    }

    [Fact]
    public void SplittingIntoLanes_FilesCopiesWhoseOldSectionNamesALane_InThatLane()
    {
        var blue = Lot("Counterspell", _boxId, section: "blue");
        var other = Lot("Sol Ring", _boxId, section: "misc");

        Split("Red", "Blue");

        Assert.Equal("Blue", Get(blue).Section);
        Assert.Equal("Red", Get(other).Section);
    }

    [Fact]
    public void MixedGameLanes_LeaveTheLocationWithoutAGame()
    {
        _lanes.SetLanes(_boxId, [new LaneSpec(0, "A", CardGame.Mtg), new LaneSpec(null, "B", CardGame.Pokemon)]);

        Assert.Null(Box().Game);
    }

    [Fact]
    public void RenamingALane_TakesItsCopiesAndDeckOriginsAlong()
    {
        var lanes = Split("1", "2");
        var lot = Lot("Sol Ring", _boxId, section: "2");
        var inDeck = Lot("Counterspell", _boxId, section: "2");
        _cards.MoveCardsToContainer([inDeck], _deckId);
        Assert.Equal("2", Get(inDeck).OriginSection);

        var specs = Specs(lanes);
        specs[1] = specs[1] with { Name = "Blue" };
        _lanes.SetLanes(_boxId, specs);

        Assert.Equal("Blue", Get(lot).Section);
        Assert.Equal("Blue", Get(inDeck).OriginSection);
    }

    [Fact]
    public void SwappingTwoLaneNames_SwapsTheirCopies()
    {
        var lanes = Split("A", "B");
        var a = Lot("Sol Ring", _boxId, section: "A");
        var b = Lot("Counterspell", _boxId, section: "B");

        _lanes.SetLanes(_boxId, [new LaneSpec(lanes[0].Id, "B"), new LaneSpec(lanes[1].Id, "A")]);

        Assert.Equal(("B", "A"), (Get(a).Section, Get(b).Section));
    }

    [Fact]
    public void RemovingALaneThatHoldsCards_NeedsATarget_AndMovesThemThere()
    {
        var lanes = Split("1", "2", "3");
        var lot = Lot("Sol Ring", _boxId, section: "3");
        var kept = Specs(lanes).Take(2).ToList();

        var ex = Assert.Throws<InvalidOperationException>(() => _lanes.SetLanes(_boxId, kept));
        Assert.Contains("still holds cards", ex.Message);

        _lanes.SetLanes(_boxId, kept, new Dictionary<int, int> { [lanes[2].Id] = 0 });
        Assert.Equal("1", Get(lot).Section);
        Assert.Equal(2, RowCount(_boxId));
    }

    [Fact]
    public void RemovingAnEmptyLane_NeedsNoTarget()
    {
        var lanes = Split("1", "2", "3");
        Lot("Sol Ring", _boxId, section: "1");

        _lanes.SetLanes(_boxId, Specs(lanes).Take(2).ToList());

        Assert.Equal(2, RowCount(_boxId));
    }

    [Fact]
    public void GoingBackToOneLane_DropsTheRows_ClearsSections_AndGivesTheLocationTheLanesGame()
    {
        var lanes = _lanes.SetLanes(_boxId, [new LaneSpec(0, "1", CardGame.Mtg, ["mh3"]), new LaneSpec(null, "2", CardGame.Mtg)]);
        var lot = Lot("Sol Ring", _boxId, section: "2");
        var inDeck = Lot("Counterspell", _boxId, section: "2");
        _cards.MoveCardsToContainer([inDeck], _deckId);

        _lanes.SetLanes(_boxId, [new LaneSpec(lanes[0].Id, "1", CardGame.Mtg, ["mh3"])],
            new Dictionary<int, int> { [lanes[1].Id] = 0 });

        Assert.Equal(0, RowCount(_boxId));
        Assert.Null(Get(lot).Section);
        Assert.Null(Get(inDeck).OriginSection);
        Assert.Equal((CardGame?)CardGame.Mtg, Box().Game);
        Assert.Equal("mh3", Box().DefaultSets);
    }

    [Fact]
    public void ALaneCantBeGivenAGameItsCopiesDontHave()
    {
        var lanes = Split("1", "2");
        Lot("Pikachu", _boxId, CardGame.Pokemon, section: "2");
        var specs = Specs(lanes);
        specs[1] = specs[1] with { Game = CardGame.Mtg };

        Assert.Throws<LocationGameMismatchException>(() => _lanes.SetLanes(_boxId, specs));
    }

    [Theory]
    [InlineData("A", "a")]
    [InlineData("A", " ")]
    public void LaneNamesMustBeUniqueAndNonBlank(string first, string second) =>
        Assert.Throws<InvalidOperationException>(() =>
            _lanes.SetLanes(_boxId, [new LaneSpec(0, first), new LaneSpec(null, second)]));

    [Fact]
    public void OnlyBoxesAndDisplayCasesHaveLanes()
    {
        var binder = _containers.Create("Binder", ContainerType.Binder).Id;

        Assert.Throws<InvalidOperationException>(() =>
            _lanes.SetLanes(binder, [new LaneSpec(0, "1"), new LaneSpec(null, "2")]));
        Assert.Throws<InvalidOperationException>(() =>
            _lanes.SetLanes(_deckId, [new LaneSpec(0, "1"), new LaneSpec(null, "2")]));
    }

    [Fact]
    public void TheLocationsDerivedGame_MustNotClashWithAnotherLocationsName()
    {
        _containers.Create("Red Box", ContainerType.Box, game: CardGame.Mtg);

        Assert.Throws<LocationNameTakenException>(() =>
            _lanes.SetLanes(_boxId, [new LaneSpec(0, "1", CardGame.Mtg), new LaneSpec(null, "2", CardGame.Mtg)]));
    }

    [Fact]
    public void AMultiLaneLocation_TakesItsGameAndSetsOnItsLanes_NotOnTheLocation()
    {
        Split("1", "2");

        var ex = Assert.Throws<InvalidOperationException>(() => _containers.SetCardFilter(_boxId, CardGame.Mtg, null));
        Assert.Contains("lanes", ex.Message);
    }

    // --- placing copies ---

    [Fact]
    public void Move_ToAChosenLane_FilesTheCopyThere_MatchingTheNameCaseInsensitively()
    {
        Split("Red", "Blue");
        var lot = Lot("Counterspell", null);

        _cards.MoveCardsToContainer([lot], _boxId, "blue");

        Assert.Equal("Blue", Get(lot).Section);
    }

    [Fact]
    public void Move_ToAnUnknownLane_IsRefused_AndMovesNothing()
    {
        Split("1", "2");
        var lot = Lot("Sol Ring", null);

        Assert.Throws<LaneNotFoundException>(() => _cards.MoveCardsToContainer([lot], _boxId, "9"));
        Assert.Null(Get(lot).LocationId);
    }

    [Fact]
    public void Move_ToALaneOfAnotherGame_IsRefused()
    {
        _lanes.SetLanes(_boxId, [new LaneSpec(0, "Magic", CardGame.Mtg), new LaneSpec(null, "Pokémon", CardGame.Pokemon)]);
        var lot = Lot("Pikachu", null, CardGame.Pokemon);

        var ex = Assert.Throws<LocationGameMismatchException>(() => _cards.MoveCardsToContainer([lot], _boxId, "Magic"));
        Assert.Contains("Red Box ▸ Magic", ex.Message);
    }

    [Fact]
    public void Move_WithoutALane_PicksTheFirstLaneThatTakesTheGame()
    {
        _lanes.SetLanes(_boxId, [new LaneSpec(0, "Magic", CardGame.Mtg), new LaneSpec(null, "Pokémon", CardGame.Pokemon)]);
        var pika = Lot("Pikachu", null, CardGame.Pokemon);
        var ring = Lot("Sol Ring", null);

        _cards.MoveCardsToContainer([pika, ring], _boxId);

        Assert.Equal(("Pokémon", "Magic"), (Get(pika).Section, Get(ring).Section));
    }

    [Fact]
    public void Move_WhenNoLaneTakesTheGame_IsRefused()
    {
        _lanes.SetLanes(_boxId, [new LaneSpec(0, "A", CardGame.Mtg), new LaneSpec(null, "B", CardGame.Mtg)]);
        var lot = Lot("Pikachu", null, CardGame.Pokemon);

        Assert.ThrowsAny<LocationRuleException>(() => _cards.MoveCardsToContainer([lot], _boxId));
    }

    [Fact]
    public void Move_IntoALocationWithoutLanes_KeepsTheGivenSection()
    {
        var lot = Lot("Sol Ring", null);

        _cards.MoveCardsToContainer([lot], _boxId, "Front");

        Assert.Equal("Front", Get(lot).Section);
    }

    [Fact]
    public void PartialMove_FilesTheSplitCopiesInALane()
    {
        Split("1", "2");
        var stack = Lot("Sol Ring", null, quantity: 4);

        _cards.MoveQuantitiesToContainer([(stack, 2)], _boxId);

        using var ctx = new OmniCardDbContext(_opts);
        var moved = ctx.Lots.AsNoTracking().Single(l => l.LocationId == _boxId);
        Assert.Equal((2, "1"), (moved.Quantity, moved.Section));
    }

    [Fact]
    public void Import_KeepsASectionThatNamesALane_AndFilesTheRestAutomatically()
    {
        Split("1", "2");

        var ids = _cards.ImportCollectionCardLots(
        [
            new CollectionCard { Game = CardGame.Mtg, GameCardId = "a", Name = "A", ContainerId = _boxId, Section = "2" },
            new CollectionCard { Game = CardGame.Mtg, GameCardId = "b", Name = "B", ContainerId = _boxId, Section = "Sideboard" },
        ], skipDuplicates: false);

        Assert.Equal(("2", "1"), (Get(ids[0]).Section, Get(ids[1]).Section));
    }

    [Fact]
    public void ScannedCards_GetALane()
    {
        Split("1", "2");

        var ids = _cards.AddScannedLots(
        [
            new CollectionCard { Game = CardGame.Mtg, GameCardId = "a", Name = "A", ContainerId = _boxId },
            new CollectionCard { Game = CardGame.Mtg, GameCardId = "b", Name = "B", ContainerId = _boxId, Section = "2" },
        ]);

        Assert.Equal(("1", "2"), (Get(ids[0]).Section, Get(ids[1]).Section));
    }

    // --- per-lane audit ---

    [Fact]
    public void ALaneAudit_ReconcilesOnlyThatLane_AndAddsNewCardsToIt()
    {
        Split("1", "2");
        var keptInTwo = Lot("Kept", _boxId, section: "2");
        var goneFromTwo = Lot("Gone", _boxId, section: "2");
        var inOne = Lot("Other lane", _boxId, section: "1");

        var result = _cards.ReconcileLocationAudit(_boxId,
        [
            new CollectionCard { Game = CardGame.Mtg, GameCardId = "kept", Name = "Kept", SetCode = "SET", Number = "1", Quantity = 1 },
            new CollectionCard { Game = CardGame.Mtg, GameCardId = "found", Name = "Found", SetCode = "SET", Number = "1", Quantity = 1, ContainerId = _boxId },
        ], lane: "2");

        using var ctx = new OmniCardDbContext(_opts);
        Assert.True(ctx.Lots.Any(l => l.Id == keptInTwo));
        Assert.False(ctx.Lots.Any(l => l.Id == goneFromTwo));
        Assert.True(ctx.Lots.Any(l => l.Id == inOne));
        Assert.Equal("2", Get(Assert.Single(result.AddedLots).LotId).Section);
    }

    [Fact]
    public void ALaneAudit_OfAnUnknownLane_IsRefused()
    {
        Split("1", "2");
        Assert.Throws<LaneNotFoundException>(() => _cards.ReconcileLocationAudit(_boxId, [], lane: "9"));
    }

    // --- lane rules ---

    /// <summary>Lane 1 takes MH3 cards by rule, lane 2 has no rule (the fallback), lane 3 takes BLB by rule.</summary>
    private void SplitWithRules() =>
        _lanes.SetLanes(_boxId,
        [
            new LaneSpec(0, "1", CardGame.Mtg, RuleQuery: "set:mh3"),
            new LaneSpec(null, "2", CardGame.Mtg),
            new LaneSpec(null, "3", CardGame.Mtg, RuleQuery: "set:blb"),
        ]);

    private static CollectionCard Card(string name, string set, string? section = null) => new()
    {
        Game = CardGame.Mtg, GameCardId = name.ToLowerInvariant(), Name = name, SetCode = set, Section = section,
    };

    [Fact]
    public void NewCards_GoToTheFirstLaneWhoseRuleMatches_ElseTheFirstLaneWithoutARule()
    {
        SplitWithRules();

        var ids = _cards.AddScannedLots(
            new[] { Card("A", "MH3"), Card("B", "BLB"), Card("C", "DSK"), Card("D", "BLB", section: "1") }
                .Select(c => { c.ContainerId = _boxId; return c; }).ToList());

        Assert.Equal(["1", "3", "2", "1"], ids.Select(id => Get(id).Section));
    }

    [Fact]
    public void ImportedCards_FollowLaneRules_UnlessTheFileNamesALane()
    {
        SplitWithRules();

        var ids = _cards.ImportCollectionCardLots(
            new[] { Card("A", "BLB"), Card("B", "MH3", section: "2") }
                .Select(c => { c.ContainerId = _boxId; return c; }).ToList(), skipDuplicates: false);

        Assert.Equal(["3", "2"], ids.Select(id => Get(id).Section));
    }

    [Fact]
    public void MovedCards_DontUseLaneRules()
    {
        SplitWithRules();
        var lot = Lot("Bloomburrow card", null, setCode: "BLB");

        _cards.MoveCardsToContainer([lot], _boxId);

        Assert.Equal("2", Get(lot).Section);
    }

    [Fact]
    public void ScanReview_IsToldEachCardsAutomaticLane()
    {
        SplitWithRules();
        var items = new[] { ("k1", "MH3"), ("k2", "DSK") }
            .Select(x => new ScanTagRuleItem { Key = x.Item1, GameCardId = x.Item1, Name = x.Item1, SetCode = x.Item2 })
            .ToList();

        Assert.Equal(["1", "2"], _cards.SuggestLanes(_boxId, CardGame.Mtg, items));
        Assert.Equal([null, null], _cards.SuggestLanes(_deckId, CardGame.Mtg, items));
    }

    [Fact]
    public void LaneRules_UseTheStrictRuleSyntax()
    {
        Assert.Empty(LaneRules.Validate(CardGame.Mtg, "set:mh3 r:rare", null));
        Assert.NotEmpty(LaneRules.Validate(CardGame.Mtg, "lane:2", null));
        Assert.NotEmpty(LaneRules.Validate(CardGame.Mtg, "frobnicate:yes", null));
    }

    [Fact]
    public void EditingACopyInPlace_KeepsItsLane()
    {
        Split("1", "2");
        var lot = Lot("Sol Ring", _boxId, section: "2");
        var card = _cards.GetCollectionCards([lot]).Single();
        card.Condition = "LP";

        _cards.UpdateCollectionCard(card);

        Assert.Equal(("2", "LP"), (Get(lot).Section, Get(lot).Condition));
    }

    [Fact]
    public void ADeckCopy_GoesBackToItsLane_EvenAfterTheLaneIsRenamed()
    {
        var lanes = Split("1", "2");
        var lot = Lot("Sol Ring", _boxId, section: "2");
        _cards.MoveCardsToContainer([lot], _deckId);
        var specs = Specs(lanes);
        specs[1] = specs[1] with { Name = "Artifacts" };
        _lanes.SetLanes(_boxId, specs);

        _returns.Apply(_deckId, new DeckReturnRequest(), SiteAccess.Unrestricted, "tester");

        Assert.Equal(((int?)_boxId, "Artifacts"), (Get(lot).LocationId, Get(lot).Section));
    }

    [Fact]
    public void ADeckCopy_WhoseLaneIsGone_GoesToTheAutomaticLane()
    {
        var lanes = Split("1", "2", "3");
        var lot = Lot("Sol Ring", _boxId, section: "3");
        _cards.MoveCardsToContainer([lot], _deckId);
        _lanes.SetLanes(_boxId, Specs(lanes).Take(2).ToList());

        _returns.Apply(_deckId, new DeckReturnRequest(), SiteAccess.Unrestricted, "tester");

        Assert.Equal(((int?)_boxId, "1"), (Get(lot).LocationId, Get(lot).Section));
    }

    // --- search ---

    [Theory]
    [InlineData("lane:1", new[] { "One" })]
    [InlineData("lane:10", new[] { "Ten" })]
    [InlineData("-lane:1", new[] { "Ten", "Loose" })]
    public void LaneSearch_MatchesTheLaneByExactName(string query, string[] expected)
    {
        Split("1", "10");
        Lot("One", _boxId, section: "1");
        Lot("Ten", _boxId, section: "10");
        Lot("Loose", null);

        using var ctx = new OmniCardDbContext(_opts);
        var names = CollectionQueryBuilder.BuildFilteredQuery(ctx, query, null, null, null)
            .Select(c => c.Name).AsEnumerable().Order().ToArray();

        Assert.Equal(expected.Order(), names);
    }

    [Fact]
    public void LaneSearch_TakesQuotedNames_AndFindsEachLanesCardsOutsideItsOwnSets()
    {
        _lanes.SetLanes(_boxId,
        [
            new LaneSpec(0, "Top row", CardGame.Mtg, ["mh3"]),
            new LaneSpec(null, "2", CardGame.Mtg, ["blb"]),
        ]);
        Lot("In top", _boxId, section: "Top row", setCode: "MH3");
        Lot("Stray top", _boxId, section: "Top row", setCode: "BLB");
        Lot("In two", _boxId, section: "2", setCode: "BLB");
        Lot("Stray two", _boxId, section: "2", setCode: "MH3");

        using var ctx = new OmniCardDbContext(_opts);
        string[] Find(string q) => CollectionQueryBuilder.BuildFilteredQuery(ctx, q, null, null, null)
            .Select(c => c.Name).AsEnumerable().Order().ToArray();

        Assert.Equal(["In top", "Stray top"], Find("lane:\"Top row\""));
        // The Location page's per-lane "outside its default sets" search.
        Assert.Equal(["Stray top", "Stray two"], Find("(lane:\"Top row\" -set:mh3) or (lane:\"2\" -set:blb)"));
    }

    [Fact]
    public void LaneNames_CantContainQuotationMarks()
    {
        Assert.Throws<InvalidOperationException>(() => Split("1", "Row \"A\""));
    }

    // --- split a lane out ---

    [Fact]
    public void SplittingALaneOut_MakesALocationWithItsGameSetsCards_AndDeckOrigins()
    {
        var lanes = _lanes.SetLanes(_boxId,
        [
            new LaneSpec(0, "1", CardGame.Mtg),
            new LaneSpec(null, "2", CardGame.Mtg, ["mh3"]),
            new LaneSpec(null, "3", CardGame.Mtg),
        ]);
        var inTwo = Lot("In two", _boxId, section: "2");
        var inOne = Lot("In one", _boxId, section: "1");
        var fromTwo = Lot("From two", _deckId);
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var lot = ctx.Lots.Single(l => l.Id == fromTwo);
            (lot.OriginLocationId, lot.OriginSection) = (_boxId, "2");
            ctx.SaveChanges();
        }

        var created = _lanes.SplitOut(_boxId, lanes[1].Id, null);

        Assert.Equal(("Red Box 2", ContainerType.Box, CardGame.Mtg, "mh3"),
            (created.Name, created.ContainerType, created.Game, created.DefaultSets));
        Assert.Equal((created.Id, (string?)null), (Get(inTwo).LocationId!.Value, Get(inTwo).Section));
        Assert.Equal((_boxId, "1"), (Get(inOne).LocationId!.Value, Get(inOne).Section));
        Assert.Equal((created.Id, (string?)null), (Get(fromTwo).OriginLocationId!.Value, Get(fromTwo).OriginSection));
        Assert.Equal(["1", "3"], _lanes.GetLanes(_boxId).Select(l => l.Name));
    }

    [Fact]
    public void SplittingOutTheSecondOfTwoLanes_LeavesTheBoxWithoutLanes()
    {
        var lanes = _lanes.SetLanes(_boxId, [new LaneSpec(0, "1", CardGame.Mtg, ["blb"]), new LaneSpec(null, "2")]);
        var inOne = Lot("In one", _boxId, section: "1");

        _lanes.SplitOut(_boxId, lanes[1].Id, "Spare box");

        Assert.Equal(0, RowCount(_boxId));
        Assert.Null(Get(inOne).Section);
        Assert.Equal((CardGame.Mtg, "blb"), (Box().Game, Box().DefaultSets));
    }

    [Fact]
    public void SplittingOut_RefusesATakenName()
    {
        var lanes = Split("1", "2");
        _containers.Create("Spare box", ContainerType.Box);

        Assert.Throws<LocationNameTakenException>(() => _lanes.SplitOut(_boxId, lanes[1].Id, "Spare box"));
        Assert.Equal(2, RowCount(_boxId));
    }

    [Fact]
    public void CountBySection_CountsCardRowsPerLane()
    {
        Split("1", "2");
        Lot("A", _boxId, section: "1", quantity: 3);
        Lot("B", _boxId, section: "1");
        Lot("C", _boxId, section: "2");

        var counts = _lanes.CountBySection(_boxId).ToDictionary(c => c.Section, c => c.Count);

        Assert.Equal(2, counts["1"]);
        Assert.Equal(1, counts["2"]);
    }

    [Fact]
    public async Task LocationOverview_CarriesLanesWithCounts_AndTheGameFilterLooksAtEachLane()
    {
        _lanes.SetLanes(_boxId,
        [
            new LaneSpec(0, "1", CardGame.Mtg),
            new LaneSpec(null, "2", CardGame.Pokemon),
        ]);
        Lot("Sol Ring", _boxId, section: "1");
        Lot("Pikachu", _boxId, CardGame.Pokemon, section: "2");
        var service = Overview();

        var all = (await service.GetLocationOverviewsAsync()).Single(s => s.Container.Id == _boxId);
        Assert.Equal(["1", "2"], all.Lanes.Select(l => l.Name));
        Assert.Equal(1, all.LaneCardCounts["1"]);
        Assert.Equal(1, all.LaneCardCounts["2"]);

        // A mixed box shows for a game one of its lanes takes, not for another.
        Assert.Contains(await service.GetLocationOverviewsAsync(CardGame.Pokemon), s => s.Container.Id == _boxId);
        Assert.DoesNotContain(await service.GetLocationOverviewsAsync(CardGame.Lorcana), s => s.Container.Id == _boxId);
    }

    [Fact]
    public void GroupingByLane_OrdersNumberedLanesByNumber()
    {
        var keys = new[] { "10", "2", "Top" }
            .Select(s => CollectionGrouping.KeyOf("section", new CollectionCard { Section = s }))
            .OrderBy(k => k.Rank).Select(k => k.Key);

        Assert.Equal(["2", "10", "Top"], keys);
    }

    private CollectionQueryService Overview()
    {
        var games = new Moq.Mock<OmniCard.Shared.Games.ICardGameService>();
        games.Setup(g => g.GetCurrentPrices(Moq.It.IsAny<IEnumerable<string>>(), Moq.It.IsAny<bool>()))
            .Returns(new Dictionary<string, decimal>());
        var cards = new Moq.Mock<ICardService>();
        cards.Setup(c => c.GetGameService(Moq.It.IsAny<CardGame>())).Returns(games.Object);
        var factory = new Factory(_opts);
        return new CollectionQueryService(factory, _containers, cards.Object,
            new OmniCard.Collection.Sales.ListingService(factory, new Moq.Mock<OmniCard.Shared.Sales.ISalesSettingsService>().Object));
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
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
        public void SetPendingDataDirectory(string path) { }
        public bool IsMigrationPending => false;
        public void CommitMigration() { }
        public void CancelPendingMigration() { }
    }
}
