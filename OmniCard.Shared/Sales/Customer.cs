namespace OmniCard.Shared.Sales;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? TcgPlayerUsername { get; set; }
    /// <summary>The buyer's eBay user name: eBay orders find their customer by it, so a repeat buyer is one customer.</summary>
    public string? EbayUsername { get; set; }
    /// <summary>The date of the eBay order the contact details last came from: an older order (re-synced) never
    /// overwrites them, and eBay's masked details (orders over 90 days old) never do.</summary>
    public DateTime? EbayContactAsOf { get; set; }
    /// <summary>The buyer's CardNexus user name: CardNexus orders find their customer by it.</summary>
    public string? CardNexusBuyerUsername { get; set; }
    /// <summary>The date of the CardNexus order the ship-to details last came from: an older one never overwrites them.</summary>
    public DateTime? CardNexusContactAsOf { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string? Country { get; set; }
    public string? Notes { get; set; }
    /// <summary>Buys without sales tax (a reseller, a charity): counter sales to this customer charge none.</summary>
    public bool TaxExempt { get; set; }
    /// <summary>Store credit left to spend: the last <see cref="StoreCreditEntry"/>'s balance, written only by
    /// <c>StoreCreditService</c>. A concurrency token, so two sales can't both spend the same credit.</summary>
    public decimal StoreCreditBalance { get; set; }
    /// <summary>The customer's <see cref="Rewards.RewardLevel"/>, if any.</summary>
    public int? RewardLevelId { get; set; }
    /// <summary>The level was set by hand and stays: sales never change it.</summary>
    public bool RewardLevelLocked { get; set; }
    /// <summary>Reward points left to spend: the last ledger entry's balance, written only by <c>RewardService</c>.</summary>
    public int PointsBalance { get; set; }
    /// <summary>Points earned in all (sales, their bonuses and adjustments, less what refunds took back; level-up
    /// bonuses and redemptions don't count): what the points-based levels go by.</summary>
    public int LifetimePointsEarned { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
