using OmniCard.Shared.Storage;
namespace OmniCard.Shared.Collection;

public class LocationTileSummary
{
    public required StorageContainer Container { get; init; }

    /// <summary>Total physical cards in the location (including duplicates).</summary>
    public int CardCount { get; init; }

    /// <summary>Distinct card printings in the location (distinct GameCardId).</summary>
    public int UniquePrintCount { get; init; }

    /// <summary>Units of store products (sealed and general retail) in the location, by department: everything
    /// <see cref="CardCount"/> and the values below, which are about singles, leave out. Departments with none are absent.</summary>
    public IReadOnlyDictionary<Inventory.LocationDepartment, int> ProductCounts { get; init; } = new Dictionary<Inventory.LocationDepartment, int>();

    /// <summary>Market value, bulk cards counted at the bulk rate (<see cref="Pricing.BulkRules"/>).</summary>
    public decimal TotalMarketValue { get; init; }
    /// <summary>Cards counted as bulk, and what they are worth together (part of <see cref="TotalMarketValue"/>).</summary>
    public int BulkCards { get; init; }
    public decimal BulkValue { get; init; }
    public decimal TotalPurchaseCost { get; init; }
    public decimal PriceDelta { get; init; }
    public double PriceDeltaPercent { get; init; }
    public string? CoverImageUri { get; init; }

    /// <summary>Display name of the deck box's assigned deck type, resolved from
    /// <see cref="StorageContainer.DeckTypeId"/>; null when unset or not a deck box.</summary>
    public string? DeckTypeName { get; init; }

    /// <summary>What the user calls the location's type, and the departments it doesn't take.</summary>
    public string? LocationTypeName { get; init; }
    public IReadOnlyList<Inventory.LocationDepartment> RefusedDepartments { get; init; } = [];

    /// <summary>The location's lanes in order when it has 2+ (empty otherwise).</summary>
    public IReadOnlyList<StorageLane> Lanes { get; init; } = [];

    /// <summary>Copies per lane (like <see cref="CardCount"/>), keyed by <see cref="StorageLane.NameKey"/> (only for locations with lanes).</summary>
    public IReadOnlyDictionary<string, int> LaneCardCounts { get; init; } = new Dictionary<string, int>();
}
