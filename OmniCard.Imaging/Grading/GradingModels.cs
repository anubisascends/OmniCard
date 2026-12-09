using OmniCard.Shared.Cards;

namespace OmniCard.Imaging.Grading;

/// <summary>Where a graded image came from, which decides what can be measured and how far to trust it.</summary>
public enum GradingSource
{
    /// <summary>A sheet-fed / flatbed scan with a margin of background around the whole card (Ricoh fi-8170).</summary>
    Flatbed,
    /// <summary>A scan that cuts into the card (Canon RS40): its edges and corners aren't in the image.</summary>
    FlatbedCropped,
    /// <summary>A webcam / phone capture: perspective, glare and uneven light, so never trusted highly.</summary>
    Camera,
}

/// <summary>The four things a grader looks at. Only corners, edges and surface decide a raw card's condition;
/// centering is measured and shown but never lowers it (raw condition scales grade wear, not printing).</summary>
public enum GradeAxis { Centering, Corners, Edges, Surface }

/// <summary>Which side of the card a finding is on.</summary>
public enum GradedFace { Front, Back }

/// <summary>Why an estimate is less complete or less certain than it could be.</summary>
public enum GradingLimitation
{
    /// <summary>The card's outline couldn't be found, so nothing was measured.</summary>
    OutlineNotFound,
    /// <summary>The scanner cut into the card: its edges and corners aren't in the image.</summary>
    CroppedEdges,
    /// <summary>One side of the card touches the image border, so wear right at that edge can be missed.</summary>
    EdgeAtImageBorder,
    /// <summary>A webcam / phone capture.</summary>
    Camera,
    /// <summary>A foil: its holo shift looks like surface marks, so the surface counts for less.</summary>
    Foil,
    /// <summary>No back image: back edges and corners (where whitening shows most) weren't seen.</summary>
    NoBack,
    /// <summary>No usable clean image of the printing to compare the surface against.</summary>
    NoReference,
    /// <summary>Light borders: whitening can't be told apart from the border itself.</summary>
    LowContrastBorder,
    /// <summary>Full-art / borderless face: centering isn't defined.</summary>
    CenteringNotMeasurable,
    /// <summary>Edges read from a borderless front only (no back): art at the edge can look like whitening.</summary>
    BorderlessEdges,
}

/// <summary>Everything the grader needs for one physical card.</summary>
/// <param name="Front">The card front, exactly as uploaded (never the normalized image: normalization paints
/// cut-off edges with the border colour and would hide the wear).</param>
/// <param name="Back">The duplex back, when the scanner sent one.</param>
/// <param name="FrontReference">A clean image of the matched printing (catalog art), for the surface check.</param>
/// <param name="BackReference">The game's clean card-back image.</param>
/// <param name="Dpi">The scan's resolution when the file doesn't say (the scanner profile's default).</param>
public sealed record GradingInput(
    byte[] Front,
    CardGame Game,
    GradingSource Source = GradingSource.Flatbed,
    bool IsFoil = false,
    byte[]? Back = null,
    byte[]? FrontReference = null,
    byte[]? BackReference = null,
    double? Dpi = null);

/// <summary>One measured axis. <see cref="Score"/> runs 100 (pristine) → 0; <see cref="Wear"/> is the raw
/// measurement the thresholds act on (units depend on the axis, see <see cref="GradingThresholds"/>).</summary>
public sealed record AxisGrade(GradeAxis Axis, bool Measured, double Score, string? Condition, double Wear);

/// <summary>A spot the grader counted against the card, in the source image's pixels.</summary>
/// <param name="Where">Which edge or corner ("top", "top-left") or "surface".</param>
/// <param name="Size">Size in millimetres (length along an edge, square mm for a surface mark).</param>
public sealed record GradingDefect(GradeAxis Axis, GradedFace Face, string Where, double Size, int X, int Y, int Width, int Height);

/// <summary>Centering as border shares, e.g. 55/45: the left (top) border's share of left + right
/// (top + bottom), in percent.</summary>
public sealed record CenteringRatio(double LeftRight, double TopBottom);

/// <summary>The estimate for one card.</summary>
public sealed record ConditionEstimate
{
    /// <summary>NM / LP / MP / HP / DMG, or null when nothing could be measured.</summary>
    public string? Condition { get; init; }
    /// <summary>0–1: how much the estimate can be trusted (what was measured, the image source, how close the
    /// card sits to a threshold).</summary>
    public double Confidence { get; init; }
    public ConfidenceLevel ConfidenceLevel => Confidence >= 0.7 ? ConfidenceLevel.High
        : Confidence >= 0.45 ? ConfidenceLevel.Medium : ConfidenceLevel.Low;
    public required IReadOnlyList<AxisGrade> Axes { get; init; }
    public CenteringRatio? FrontCentering { get; init; }
    public CenteringRatio? BackCentering { get; init; }
    public IReadOnlyList<GradingDefect> Defects { get; init; } = [];
    public IReadOnlyList<GradingLimitation> Limitations { get; init; } = [];
    /// <summary>Bumped whenever thresholds or measurements change, so stored estimates can be told apart.</summary>
    public int GraderVersion { get; init; } = ConditionGrader.Version;

    public AxisGrade Axis(GradeAxis axis) => Axes.First(a => a.Axis == axis);
}

public enum ConfidenceLevel { Low, Medium, High }

/// <summary>The condition scale, best first. Codes are the app's stored condition codes.</summary>
public static class ConditionScale
{
    public static readonly string[] Codes = ["NM", "LP", "MP", "HP", "DMG"];

    public static int IndexOf(string? code) =>
        code is null ? -1 : Array.FindIndex(Codes, c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase));
}
