using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Pricing;

/// <summary>Which copies a <see cref="BulkPricingRule"/> is for.</summary>
public enum BulkFinish
{
    /// <summary>Non-foil copies.</summary>
    NonFoil,
    /// <summary>Foil copies of any finish (a rule for the copy's own foil type wins).</summary>
    Foil,
    /// <summary>Foil copies of one named finish (<see cref="BulkPricingRule.FoilType"/>, e.g. "Etched").</summary>
    FoilType,
}

/// <summary>
/// Cards of a game + finish whose market price is under <see cref="Threshold"/> are bulk and are worth
/// <see cref="Price"/> per <see cref="PerCards"/> cards (pro-rated, so each is worth <c>Price / PerCards</c>).
/// A card with no market price is bulk too. <see cref="Game"/> null = every game without a rule of its own.
/// </summary>
public sealed class BulkPricingRule
{
    public const int DefaultPerCards = 1000;

    public CardGame? Game { get; set; }
    public BulkFinish Finish { get; set; }
    /// <summary>The finish of a <see cref="BulkFinish.FoilType"/> rule; null otherwise.</summary>
    public string? FoilType { get; set; }
    /// <summary>Cards priced strictly below this are bulk.</summary>
    public decimal Threshold { get; set; }
    /// <summary>What <see cref="PerCards"/> bulk cards are worth.</summary>
    public decimal Price { get; set; }
    public int PerCards { get; set; } = DefaultPerCards;

    /// <summary>What one bulk card is worth.</summary>
    public decimal UnitValue => PerCards > 0 ? Price / PerCards : 0m;
}

/// <summary>Bulk pricing (<c>bulk-pricing.json</c> in the data directory, Settings ▸ Pricing ▸ Bulk pricing).
/// No rules = nothing is bulk.</summary>
public sealed class BulkPricingSettings
{
    public List<BulkPricingRule> Rules { get; set; } = [];
}

/// <summary>Reads and saves <see cref="BulkPricingSettings"/>; <see cref="Rules"/> is the current rule set.</summary>
public interface IBulkPricingSettingsService
{
    BulkPricingSettings Get();
    void Save(BulkPricingSettings settings);
    BulkRules Rules { get; }
}
