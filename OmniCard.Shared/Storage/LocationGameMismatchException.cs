using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Storage;

/// <summary>Base for the card-in rules of a location (its game, its lanes): a path that puts cards into a
/// location throws one of these before changing anything. Controllers map it to HTTP 409.</summary>
public abstract class LocationRuleException(string message) : InvalidOperationException(message);

/// <summary>Thrown when cards would be added to or moved into a location whose assigned game
/// (<see cref="StorageContainer.Game"/>) — or the chosen lane's (<see cref="StorageLane.Game"/>) — differs
/// from the cards' game: a deck box, or any binder/box/lane fixed to one game. Controllers map this to HTTP 409.</summary>
public sealed class LocationGameMismatchException(string locationName, CardGame locationGame, CardGame offendingGame)
    : LocationRuleException(
        $"\"{locationName}\" holds only {locationGame.DisplayName()} cards and can't take {offendingGame.DisplayName()} cards.")
{
    public string LocationName { get; } = locationName;
    public CardGame LocationGame { get; } = locationGame;
    public CardGame OffendingGame { get; } = offendingGame;
}

/// <summary>Thrown when cards are sent to a lane the location doesn't have, or when no lane of a multi-lane
/// location accepts the cards' game. Controllers map this to HTTP 409.</summary>
public sealed class LaneNotFoundException(string message) : LocationRuleException(message);

/// <summary>Thrown when something is put into a location whose type (<see cref="LocationTypeDefinition"/>) doesn't take
/// its department. Controllers map this to HTTP 409.</summary>
public sealed class LocationDepartmentException(string locationName, string typeName, IEnumerable<Inventory.LocationDepartment> departments)
    : LocationRuleException(
        $"\"{locationName}\" can't take {Inventory.LocationDepartments.List(departments)}: they're not allowed in {typeName} locations.");
