namespace OmniCard.Shared.Ebay;

/// <summary>What an eBay call that may fail answered: a value, or why there is none.</summary>
public sealed record EbayResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;
    public static EbayResult<T> Of(T value) => new(value, null);
    public static EbayResult<T> Fail(string error) => new(default, error);
}

/// <summary>Fulfillment API: orders and pushing tracking.</summary>
public interface IEbayFulfillmentClient
{
    /// <summary>Paid orders changed since <paramref name="since"/> (<c>getOrders</c>, <c>lastmodifieddate</c> filter, every
    /// page, with the tax breakdown).</summary>
    Task<EbayResult<List<EbayOrderSnapshot>>> GetOrdersModifiedSinceAsync(DateTime since, CancellationToken ct = default);
    /// <summary>One order (<c>getOrder</c>, which also carries cancel requests).</summary>
    Task<EbayResult<EbayOrderSnapshot>> GetOrderAsync(string orderId, CancellationToken ct = default);
    /// <summary>Marks lines of an order shipped on eBay with a carrier + tracking number (<c>createShippingFulfillment</c>).
    /// Returns eBay's fulfillment id.</summary>
    Task<EbayResult<string>> PushTrackingAsync(string orderId, IReadOnlyList<(string LineItemId, int Quantity)> lines,
        string carrierCode, string trackingNumber, DateTime shippedAt, CancellationToken ct = default);
}

public sealed record EbayPayoutSnapshot(
    string PayoutId, string Status, DateTime? PayoutDate, decimal Amount, string Currency, int TransactionCount,
    string? BankReference, string? Instrument);

public sealed record EbayTransactionSnapshot(
    string TransactionId, string TransactionType, string? TransactionStatus, DateTime TransactionDate,
    decimal Amount, decimal FeeAmount, string Currency, string? OrderId, string? PayoutId, string? Memo);

/// <summary>Finances API: payouts, transactions and funds.</summary>
public interface IEbayFinancesClient
{
    Task<EbayResult<List<EbayPayoutSnapshot>>> GetPayoutsAsync(DateTime from, CancellationToken ct = default);
    Task<EbayResult<List<EbayTransactionSnapshot>>> GetTransactionsAsync(DateTime from, CancellationToken ct = default);
    Task<EbayResult<EbayFundsSummary>> GetFundsSummaryAsync(CancellationToken ct = default);
}

/// <summary>A live listing as eBay's selling list shows it.</summary>
public sealed record EbayActiveItem(string ItemId, int WatchCount, int QuantityAvailable);

public sealed record EbayTrafficSnapshot(
    string ItemId, int Views, int Impressions, decimal? ConversionRate,
    int ViewsSearch, int ViewsDirect, int ViewsStore, int ViewsOffEbay, int ViewsOtherEbay);

/// <summary>Watchers (Trading API) and traffic (Analytics API). eBay never says who watched or viewed.</summary>
public interface IEbayEngagementClient
{
    /// <summary>Every live listing with its watcher count (<c>GetMyeBaySelling</c> ActiveList).</summary>
    Task<EbayResult<List<EbayActiveItem>>> GetActiveItemsAsync(CancellationToken ct = default);
    /// <summary>Views, impressions and conversion per listing over [<paramref name="from"/>, <paramref name="to"/>]
    /// (<c>getTrafficReport</c>, dimension LISTING).</summary>
    Task<EbayResult<List<EbayTrafficSnapshot>>> GetTrafficAsync(IReadOnlyList<string> itemIds, DateTime from, DateTime to,
        CancellationToken ct = default);
}

/// <summary>Negotiation API: offers to interested buyers (watchers, cart abandoners), without naming them.</summary>
public interface IEbayNegotiationClient
{
    Task<EbayResult<List<string>>> FindEligibleItemsAsync(CancellationToken ct = default);
    Task<EbayResult<int>> SendOfferAsync(string itemId, decimal discountPercent, int quantity, string? message, int durationDays,
        CancellationToken ct = default);
}

public sealed record EbayTopic(string TopicId, string Scope, string Status, IReadOnlyList<string> AuthorizationScopes,
    string? SchemaVersion);

public sealed record EbayPublicKey(string Algorithm, string Digest, string Key);

/// <summary>Notification API: destinations, subscriptions and the keys notifications are signed with.</summary>
public interface IEbayNotificationClient
{
    Task<EbayResult<List<EbayTopic>>> GetTopicsAsync(CancellationToken ct = default);
    /// <summary>The destination for <paramref name="endpoint"/>: found, updated to <paramref name="verificationToken"/>, or
    /// made. eBay challenges the endpoint while doing it.</summary>
    Task<EbayResult<string>> EnsureDestinationAsync(string endpoint, string verificationToken, CancellationToken ct = default);
    /// <summary>Topic id → subscription id of the app's current subscriptions.</summary>
    Task<EbayResult<Dictionary<string, (string SubscriptionId, string DestinationId, string Status)>>> GetSubscriptionsAsync(
        CancellationToken ct = default);
    Task<EbayResult<string>> SubscribeAsync(string topicId, string destinationId, string schemaVersion, CancellationToken ct = default);
    Task<EbayResult<bool>> EnableSubscriptionAsync(string subscriptionId, string topicId, string destinationId, string schemaVersion,
        CancellationToken ct = default);
    Task<EbayResult<bool>> TestSubscriptionAsync(string subscriptionId, CancellationToken ct = default);
    Task<EbayResult<EbayPublicKey>> GetPublicKeyAsync(string keyId, CancellationToken ct = default);
}
