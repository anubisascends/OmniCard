using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Data.Locations;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Storage;

namespace OmniCard.Collection.Inventory;

/// <summary>How a requested lane is treated by <see cref="LanePlacer.SectionFor"/>.</summary>
public enum LaneChoice
{
    /// <summary>The user chose the lane: an unknown lane, or one whose game doesn't take the card, is an
    /// error (<see cref="LaneNotFoundException"/> / <see cref="LocationGameMismatchException"/>).</summary>
    Strict,

    /// <summary>The lane is carried over (a copy's old section, a deck origin): used when the location has it
    /// and it takes the card, otherwise the lane is picked automatically.</summary>
    Lenient,
}

/// <summary>
/// The one rule for where a copy goes inside a location — every card-in path asks it for the copy's
/// <see cref="Shared.Inventory.InventoryLot.Section"/> after choosing the location. It also enforces the game:
/// the location's (like <see cref="LocationGameGuard"/>) and, in a multi-lane location, the lane's; and the
/// departments the location's type takes. <b>Pass <c>department</c> for anything that isn't a single.</b>
/// <list type="bullet">
/// <item>No location, or a location without lanes: the requested section passes through unchanged (deck
/// boxes keep their own sections).</item>
/// <item>A multi-lane location never leaves a copy without a lane. A requested lane is used per
/// <see cref="LaneChoice"/>; none (or a lenient miss) picks <b>Auto</b>: the first lane, in order, whose rule
/// matches the card and whose game takes it; else the first rule-less lane that takes it; else the first lane
/// that takes it; else <see cref="LaneNotFoundException"/>.</item>
/// </list>
/// One placer per operation (it caches each location's lanes); the caller saves.
/// </summary>
public sealed class LanePlacer(OmniCardDbContext context)
{
    private readonly Dictionary<int, Target?> _targets = [];
    private LocationTypeRules? _rules;

    /// <summary>Throws <see cref="LocationDepartmentException"/> when the location's type doesn't take
    /// <paramref name="department"/>. No location takes anything.</summary>
    public void ValidateDepartment(int? containerId, LocationDepartment department)
    {
        if (containerId is int id && (_rules ??= LocationTypeRules.Load(context)).Refused(context, id, [department]) is { } refused)
            throw refused;
    }

    /// <summary>A location as the placer sees it: its game and its lanes in order (empty = no lanes).</summary>
    public sealed record Target(int Id, string Name, CardGame? Game, IReadOnlyList<StorageLane> Lanes)
    {
        public bool HasLanes => Lanes.Count >= 2;

        public StorageLane? FindLane(string? name)
        {
            var key = StorageLane.NameKey(name);
            return key.Length == 0 ? null : Lanes.FirstOrDefault(l => StorageLane.NameKey(l.Name) == key);
        }
    }

    /// <summary>The location and its lanes, or null when it doesn't exist (cached per placer).</summary>
    public Target? Load(int containerId)
    {
        if (_targets.TryGetValue(containerId, out var cached))
            return cached;

        var container = context.StorageContainers.AsNoTracking()
            .Where(c => c.Id == containerId)
            .Select(c => new { c.Id, c.Name, c.Game })
            .FirstOrDefault();
        Target? target = null;
        if (container is not null)
        {
            var lanes = context.StorageLanes.AsNoTracking()
                .Where(l => l.ContainerId == containerId)
                .OrderBy(l => l.Position).ThenBy(l => l.Id)
                .ToList();
            target = new Target(container.Id, container.Name, container.Game, lanes.Count >= 2 ? lanes : []);
        }
        _targets[containerId] = target;
        return target;
    }

    /// <summary>The section a copy of <paramref name="game"/> gets in <paramref name="containerId"/>, given the
    /// <paramref name="requested"/> lane (null/blank = Auto). Throws a <see cref="LocationRuleException"/> when
    /// the location or the lane can't take the card. <paramref name="ruleMatches"/> says whether a lane's
    /// <see cref="StorageLane.RuleQuery"/> matches this card (null = rules aren't evaluated). A product with no
    /// game (general retail) breaks no game rule: it goes wherever it's put, in an Auto lane by the lane rules.</summary>
    public string? SectionFor(int? containerId, CardGame? game, string? requested,
        LaneChoice choice = LaneChoice.Strict, Func<StorageLane, bool>? ruleMatches = null,
        LocationDepartment department = LocationDepartment.Singles)
    {
        var trimmed = string.IsNullOrWhiteSpace(requested) ? null : requested.Trim();
        if (containerId is not int id || Load(id) is not { } target)
            return trimmed;
        ValidateDepartment(id, department);

        if (game is CardGame cardGame && target.Game is CardGame locationGame && locationGame != cardGame)
            throw new LocationGameMismatchException(target.Name, locationGame, cardGame);
        if (!target.HasLanes)
            return trimmed;

        if (target.FindLane(trimmed) is { } lane)
        {
            if (lane.Accepts(game))
                return lane.Name;
            if (choice == LaneChoice.Strict)
                throw new LocationGameMismatchException(LaneLabel(target, lane), lane.Game!.Value, game!.Value);
        }
        else if (trimmed is not null && choice == LaneChoice.Strict)
        {
            throw new LaneNotFoundException($"\"{target.Name}\" has no lane named \"{trimmed}\".");
        }

        return AutoLane(target, game, ruleMatches).Name;
    }

    /// <summary>Throws when some game in <paramref name="games"/> can't go into <paramref name="containerId"/> at
    /// all — lets a multi-step write check a target before it changes anything.</summary>
    public void ValidateGames(int? containerId, IEnumerable<CardGame> games, LocationDepartment department = LocationDepartment.Singles) =>
        ValidateGames(containerId, games.Select(g => (CardGame?)g), department);

    /// <inheritdoc cref="ValidateGames(int?, IEnumerable{CardGame}, LocationDepartment)"/>
    public void ValidateGames(int? containerId, IEnumerable<CardGame?> games, LocationDepartment department = LocationDepartment.Singles)
    {
        if (containerId is not int id || Load(id) is not { } target)
            return;
        var incoming = games.ToList();
        if (incoming.Count > 0) ValidateDepartment(id, department);
        // A product with no game (general retail) breaks no game rule.
        foreach (var game in incoming.OfType<CardGame>().Distinct())
        {
            if (target.Game is CardGame locationGame && locationGame != game)
                throw new LocationGameMismatchException(target.Name, locationGame, game);
            if (target.HasLanes && !target.Lanes.Any(l => l.Accepts(game)))
                throw NoLaneFor(target, game);
        }
    }

    private static StorageLane AutoLane(Target target, CardGame? game, Func<StorageLane, bool>? ruleMatches)
    {
        var open = target.Lanes.Where(l => l.Accepts(game)).ToList();
        if (open.Count == 0)
            throw NoLaneFor(target, game);
        if (ruleMatches is not null
            && open.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.RuleQuery) && ruleMatches(l)) is { } byRule)
            return byRule;
        return open.FirstOrDefault(l => string.IsNullOrWhiteSpace(l.RuleQuery)) ?? open[0];
    }

    private static LaneNotFoundException NoLaneFor(Target target, CardGame? game) =>
        new($"No lane of \"{target.Name}\" takes {game?.DisplayName() ?? "these"} cards.");

    /// <summary>How a lane is named in messages: <c>Red Box ▸ 2</c>.</summary>
    public static string LaneLabel(Target target, StorageLane lane) => $"{target.Name} ▸ {lane.Name}";
}
