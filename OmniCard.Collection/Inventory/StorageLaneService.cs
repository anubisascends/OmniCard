using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Storage;

namespace OmniCard.Collection.Inventory;

/// <summary>One lane as the editor sends it. <see cref="Id"/> is an existing lane's id, 0 for the single
/// virtual lane of a location without lanes, or null for a new lane.</summary>
public sealed record LaneSpec(int? Id, string Name, CardGame? Game = null,
    IReadOnlyList<string>? DefaultSets = null, string? RuleQuery = null);

/// <summary>
/// Reads and edits a box's / display case's lanes (see <see cref="StorageLane"/>). A location without lane
/// rows has one <b>virtual</b> lane (id 0, named "1") standing for the location itself: its game and default
/// sets are the location's. Every edit is one transaction that also re-files the location's copies:
/// renamed lanes take their copies along, a removed lane's copies go to the lane the caller names, and going
/// back to one lane drops the rows and clears the copies' sections.
/// </summary>
public sealed class StorageLaneService(IDbContextFactory<OmniCardDbContext> dbContextFactory)
{
    /// <summary>Name of the virtual lane of a location without lanes.</summary>
    public const string SingleLaneName = "1";

    /// <summary>The location's lanes in order; a location without lanes gets its one virtual lane (id 0).</summary>
    public IReadOnlyList<StorageLane> GetLanes(int containerId)
    {
        using var context = dbContextFactory.CreateDbContext();
        var container = context.StorageContainers.AsNoTracking().FirstOrDefault(c => c.Id == containerId)
            ?? throw new InvalidOperationException($"Container {containerId} not found");
        return LanesOf(context, container);
    }

    /// <summary>Lanes of a loaded location (the virtual lane when it has none). Shared with readers that already
    /// hold a context.</summary>
    public static IReadOnlyList<StorageLane> LanesOf(OmniCardDbContext context, StorageContainer container)
    {
        var rows = context.StorageLanes.AsNoTracking()
            .Where(l => l.ContainerId == container.Id)
            .OrderBy(l => l.Position).ThenBy(l => l.Id)
            .ToList();
        return rows.Count >= 2 ? rows : [VirtualLane(container)];
    }

    private static StorageLane VirtualLane(StorageContainer container) => new()
    {
        Id = 0,
        ContainerId = container.Id,
        Position = 0,
        Name = SingleLaneName,
        Game = container.Game,
        DefaultSets = container.DefaultSets,
    };

    /// <summary>Card rows (lots) per section text of the location's singles — per lane name key for a location
    /// with lanes, per free-text section otherwise (null/blank = "").</summary>
    public IReadOnlyList<(string Section, int Count)> CountBySection(int containerId)
    {
        using var context = dbContextFactory.CreateDbContext();
        return context.Lots.AsNoTracking()
            .Where(l => l.LocationId == containerId && l.Product.Category == ProductCategory.Single)
            .GroupBy(l => l.Section)
            .Select(g => new { g.Key, Count = g.Count() })
            .AsEnumerable()
            .GroupBy(x => StorageLane.NameKey(x.Key))
            .Select(g => (Section: g.Select(x => (x.Key ?? "").Trim()).First(), Count: g.Sum(x => x.Count)))
            .ToList();
    }

    /// <summary>
    /// Replaces the location's lanes with <paramref name="lanes"/> (in order). Existing lanes are matched by id
    /// (0 = the virtual lane); lanes left out are removed, and their copies go to the lane at the index
    /// <paramref name="removedLaneTargets"/> gives for the removed lane's id (required only when it holds
    /// copies). When a location first gets lanes, a copy whose old section text names a new lane goes there;
    /// the rest go where the virtual lane went. Throws <see cref="InvalidOperationException"/> for a bad edit,
    /// <see cref="LocationGameMismatchException"/> when a copy would land in a lane of another game, and
    /// <see cref="LocationNameTakenException"/> when the location's resulting game clashes with another
    /// location's name.
    /// </summary>
    public IReadOnlyList<StorageLane> SetLanes(int containerId, IReadOnlyList<LaneSpec> lanes,
        IReadOnlyDictionary<int, int>? removedLaneTargets = null)
    {
        using var context = dbContextFactory.CreateDbContext();
        var container = context.StorageContainers.FirstOrDefault(c => c.Id == containerId)
            ?? throw new InvalidOperationException($"Container {containerId} not found");
        Apply(context, container, lanes, removedLaneTargets);
        context.SaveChanges();
        return LanesOf(context, container);
    }

