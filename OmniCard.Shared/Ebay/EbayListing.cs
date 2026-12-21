using OmniCard.Shared.Inventory;
namespace OmniCard.Shared.Ebay;

public class EbayListing
{
    public int Id { get; set; }
    public int LotId { get; set; }
    public InventoryLot? Lot { get; set; }
    public string EbayItemId { get; set; } = "";
    public string? EbayCatalogProductId { get; set; }
    public EbayListingStatus Status { get; set; }
    public EbayListingType ListingType { get; set; }
    public decimal ListedPrice { get; set; }
    public decimal? SoldPrice { get; set; }
    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public int? AuctionDuration { get; set; }
    public string? BuyerUsername { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? ErrorMessage { get; set; }

    // Engagement (synced from eBay; null until first seen). eBay never says who watched or viewed: only how many.
    /// <summary>Buyers watching the listing (Trading API <c>WatchCount</c>).</summary>
    public int? WatchCount { get; set; }
    /// <summary>Listing page views over the last <see cref="EbayEngagement.WindowDays"/> days (Analytics API).</summary>
    public int? ViewCount { get; set; }
    /// <summary>Times the listing was shown in search and elsewhere over the same window.</summary>
    public int? ImpressionCount { get; set; }
    /// <summary>Sales per view over the same window, as a fraction (0.05 = 5 %).</summary>
    public decimal? ConversionRate { get; set; }
    /// <summary>Views by where they came from, as JSON: <c>{"search":12,"direct":3,"store":1,"offEbay":0,"otherEbay":2}</c>.</summary>
    public string? ViewSourcesJson { get; set; }
    public DateTime? EngagementSyncedAt { get; set; }
    /// <summary>eBay says an offer can be sent to the listing's interested buyers (Negotiation API).</summary>
    public bool OfferEligible { get; set; }
    /// <summary>When an offer was last sent to its watchers.</summary>
    public DateTime? OfferSentAt { get; set; }
}

/// <summary>Constants of the engagement sync.</summary>
public static class EbayEngagement
{
    /// <summary>The days traffic is counted over.</summary>
    public const int WindowDays = 30;
}
