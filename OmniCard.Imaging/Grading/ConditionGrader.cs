using OmniCard.Imaging.Scanning;

namespace OmniCard.Imaging.Grading;

/// <summary>
/// Estimates a raw card's condition (NM / LP / MP / HP / DMG) from its scan: corners, edges and surface on
/// the front and, when the scanner sent one, the back. Each is turned into a condition by
/// <see cref="GradingThresholds"/>, and the card takes the worst of them, as graders do (the worst flaw
/// limits the card). Centering is measured and reported but never lowers a raw card's condition.
/// The result is an estimate: <see cref="ConditionEstimate.Confidence"/> says how far to trust it, and
/// <see cref="ConditionEstimate.Limitations"/> why not more.
/// </summary>
public static class ConditionGrader
{
    /// <summary>Bump whenever a threshold or a measurement changes.</summary>
    public const int Version = 1;

    private static readonly GradeAxis[] WearAxes = [GradeAxis.Corners, GradeAxis.Edges, GradeAxis.Surface];

    public static ConditionEstimate Grade(GradingInput input)
    {
        var limitations = new List<GradingLimitation>();
        var defects = new List<GradingDefect>();
        var layout = ScanLayout.For(input.Game);
        if (input.Source == GradingSource.Camera) limitations.Add(GradingLimitation.Camera);
        if (input.Source == GradingSource.FlatbedCropped) limitations.Add(GradingLimitation.CroppedEdges);
        if (input.IsFoil) limitations.Add(GradingLimitation.Foil);
        if (input.Back is null) limitations.Add(GradingLimitation.NoBack);

        var front = Face(input.Front, input.FrontReference, GradedFace.Front, input, layout, limitations, defects);
        var back = input.Back is null ? null : Face(input.Back, input.BackReference, GradedFace.Back, input, layout, limitations, defects);

        if (input.Source != GradingSource.FlatbedCropped && front.Outline is null && back?.Outline is null)
            limitations.Add(GradingLimitation.OutlineNotFound);
        if (front.Surface is null && (back is null || back.Surface is null)) limitations.Add(GradingLimitation.NoReference);

        // A borderless front's edges are art, where whitening can't be told from print: with a back to read
        // them from, the front's edges don't count.
        bool frontBorderless = front.Outline is not null && front.Centering is null;
        bool useFrontEdges = !(frontBorderless && back?.Edges is { Measured: true });
        if (!useFrontEdges) defects.RemoveAll(d => d.Axis == GradeAxis.Edges && d.Face == GradedFace.Front);

        // Each wear axis: the worse face.
        double? edgeWear = Worst(useFrontEdges && front.Edges is { Measured: true } e1 ? e1.Wear : null, back?.Edges is { Measured: true } e2 ? e2.Wear : null);
        double? cornerWear = Worst(front.Corners is { Measured: true } c1 ? c1.Wear : null, back?.Corners is { Measured: true } c2 ? c2.Wear : null);
        double? frontSurface = front.Surface is { Measured: true } s1 ? s1.Wear * (input.IsFoil ? GradingThresholds.FoilSurfaceWeight : 1) : null;
        double? surfaceWear = Worst(frontSurface, back?.Surface is { Measured: true } s2 ? s2.Wear : null);
        bool lowContrast = (front.Edges?.LowContrast ?? false) && (back?.Edges is null || back.Edges.LowContrast);
        if (lowContrast) limitations.Add(GradingLimitation.LowContrastBorder);

        var axes = new List<AxisGrade>
        {
            Centering(front.Centering),
            Axis(GradeAxis.Corners, cornerWear, GradingThresholds.CornerBounds),
            Axis(GradeAxis.Edges, edgeWear, GradingThresholds.EdgeBounds),
            Axis(GradeAxis.Surface, surfaceWear, GradingThresholds.SurfaceBounds),
        };
        if (frontBorderless) limitations.Add(GradingLimitation.CenteringNotMeasurable);
        if (frontBorderless && back is null && edgeWear is not null) limitations.Add(GradingLimitation.BorderlessEdges);

        var wear = axes.Where(a => a.Measured && WearAxes.Contains(a.Axis)).ToList();
        string? condition = wear.Count == 0
            ? null
            : ConditionScale.Codes[wear.Max(a => ConditionScale.IndexOf(a.Condition))];

        return new ConditionEstimate
        {
            Condition = condition,
            Confidence = condition is null ? 0 : Confidence(input, wear, limitations),
            Axes = axes,
            FrontCentering = front.Centering,
            BackCentering = back?.Centering,
            Defects = defects,
            Limitations = limitations.Distinct().ToList(),
        };
    }

    private sealed record FaceResult(CardOutline? Outline, EdgeResult? Edges, CornerResult? Corners, SurfaceResult? Surface, CenteringRatio? Centering);

