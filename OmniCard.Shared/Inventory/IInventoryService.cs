using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Inventory;

public interface IInventoryService
{
    List<Product> GetProducts(CardGame? game = null, ProductCategory? category = null);

    /// <summary>Products with their owned quantity counted in <paramref name="siteIds"/> (null = every site; a
    /// lot with no location is in the default site). A product whose lots all sit in other sites is left out;
    /// one with no lots at all stays (a fresh product, or one sold out everywhere). <paramref name="excludeSingles"/>
    /// drops singles when no category is given (they live in the Collection).</summary>
    List<(Product Product, int Quantity)> GetProductsWithQuantity(CardGame? game, ProductCategory? category,
        IReadOnlyCollection<int>? siteIds, bool excludeSingles = true);
    /// <summary>The store product (not a single) a scanned or typed code names: its main barcode (leading zeros
    /// ignored), one of its other barcodes, or its SKU. Null when none does.</summary>
    Product? FindProductByUpc(string upc);
    Product CreateProduct(Product product);
    void UpdateProduct(Product product);
    void DeleteProduct(int productId);
    /// <summary>A product's lots, oldest first; <paramref name="siteIds"/> limits them to those sites.</summary>
    List<InventoryLot> GetLots(int productId, IReadOnlyCollection<int>? siteIds = null);
    /// <summary>Adds a lot (and its Acquire movement). <paramref name="acquisitionDate"/> = when it was received
    /// (default now); <paramref name="note"/> = a note on the lot.</summary>
    InventoryLot AddLot(int productId, int quantity, decimal? unitCost, int? locationId, string? source,
        DateTime? acquisitionDate = null, string? note = null);
    void UpdateLot(InventoryLot lot);
    void DeleteLot(int lotId);
    void OpenUnits(int lotId, int quantity, string? note);
    IReadOnlyList<InventoryMovement> GetMovements(int productId);
    /// <summary>Units, cost and market value of the lots; <paramref name="siteIds"/> limits them to those sites.</summary>
    InventoryValuation GetValuation(CardGame? game = null, ProductCategory? category = null,
        IReadOnlyCollection<int>? siteIds = null);
}
