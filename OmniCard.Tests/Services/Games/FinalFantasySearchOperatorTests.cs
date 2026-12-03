using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.CardMatching.Games;
using OmniCard.CardMatching.Search;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Data.Catalogs;
using OmniCard.Imaging;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Services.Ebay;

namespace OmniCard.Tests.Services.Games;

/// <summary>
/// Every FFTCG search field × operator, run through all three search paths against a real (in-memory SQLite)
/// FFTCG catalog and owned copies of the same cards: catalog search (scan search / Add card), owned-collection
/// search (SQL, falling back to the in-memory pass for catalog fields under OR/NOT) and
/// <see cref="CollectionCardMatcher"/> (tag rules, import tray). All three must agree.
/// </summary>
public class FinalFantasySearchOperatorTests : IDisposable
{
    private readonly SqliteConnection _catalogConnection;
    private readonly SqliteConnection _storeConnection;
    private readonly IDbContextFactory<FinalFantasyDbContext> _catalog;
    private readonly IDbContextFactory<OmniCardDbContext> _store;
    private readonly string _dataDir;
    private readonly FinalFantasyService _service;

    // id, name, element, rarity, cost, power (null = none), type, category, job
    private static readonly (int Id, string Name, string Element, string Rarity, int Cost, int? Power, string Type, string Category, string Job)[] Cards =
    [
        (1, "Auron", "Fire", "Hero", 6, 9000, "Forward", "X", "Guardian"),
        (2, "Shiva", "Ice", "Common", 1, null, "Summon", "VI", ""),
        (3, "Ifrit", "Fire", "Rare", 10, null, "Summon", "VIII", ""),
        (4, "Cloud", "Wind", "Legend", 5, 8000, "Forward", "VII;DFF", "SOLDIER"),
        (5, "Lightning", "Lightning", "Hero", 3, 7000, "Forward", "XIII", "Soldier"),
        (6, "Warrior of Light", "Light", "Legend", 2, 1000, "Forward", "I;DFF", "Warrior of Light"),
        (7, "Kefka", "Dark", "Rare", 4, 10000, "Forward", "VI", "Emperor"),
        (8, "Moogle", "Earth;Fire", "Starter", 2, 500, "Backup", "XVI", "Moogle"),
        (9, "Tifa", "Earth", "Promo", 2, 5000, "Forward", "VII", "Monk"),
    ];

    public FinalFantasySearchOperatorTests()
    {
        _catalogConnection = new SqliteConnection("Data Source=:memory:");
        _catalogConnection.Open();
        _catalog = new CatalogFactory(new DbContextOptionsBuilder<FinalFantasyDbContext>().UseSqlite(_catalogConnection).Options);
        using (var ctx = _catalog.CreateDbContext())
        {
            ctx.Database.EnsureCreated();
            ctx.MarkMigrationComplete();
            ctx.Cards.AddRange(Cards.Select(c => new TcgCsvCard
            {
                ProductId = c.Id,
                Game = CardGame.FinalFantasy,
                Name = c.Name,
                SetCode = "OP1",
                SetName = "Opus I",
                CollectorNumber = $"1-00{c.Id}{c.Rarity[0]}",
                Rarity = c.Rarity,
                CardType = c.Type,
                ExtendedDataJson = ExtendedData(c),
            }));
            ctx.SaveChanges();
        }

        _storeConnection = new SqliteConnection("Data Source=:memory:");
        _storeConnection.Open();
        _store = new TestDbContextFactory(new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_storeConnection).Options);
        using (var ctx = _store.CreateDbContext())
        {
            ctx.Database.EnsureCreated();
            foreach (var c in Cards)
                AddOwned(ctx, CardGame.FinalFantasy, c.Id.ToString(), c.Name, c.Rarity, c.Type, c.Element, $"1-00{c.Id}{c.Rarity[0]}");
            ctx.SaveChanges();
        }

        _dataDir = Path.Combine(Path.GetTempPath(), "fftcg-ops-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
        var dataPath = new Moq.Mock<IDataPathService>();
        dataPath.Setup(d => d.DataDirectory).Returns(_dataDir);
        _service = new FinalFantasyService(new StubHttpClientFactory(), _catalog,
            new PerceptualHashService(NullLogger<PerceptualHashService>.Instance), dataPath.Object,
            NullLogger<FinalFantasyService>.Instance);
    }

    public void Dispose()
    {
        _catalogConnection.Dispose();
        _storeConnection.Dispose();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }

    private static string ExtendedData((int Id, string Name, string Element, string Rarity, int Cost, int? Power, string Type, string Category, string Job) c)
    {
        var attrs = new List<(string, string)>
        {
            ("Rarity", c.Rarity), ("Element", c.Element), ("Cost", c.Cost.ToString()), ("CardType", c.Type), ("Category", c.Category),
        };
        if (c.Power is { } power) attrs.Add(("Power", power.ToString()));
        if (c.Job.Length > 0) attrs.Add(("Job", c.Job));
        return "[" + string.Join(",", attrs.Select(a => $"{{\"name\":\"{a.Item1}\",\"displayName\":\"{a.Item1}\",\"value\":\"{a.Item2}\"}}")) + "]";
    }