    private static FaceResult Face(byte[] bytes, byte[]? referenceBytes, GradedFace face, GradingInput input, ScanLayout layout,
        List<GradingLimitation> limitations, List<GradingDefect> defects)
    {
        GradingRaster img;
        try { img = GradingRaster.Decode(bytes); }
        catch (ArgumentException) { return new FaceResult(null, null, null, null, null); }

        double? dpi = input.Source == GradingSource.Camera ? null : ImageResolution.Read(bytes)?.X ?? input.Dpi;
        GradingRaster? reference = null;
        if (referenceBytes is not null)
        {
            try { reference = GradingRaster.Decode(referenceBytes); }
            catch (ArgumentException) { }
        }

        CardOutline? outline = null;
        EdgeResult? edges = null;
        CornerResult? corners = null;
        CenteringRatio? centering = null;
        Func<double, double, (double X, double Y)>? map = null;
        CardArea? view = null;
        double shiftMm = 1;

        if (input.Source != GradingSource.FlatbedCropped)
        {
            outline = CardOutlineLocator.Locate(img, input.Game, dpi);
            if (outline is not null)
            {
                if (outline.Sides.Any(s => s.AtImageBorder)) limitations.Add(GradingLimitation.EdgeAtImageBorder);
                edges = EdgeWearAnalyzer.Analyze(img, outline, face);
                corners = CornerWearAnalyzer.Analyze(img, outline, input.Game, face);
                centering = CenteringMeasurer.Measure(img, outline);
                defects.AddRange(edges.Defects);
                defects.AddRange(corners.Defects);
                var o = outline;
                map = (u, v) => o.MapMm(u, v, layout.CardWidthMm, layout.CardHeightMm);
            }
        }
        else if (dpi is { } d)
        {
            // The scan shows the middle of the card, at its dpi: compare that part only, letting the reference
            // search a wider shift (where the scanner cut isn't known exactly).
            double pxPerMm = d / 25.4;
            double w = Math.Min(layout.CardWidthMm, img.Width / pxPerMm), h = Math.Min(layout.CardHeightMm, img.Height / pxPerMm);
            var area = new CardArea((layout.CardWidthMm - w) / 2, (layout.CardHeightMm - h) / 2, w, h);
            view = area;
            map = (u, v) => ((u - area.X) * pxPerMm, (v - area.Y) * pxPerMm);
            shiftMm = 3;
        }

        SurfaceResult? surface = null;
        if (map is not null && reference is not null)
        {
            surface = SurfaceAnalyzer.Analyze(img, map, reference, layout.CardWidthMm, layout.CardHeightMm, face, view, shiftMm);
            if (surface.Measured) defects.AddRange(surface.Defects);
            else surface = null;
        }
        return new FaceResult(outline, edges, corners, surface, centering);
    }

    private static double? Worst(double? a, double? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    private static AxisGrade Axis(GradeAxis axis, double? wear, double[] bounds)
    {
        if (wear is not { } w) return new AxisGrade(axis, false, 0, null, 0);
        int index = bounds.Count(b => w >= b);
        return new AxisGrade(axis, true, Math.Round(Score(w, bounds), 1), ConditionScale.Codes[index], Math.Round(w, 4));
    }

    /// <summary>100 at no wear, <see cref="GradingThresholds.ScoreAtBounds"/> at each boundary, 0 at twice the last.</summary>
    internal static double Score(double wear, double[] bounds)
    {
        var at = GradingThresholds.ScoreAtBounds;
        double prevWear = 0, prevScore = 100;
        for (int i = 0; i < bounds.Length; i++)
        {
            if (wear <= bounds[i])
                return prevScore - (prevScore - at[i]) * (wear - prevWear) / (bounds[i] - prevWear);
            prevWear = bounds[i];
            prevScore = at[i];
        }
        double end = bounds[^1] * 2;
        return wear >= end ? 0 : prevScore * (1 - (wear - prevWear) / (end - prevWear));
    }

    /// <summary>Centering as a share: the further the worse border sits from 50/50, the lower the score
    /// (60/40 → 80, 75/25 → 50). Never a condition.</summary>
    private static AxisGrade Centering(CenteringRatio? ratio)
    {
        if (ratio is null) return new AxisGrade(GradeAxis.Centering, false, 0, null, 0);
        double off = new[] { ratio.LeftRight, ratio.TopBottom }.Where(v => !double.IsNaN(v)).Select(v => Math.Abs(v - 50)).DefaultIfEmpty(0).Max();
        return new AxisGrade(GradeAxis.Centering, true, Math.Round(Math.Max(0, 100 - 2 * off), 1), null, Math.Round(off, 1));
    }

    private static double Confidence(GradingInput input, List<AxisGrade> wear, List<GradingLimitation> limitations)
    {
        double c = 1.0;
        c -= 0.2 * (WearAxes.Length - wear.Count);
        if (limitations.Contains(GradingLimitation.NoBack)) c -= 0.2;
        if (limitations.Contains(GradingLimitation.EdgeAtImageBorder)) c -= 0.05;
        if (limitations.Contains(GradingLimitation.LowContrastBorder)) c -= 0.1;
        if (limitations.Contains(GradingLimitation.BorderlessEdges)) c -= 0.1;
        if (limitations.Contains(GradingLimitation.CroppedEdges)) c -= 0.15;
        if (input.IsFoil) c -= 0.05;

        // A card sitting right on a boundary could as easily be the next condition.
        var deciding = wear.MaxBy(a => ConditionScale.IndexOf(a.Condition))!;
        var bounds = deciding.Axis switch
        {
            GradeAxis.Corners => GradingThresholds.CornerBounds,
            GradeAxis.Edges => GradingThresholds.EdgeBounds,
            _ => GradingThresholds.SurfaceBounds,
        };
        if (bounds.Any(b => Math.Abs(deciding.Wear - b) <= b * 0.15)) c -= 0.1;

        if (input.Source == GradingSource.Camera) c = Math.Min(c, 0.4);
        return Math.Round(Math.Clamp(c, 0.05, 1.0), 2);
    }
}
