namespace OmniCard.Shared.Rewards;

/// <summary>How a customer earns a <see cref="RewardLevel"/>. Points modes count points <b>earned</b>, never the
/// unspent balance, so redeeming points can't cost anyone a level.</summary>
public enum RewardQualification
{
    /// <summary>Points earned since the customer joined.</summary>
    LifetimePoints,
    /// <summary>Points earned in the last <see cref="RewardLevel.QualificationDays"/> days.</summary>
    RollingPoints,
    /// <summary>Qualifying spend (what earned points, in money) since the customer joined.</summary>
    LifetimeSpend,
    /// <summary>Qualifying spend in the last <see cref="RewardLevel.QualificationDays"/> days.</summary>
    RollingSpend,
}

/// <summary>A tier of the reward program (Member, Silver, Gold…), lowest <see cref="SortOrder"/> first.</summary>
public class RewardLevel
{
    public const int MaxNameLength = 50;
    public const int MaxDays = 3650;
    public const decimal MaxMultiplier = 100m;
    public const int MaxBonusPoints = 1_000_000;
    public const decimal MaxThreshold = 100_000_000m;

    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The level's rank: customers move up this order.</summary>
    public int SortOrder { get; set; }
    /// <summary>The badge's colour as <c>#rrggbb</c>; null = the default chip.</summary>
    public string? BadgeColor { get; set; }
    public RewardQualification QualificationType { get; set; }
    /// <summary>Points or money to reach the level, by <see cref="QualificationType"/>; 0 = everyone has it.</summary>
    public decimal QualificationThreshold { get; set; }
    /// <summary>The window of the rolling modes; null for the lifetime ones.</summary>
    public int? QualificationDays { get; set; }
    /// <summary>Multiplies the points a sale earns (1.5 = half as many again).</summary>
    public decimal PointMultiplier { get; set; } = 1m;
    /// <summary>Points given once, when a customer reaches the level.</summary>
    public int LevelUpBonusPoints { get; set; }
    /// <summary>Points added to each sale that earns at least one point.</summary>
    public int PerOrderBonusPoints { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public bool IsRolling => QualificationType is RewardQualification.RollingPoints or RewardQualification.RollingSpend;
    public bool IsSpend => QualificationType is RewardQualification.LifetimeSpend or RewardQualification.RollingSpend;
}

/// <summary>What a department's sales earn. A department without a rule earns at
/// <see cref="RewardSettings.DefaultDollarsPerPoint"/>.</summary>
public class RewardDepartmentRule
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    /// <summary>Money spent per point (5 = one point per $5); null = the default rate.</summary>
    public decimal? DollarsPerPoint { get; set; }
    /// <summary>False: the department earns nothing.</summary>
    public bool IsEligible { get; set; } = true;
}