    private static void AddOwned(OmniCardDbContext ctx, CardGame game, string gameCardId, string name, string rarity,
        string? type, string? color, string number)
    {
        var product = new Product
        {
            Game = game, Category = ProductCategory.Single, GameCardId = gameCardId, Name = name,
            SetCode = "OP1", SetName = "Opus I", CollectorNumber = number, Rarity = rarity, CardType = type, Color = color,
        };
        ctx.Products.Add(product);
        ctx.SaveChanges();
        ctx.Lots.Add(new InventoryLot { ProductId = product.Id, Quantity = 1 });
    }

    private IReadOnlyDictionary<CardGame, ICardGameService> Services() =>
        new Dictionary<CardGame, ICardGameService> { [CardGame.FinalFantasy] = _service };

    public static TheoryData<string, string[]> Queries => new()
    {
        // Rarity — FFTCG's own ladder: Common < Rare < Hero < Legend; Starter/Promo unranked.
        { "rarity<hero", ["Shiva", "Ifrit", "Kefka"] },
        { "r<hero", ["Shiva", "Ifrit", "Kefka"] },
        { "r<=hero", ["Shiva", "Ifrit", "Kefka", "Auron", "Lightning"] },
        { "r>hero", ["Cloud", "Warrior of Light"] },
        { "r>=rare", ["Ifrit", "Kefka", "Auron", "Lightning", "Cloud", "Warrior of Light"] },
        { "r<l", ["Shiva", "Ifrit", "Kefka", "Auron", "Lightning"] },
        { "r:hero", ["Auron", "Lightning"] },
        { "r=hero", ["Auron", "Lightning"] },
        { "r:h", ["Auron", "Lightning"] },
        { "r!=hero", ["Shiva", "Ifrit", "Cloud", "Warrior of Light", "Kefka", "Moogle", "Tifa"] },
        { "-r:hero", ["Shiva", "Ifrit", "Cloud", "Warrior of Light", "Kefka", "Moogle", "Tifa"] },
        { "r:starter", ["Moogle"] },
        { "r:s", ["Moogle"] },
        { "r:p", ["Tifa"] },
        // Cost / power — numbers: cost:1 is not 10, power:500 is not 5000.
        { "cost:1", ["Shiva"] },
        { "cost=1", ["Shiva"] },
        { "cost!=2", ["Auron", "Shiva", "Ifrit", "Cloud", "Lightning", "Kefka"] },
        { "cost<3", ["Shiva", "Warrior of Light", "Moogle", "Tifa"] },
        { "cost<=2", ["Shiva", "Warrior of Light", "Moogle", "Tifa"] },
        { "cost>5", ["Auron", "Ifrit"] },
        { "cost>=10", ["Ifrit"] },
        { "power:1000", ["Warrior of Light"] },
        { "power:500", ["Moogle"] },
        { "power>=9000", ["Auron", "Kefka"] },
        { "power<1000", ["Moogle"] },
        { "power!=7000", ["Auron", "Cloud", "Warrior of Light", "Kefka", "Moogle", "Tifa"] },
        // Element — a ;-list; Light is not Lightning; = is exactly that element; c:/color: are element.
        { "element:fire", ["Auron", "Ifrit", "Moogle"] },
        { "e:f", ["Auron", "Ifrit", "Moogle"] },
        { "c:fire", ["Auron", "Ifrit", "Moogle"] },
        { "color:f", ["Auron", "Ifrit", "Moogle"] },
        { "element=fire", ["Auron", "Ifrit"] },
        { "element!=fire", ["Shiva", "Cloud", "Lightning", "Warrior of Light", "Kefka", "Moogle", "Tifa"] },
        { "-element:fire", ["Shiva", "Cloud", "Lightning", "Warrior of Light", "Kefka", "Tifa"] },
        { "element:light", ["Warrior of Light"] },
        { "e:li", ["Warrior of Light"] },
        { "element:lightning", ["Lightning"] },
        { "e:l", ["Lightning"] },
        { "element:ligh", ["Lightning", "Warrior of Light"] },
        { "element=\"fire;earth\"", ["Moogle"] },
        { "element=\"earth,fire\"", ["Moogle"] },
        { "e:ea", ["Moogle", "Tifa"] },
        // Category — a ;-list too: VI is not VII/VIII/XVI.
        { "category:vi", ["Shiva", "Kefka"] },
        { "category:vii", ["Cloud", "Tifa"] },
        { "cat:dff", ["Cloud", "Warrior of Light"] },
        { "category=vii", ["Tifa"] },
        // Job — free text.
        { "job:soldier", ["Cloud", "Lightning"] },
        // Core text fields.
        { "type:summon", ["Shiva", "Ifrit"] },
        { "t:forward", ["Auron", "Cloud", "Lightning", "Warrior of Light", "Kefka", "Tifa"] },
        { "-t:forward", ["Shiva", "Ifrit", "Moogle"] },
        { "name:cloud", ["Cloud"] },
        { "!kefka", ["Kefka"] },
        { "cn=1-004L", ["Cloud"] },
        // Combinations.
        { "e:fire r>=rare", ["Auron", "Ifrit"] },
        { "(e:fire or e:ice) r<hero", ["Shiva", "Ifrit"] },
        { "e:ice or r>hero", ["Shiva", "Cloud", "Warrior of Light"] },
        { "-(r>=hero)", ["Shiva", "Ifrit", "Kefka", "Moogle", "Tifa"] },
        { "cost>=5 -e:fire", ["Cloud"] },
        { "r>=hero is:foil", [] }, // nothing owned is foil
    };

