namespace OmniCard.Shared.Pricing;

/// <summary>Settings of the automatic reprice (<c>pricing-settings.json</c> in the data directory, Settings ▸
/// Pricing rules). Off unless a site is ticked.</summary>
public sealed class PricingSettings
{
    public const decimal DefaultMaxChangePercent = 20m;

    /// <summary>Sites whose listings are repriced after each scheduled price update. Manual and eBay listings
    /// only: TCGplayer prices are typed in by hand, so they wait for a reprice the user runs.</summary>
    public List<int> AutoRepriceSiteIds { get; set; } = [];
    /// <summary>Whether the automatic reprice also sets sealed shelf prices (<c>Product.SellPrice</c>).</summary>
    public bool AutoRepriceSealed { get; set; }
    /// <summary>The largest change one automatic run makes to a price, in percent (either way); a bigger move
    /// goes this far and the rest waits for the next run or a hand reprice.</summary>
    public decimal MaxChangePercent { get; set; } = DefaultMaxChangePercent;
}
