using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Storage;

/// <summary>
/// A named lane of a multi-lane box or display case (e.g. the 4 rows of a 4-row box). A location has lanes
/// only when it has two or more: a 1-lane location stores no rows and behaves as before (its own
/// <see cref="StorageContainer.Game"/> and <see cref="StorageContainer.DefaultSets"/>). Each lane carries its
/// own game (a hard rule, like a location's) and default sets (a soft search default). A copy's lane is its
/// <see cref="Inventory.InventoryLot.Section"/>, holding the lane's <see cref="Name"/>: renaming a lane
/// rewrites its copies. Every card-in path places copies through <c>LocationLanes</c>, which never leaves a
/// copy of a multi-lane location without a lane.
/// </summary>
public class StorageLane
{
    public int Id { get; set; }
    public int ContainerId { get; set; }

    /// <summary>0-based order of the lane within its location.</summary>
    public int Position { get; set; }

    /// <summary>The lane's name, unique within its location (case-insensitive) — as short as "A" or "1".</summary>
    public string Name { get; set; } = "";

    /// <summary>The game this lane holds, or null for any game. Rejects cards from other games.</summary>
    public CardGame? Game { get; set; }

    /// <summary>Comma-separated default set codes (see <see cref="StorageContainer.DefaultSets"/>); only kept
    /// while <see cref="Game"/> is set.</summary>
    public string? DefaultSets { get; set; }

    /// <summary>Optional search query (tag-rule syntax) that picks this lane automatically for cards it
    /// matches when a card goes into the location without a chosen lane. Only a suggestion at card-in time.</summary>
    public string? RuleQuery { get; set; }

    public const int MaxNameLength = 40;
    public const int MaxLanes = 50;
    public const int MaxRuleQueryLength = 500;

    /// <summary><see cref="DefaultSets"/> as a list (empty when unset).</summary>
    public IReadOnlyList<string> DefaultSetCodes => StorageContainer.ParseSetCodes(DefaultSets);

    /// <summary>Whether a location of <paramref name="type"/> can be split into lanes (boxes and display cases).</summary>
    public static bool Supports(ContainerType type) => type is ContainerType.Box or ContainerType.DisplayCase;

    /// <summary>The comparison key for lane names (trimmed, case-insensitive).</summary>
    public static string NameKey(string? name) => (name ?? "").Trim().ToUpperInvariant();

    /// <summary>Whether this lane accepts cards of <paramref name="game"/>. A product with no game (general
    /// retail: sleeves, board games…) isn't a card of any game, so every lane takes it.</summary>
    public bool Accepts(CardGame? game) => Game is null || game is null || Game == game;
}
