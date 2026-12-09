using System.Text.Json;
using OmniCard.Api.Contracts;
using OmniCard.Imaging.Grading;
using OmniCard.Shared.Inventory;

namespace OmniCard.Web.Services.Grading;

/// <summary>Converts condition estimates between the grader's result, the API's
/// <see cref="ConditionEstimateDto"/> and the stored <see cref="LotConditionEstimate"/>. An estimate coming
/// back from the browser with a commit is checked and trimmed before it is kept.</summary>
public static class ConditionEstimateMapping
{
    /// <summary>Most defects kept per estimate (the largest): enough for an overlay, bounded for storage.</summary>
    public const int MaxDefects = 60;

    private const int MaxLimitations = 16;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static ConditionEstimateDto ToDto(ConditionEstimate estimate, bool hasBack) => new()
    {
        Condition = estimate.Condition,
        Confidence = Math.Round(estimate.Confidence, 3),
        ConfidenceLevel = estimate.ConfidenceLevel.ToString(),
        Axes = estimate.Axes
            .Select(a => new ConditionAxisDto(a.Axis.ToString(), a.Measured, Math.Round(a.Score, 1), a.Condition))
            .ToList(),
        FrontCentering = Centering(estimate.FrontCentering),
        BackCentering = Centering(estimate.BackCentering),
        Defects = estimate.Defects
            .OrderByDescending(d => d.Size)
            .Take(MaxDefects)
            .Select(d => new ConditionDefectDto(d.Axis.ToString(), d.Face.ToString(), d.Where, Math.Round(d.Size, 2),
                d.X, d.Y, d.Width, d.Height))
            .ToList(),
        Limitations = estimate.Limitations.Select(l => l.ToString()).ToList(),
        GraderVersion = estimate.GraderVersion,
        HasBack = hasBack,
    };

    private static CenteringRatioDto? Centering(CenteringRatio? c) =>
        c is null ? null : new CenteringRatioDto(Math.Round(c.LeftRight, 1), Math.Round(c.TopBottom, 1));

    /// <summary>The row to keep for an estimate sent with a commit; null when there is nothing to keep (no
    /// condition, or not one of ours). Values are checked and clamped: the browser sent them.</summary>
    public static LotConditionEstimate? ToEntity(ConditionEstimateDto? dto)
    {
        if (dto?.Condition is null || ConditionScale.IndexOf(dto.Condition) < 0) return null;
        var clean = Sanitize(dto);
        return new LotConditionEstimate
        {
            Condition = clean.Condition!,
            Confidence = clean.Confidence,
            GraderVersion = clean.GraderVersion,
            HadBack = clean.HasBack,
            DetailsJson = JsonSerializer.Serialize(clean, Json),
            CreatedUtc = DateTime.UtcNow,
        };
    }

    /// <summary>The stored estimate as the API shows it. The columns win over the JSON (they are what
    /// search reads); a breakdown that can't be read leaves just the condition.</summary>
    public static ConditionEstimateDto FromEntity(LotConditionEstimate entity)
    {
        ConditionEstimateDto? details = null;
        try { details = JsonSerializer.Deserialize<ConditionEstimateDto>(entity.DetailsJson, Json); }
        catch (JsonException) { }
        return (details ?? new ConditionEstimateDto()) with
        {
            Condition = entity.Condition,
            Confidence = entity.Confidence,
            ConfidenceLevel = LevelOf(entity.Confidence),
            GraderVersion = entity.GraderVersion,
            HasBack = entity.HadBack,
        };
    }

    private static ConditionEstimateDto Sanitize(ConditionEstimateDto dto)
    {
        var confidence = double.IsFinite(dto.Confidence) ? Math.Clamp(dto.Confidence, 0, 1) : 0;
        return dto with
        {
            Condition = ConditionScale.Codes[ConditionScale.IndexOf(dto.Condition)],
            Confidence = Math.Round(confidence, 3),
            ConfidenceLevel = LevelOf(confidence),
            Axes = (dto.Axes ?? [])
                .Where(a => Enum.TryParse<GradeAxis>(a.Axis, out _))
                .DistinctBy(a => a.Axis)
                .Select(a => a with
                {
                    Score = double.IsFinite(a.Score) ? Math.Clamp(Math.Round(a.Score, 1), 0, 100) : 0,
                    Condition = ConditionScale.IndexOf(a.Condition) < 0 ? null : ConditionScale.Codes[ConditionScale.IndexOf(a.Condition)],
                })
                .ToList(),
            FrontCentering = Ratio(dto.FrontCentering),
            BackCentering = Ratio(dto.BackCentering),
            Defects = (dto.Defects ?? [])
                .Where(d => Enum.TryParse<GradeAxis>(d.Axis, out _) && Enum.TryParse<GradedFace>(d.Face, out _))
                .Take(MaxDefects)
                .Select(d => d with
                {
                    Where = Trim(d.Where, 16),
                    Size = double.IsFinite(d.Size) ? Math.Clamp(Math.Round(d.Size, 2), 0, 10_000) : 0,
                })
                .ToList(),
            Limitations = (dto.Limitations ?? [])
                .Where(l => Enum.TryParse<GradingLimitation>(l, out _))
                .Distinct()
                .Take(MaxLimitations)
                .ToList(),
            GraderVersion = Math.Clamp(dto.GraderVersion, 0, 10_000),
        };
    }

    private static CenteringRatioDto? Ratio(CenteringRatioDto? c) =>
        c is null || !double.IsFinite(c.LeftRight) || !double.IsFinite(c.TopBottom)
            ? null
            : new CenteringRatioDto(Math.Clamp(Math.Round(c.LeftRight, 1), 0, 100), Math.Clamp(Math.Round(c.TopBottom, 1), 0, 100));

    private static string Trim(string? s, int max) => s is null ? "" : s.Length <= max ? s : s[..max];

    /// <summary>The same bands as <see cref="ConditionEstimate.ConfidenceLevel"/>.</summary>
    public static string LevelOf(double confidence) =>
        (confidence >= 0.7 ? ConfidenceLevel.High : confidence >= 0.45 ? ConfidenceLevel.Medium : ConfidenceLevel.Low).ToString();
}
