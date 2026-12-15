using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Pricing;

/// <summary>What a priced item is: a printing of a single (by catalog card id + finish) or a sealed product
/// (by TCGplayer product id).</summary>
public enum PriceItemKind
{
    Single,
    Sealed,
}

/// <summary>One day's market/low price of an item the store held, written only when the price moved (and the
/// first time the item was seen). Keyed by price identity rather than by store product, so two products of one
/// printing share a series and the history outlives the product row. Read as steps: a price holds until the
/// next row.</summary>
public class PriceSnapshot
{
    public const int MaxItemIdLength = 100;

    public long Id { get; set; }
    public PriceItemKind Kind { get; set; }
    public CardGame Game { get; set; }
    /// <summary>The catalog card id for a single; the TCGplayer product id (as text) for sealed.</summary>
    public string ItemId { get; set; } = "";
    /// <summary>The finish a single's price is for (foil types share the foil price). Always false for sealed.</summary>
    public bool Foil { get; set; }
    /// <summary>The UTC day the price was seen.</summary>
    public DateOnly Date { get; set; }
    public decimal? Market { get; set; }
    public decimal? Low { get; set; }
}
