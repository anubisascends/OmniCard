namespace OmniCard.Shared.Rewards;

public enum RewardTransactionType
{
    /// <summary>Points a sale earned (department points × the level's multiplier). May be 0 when the spend was too
    /// small for a point: the spend still counts toward levels.</summary>
    Earned,
    /// <summary>A level was reached; carries its one-time bonus (0 when the level has none).</summary>
    LevelUpBonus,
    /// <summary>The level's flat bonus on a sale.</summary>
    OrderBonus,
    /// <summary>Points spent as store credit on an order.</summary>
    Redeemed,
    /// <summary>Redeemed points given back (the order was cancelled, voided or refunded).</summary>
    RedemptionReversal,
    /// <summary>Earned points taken back (the sale was cancelled, voided or refunded); with
    /// <see cref="RewardPointTransaction.RewardLevelId"/>, the bonus of a level that sale had reached.</summary>
    EarnedReversal,
    /// <summary>Points a reversal would have taken but the customer had already spent, let go because balances can't
    /// go below zero (<see cref="RewardSettings.AllowNegativeBalance"/>). Written just before the reversal, which is
    /// always complete. Negative when the same order or level pays those points again.</summary>
    ReversalWaived,
    ManualAdjustment,
}

/// <summary>
/// One change to a customer's points. Entries are only ever added. <c>Customer.PointsBalance</c> and
/// <c>Customer.LifetimePointsEarned</c> are kept in step in the same save (<c>RewardService</c> is the only writer).
/// </summary>
public class RewardPointTransaction
{
    public const int MaxDescriptionLength = 500;

    public int Id { get; set; }
    public int CustomerId { get; set; }
    /// <summary>The order it belongs to, if any (no FK).</summary>
    public int? OrderId { get; set; }
    public RewardTransactionType Type { get; set; }
    public int PointsDelta { get; set; }
    /// <summary>The customer's points after this entry. Negative when a refund took back points already
    /// spent (and <see cref="RewardSettings.AllowNegativeBalance"/> is on).</summary>
    public int BalanceAfter { get; set; }
    /// <summary>The money behind an <see cref="RewardTransactionType.Earned"/> entry (negative on its reversal):
    /// what the spend-based levels add up.</summary>
    public decimal QualifyingSpend { get; set; }
    /// <summary>The level reached (<see cref="RewardTransactionType.LevelUpBonus"/>) or undone (no FK).</summary>
    public int? RewardLevelId { get; set; }
    public string Description { get; set; } = "";
    /// <summary>On an <see cref="RewardTransactionType.Earned"/> entry: the sale's spend and rate per department as
    /// JSON, so a refund takes back exactly what those items earned even after the rates change.</summary>
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";
}
