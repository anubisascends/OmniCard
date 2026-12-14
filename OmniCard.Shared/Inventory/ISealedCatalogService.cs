using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Inventory;

/// <summary>The sealed-product catalog (TCGplayer's sealed products from TCGCSV, every game): refresh, search
/// and barcode lookup.</summary>
public interface ISealedCatalogService
{
    /// <summary>Whether <paramref name="game"/> has a TCGplayer category to download sealed products from.</summary>
    bool Supports(CardGame game);

    /// <summary>Downloads <paramref name="game"/>'s sealed products and their prices, replacing its rows.
    /// Returns the number of products stored.</summary>
    Task<int> RefreshAsync(CardGame game, IProgress<string>? progress = null, CancellationToken ct = default);

    /// <summary>Products whose name, set name or set code contains every word of <paramref name="query"/>
    /// (or whose UPC is <paramref name="query"/>), newest release first.</summary>
    IReadOnlyList<SealedCatalogProduct> Search(CardGame? game, string query, int take = 25);

    /// <summary>Every product of <paramref name="game"/> (for link suggestions).</summary>
    IReadOnlyList<SealedCatalogProduct> All(CardGame game);

    SealedCatalogProduct? Get(int productId);

    IReadOnlyDictionary<int, SealedCatalogProduct> GetMany(IEnumerable<int> productIds);

    /// <summary>Products carrying this barcode (leading zeros and UPC-A / EAN-13 forms compared alike).</summary>
    IReadOnlyList<SealedCatalogProduct> FindByUpc(string upc);

    /// <summary>How many products each game has (for Settings ▸ Catalog data).</summary>
    IReadOnlyDictionary<CardGame, int> Counts();
}