    [Theory]
    [MemberData(nameof(Queries))]
    public void CatalogSearch(string query, string[] expected)
    {
        if (query.Contains("is:foil")) expected = ["Auron", "Lightning", "Cloud", "Warrior of Light"]; // no meaning in the catalog
        var names = _service.SearchCards(query, maxResults: 100).Select(m => m.Name);
        Assert.Equal(expected.Order(), names.Order());
    }

    [Theory]
    [MemberData(nameof(Queries))]
    public void CollectionSearch(string query, string[] expected)
    {
        using var ctx = _store.CreateDbContext();
        var names = CollectionQueryBuilder.BuildFilteredQuery(ctx, query, CardGame.FinalFantasy, null, null, Services())
            .Select(c => c.Name).ToList();
        Assert.Equal(expected.Order(), names.Order());
    }

    [Theory]
    [MemberData(nameof(Queries))]
    public void InMemoryMatcher(string query, string[] expected)
    {
        using var ctx = _store.CreateDbContext();
        var all = CollectionQueryBuilder.BuildFilteredQuery(ctx, "", CardGame.FinalFantasy, null, null).ToList();
        var names = CollectionCardMatcher.Filter(all, query, Services(), _service.SearchSchema).Select(c => c.Name);
        Assert.Equal(expected.Order(), names.Order());
    }

    // All Games: each game's copies are ordered by that game's ladder.
    [Theory]
    [InlineData("r<rare", new[] { "Bolt", "Shiva" })]
    [InlineData("r<hero", new[] { "Shiva", "Ifrit", "Kefka" })]
    [InlineData("r>=rare", new[] { "Wrath", "Jace", "Ifrit", "Kefka", "Auron", "Lightning", "Cloud", "Warrior of Light" })]
    [InlineData("r:m", new[] { "Jace" })]
    [InlineData("r=common", new[] { "Bolt", "Shiva" })]
    public void AllGames_RarityUsesEachGamesLadder(string query, string[] expected)
    {
        using (var seed = _store.CreateDbContext())
        {
            AddOwned(seed, CardGame.Mtg, "m1", "Bolt", "common", "Instant", "R", "1");
            AddOwned(seed, CardGame.Mtg, "m2", "Wrath", "rare", "Sorcery", "W", "2");
            AddOwned(seed, CardGame.Mtg, "m3", "Jace", "mythic", "Planeswalker", "U", "3");
            seed.SaveChanges();
        }

        using var ctx = _store.CreateDbContext();
        var sql = CollectionQueryBuilder.BuildFilteredQuery(ctx, query, null, null, null, Services()).Select(c => c.Name).ToList();
        var all = CollectionQueryBuilder.BuildFilteredQuery(ctx, "", null, null, null).ToList();
        var inMemory = CollectionCardMatcher.Filter(all, query, Services()).Select(c => c.Name);

        Assert.Equal(expected.Order(), sql.Order());
        Assert.Equal(expected.Order(), inMemory.Order());
    }

    [Fact]
    public void Schema_ColorIsElement_AndRarityKeepsItsPlace()
    {
        var schema = _service.SearchSchema;
        Assert.Equal("element", schema.ResolveField("c"));
        Assert.Equal("element", schema.ResolveField("color"));
        Assert.DoesNotContain(schema.Fields, f => f.Canonical == "color");
        var rarity = schema.Fields.Single(f => f.Canonical == "rarity");
        Assert.Contains("Hero", rarity.Description);
        Assert.Equal(SearchFieldKind.Core, rarity.Kind);
        Assert.Equal(
            SharedSearchSchema.CoreFields.ToList().FindIndex(f => f.Canonical == "rarity"),
            schema.Fields.ToList().FindIndex(f => f.Canonical == "rarity"));
    }

    private sealed class CatalogFactory(DbContextOptions<FinalFantasyDbContext> options) : IDbContextFactory<FinalFantasyDbContext>
    {
        public FinalFantasyDbContext CreateDbContext() => new(options);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler());
        private sealed class StubHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
                => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }
}
