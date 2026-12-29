using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

/// <summary>The single enforcement point for the one-game location rule. Every card-in path (web
/// move, scan commit, imports, desktop moves/adds, deck-box sync) funnels through here so the hard block
/// can't drift between the card services. A location with an assigned
/// <see cref="Shared.Storage.StorageContainer.Game"/> — a deck box, or any binder/box fixed to a game —
/// rejects cards from another game; a location without a game allows anything, except that a multi-lane
/// location needs a lane that takes the game (see <see cref="LanePlacer"/>, which also picks the lane). A
/// location's default sets are only a search default and are never enforced here.</summary>
public static class LocationGameGuard
{
    /// <summary>Validates that every game in <paramref name="incomingGames"/> is allowed into the
    /// target location. Throws <see cref="Shared.Storage.LocationGameMismatchException"/> (or, for a
    /// multi-lane location no lane of which takes the game, <see cref="Shared.Storage.LaneNotFoundException"/>)
    /// on the first mismatch. A null <paramref name="targetContainerId"/> (unplaced) is always allowed, and so is a
    /// null game (a general retail product, which belongs to no game). The location's type must take
    /// <paramref name="department"/> too (<see cref="Shared.Storage.LocationDepartmentException"/>).</summary>
    public static void ValidateIncoming(OmniCardDbContext context, int? targetContainerId,
        IEnumerable<CardGame?> incomingGames, LocationDepartment department = LocationDepartment.Singles) =>
        new LanePlacer(context).ValidateGames(targetContainerId, incomingGames, department);

    /// <inheritdoc cref="ValidateIncoming(OmniCardDbContext, int?, IEnumerable{CardGame?}, LocationDepartment)"/>
    public static void ValidateIncoming(OmniCardDbContext context, int? targetContainerId,
        IEnumerable<CardGame> incomingGames, LocationDepartment department = LocationDepartment.Singles) =>
        new LanePlacer(context).ValidateGames(targetContainerId, incomingGames, department);
}
