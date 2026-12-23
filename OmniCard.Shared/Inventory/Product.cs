using System.ComponentModel.DataAnnotations.Schema;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;

namespace OmniCard.Shared.Inventory;

public class Product
{
    public const int MaxSkuLength = 64;
    public const int MaxBrandLength = 200;

    public int Id { get; set; }
    /// <summary>The card game. Every single and TCG sealed product has one; a general retail product (sleeves,
    /// board games, snacks — see <see cref="RetailCategory"/>) may have none. Read it with
    /// <see cref="ProductGames.RequiredGame"/> on a path that only sees singles.</summary>
    public CardGame? Game { get; set; }
    /// <summary>A sealed product's packaging type (box, pack…); <see cref="ProductCategory.Single"/> for a single.
    /// General retail products are <see cref="ProductCategory.Other"/>.</summary>
    public ProductCategory Category { get; set; }
    /// <summary>What kind of store product this is (TCG sealed, supplies, board games…).</summary>
    public RetailCategory RetailCategory { get; set; } = RetailCategory.SealedTcg;
    public string Name { get; set; } = "";
    public string? SetCode { get; set; }
    /// <summary>The main barcode (UPC-A, EAN-13, EAN-8…), saved as its digits; scans compare it without leading
    /// zeros (<see cref="Barcodes.Key"/>). More barcodes for the same product are <see cref="ProductBarcode"/>s.</summary>
    public string? Upc { get; set; }
    /// <summary>The store's own stock code, unique among products (case ignored); a scan or search finds it too.</summary>
    public string? Sku { get; set; }
    /// <summary>The maker (Dragon Shield, Ultra PRO, Games Workshop…).</summary>
    public string? Brand { get; set; }
    /// <summary>False for a product sales tax never applies to (some snacks, services): its sale lines start
    /// untaxed whatever the site's taxable categories say.</summary>
    public bool IsTaxable { get; set; } = true;
    // Single-oriented fields (unused in Phase 1; present so Phase 2 needs no schema change).
    public string? GameCardId { get; set; }
    public string? CollectorNumber { get; set; }
    public string? Rarity { get; set; }
    public bool Foil { get; set; }
    /// <summary>Foil finish sub-type (e.g. "Etched", "Reverse Holofoil", "Premium"). Null for
    /// non-foil cards. Part of the product's catalog identity alongside <see cref="Foil"/>, so a
    /// different finish of the same print is a distinct product. See <see cref="FoilTypes"/>.</summary>
    public string? FoilType { get; set; }
    public string? ImageUri { get; set; }
    // Added in the Phase 2a unified-store migration (Task 2) to carry the remaining
    // CollectionCard fields faithfully — the Phase-1 model omitted these.
    public string? SetName { get; set; }
    public string? Color { get; set; }
    public string? CardType { get; set; }

    /// <summary>Cached market price for display/valuation. Not persisted.</summary>
    [NotMapped] public decimal MarketPrice { get; set; }

    // Added by Task 1 (Phase 3): automated sealed pricing via eBay median. Persisted so a
    // sealed product's last-known market price survives across app restarts without needing
    // a live re-query every time it's displayed.
    /// <summary>Last eBay-derived median market price for this product (sealed products only;
    /// singles are priced live via <see cref="ICardGameService"/>). Null until a refresh runs.</summary>
    public decimal? LastMarketPrice { get; set; }

    /// <summary>UTC timestamp of the last successful <see cref="LastMarketPrice"/> update.</summary>
    public DateTime? PriceUpdatedAt { get; set; }

    /// <summary>The sealed catalog product (<see cref="SealedCatalogProduct"/>) this product is linked to.
    /// A linked product takes its <see cref="LastMarketPrice"/> from the catalog after each sealed refresh.</summary>
    public int? TcgplayerProductId { get; set; }

    /// <summary>The store's own shelf price for one unit; null = sell at the market price.</summary>
    public decimal? SellPrice { get; set; }

    /// <summary><see cref="SellPrice"/> was set by hand: a reprice leaves it alone unless asked to include locked
    /// prices (and applying one then unlocks it).</summary>
    public bool SellPriceLocked { get; set; }

    /// <summary>The store department this product sells under; null = by category (singles → TCG Singles, the rest →
    /// TCG Sealed, see <see cref="Departments.IdOf"/>).</summary>
    public int? DepartmentId { get; set; }
}
