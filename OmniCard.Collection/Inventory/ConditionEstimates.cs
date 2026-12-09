using OmniCard.Data;
using OmniCard.Shared.Inventory;

namespace OmniCard.Collection.Inventory;

/// <summary>Keeps a copy's estimated condition (<see cref="LotConditionEstimate"/>) with it when a stack
/// changes shape. A stack keeps the worst estimate of its copies:
/// <list type="bullet">
/// <item>copies split off a stack into a new lot take the stack's estimate (<see cref="ForSplit"/>);</item>
/// <item>a lot that joins another stack leaves it the worse of the two (<see cref="ForMerge"/>).</item>
/// </list>
/// Every path that splits copies into a new lot calls <see cref="ForSplit"/> next to
/// <see cref="DeckOrigin.ForSplit"/>; the new row is saved with the split lot.</summary>
public static class ConditionEstimates
{
    private static readonly string[] Scale = ["NM", "LP", "MP", "HP", "DMG"];

    /// <summary>Gives <paramref name="split"/>, a new lot of copies split off <paramref name="parent"/>, the
    /// parent's estimate (if it has one). Call before saving the split lot.</summary>
    public static void ForSplit(OmniCardDbContext context, InventoryLot parent, InventoryLot split)
    {
        if (parent.Id == 0) return;
        var estimate = Find(context, parent.Id);
        if (estimate is not null)
            context.ConditionEstimates.Add(estimate.CloneFor(split));
    }

    /// <summary><paramref name="joining"/>'s copies are joining the stack <paramref name="target"/>: the stack
    /// keeps the worse estimate of the two. Call before <paramref name="joining"/> is removed.</summary>
    public static void ForMerge(OmniCardDbContext context, InventoryLot joining, InventoryLot target)
    {
        if (joining.Id == 0 || target.Id == 0) return;
        if (Find(context, joining.Id) is not { } incoming) return;
        var kept = Find(context, target.Id);
        if (kept is null)
            context.ConditionEstimates.Add(incoming.CloneFor(target));
        else if (Rank(incoming.Condition) > Rank(kept.Condition)
            || (Rank(incoming.Condition) == Rank(kept.Condition) && incoming.Confidence < kept.Confidence))
        {
            kept.Condition = incoming.Condition;
            kept.Confidence = incoming.Confidence;
            kept.GraderVersion = incoming.GraderVersion;
            kept.HadBack = incoming.HadBack;
            kept.DetailsJson = incoming.DetailsJson;
            kept.CreatedUtc = incoming.CreatedUtc;
        }
    }

    /// <summary>Position on the condition scale (NM = 0); unknown codes count as NM.</summary>
    public static int Rank(string? condition) =>
        Math.Max(0, Array.FindIndex(Scale, c => string.Equals(c, condition, StringComparison.OrdinalIgnoreCase)));

    private static LotConditionEstimate? Find(OmniCardDbContext context, int lotId) =>
        context.ConditionEstimates.Local.FirstOrDefault(e => e.LotId == lotId)
        ?? context.ConditionEstimates.FirstOrDefault(e => e.LotId == lotId);
}
