namespace OmniCard.Shared.Sales;

/// <summary>Where a sale was made. <see cref="Counter"/> is a sale rung up at the store's register (Sales ▸
/// Counter): it is only ever an order's channel, never a listing's. <see cref="CardNexus"/> orders only come from the
/// CardNexus sync.</summary>
public enum SalesChannel { Manual, TcgPlayer, Ebay, Counter, CardNexus }

public static class SalesChannels
{
    /// <summary>Whether a listing can be on <paramref name="channel"/> (not <see cref="SalesChannel.Counter"/> or
    /// <see cref="SalesChannel.CardNexus"/>).</summary>
    public static bool IsListingChannel(SalesChannel channel) =>
        channel is SalesChannel.Manual or SalesChannel.TcgPlayer or SalesChannel.Ebay;
}
