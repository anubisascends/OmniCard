using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Inventory;

/// <summary>
/// One sealed product (booster box, pack, bundle, deck, case…) as TCGplayer lists it, from TCGCSV. Lives in
/// the shared sealed catalog database (<c>OmniCard_Sealed</c> / <c>catalog-sealed.db</c>): a disposable
/// reference cache like the per-game card catalogs, refreshed by the <c>sealed</c> catalog job. A store's
/// own <see cref="Product"/> links to a row through <see cref="Product.TcgplayerProductId"/> and takes its
/// market price from it.
/// </summary>
public class SealedCatalogProduct
{
    /// <summary>TCGplayer product id. Primary key.</summary>
    public int ProductId { get; set; }
    public CardGame Game { get; set; }
    /// <summary>TCGCSV group (set) id.</summary>
    public int GroupId { get; set; }
    /// <summary>The game catalog's code for the set when it has one, else TCGplayer's abbreviation.</summary>
    public string SetCode { get; set; } = "";
    public string SetName { get; set; } = "";
    public string Name { get; set; } = "";
    public string? CleanName { get; set; }
    /// <summary>Best guess from the name (<c>SealedCategoryGuesser</c>); a linked product keeps its own.</summary>
    public ProductCategory Category { get; set; } = ProductCategory.Other;
    /// <summary>Barcode from TCGplayer's extended data, digits only (many products carry none).</summary>
    public string? Upc { get; set; }
    public string? ImageUrl { get; set; }
    public string? Url { get; set; }
    public DateTime? ReleasedOn { get; set; }
    public decimal? MarketPrice { get; set; }
    public decimal? LowPrice { get; set; }
    /// <summary>UTC.</summary>
    public DateTime? PriceUpdatedAt { get; set; }
}
