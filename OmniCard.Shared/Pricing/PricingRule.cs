using System.Text.Json;
using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Pricing;

/// <summary>What a pricing rule prices.</summary>
public enum PricingTarget { Singles, Sealed }

/// <summary>The price a rule starts from.</summary>
public enum PriceBase { Market, Low, HigherOfMarketAndLow, LowerOfMarketAndLow }

/// <summary>How a rule's price is rounded: <see cref="None"/> to the cent, the others UP to the next price
/// ending as named (4.12 → 4.99 with <see cref="Cents99"/>), so a rule never undercuts its own maths.</summary>
public enum PriceRounding { None, Cents99, Cents49And99, Quarter, WholeDollar }

/// <summary>
/// A store pricing rule (Settings ▸ Pricing rules): copies of <see cref="Game"/> matching <see cref="Query"/> (the
/// search language, checked by the pricing-rule validator) are priced at <see cref="Base"/> × <see cref="Percent"/>
/// × the condition percentage (singles) × <see cref="FoilPercent"/> (foil singles), held between
/// <see cref="Floor"/> and <see cref="Ceiling"/>, then rounded. The first matching enabled rule wins: rules of the
/// copy's site (<see cref="SiteId"/>) before rules for every site, each by <see cref="Position"/>. Rules write
/// listing prices and sealed shelf prices (<c>Product.SellPrice</c>) when a reprice is applied, and price unlisted
/// singles at the counter; they never change catalog prices.
/// </summary>
public class PricingRule
{
    public const int MaxNameLength = 100;
    public const int MaxQueryLength = 1000;
    public const decimal MaxPercent = 1000m;

    public int Id { get; set; }
    public CardGame Game { get; set; }
    /// <summary>Only copies in this site; null = every site. A sealed product's shelf price uses every-site rules
    /// only (a product is not in one site).</summary>
    public int? SiteId { get; set; }
    public int Position { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The search a copy must match; empty = every copy of the game (a catch-all rule).</summary>
    public string Query { get; set; } = "";
    public PricingTarget Applies { get; set; }
    public PriceBase Base { get; set; }
    /// <summary>Percentage of the base price (100 = the base price itself).</summary>
    public decimal Percent { get; set; } = 100m;
    public decimal? Floor { get; set; }
    public decimal? Ceiling { get; set; }
    public PriceRounding Rounding { get; set; }
    /// <summary>JSON object of condition → percentage (NM, LP, MP, HP, DMG); null = the counter's table.
    /// Singles only. Read it through <see cref="ConditionTable"/>.</summary>
    public string? ConditionPercents { get; set; }
    /// <summary>Extra percentage for foil singles (null = 100).</summary>
    public decimal? FoilPercent { get; set; }
    public bool Enabled { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>The rule's own condition table, or null when it uses the counter's.</summary>
    public IReadOnlyDictionary<string, decimal>? ConditionTable()
    {
        if (string.IsNullOrWhiteSpace(ConditionPercents)) return null;
        try
        {
            var table = JsonSerializer.Deserialize<Dictionary<string, decimal>>(ConditionPercents);
            return table is null ? null : new Dictionary<string, decimal>(table, StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
