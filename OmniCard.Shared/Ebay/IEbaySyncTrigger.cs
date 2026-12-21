namespace OmniCard.Shared.Ebay;

/// <summary>Parts of the eBay sync.</summary>
[Flags]
public enum EbaySyncParts
{
    None = 0,
    Orders = 1,
    Finances = 2,
    Engagement = 4,
    Tracking = 8,
    Drift = 16,
    All = Orders | Finances | Engagement | Tracking | Drift,
}

/// <summary>Asks the eBay sync to run soon (a webhook arrived, an eBay order shipped here, a button was pressed),
/// instead of at its next scheduled time.</summary>
public interface IEbaySyncTrigger
{
    /// <param name="orderId">An eBay order to fetch by itself too (a notification named it).</param>
    void Nudge(EbaySyncParts parts, string? orderId = null);
}
