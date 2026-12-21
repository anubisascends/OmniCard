using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;

namespace OmniCard.Shared.Ebay;

public interface IEbayListingService
{
    Task<bool> CreateListingAsync(CollectionCard card, EbayListingOptions options);

    /// <summary>Lists a sealed inventory product (a booster box/pack/case/etc.) on eBay. Unlike
    /// <see cref="CreateListingAsync"/>, this builds a NEW-condition inventory item without the
    /// trading-card-single grade descriptor. <paramref name="lotId"/> is the <see cref="InventoryLot"/>
    /// id that keys the SKU and bridges the result into the generic listing/pick-list system.</summary>
    Task<bool> CreateSealedListingAsync(Product product, int lotId, EbayListingOptions options);

    Task<bool> ReviseListingAsync(EbayListing listing, EbayListingOptions options);

    /// <summary>Updates only the available quantity of an already-published listing (the SKU is keyed by
    /// <see cref="CollectionCard.Id"/>). A published listing's quantity is sourced from its inventory
    /// item, so this re-PUTs just the inventory item with <see cref="EbayListingOptions.Quantity"/> and
    /// does NOT touch/re-publish the offer — re-publishing right after a quantity change trips eBay's
    /// transient "Availability not found" error (errorId 25604). Used when folding an identical item
    /// into an existing multi-quantity listing.</summary>
    Task<bool> UpdateQuantityAsync(CollectionCard card, EbayListingOptions options);

    Task<bool> EndListingAsync(EbayListing listing);

    /// <summary>Changes only the price of the published fixed-price listing of lot <paramref name="lotId"/> (a
    /// reprice): the offer's price, nothing else of the listing. Returns null on success, else why it failed.</summary>
    Task<string?> UpdatePriceAsync(int lotId, decimal price) =>
        Task.FromResult<string?>("Changing eBay prices isn't available here.");

    /// <summary>Changes only how many copies the published listing of lot <paramref name="lotId"/> offers (copies sold
    /// elsewhere): its inventory item and offer quantity, nothing else. Returns null on success, else why it failed.</summary>
    Task<string?> SetQuantityAsync(int lotId, int quantity) =>
        Task.FromResult<string?>("Changing eBay quantities isn't available here.");
    Task<List<EbaySellerPolicy>> GetSellerPoliciesAsync(string policyType);
}
