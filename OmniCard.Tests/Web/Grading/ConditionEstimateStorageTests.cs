using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Shared.Settings;
using OmniCard.Tests.Fakes;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Grading;

namespace OmniCard.Tests.Web.Grading;

/// <summary>A copy's estimated condition is kept with it from the scan commit on, follows the copies when a
/// stack is split, leaves a merged stack the worst estimate, and goes when the copy does. What the browser
/// sends is checked before it is kept.</summary>
public class ConditionEstimateStorageTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly WebBinderCardService _binderCards;
    private readonly StorageContainerService _containers;
    private readonly ScanCommitService _commits;

    public ConditionEstimateStorageTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        var factory = new MockFactory(_opts);
        _binderCards = new WebBinderCardService(factory, new StubDataPath());
        _containers = new StorageContainerService(factory);
        _commits = new ScanCommitService(new Mock<ICardService>().Object, _binderCards, new Mock<ITagService>().Object,
            BuyListServices.Create(factory), NullLogger<ScanCommitService>.Instance);
    }

    public void Dispose() => _conn.Dispose();

    private static ConditionEstimateDto Estimate(string condition = "LP", double confidence = 0.62) => new()
    {
        Condition = condition,
        Confidence = confidence,
        ConfidenceLevel = "Medium",
        Axes =
        [
            new("Centering", true, 90, null),
            new("Corners", true, 70, condition),
            new("Edges", true, 88, "NM"),
            new("Surface", false, 0, null),
        ],
        FrontCentering = new(55, 48),
        Defects = [new("Corners", "Front", "top-left", 0.6, 10, 12, 20, 20)],
        Limitations = ["NoBack", "NoReference"],
        GraderVersion = 1,
    };

    private static ScanCommitItem Item(ConditionEstimateDto? estimate, string condition = "NM", int quantity = 1) => new()
    {
        Game = "Mtg", GameCardId = "id-1", Name = "Bolt", SetCode = "lea", SetName = "Alpha", CollectorNumber = "161",
        Rarity = "common", Condition = condition, Quantity = quantity, ConditionEstimate = estimate,
    };

    private int Box() => _containers.Create("Box", ContainerType.Box).Id;

    private LotConditionEstimate? Stored(int lotId)
    {
        using var ctx = new OmniCardDbContext(_opts);
        return ctx.ConditionEstimates.AsNoTracking().SingleOrDefault(e => e.LotId == lotId);
    }

    [Fact]
    public void Commit_KeepsTheEstimate_EvenWhenTheReviewerChoseAnotherCondition()
    {
        var lots = _commits.Commit(Box(), [Item(Estimate("LP"), condition: "NM"), Item(null)]);

        var kept = Stored(lots[0]);
        Assert.NotNull(kept);
        Assert.Equal("LP", kept.Condition);
        Assert.Equal(0.62, kept.Confidence);
        var details = ConditionEstimateMapping.FromEntity(kept);
        Assert.Equal(new[] { "NoBack", "NoReference" }, details.Limitations);
        Assert.Equal(55, details.FrontCentering!.LeftRight);
        Assert.Single(details.Defects);
        Assert.Equal("Medium", details.ConfidenceLevel);

        Assert.Null(Stored(lots[1]));
        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal("NM", ctx.Lots.Single(l => l.Id == lots[0]).Condition);
    }

    [Fact]
    public void Commit_AnEstimateWithoutACondition_KeepsNothing()
    {
        var lots = _commits.Commit(Box(), [Item(Estimate() with { Condition = null })]);
        Assert.Null(Stored(lots[0]));
    }

    [Fact]
    public void ToEntity_ChecksWhatTheBrowserSent()
    {
        Assert.Null(ConditionEstimateMapping.ToEntity(Estimate("Mint")));
        Assert.Null(ConditionEstimateMapping.ToEntity(null));

        var dto = Estimate("lp", confidence: 7) with
        {
            Limitations = ["NoBack", "<script>", "NoBack"],
            Axes = [new("Corners", true, 250, "Bogus"), new("Elbows", true, 50, "NM")],
            Defects = Enumerable.Range(0, 500).Select(i => new ConditionDefectDto("Edges", "Back", new string('x', 99), 1, i, 0, 1, 1))
                .Append(new ConditionDefectDto("Nope", "Front", "top", 1, 0, 0, 1, 1)).ToList(),
            FrontCentering = new(double.NaN, 50),
        };
        var entity = ConditionEstimateMapping.ToEntity(dto)!;
        Assert.Equal("LP", entity.Condition);
        Assert.Equal(1, entity.Confidence);

        var back = ConditionEstimateMapping.FromEntity(entity);
        Assert.Equal("High", back.ConfidenceLevel);
        Assert.Equal(new[] { "NoBack" }, back.Limitations);
        var axis = Assert.Single(back.Axes);
        Assert.Equal(100, axis.Score);
        Assert.Null(axis.Condition);
        Assert.Equal(ConditionEstimateMapping.MaxDefects, back.Defects.Count);
        Assert.All(back.Defects, d => Assert.True(d.Where.Length <= 16));
        Assert.Null(back.FrontCentering);
        Assert.True(entity.DetailsJson.Length <= LotConditionEstimate.MaxDetailsLength);
    }

    [Fact]
    public void SplittingAStack_GivesEveryPartTheEstimate()
    {
        var lot = _commits.Commit(Box(), [Item(Estimate("MP"), quantity: 4)])[0];

        var split = _binderCards.SplitStack(lot, 1);
        var singles = _binderCards.SplitStackIntoSingles(lot)!;

        Assert.Equal("MP", Stored(split)?.Condition);
        Assert.Equal(2, singles.Count);
        Assert.All(singles, id => Assert.Equal("MP", Stored(id)?.Condition));
        Assert.Equal("MP", Stored(lot)?.Condition);
    }

    [Fact]
    public void MovingPartOfAStack_TakesTheEstimateAlong()
    {
        var lot = _commits.Commit(Box(), [Item(Estimate("HP"), quantity: 3)])[0];
        var other = _containers.Create("Binder", ContainerType.Binder).Id;

        _binderCards.MoveQuantitiesToContainer([(lot, 1)], other);

        using var ctx = new OmniCardDbContext(_opts);
        var moved = ctx.Lots.Single(l => l.LocationId == other);
        Assert.NotEqual(lot, moved.Id);
        Assert.Equal("HP", Stored(moved.Id)?.Condition);
    }

    [Fact]
    public void Merging_KeepsTheWorseEstimate()
    {
        var box = Box();
        var lots = _commits.Commit(box, [Item(Estimate("LP")), Item(Estimate("HP")), Item(null), Item(Estimate("NM"))]);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            var byId = ctx.Lots.ToDictionary(l => l.Id);
            ConditionEstimates.ForMerge(ctx, byId[lots[1]], byId[lots[0]]);  // HP joins LP → HP
            ConditionEstimates.ForMerge(ctx, byId[lots[3]], byId[lots[2]]);  // NM joins an ungraded stack → NM
            ctx.SaveChanges();
        }
        Assert.Equal("HP", Stored(lots[0])?.Condition);
        Assert.Equal("NM", Stored(lots[2])?.Condition);

        using (var ctx = new OmniCardDbContext(_opts))
        {
            var byId = ctx.Lots.ToDictionary(l => l.Id);
            ConditionEstimates.ForMerge(ctx, byId[lots[3]], byId[lots[0]]);  // NM joins HP → stays HP
            ctx.SaveChanges();
        }
        Assert.Equal("HP", Stored(lots[0])?.Condition);
    }

    [Fact]
    public void DeletingTheCopy_DeletesItsEstimate()
    {
        var lot = _commits.Commit(Box(), [Item(Estimate())])[0];
        using (var ctx = new OmniCardDbContext(_opts))
        {
            ctx.Lots.Remove(ctx.Lots.Single(l => l.Id == lot));
            ctx.SaveChanges();
        }
        using var check = new OmniCardDbContext(_opts);
        Assert.Empty(check.ConditionEstimates);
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