    /// <summary>
    /// Moves one lane out to a location of its own (the way back from a merge): a new location of the same type in
    /// the same site, named <paramref name="name"/> (default "Box Lane"), with the lane's game and default sets. The
    /// lane's cards move there, deck copies that came from the lane will go back there, and the lane is removed — a
    /// box left with one lane goes back to having none. Returns the new location. Throws
    /// <see cref="InvalidOperationException"/> for a bad request and <see cref="LocationNameTakenException"/> when
    /// the name is taken for that game in the site.
    /// </summary>
    public StorageContainer SplitOut(int containerId, int laneId, string? name)
    {
        using var context = dbContextFactory.CreateDbContext();
        using var tx = context.Database.BeginTransaction();
        var container = context.StorageContainers.FirstOrDefault(c => c.Id == containerId)
            ?? throw new InvalidOperationException($"Container {containerId} not found");
        var lanes = LanesOf(context, container);
        if (lanes.Count < 2)
            throw new InvalidOperationException("This location has no lanes to move out.");
        var lane = lanes.FirstOrDefault(l => l.Id == laneId)
            ?? throw new InvalidOperationException("That lane no longer exists. Reload and try again.");

        var newName = string.IsNullOrWhiteSpace(name) ? $"{container.Name} {lane.Name}" : name.Trim();
        var created = new StorageContainer
        {
            Name = newName,
            ContainerType = container.ContainerType,
            LocationTypeId = container.LocationTypeId,
            SiteId = container.SiteId,
            Game = lane.Game,
            DefaultSets = lane.Game is null ? null : lane.DefaultSets,
            SlotsPerPage = container.SlotsPerPage,
        };
        context.StorageContainers.Add(created);
        if (StorageContainerService.FindNameClashes(context, [created]) is [var clash, ..])
            throw new LocationNameTakenException(clash.Error);
        context.SaveChanges();

        var key = StorageLane.NameKey(lane.Name);
        // A copy with no valid lane counts as the first lane's (as everywhere else).
        bool InLane(string? section) =>
            lanes.FirstOrDefault(l => StorageLane.NameKey(l.Name) == StorageLane.NameKey(section)) is { } own
                ? own.Id == lane.Id
                : lanes[0].Id == lane.Id;
        foreach (var lot in context.Lots.Include(l => l.Product)
                     .Where(l => l.LocationId == container.Id && l.Product.Category == ProductCategory.Single)
                     .AsEnumerable()
                     .Where(l => InLane(l.Section)))
        {
            DeckOrigin.BeforeMove(context, lot, created.Id);
            lot.LocationId = created.Id;
            lot.Page = null;
            lot.Slot = null;
            lot.Section = null;
        }
        foreach (var lot in context.Lots.Where(l => l.OriginLocationId == container.Id).AsEnumerable()
                     .Where(l => StorageLane.NameKey(l.OriginSection) == key))
        {
            lot.OriginLocationId = created.Id;
            lot.OriginSection = null;
        }
        context.SaveChanges();

        // The box without the lane (its cards are gone, so nothing needs re-filing).
        var rest = lanes.Where(l => l.Id != lane.Id)
            .Select(l => new LaneSpec(l.Id, l.Name, l.Game, l.DefaultSetCodes, l.RuleQuery))
            .ToList();
        Apply(context, container, rest, null);
        context.SaveChanges();
        tx.Commit();
        return created;
    }

