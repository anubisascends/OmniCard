using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Sales;

public interface IListingService
{
    int ListForSale(IEnumerable<int> lotIds, SalesChannel channel, decimal price, int quantity, string? note = null);

    /// <summary>Lists <paramref name="quantity"/> copies of a lot (a single or sealed product) for sale. When the lot holds more
    /// than <paramref name="quantity"/>, it is first split so a sibling lot of exactly that quantity is
    /// created in the same location and only that lot is listed — this keeps a later pick/move from moving
    /// the copies that weren't sold. Returns the listed (possibly newly split) lot id, or 0 if the lot
    /// wasn't found. Throws <see cref="ArgumentOutOfRangeException"/> if quantity is outside 1..lot quantity.</summary>
    int ListForSaleSplitting(int lotId, SalesChannel channel, decimal price, int quantity, string? note = null);
    void Unlist(IEnumerable<int> lotIds);
    int MarkPicked(IEnumerable<int> lotIds);
    /// <summary>The Listed copies to pull, by location. <paramref name="siteIds"/> limits it to copies in those
    /// sites (null = every site); when the result spans several sites each location name starts with its site.</summary>
    List<PickListEntry> GetPickList(CardGame? game = null, IReadOnlyCollection<int>? siteIds = null);
    Dictionary<int, ListingStatus> GetActiveListingStatusByLot(IEnumerable<int> lotIds);
    List<ActiveListing> GetActiveListings(CardGame? game = null, IReadOnlyCollection<int>? siteIds = null);
    /// <summary>After a sale from <paramref name="lotId"/> (its lot already decremented or removed): the lot's
    /// active listing is Sold to <paramref name="orderLineId"/> when no copies are left, else shrunk to the
    /// copies left (the lot's unlisted copies sell first).</summary>
    void MarkSold(int lotId, int orderLineId);

    /// <summary>Like <see cref="MarkSold(int,int)"/>, for a sale made through the listing itself (an eBay order of an
    /// eBay-listed lot): its listed copies go first, so the listing shrinks by <paramref name="fromListing"/> (and is Sold
    /// when none are left), never to more than the lot still holds.</summary>
    void MarkSold(int lotId, int orderLineId, int fromListing) => MarkSold(lotId, orderLineId);

    /// <summary>Full detail (including Id and every editable sale property) for every Listed/Picked
    /// listing, for the Manage Listings screen.</summary>
    List<ListingDetail> GetListingDetails(CardGame? game = null, IReadOnlyCollection<int>? siteIds = null);

    /// <summary>Updates the sale properties of an existing Listed/Picked listing in place — does not
    /// touch inventory location or status. Use <see cref="Unlist"/> to cancel a listing instead.
    /// <paramref name="priceLocked"/> null locks the price when it changes (a price typed in by hand is kept by
    /// reprices).</summary>
    void UpdateListing(int listingId, decimal price, SalesChannel channel, int quantity, string? note, bool? priceLocked = null);
}
