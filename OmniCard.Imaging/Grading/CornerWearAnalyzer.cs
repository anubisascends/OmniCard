using OmniCard.Shared.Cards;

namespace OmniCard.Imaging.Grading;

/// <summary>What the corner check found on one face. <see cref="Wear"/> is summed over the four corners
/// (scaled up when one couldn't be read).</summary>
internal sealed record CornerResult(bool Measured, double Wear, int MeasuredCorners, IReadOnlyList<CornerMeasure> Corners, IReadOnlyList<GradingDefect> Defects);

/// <summary>One corner: the largest extra distance (mm) a ray travelled past where a new corner has material,
/// the share of rays whose first stretch of card is whitened, the radius that best fits the rays, and the
/// wear these add up to.</summary>
internal sealed record CornerMeasure(string Name, double ExtraMm, double Whitening, double RadiusMm, double Wear);

/// <summary>
/// Corner wear on one face. From each corner point (where two fitted sides cross), rays fan into the card;
/// on a new card each ray meets material where a rounded corner of the game's radius says it should, and a
/// worn corner meets it later (rounded off, chipped or bent away). Wear per corner = the largest extra
/// distance (mm) + <see cref="GradingThresholds.CornerWhiteningWeight"/> × the share of rays whose first
/// stretch of card is whitened. A corner is only read when both sides that place it are readable.
/// </summary>
internal static class CornerWearAnalyzer
{
    private static readonly double[] RayAngles = [15, 25, 35, 45, 55, 65, 75];

    public static CornerResult Analyze(GradingRaster img, CardOutline outline, CardGame game, GradedFace face)
    {
        double radiusMm = GradingThresholds.CornerRadiusMm(game);
        double pxPerMm = (outline.PxPerMmX + outline.PxPerMmY) / 2;
        var corners = new (string Name, (double X, double Y) P, int Sx, int Sy, SideFit A, SideFit B)[]
        {
            ("top-left", outline.TopLeft, 1, 1, outline.Top, outline.Left),
            ("top-right", outline.TopRight, -1, 1, outline.Top, outline.Right),
            ("bottom-right", outline.BottomRight, -1, -1, outline.Bottom, outline.Right),
            ("bottom-left", outline.BottomLeft, 1, -1, outline.Bottom, outline.Left),
        };

        var measures = new List<CornerMeasure>();
        var defects = new List<GradingDefect>();
        foreach (var (name, p, sx, sy, sideA, sideB) in corners)
        {
            if (!sideA.Readable || !sideB.Readable) continue;
            if (p.X < -2 || p.Y < -2 || p.X > img.Width + 1 || p.Y > img.Height + 1) continue;
            if (Measure(img, name, p, sx, sy, radiusMm, pxPerMm) is not { } m) continue;
            measures.Add(m);
            if (m.Wear >= 0.15)
            {
                int size = (int)Math.Round(radiusMm * 1.6 * pxPerMm);
                int x = sx > 0 ? (int)p.X : (int)p.X - size, y = sy > 0 ? (int)p.Y : (int)p.Y - size;
                defects.Add(new GradingDefect(GradeAxis.Corners, face, name, Math.Round(m.Wear, 2), x, y, size, size));
            }
        }
        if (measures.Count == 0) return new CornerResult(false, 0, 0, measures, defects);
        return new CornerResult(true, measures.Sum(m => m.Wear) * 4 / measures.Count, measures.Count, measures, defects);
    }

    /// <summary>One corner, or null when it can't be read (no contrast with the background, or the card already
    /// starts at the corner point: cut off by the image). Card and background are told apart halfway between
    /// the background just outside the corner and the card just inside it, so the scanner's shadow strip along
    /// a side (darker than the open background) isn't taken for card.</summary>
    private static CornerMeasure? Measure(GradingRaster img, string name, (double X, double Y) p, int sx, int sy,
        double radiusMm, double pxPerMm)
    {
        double r = radiusMm * pxPerMm;
        double maxT = r * 2.5;
        double bandPx = GradingThresholds.EdgeBandMm * pxPerMm;
        double refFrom = GradingThresholds.EdgeReferenceFromMm * pxPerMm, refTo = GradingThresholds.EdgeReferenceToMm * pxPerMm;
        int wornPx = Math.Max(2, (int)Math.Ceiling(GradingThresholds.WornDepthMm * pxPerMm));

        var bg = img.RgbAt(p.X - sx * 1.5, p.Y - sy * 1.5);
        double t45 = r * (Math.Sqrt(2) - 1);
        double inside = t45 + 1.2 * pxPerMm;
        var card = img.RgbAt(p.X + sx * inside / Math.Sqrt(2), p.Y + sy * inside / Math.Sqrt(2));
        double contrast = Math.Abs(card.R - bg.R) + Math.Abs(card.G - bg.G) + Math.Abs(card.B - bg.B);
        if (contrast < 2 * GradingThresholds.OutlineStep) return null;
        double half = contrast / 2;

        bool IsCard(double x, double y)
        {
            var c = img.RgbAt(x, y);
            return Math.Abs(c.R - bg.R) + Math.Abs(c.G - bg.G) + Math.Abs(c.B - bg.B) > half;
        }

        // The corner point itself must be background (the rounded corner leaves a gap there).
        if (IsCard(p.X + sx * 0.5, p.Y + sy * 0.5)) return null;

        double worstExtra = 0, fitNum = 0, fitDen = 0;
        int rays = 0, whitenedRays = 0;
        foreach (double deg in RayAngles)
        {
            double th = deg * Math.PI / 180, c = Math.Cos(th), s = Math.Sin(th);
            double k = c + s;
            double shape = k - Math.Sqrt(k * k - 1); // distance to a unit-radius corner's arc along this ray
            double expected = r * shape;
            double dx = sx * c, dy = sy * s;
            double hit = double.NaN;
            for (double t = 0; t <= maxT; t += 0.5)
            {
                if (IsCard(p.X + dx * t, p.Y + dy * t) && IsCard(p.X + dx * (t + 1), p.Y + dy * (t + 1)))
                {
                    hit = t;
                    break;
                }
            }
            rays++;
            if (double.IsNaN(hit))
            {
                worstExtra = Math.Max(worstExtra, (maxT - expected) / pxPerMm);
                whitenedRays++;
                continue;
            }
            worstExtra = Math.Max(worstExtra, (hit - expected) / pxPerMm);
            fitNum += hit * shape;
            fitDen += shape * shape;

            // Whitening: the first stretch of card along the ray, against the card a little deeper in.
            double refSum = 0; int refN = 0;
            for (double t = hit + refFrom; t <= hit + refTo; t += 1) { refSum += img.LumaAt(p.X + dx * t, p.Y + dy * t); refN++; }
            double reference = refSum / Math.Max(1, refN);
            if (reference > GradingThresholds.LightBorderLuma) continue;
            int whitened = 0;
            for (double t = hit + 1; t <= hit + bandPx; t += 1)
                if (EdgeWearAnalyzer.IsWhitened(img, p.X + dx * t, p.Y + dy * t, reference)) whitened++;
            if (whitened >= wornPx) whitenedRays++;
        }
        double whitening = (double)whitenedRays / rays;
        double extra = Math.Max(0, worstExtra);
        double radius = fitDen > 0 ? fitNum / fitDen / pxPerMm : double.NaN;
        return new CornerMeasure(name, Math.Round(extra, 3), Math.Round(whitening, 3), Math.Round(radius, 3),
            extra + GradingThresholds.CornerWhiteningWeight * whitening);
    }
}
