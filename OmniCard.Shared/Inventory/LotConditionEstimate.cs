namespace OmniCard.Shared.Inventory;

/// <summary>
/// The condition the grader estimated for a copy when it was scanned (one row per <see cref="InventoryLot"/>,
/// deleted with it). Kept whatever condition the reviewer finally chose, so a copy whose condition differs
/// from its estimate can be found and the grader retuned. <see cref="Condition"/> and <see cref="Confidence"/>
/// are columns for search; the full breakdown (axes, centering, defects, limitations) is the
/// <c>ConditionEstimateDto</c> JSON in <see cref="DetailsJson"/>.
/// A stack keeps the worst estimate of its copies: split-off copies take the stack's estimate
/// (<c>ConditionEstimates.ForSplit</c>), and a stack another joins keeps the worse of the two
/// (<c>ConditionEstimates.ForMerge</c>).
/// </summary>
public class LotConditionEstimate
{
    public const int MaxDetailsLength = 32_000;

    public int Id { get; set; }
    public int LotId { get; set; }
    public InventoryLot Lot { get; set; } = null!;

    /// <summary>NM / LP / MP / HP / DMG.</summary>
    public string Condition { get; set; } = "NM";

    /// <summary>0–1.</summary>
    public double Confidence { get; set; }

    /// <summary>The grader version that made the estimate (bumped when its thresholds change).</summary>
    public int GraderVersion { get; set; }

    /// <summary>Whether the card's back was graded too.</summary>
    public bool HadBack { get; set; }

    public string DetailsJson { get; set; } = "{}";

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>A copy of this estimate for another lot (a split-off part of the stack).</summary>
    public LotConditionEstimate CloneFor(InventoryLot lot) => new()
    {
        Lot = lot,
        Condition = Condition,
        Confidence = Confidence,
        GraderVersion = GraderVersion,
        HadBack = HadBack,
        DetailsJson = DetailsJson,
        CreatedUtc = CreatedUtc,
    };
}
