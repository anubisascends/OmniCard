namespace OmniCard.Shared.Notifications;

/// <summary>
/// An in-app notification (the top bar's bell, plus a toast when it arrives): something happened that staff should
/// know about, such as an eBay sale. Written by the server, read by everyone allowed to see its <see cref="Permission"/>
/// (in <see cref="SiteId"/>'s site, when it has one). Not translated here: the SPA words it from <see cref="Kind"/> and
/// <see cref="ArgsJson"/>. Who has seen what is a per-user "seen up to" id (user preference <c>notifications</c>).
/// </summary>
public class AppNotification
{
    public const int MaxKindLength = 64;
    public const int MaxArgsLength = 4000;
    public const int MaxLinkLength = 400;

    public int Id { get; set; }
    /// <summary>What happened, e.g. <c>ebay.orderReceived</c> (see <see cref="NotificationKinds"/>).</summary>
    public string Kind { get; set; } = "";
    /// <summary>A flat JSON object of the values the message names (order number, buyer, amount…).</summary>
    public string ArgsJson { get; set; } = "{}";
    /// <summary>The app page it leads to (e.g. <c>/sales/orders?order=12</c>), if any.</summary>
    public string? Link { get; set; }
    /// <summary>Only users with this permission see it (null = everyone signed in).</summary>
    public string? Permission { get; set; }
    /// <summary>Only users who can read this site see it (null = not about one site).</summary>
    public int? SiteId { get; set; }
    /// <summary>Something went wrong (shown as a warning).</summary>
    public bool IsWarning { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>The notification kinds the server writes (the SPA's <c>notifications.kinds.*</c> words them).</summary>
public static class NotificationKinds
{
    public const string EbayOrderReceived = "ebay.orderReceived";
    public const string EbayOrderCancelled = "ebay.orderCancelled";
    public const string EbayOrderCancelledAfterShip = "ebay.orderCancelledAfterShip";
    public const string EbayRefund = "ebay.refund";
    public const string EbayUnmatched = "ebay.unmatched";
    public const string EbayPayoutInitiated = "ebay.payoutInitiated";
    public const string EbayPayoutSucceeded = "ebay.payoutSucceeded";
    public const string EbayPayoutFailed = "ebay.payoutFailed";
    public const string EbayTrackingFailed = "ebay.trackingFailed";
    public const string EbayPriceDrift = "ebay.priceDrift";
    public const string EbayReconnect = "ebay.reconnect";
    public const string CardNexusOrderReceived = "cardnexus.orderReceived";
    public const string CardNexusOrderCancelled = "cardnexus.orderCancelled";
    public const string CardNexusOrderCancelledAfterShip = "cardnexus.orderCancelledAfterShip";
    /// <summary>The buyer asks to cancel; CardNexus accepts by itself after 48 hours.</summary>
    public const string CardNexusCancellationRequested = "cardnexus.cancellationRequested";
    public const string CardNexusDisputeOpened = "cardnexus.disputeOpened";
    public const string CardNexusRefund = "cardnexus.refund";
    /// <summary>An order sold copies OmniCard couldn't find.</summary>
    public const string CardNexusUnlinked = "cardnexus.unlinked";
    /// <summary>Copies sold on CardNexus are still for sale on eBay, which didn't take the change.</summary>
    public const string CardNexusEbayNotEnded = "cardnexus.ebayNotEnded";
    /// <summary>An order shipped here, but CardNexus refused to mark it shipped.</summary>
    public const string CardNexusShipFailed = "cardnexus.shipFailed";
    /// <summary>A nightly reconciliation failed, or CardNexus refused some of its lines.</summary>
    public const string CardNexusReconcileFailed = "cardnexus.reconcileFailed";
    /// <summary>A buyer's offer waits for the store's answer.</summary>
    public const string CardNexusOfferReceived = "cardnexus.offerReceived";
    /// <summary>The buyer agreed to the store's counter-offer.</summary>
    public const string CardNexusOfferAccepted = "cardnexus.offerAccepted";
    /// <summary>A player didn't pay for their seat in time.</summary>
    public const string EventReservationExpired = "event.reservationExpired";
    /// <summary>A player moved up from the waitlist: tell them.</summary>
    public const string EventWaitlistPromoted = "event.waitlistPromoted";
    /// <summary>An event couldn't be written to Google Calendar.</summary>
    public const string EventSyncFailed = "event.syncFailed";
    /// <summary>Another site asks this one for stock.</summary>
    public const string TransferRequested = "transfer.requested";
    /// <summary>Stock is on its way to this site.</summary>
    public const string TransferDispatched = "transfer.dispatched";
    /// <summary>A transfer arrived with more or fewer copies than were sent.</summary>
    public const string TransferDiscrepancy = "transfer.discrepancy";
}
