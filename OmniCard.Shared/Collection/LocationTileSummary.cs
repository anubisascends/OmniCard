using OmniCard.Shared.Storage;
namespace OmniCard.Shared.Collection;

public class LocationTileSummary
{
    public required StorageContainer Container { get; init; }

    /// <summary>Total physical cards in the location (including duplicates).</summary>
    public int CardCount { get; init; }

    /// <summary>Distinct card printings in the location (distinct GameCardId).</summary>
    public int UniquePrintCount { get; init; }

    public decimal TotalMarketValue { get; init; }
    public decimal TotalPurchaseCost { get; init; }
    public decimal PriceDelta { get; init; }
    public double PriceDeltaPercent { get; init; }
    public string? CoverImageUri { get; init; }

    /// <summary>Display name of the deck box's assigned deck type, resolved from
    /// <see cref="StorageContainer.DeckTypeId"/>; null when unset or not a deck box.</summary>
    public string? DeckTypeName { get; init; }

    /// <summary>The location's lanes in order when it has 2+ (empty otherwise).</summary>
    public IReadOnlyList<StorageLane> Lanes { get; init; } = [];

    /// <summary>Card rows per lane, keyed by <see cref="StorageLane.NameKey"/> (only for locations with lanes).</summary>
    public IReadOnlyDictionary<string, int> LaneCardCounts { get; init; } = new Dictionary<string, int>();
}
