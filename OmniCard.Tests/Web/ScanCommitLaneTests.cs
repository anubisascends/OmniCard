using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Storage;
using OmniCard.Tests.Web.BuyLists;

namespace OmniCard.Tests.Web;

/// <summary>Scan commits into a box split into lanes: the commit's lane, a card's own lane, automatic, and the Buy
/// List's set-aside (where the scan's lane means nothing).</summary>
public sealed class ScanCommitLaneTests : IDisposable
{
    private readonly BuyListFixture _f = new();
    private readonly int _box;

    public ScanCommitLaneTests()
    {
        _box = _f.Box("Long box");
        new StorageLaneService(_f.Factory).SetLanes(_box,
        [
            new LaneSpec(0, "A"),
            new LaneSpec(null, "B"),
            new LaneSpec(null, "C"),
        ]);
    }

    public void Dispose() => _f.Dispose();

    private List<(string Name, int? LocationId, string? Section, int Quantity)> Lots()
    {
        using var ctx = _f.Factory.CreateDbContext();
        return ctx.Lots.AsNoTracking().Include(l => l.Product)
            .OrderBy(l => l.Id)
            .Select(l => new { l.Product.Name, l.LocationId, l.Section, l.Quantity })
            .AsEnumerable()
            .Select(l => (l.Name, l.LocationId, l.Section, l.Quantity))
            .ToList();
    }

    [Fact]
    public void TheCommitsLane_FilesEveryCard_UnlessACardNamesItsOwn()
    {
        _f.Commits.Commit(_box,
        [
            BuyListFixture.Scan("Sol Ring"),
            BuyListFixture.Scan("Mana Crypt", "printing-2") with { Lane = "c" },
        ], lane: "B");

        Assert.Equal([("Sol Ring", _box, "B", 1), ("Mana Crypt", _box, "C", 1)],
            Lots().Select(l => (l.Name, l.LocationId, l.Section, l.Quantity)));
    }

    [Fact]
    public void WithoutALane_CardsGoIntoTheFirstLaneThatTakesThem()
    {
        _f.Commits.Commit(_box, [BuyListFixture.Scan("Sol Ring")]);

        Assert.Equal("A", Assert.Single(Lots()).Section);
    }

    [Fact]
    public void AnUnknownLane_RefusesTheCommit_AndWritesNothing()
    {
        Assert.Throws<LaneNotFoundException>(() =>
            _f.Commits.Commit(_box, [BuyListFixture.Scan("Sol Ring"), BuyListFixture.Scan("Mana Crypt", "printing-2")], lane: "Z"));

        Assert.Empty(Lots());
    }

    [Fact]
    public void WantedCopies_GoToTheSetAsideLocation_WithoutTheScansLane()
    {
        var setAside = _f.Box("For the owner");
        _f.Settings.Value.SetAsideLocationIds[CardGame.Mtg] = setAside;
        _f.Want("Sol Ring", quantity: 1);

        _f.Commits.CommitWithBuyList(_box, [BuyListFixture.Scan("Sol Ring", quantity: 3)], lane: "B");

        var lots = Lots();
        Assert.Contains(("Sol Ring", (int?)_box, "B", 2), lots);
        Assert.Contains(("Sol Ring", (int?)setAside, (string?)null, 1), lots);
    }
}