    /// <summary>The edit behind <see cref="SetLanes"/> on a tracked <paramref name="container"/>; the caller
    /// saves. Shared with the location merge.</summary>
    public static void Apply(OmniCardDbContext context, StorageContainer container, IReadOnlyList<LaneSpec> lanes,
        IReadOnlyDictionary<int, int>? removedLaneTargets)
    {
        if (!StorageLane.Supports(container.ContainerType) || container.IsSystem)
            throw new InvalidOperationException("Only boxes and display cases can have lanes.");

        var specs = Normalize(lanes);
        var oldRows = context.StorageLanes.Where(l => l.ContainerId == container.Id)
            .OrderBy(l => l.Position).ThenBy(l => l.Id).ToList();
        var hadLanes = oldRows.Count >= 2;
        var oldLanes = hadLanes ? oldRows : [VirtualLane(container)];

        // Which new lane (index) each old lane becomes, by id.
        var oldIds = oldLanes.Select(l => l.Id).ToHashSet();
        foreach (var spec in specs)
        {
            if (spec.Id is int sid && !oldIds.Contains(sid))
                throw new InvalidOperationException($"Lane \"{spec.Name}\" is not one of this location's lanes.");
        }
        var keptAt = specs.Select((s, i) => (s.Id, i)).Where(x => x.Id is not null).ToDictionary(x => x.Id!.Value, x => x.i);
        var newIndexOfOld = new Dictionary<int, int>();
        foreach (var old in oldLanes)
        {
            if (keptAt.TryGetValue(old.Id, out var kept))
                newIndexOfOld[old.Id] = kept;
            else if (removedLaneTargets?.TryGetValue(old.Id, out var target) == true)
            {
                if (target < 0 || target >= specs.Count)
                    throw new InvalidOperationException($"Lane \"{old.Name}\" is moved to a lane that doesn't exist.");
                newIndexOfOld[old.Id] = target;
            }
        }

        var multi = specs.Count >= 2;
        var oldByKey = oldLanes.ToDictionary(l => StorageLane.NameKey(l.Name));
        var newByKey = specs.Select((s, i) => (Key: StorageLane.NameKey(s.Name), i)).ToDictionary(x => x.Key, x => x.i);
        var newLanes = specs.Select(s => new StorageLane { Name = s.Name, Game = s.Game }).ToList();

        // The new lane index a copy (of game, when known) filed under oldSection goes to; null when its old lane
        // was removed without a target.
        int? NewIndexFor(string? oldSection, CardGame? game, out StorageLane oldLane)
        {
            if (!hadLanes)
            {
                oldLane = oldLanes[0];
                // First split into lanes: old free-text sections that name a new lane go there.
                if (multi && newByKey.TryGetValue(StorageLane.NameKey(oldSection), out var named)
                    && (game is not CardGame g || newLanes[named].Accepts(g)))
                    return named;
            }
            else
            {
                // A copy that somehow has no valid lane counts as the first lane's.
                oldLane = oldByKey.GetValueOrDefault(StorageLane.NameKey(oldSection)) ?? oldLanes[0];
            }
            return newIndexOfOld.TryGetValue(oldLane.Id, out var idx) ? idx : null;
        }

        // Re-file the copies.
        var lots = context.Lots.Include(l => l.Product)
            .Where(l => l.LocationId == container.Id && l.Product.Category == ProductCategory.Single)
            .ToList();
        foreach (var lot in lots)
        {
            if (NewIndexFor(lot.Section, lot.Product.Game, out var oldLane) is not int idx)
                throw new InvalidOperationException(
                    $"Lane \"{oldLane.Name}\" still holds cards — choose the lane they move to.");
            if (!newLanes[idx].Accepts(lot.Product.Game))
                throw new LocationGameMismatchException($"{container.Name} ▸ {specs[idx].Name}",
                    specs[idx].Game!.Value, lot.Product.Game!.Value);
            if (multi)
                lot.Section = specs[idx].Name;
            else if (hadLanes)
                lot.Section = null;
            // 1 → 1: a location without lanes keeps whatever section text its copies had.
        }

        // Deck copies that remember a lane of this location as their origin follow their lane.
        var originLots = context.Lots.Where(l => l.OriginLocationId == container.Id).ToList();
        foreach (var lot in originLots)
        {
            if (!hadLanes && !multi)
                continue;
            var idx = NewIndexFor(lot.OriginSection, null, out _);
            lot.OriginSection = !multi ? null : idx is int i ? specs[i].Name : null;
        }

        // Rows.
        if (!multi)
        {
            context.StorageLanes.RemoveRange(oldRows);
            var only = specs[0];
            container.Game = only.Game;
            container.DefaultSets = only.Game is null ? null : StorageContainer.JoinSetCodes(only.DefaultSets);
            container.DeckTypeId = null;
        }
        else
        {
            var rowsById = oldRows.ToDictionary(r => r.Id);
            var keepIds = specs.Where(s => s.Id is int id && id != 0).Select(s => s.Id!.Value).ToHashSet();
            context.StorageLanes.RemoveRange(oldRows.Where(r => !keepIds.Contains(r.Id)));
            for (var i = 0; i < specs.Count; i++)
            {
                var spec = specs[i];
                var row = spec.Id is int id && rowsById.TryGetValue(id, out var existing) ? existing : null;
                if (row is null)
                {
                    row = new StorageLane { ContainerId = container.Id };
                    context.StorageLanes.Add(row);
                }
                row.Position = i;
                row.Name = spec.Name;
                row.Game = spec.Game;
                row.DefaultSets = spec.Game is null ? null : StorageContainer.JoinSetCodes(spec.DefaultSets);
                row.RuleQuery = string.IsNullOrWhiteSpace(spec.RuleQuery) ? null : spec.RuleQuery.Trim();
            }

            // The location's own game is the lanes' common game (null when they differ), so the name rule,
            // the game filter and the location-level guard keep working; its sets live on the lanes.
            var games = specs.Select(s => s.Game).Distinct().ToList();
            container.Game = games is [CardGame common] ? common : null;
            container.DefaultSets = null;
        }

        if (StorageContainerService.FindNameClashes(context, [container]) is [var clash, ..])
            throw new LocationNameTakenException(clash.Error);
    }

