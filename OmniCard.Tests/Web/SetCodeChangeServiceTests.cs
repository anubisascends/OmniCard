using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Sets;
using OmniCard.Data;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Lists;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Shared.Views;

namespace OmniCard.Tests.Web;

/// <summary>When a catalog set's code changes (FFTCG Journey of Discovery 28 → 27 while Dreamlike Oceans
/// keeps 28), everything stored with the old code follows: owned printings, buy list, list items and deck
/// box rows by printing; default sets by what the location holds; searches widened to both codes.</summary>
public class SetCodeChangeServiceTests : IDisposable
{
    private const CardGame Ff = CardGame.FinalFantasy;

    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly FakeScanFolders _folders = new();
    private readonly SetCodeChangeService _service;

    // Journey's cards 1001/1002 move to 27; Dreamlike's 2001 keeps 28.
    private static readonly SetCodeChange Split = new(24481, "Journey of Discovery", "28", "27", OldCodeStillUsed: true,
        [new("1001", "27-001R"), new("1002", "27-002H")]);
    private static readonly SetCodeChange Rename = Split with { OldCodeStillUsed = false };

    public SetCodeChangeServiceTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts))
            ctx.Database.EnsureCreated();
        _service = new SetCodeChangeService(new Factory(_opts), _folders);
    }

    public void Dispose() => _conn.Dispose();

    private OmniCardDbContext Db() => new(_opts);

    private int Location(string name, string? defaultSets, ContainerType type = ContainerType.Binder, CardGame? game = Ff)
    {
        using var ctx = Db();
        var c = new StorageContainer { Name = name, ContainerType = type, Game = game, DefaultSets = defaultSets };
        ctx.StorageContainers.Add(c);
        ctx.SaveChanges();
        return c.Id;
    }

    private void Lot(string gameCardId, string setCode, int? locationId, string? section = null, CardGame game = Ff)
    {
        using var ctx = Db();
        var product = ctx.Products.FirstOrDefault(p => p.GameCardId == gameCardId && p.Game == game);
        if (product is null)
        {
            product = new Product
            {
                Game = game, Category = ProductCategory.Single, Name = "Card " + gameCardId, GameCardId = gameCardId,
                SetCode = setCode, SetName = setCode == "28" ? "Journey of Discovery" : "Other",
            };
            ctx.Products.Add(product);
            ctx.SaveChanges();
        }
        ctx.Lots.Add(new InventoryLot { ProductId = product.Id, LocationId = locationId, Quantity = 1, Section = section });
        ctx.SaveChanges();
    }

    [Fact]
    public void Printings_TakeTheNewCode_OthersAndOtherGamesUntouched()
    {
        Lot("1001", "28", null);
        Lot("2001", "28", null);
        Lot("1001", "28", null, game: CardGame.Pokemon);
        using (var ctx = Db())
        {
            ctx.BuyListEntries.Add(new BuyListEntry { Game = Ff, Name = "A", MatchName = "a", GameCardId = "1002", SetCode = "28" });
            var list = new CardList { Name = "Deck", Game = Ff };
            ctx.CardLists.Add(list);
            ctx.SaveChanges();
            ctx.CardListItems.Add(new CardListItem { CardListId = list.Id, GameCardId = "1001", CardName = "A", SetCode = "28" });
            ctx.SaveChanges();
        }
        var deck = Location("Deck box", null, ContainerType.DeckBox);
        using (var ctx = Db())
        {
            ctx.DeckBoxMissingCards.AddRange(
                new DeckBoxMissingCard { ContainerId = deck, CardName = "A", SetCode = "28", CollectorNumber = "27-002H", Quantity = 1 },
                new DeckBoxMissingCard { ContainerId = deck, CardName = "B", SetCode = "28", CollectorNumber = "28-001C", Quantity = 1 });
            ctx.SaveChanges();
        }

        var report = _service.Apply(Ff, [Split]);

        using var check = Db();
        var products = check.Products.ToList();
        Assert.Equal(("27", "Journey of Discovery"), products.Where(p => p.Game == Ff && p.GameCardId == "1001").Select(p => (p.SetCode, p.SetName)).Single());
        Assert.Equal("28", products.Single(p => p.GameCardId == "2001").SetCode);
        Assert.Equal("28", products.Single(p => p.Game == CardGame.Pokemon).SetCode);
        Assert.Equal("27", check.BuyListEntries.Single().SetCode);
        Assert.Equal("27", check.CardListItems.Single().SetCode);
        Assert.Equal(["27", "28"], check.DeckBoxMissingCards.OrderBy(m => m.CardName).Select(m => m.SetCode!).ToArray());
        Assert.Equal((1, 1, 1, 1), (report.Products, report.BuyListEntries, report.ListItems, report.DeckBoxMissingCards));
    }

    [Fact]
    public void DefaultSets_OnASplit_FollowWhatTheLocationHolds()
    {
        var journeyBinder = Location("Journey", "28");
        var dreamlikeBinder = Location("Dreamlike", "28");
        var mixedBinder = Location("Mixed", "26,28");
        var emptyBinder = Location("Empty", "28");
        var otherGame = Location("Pokémon", "28", game: CardGame.Pokemon);
        Lot("1001", "28", journeyBinder);
        Lot("2001", "28", dreamlikeBinder);
        Lot("1002", "28", mixedBinder);
        Lot("2002", "28", mixedBinder);

        var report = _service.Apply(Ff, [Split]);

        using var check = Db();
        string? Sets(int id) => check.StorageContainers.Single(c => c.Id == id).DefaultSets;
        Assert.Equal("27", Sets(journeyBinder));        // only the moved set's cards
        Assert.Equal("28", Sets(dreamlikeBinder));      // only the set that kept the code
        Assert.Equal("26,28,27", Sets(mixedBinder));    // both
        Assert.Equal("28,27", Sets(emptyBinder));       // nothing to go by: keep both
        Assert.Equal("28", Sets(otherGame));
        Assert.Equal(3, report.Locations);
    }

    [Fact]
    public void DefaultSets_OnARename_SwapTheCode()
    {
        var binder = Location("Binder", "28,29");
        var already = Location("Already", "27,28");

        _service.Apply(Ff, [Rename]);

        using var check = Db();
        Assert.Equal("27,29", check.StorageContainers.Single(c => c.Id == binder).DefaultSets);
        Assert.Equal("27", check.StorageContainers.Single(c => c.Id == already).DefaultSets);
    }

    [Fact]
    public void Lanes_UseTheirOwnCards_AndRulesAreWidened()
    {
        var box = Location("Box", null, ContainerType.Box);
        using (var ctx = Db())
        {
            ctx.StorageLanes.AddRange(
                new StorageLane { ContainerId = box, Position = 0, Name = "1", Game = Ff, DefaultSets = "28", RuleQuery = "set:28" },
                new StorageLane { ContainerId = box, Position = 1, Name = "2", Game = Ff, DefaultSets = "28" });
            ctx.SaveChanges();
        }
        Lot("1001", "28", box, section: "1");
        Lot("2001", "28", box, section: "2");

        var report = _service.Apply(Ff, [Split]);

        using var check = Db();
        var lanes = check.StorageLanes.OrderBy(l => l.Position).ToList();
        Assert.Equal(("27", "(set:28 or set:27)"), (lanes[0].DefaultSets, lanes[0].RuleQuery));
        Assert.Equal("28", lanes[1].DefaultSets);
        Assert.Equal((1, 1), (report.Lanes, report.Rules));
    }

    [Fact]
    public void Searches_TagRulesValidationRulesAndSavedViews_AreRewritten()
    {
        var binder = Location("Binder", null);
        using (var ctx = Db())
        {
            ctx.TagRules.AddRange(
                new TagRule { Name = "Opus 27", Game = Ff, Query = "set:28 r:l", TagsJson = "[]" },
                new TagRule { Name = "Pokémon", Game = CardGame.Pokemon, Query = "set:28", TagsJson = "[]" });
            ctx.ScanValidationRules.Add(new ScanValidationRule { Game = Ff, Name = "Not 28", Query = "-set:28" });
            ctx.SavedViews.AddRange(
                new SavedView { Name = "Game view", Page = SavedViewPage.Collection, GameKey = "FinalFantasy", StateJson = """{"q":"set:28","pageSize":50}""" },
                new SavedView { Name = "Location view", Page = SavedViewPage.Location, ContainerId = binder, GameKey = SavedView.AnyGame, StateJson = """{"q":"e:28"}""" },
                new SavedView { Name = "Other", Page = SavedViewPage.Collection, GameKey = "Pokemon", StateJson = """{"q":"set:28"}""" });
            ctx.SaveChanges();
        }

        var report = _service.Apply(Ff, [Split]);

        using var check = Db();
        Assert.Equal("(set:28 or set:27) r:l", check.TagRules.Single(r => r.Game == Ff).Query);
        Assert.Equal("set:28", check.TagRules.Single(r => r.Game == CardGame.Pokemon).Query);
        Assert.Equal("-set:28 -set:27", check.ScanValidationRules.Single().Query);
        var views = check.SavedViews.ToDictionary(v => v.Name, v => v.StateJson);
        Assert.Contains("(set:28 or set:27)", views["Game view"]);
        Assert.Contains("\"pageSize\":50", views["Game view"]);
        Assert.Contains("(e:28 or e:27)", views["Location view"]);
        Assert.Equal("""{"q":"set:28"}""", views["Other"]);
        Assert.Equal((2, 2), (report.Rules, report.SavedViews));
    }

    [Fact]
    public void QueryBuilderSearches_SavedAndRecent_AreRewritten()
    {
        using (var ctx = Db())
        {
            ctx.SavedSearches.AddRange(
                new SavedSearch { Kind = SavedSearchKind.Saved, Context = "collection", GameKey = "FinalFantasy", Name = "Opus", Query = "set:28" },
                new SavedSearch { Kind = SavedSearchKind.Saved, Context = "collection", GameKey = "Pokemon", Name = "Other", Query = "set:28" });
            ctx.SaveChanges();
        }

        var report = _service.Apply(Ff, [Split]);

        using var check = Db();
        Assert.Equal("(set:28 or set:27)", check.SavedSearches.Single(s => s.Name == "Opus").Query);
        Assert.Equal("set:28", check.SavedSearches.Single(s => s.Name == "Other").Query);
        Assert.Equal(1, report.SavedSearches);
    }

    [Fact]
    public void ScanFolders_SwapOnARename_AddOnASplit()
    {
        _folders.Settings.Folders.Add(new ScanFolderConfig { Game = Ff, Path = "a", SetCodes = ["28"] });
        _folders.Settings.Folders.Add(new ScanFolderConfig { Game = CardGame.Pokemon, Path = "b", SetCodes = ["28"] });

        Assert.Equal(1, _service.Apply(Ff, [Split]).ScanFolders);
        Assert.Equal(["28", "27"], _folders.Settings.Folders[0].SetCodes);

        _folders.Settings.Folders[0].SetCodes = ["28"];
        _service.Apply(Ff, [Rename]);
        Assert.Equal(["27"], _folders.Settings.Folders[0].SetCodes);
        Assert.Equal(["28"], _folders.Settings.Folders[1].SetCodes);
    }

    [Fact]
    public void DashboardSearchWidgets_ForTheGame_AreRewritten()
    {
        using (var ctx = Db())
        {
            ctx.DashboardLayouts.Add(new OmniCard.Shared.Dashboard.DashboardLayout
            {
                LayoutJson = """
                {"version":1,"widgets":[
                  {"id":"a","type":"search","game":"FinalFantasy","query":"set:28","x":0,"y":0,"w":10,"h":4},
                  {"id":"b","type":"search","game":null,"query":"set:28","x":0,"y":0,"w":10,"h":4},
                  {"id":"c","type":"note","text":"set:28","x":0,"y":0,"w":10,"h":4}
                ]}
                """,
            });
            ctx.SaveChanges();
        }

        Assert.Equal(1, _service.Apply(Ff, [Split]).DashboardLayouts);

        using var check = Db();
        var widgets = System.Text.Json.Nodes.JsonNode.Parse(check.DashboardLayouts.Single().LayoutJson)!["widgets"]!.AsArray();
        Assert.Equal("(set:28 or set:27)", (string?)widgets[0]!["query"]);
        Assert.Equal("set:28", (string?)widgets[1]!["query"]);
        Assert.Equal("set:28", (string?)widgets[2]!["text"]);
    }

    [Fact]
    public void NoChanges_NothingTouched() =>
        Assert.Equal(SetCodeFixupReport.Empty, _service.Apply(Ff, []));

    private sealed class Factory(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }

    private sealed class FakeScanFolders : IScanFolderSettingsService
    {
        public ScanFolderSettings Settings { get; } = new();
        public ScanFolderSettings Get() => Settings;
        public IReadOnlyList<string> Save(ScanFolderSettings settings) { Changed?.Invoke(); return []; }
        public event Action? Changed;
    }
}
