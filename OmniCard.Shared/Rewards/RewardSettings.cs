namespace OmniCard.Shared.Rewards;

/// <summary>The reward program's switches and rates (<c>reward-settings.json</c> in the data directory). Department
/// rules and levels are in the database.</summary>
public sealed class RewardSettings
{
    public const decimal MaxDollarsPerPoint = 1_000_000m;
    public const decimal MaxPointsPerDollar = 1_000_000m;
    public const int MaxMinimumPoints = 10_000_000;

    /// <summary>Off: nothing earns or redeems (points already given stay, and refunds still undo them).</summary>
    public bool Enabled { get; set; }
    /// <summary>Money spent per point in a department without a rule of its own; 0 = those earn nothing.</summary>
    public decimal DefaultDollarsPerPoint { get; set; } = 1m;
    /// <summary>Whether points can be used as store credit at checkout.</summary>
    public bool AllowRedemption { get; set; } = true;
    /// <summary>Points that make $1.00 of store credit (at least 1).</summary>
    public decimal PointsPerDollar { get; set; } = 100m;
    /// <summary>The fewest points that can be redeemed at once; 0 = any.</summary>
    public int MinimumRedemptionPoints { get; set; }
    /// <summary>Whether taking back points that were already spent (a refund, a void, a cancelled order) leaves the
    /// customer below zero, to earn back first. Off: what they don't have any more is let go.</summary>
    public bool AllowNegativeBalance { get; set; } = true;
}