    /// <summary>Trims and checks the requested lanes: 1–<see cref="StorageLane.MaxLanes"/> lanes, each named
    /// (unique, case-insensitive, ≤ <see cref="StorageLane.MaxNameLength"/>), with a bounded set list and rule.</summary>
    private static List<LaneSpec> Normalize(IReadOnlyList<LaneSpec> lanes)
    {
        if (lanes.Count == 0)
            throw new InvalidOperationException("A location needs at least one lane.");
        if (lanes.Count > StorageLane.MaxLanes)
            throw new InvalidOperationException($"A location can have at most {StorageLane.MaxLanes} lanes.");

        var seen = new HashSet<string>();
        var result = new List<LaneSpec>(lanes.Count);
        foreach (var lane in lanes)
        {
            var name = (lane.Name ?? "").Trim();
            if (name.Length == 0)
                throw new InvalidOperationException("Every lane needs a name.");
            if (name.Contains('"'))
                throw new InvalidOperationException("Lane names can't contain quotation marks.");
            if (name.Length > StorageLane.MaxNameLength)
                throw new InvalidOperationException($"Lane names can be at most {StorageLane.MaxNameLength} characters.");
            if (!seen.Add(StorageLane.NameKey(name)))
                throw new InvalidOperationException($"Two lanes are named \"{name}\".");
            if (lane.Game is not null && StorageContainer.JoinSetCodes(lane.DefaultSets) is { Length: > StorageContainer.MaxDefaultSetsLength })
                throw new InvalidOperationException($"Lane \"{name}\" has too many default sets.");
            if (lane.RuleQuery is { Length: > StorageLane.MaxRuleQueryLength })
                throw new InvalidOperationException($"Lane \"{name}\"'s rule is too long.");
            if (lane.Id is int id && result.Any(r => r.Id == id))
                throw new InvalidOperationException("A lane is listed twice.");
            result.Add(lane with { Name = name });
        }
        return result;
    }
}
