namespace OmniCard.Imaging.Grading;

/// <summary>
/// Border widths on one face: along the middle of each side, from the edge inward until the colour leaves
/// the border's own colour for good. A side whose widths disagree from scanline to scanline (art running to
/// the edge), or that is thinner than <see cref="GradingThresholds.MinBorderMm"/> or wider than
/// <see cref="GradingThresholds.MaxBorderShare"/> of the card, has no border to centre. Informational only.
/// </summary>
internal static class CenteringMeasurer
{
    public static CenteringRatio? Measure(GradingRaster img, CardOutline outline)
    {
        var w = outline.Sides.ToDictionary(s => s.Side, s => Width(img, outline, s));
        double? lr = Ratio(w[CardSide.Left], w[CardSide.Right]);
        double? tb = Ratio(w[CardSide.Top], w[CardSide.Bottom]);
        return lr is null && tb is null ? null : new CenteringRatio(lr ?? double.NaN, tb ?? double.NaN);
    }

    private static double? Ratio(double? a, double? b) =>
        a is { } x && b is { } y && x + y > 0 ? Math.Round(100 * x / (x + y), 1) : null;

    /// <summary>The border's width in mm on one side, or null when it has none.</summary>
    private static double? Width(GradingRaster img, CardOutline outline, SideFit side)
    {
        double across = outline.PxPerMmAcross(side);
        var (from, to) = outline.Span(side);
        int len = to - from;
        if (len < 20) return null;
        int start = from + len / 5, end = to - len / 5;
        double cardAcross = side.Side is CardSide.Left or CardSide.Right
            ? (outline.TopRight.X - outline.TopLeft.X)
            : (outline.BottomLeft.Y - outline.TopLeft.Y);
        double maxDepth = GradingThresholds.MaxBorderShare * Math.Abs(cardAcross);
        int step = Math.Max(1, (end - start) / 60);
        int persist = Math.Max(3, (int)(0.25 * across));

        var widths = new List<double>();
        int tried = 0;
        for (int s = start; s <= end; s += step)
        {
            tried++;
            // The border colour: 0.4–0.6 mm in (past any edge wear).
            double r = 0, g = 0, b = 0; int n = 0;
            for (double d = 0.4 * across; d <= 0.6 * across; d += 1)
            {
                var (x, y) = side.PointAt(s, d);
                var c = img.RgbAt(x, y);
                r += c.R; g += c.G; b += c.B; n++;
            }
            r /= n; g /= n; b /= n;
            int run = 0;
            for (double d = 0.6 * across; d <= maxDepth; d += 1)
            {
                var (x, y) = side.PointAt(s, d);
                var c = img.RgbAt(x, y);
                bool off = Math.Abs(c.R - r) + Math.Abs(c.G - g) + Math.Abs(c.B - b) > GradingThresholds.OutlineStep;
                run = off ? run + 1 : 0;
                if (run >= persist)
                {
                    widths.Add((d - persist + 1) / across);
                    break;
                }
            }
        }
        if (widths.Count < tried / 2) return null;
        var sorted = widths.OrderBy(v => v).ToList();
        double q1 = sorted[sorted.Count / 4], q3 = sorted[sorted.Count * 3 / 4];
        if (q3 - q1 > 0.4) return null;
        double median = GradingRaster.Median(sorted);
        return median < GradingThresholds.MinBorderMm ? null : median;
    }
}
