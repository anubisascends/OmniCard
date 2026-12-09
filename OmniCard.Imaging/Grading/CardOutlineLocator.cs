using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;

namespace OmniCard.Imaging.Grading;

internal enum CardSide { Top, Right, Bottom, Left }

/// <summary>One side of the card: where its edge was found along every scanline across it, and the straight
/// line fitted through those points. Left/right sides run along y (position = x); top/bottom along x
/// (position = y).</summary>
internal sealed class SideFit
{
    public required CardSide Side { get; init; }
    /// <summary>Edge position (image coordinate across the side) per scanline; NaN where none was found.</summary>
    public required double[] Points { get; init; }
    /// <summary>Line: position = A × s + B.</summary>
    public double A { get; set; }
    public double B { get; set; }
    /// <summary>The card runs off the image on this side (the scanner put the edge flush with the border).</summary>
    public bool AtImageBorder { get; set; }
    /// <summary>Most points came from the weak (light card) fallback.</summary>
    public bool Weak { get; set; }
    /// <summary>Share of the fitted span's found points within 2 px of the line. A side whose points scatter
    /// (a white border on a white background, art mistaken for the edge) can't be judged.</summary>
    public double InlierShare { get; set; }

    /// <summary>Whether this side's edge (and the corners at its ends) can be read for wear: not flush with the
    /// image border (the leading edge on a sheet-fed scan blurs into a shadow there), not found by the weak
    /// fallback, and a straight line that most points agree with.</summary>
    public bool Readable => !AtImageBorder && !Weak && InlierShare >= GradingThresholds.MinInlierShare;

    public double At(double s) => A * s + B;

    /// <summary>+1 when moving inward means a larger coordinate (left, top), else -1.</summary>
    public int Inward => Side is CardSide.Left or CardSide.Top ? 1 : -1;

    /// <summary>The image point <paramref name="depth"/> pixels inward from the fitted line at scanline <paramref name="s"/>.</summary>
    public (double X, double Y) PointAt(double s, double depth)
    {
        double p = At(s) + Inward * depth;
        return Side is CardSide.Left or CardSide.Right ? (p, s) : (s, p);
    }

    /// <summary>How far inward of the fitted line the found edge sits at scanline <paramref name="s"/> (NaN if none found).</summary>
    public double InwardResidual(int s) => double.IsNaN(Points[s]) ? double.NaN : (Points[s] - At(s)) * Inward;
}

/// <summary>Where the card sits in a scan.</summary>
internal sealed class CardOutline
{
    public required SideFit Top { get; init; }
    public required SideFit Right { get; init; }
    public required SideFit Bottom { get; init; }
    public required SideFit Left { get; init; }
    public (double X, double Y) TopLeft { get; init; }
    public (double X, double Y) TopRight { get; init; }
    public (double X, double Y) BottomRight { get; init; }
    public (double X, double Y) BottomLeft { get; init; }
    public double PxPerMmX { get; init; }
    public double PxPerMmY { get; init; }
    public (int R, int G, int B) Background { get; init; }

    public IEnumerable<SideFit> Sides => [Top, Right, Bottom, Left];

    /// <summary>Scanline range of a side between its two corners.</summary>
    public (int From, int To) Span(SideFit side) => side.Side switch
    {
        CardSide.Top => ((int)Math.Ceiling(TopLeft.X), (int)Math.Floor(TopRight.X)),
        CardSide.Bottom => ((int)Math.Ceiling(BottomLeft.X), (int)Math.Floor(BottomRight.X)),
        CardSide.Left => ((int)Math.Ceiling(TopLeft.Y), (int)Math.Floor(BottomLeft.Y)),
        _ => ((int)Math.Ceiling(TopRight.Y), (int)Math.Floor(BottomRight.Y)),
    };

    /// <summary>Pixels per millimetre along a side (left/right sides run along the card's height).</summary>
    public double PxPerMmAlong(SideFit side) => side.Side is CardSide.Left or CardSide.Right ? PxPerMmY : PxPerMmX;

    /// <summary>Pixels per millimetre across a side (inward from it).</summary>
    public double PxPerMmAcross(SideFit side) => side.Side is CardSide.Left or CardSide.Right ? PxPerMmX : PxPerMmY;

    /// <summary>Maps a point on the card (millimetres from its top-left corner) into the image.</summary>
    public (double X, double Y) MapMm(double u, double v, double widthMm, double heightMm)
    {
        double fu = u / widthMm, fv = v / heightMm;
        double topX = TopLeft.X + (TopRight.X - TopLeft.X) * fu, topY = TopLeft.Y + (TopRight.Y - TopLeft.Y) * fu;
        double botX = BottomLeft.X + (BottomRight.X - BottomLeft.X) * fu, botY = BottomLeft.Y + (BottomRight.Y - BottomLeft.Y) * fu;
        return (topX + (botX - topX) * fv, topY + (botY - topY) * fv);
    }
}

/// <summary>
/// Finds the card's four edges in a scan. Each scanline is walked in from the image border until the colour
/// steps sharply away from the background just outside it (the scanner's shadow is a gradual ramp, so it
/// doesn't trigger); light cards that never step that far fall back to the strongest small gradient. A side
/// whose first pixels are already card is flush with the image border. A straight line is fitted through
/// each side's points, ignoring outliers (whitening and nicks are what's left over, and the edge checks
/// read them later), and the four lines' crossings are the card's corners.
/// </summary>
internal static class CardOutlineLocator
{
    public static CardOutline? Locate(GradingRaster img, CardGame game, double? dpi)
    {
        var layout = ScanLayout.For(game);
        var bg = Background(img);
        // Scale before the card is found: the file's dpi, else the card filling the image (as scans do).
        double approxPxPerMm = dpi is { } knownDpi ? knownDpi / 25.4 : img.Width / (layout.CardWidthMm + 2.5);

        var sides = new Dictionary<CardSide, SideFit>();
        foreach (var side in Enum.GetValues<CardSide>())
        {
            var fit = Scan(img, side, bg);
            int len = fit.Points.Length;
            // First pass: the middle 70% of the image, clear of the corners whatever the margin.
            if (!Fit(fit, (int)(len * 0.15), (int)(len * 0.85), approxPxPerMm)) return null;
            sides[side] = fit;
        }

        var (top, right, bottom, left) = (sides[CardSide.Top], sides[CardSide.Right], sides[CardSide.Bottom], sides[CardSide.Left]);
        var corners = Corners(top, right, bottom, left);

        // Scale: from the file's dpi when known, else from the outline itself.
        double widthPx = Dist(corners.TL, corners.TR) / 2 + Dist(corners.BL, corners.BR) / 2;
        double heightPx = Dist(corners.TL, corners.BL) / 2 + Dist(corners.TR, corners.BR) / 2;
        if (widthPx <= 0 || heightPx <= 0) return null;
        if (dpi is { } d)
        {
            double expectW = layout.CardWidthMm * d / 25.4, expectH = layout.CardHeightMm * d / 25.4;
            if (Math.Abs(widthPx / expectW - 1) > GradingThresholds.OutlineSizeTolerance
                || Math.Abs(heightPx / expectH - 1) > GradingThresholds.OutlineSizeTolerance)
                return null;
        }
        else
        {
            double aspect = widthPx / heightPx, expect = layout.CardWidthMm / layout.CardHeightMm;
            if (Math.Abs(aspect / expect - 1) > GradingThresholds.OutlineSizeTolerance) return null;
        }
        double pxPerMmX = widthPx / layout.CardWidthMm, pxPerMmY = heightPx / layout.CardHeightMm;

        // Second pass: refit each side between its corners, clear of the rounded corner zones.
        foreach (var fit in sides.Values)
        {
            double zone = GradingThresholds.CornerZoneMm * (fit.Side is CardSide.Left or CardSide.Right ? pxPerMmY : pxPerMmX);
            var (from, to) = fit.Side switch
            {
                CardSide.Top => (corners.TL.X, corners.TR.X),
                CardSide.Bottom => (corners.BL.X, corners.BR.X),
                CardSide.Left => (corners.TL.Y, corners.BL.Y),
                _ => (corners.TR.Y, corners.BR.Y),
            };
            Fit(fit, (int)Math.Ceiling(from + zone), (int)Math.Floor(to - zone), (pxPerMmX + pxPerMmY) / 2);
        }
        corners = Corners(top, right, bottom, left);

        // A side most of whose points miss its line was never really found (a black border on a black lid,
        // art taken for the edge): everything mapped through this outline would be wrong.
        if (sides.Values.Any(f => !f.AtImageBorder && f.InlierShare < GradingThresholds.MinOutlineInlierShare))
            return null;

        return new CardOutline
        {
            Top = top, Right = right, Bottom = bottom, Left = left,
            TopLeft = corners.TL, TopRight = corners.TR, BottomRight = corners.BR, BottomLeft = corners.BL,
            PxPerMmX = pxPerMmX, PxPerMmY = pxPerMmY, Background = bg,
        };
    }

    /// <summary>The background colour: the median of the image's outer two-pixel ring (at most one side is
    /// card, so the background is the majority).</summary>
    internal static (int R, int G, int B) Background(GradingRaster img)
    {
        var r = new List<double>(); var g = new List<double>(); var b = new List<double>();
        void Add(int x, int y) { var c = img.Rgb(x, y); r.Add(c.R); g.Add(c.G); b.Add(c.B); }
        for (int x = 0; x < img.Width; x += 2) { Add(x, 0); Add(x, 1); Add(x, img.Height - 1); Add(x, img.Height - 2); }
        for (int y = 0; y < img.Height; y += 2) { Add(0, y); Add(1, y); Add(img.Width - 1, y); Add(img.Width - 2, y); }
        return ((int)GradingRaster.Median(r), (int)GradingRaster.Median(g), (int)GradingRaster.Median(b));
    }

    private static SideFit Scan(GradingRaster img, CardSide side, (int R, int G, int B) bg)
    {
        bool vertical = side is CardSide.Left or CardSide.Right;
        int len = vertical ? img.Height : img.Width;
        int across = vertical ? img.Width : img.Height;
        int maxSearch = Math.Max(8, (int)(across * 0.15));
        var points = new double[len];
        int flush = 0, weak = 0, found = 0;

        for (int s = 0; s < len; s++)
        {
            // t counts inward from the image border.
            (int X, int Y) At(int t) => side switch
            {
                CardSide.Left => (t, s),
                CardSide.Right => (img.Width - 1 - t, s),
                CardSide.Top => (s, t),
                _ => (s, img.Height - 1 - t),
            };
            double Position(double t) => side is CardSide.Left or CardSide.Top ? t : across - 1 - t;

            var p0 = At(0);
            if (img.Distance(p0.X, p0.Y, bg) > GradingThresholds.OutlineStep)
            {
                points[s] = Position(0);
                flush++;
                found++;
                continue;
            }

            double hit = double.NaN;
            for (int t = 2; t < maxSearch; t++)
            {
                var a = At(t - 2); var c0 = img.Rgb(a.X, a.Y);
                var a1 = At(t - 3 < 0 ? 0 : t - 3); var c1 = img.Rgb(a1.X, a1.Y);
                var local = ((c0.R + c1.R) / 2, (c0.G + c1.G) / 2, (c0.B + c1.B) / 2);
                var here = At(t); var next = At(t + 1);
                if (img.Distance(here.X, here.Y, local) > GradingThresholds.OutlineStep
                    && img.Distance(next.X, next.Y, local) > GradingThresholds.OutlineStep)
                {
                    hit = t;
                    break;
                }
            }
            if (double.IsNaN(hit))
            {
                // Light card: the strongest luminance step within the search window.
                int best = 0; double bestT = double.NaN;
                for (int t = 2; t < maxSearch; t++)
                {
                    var a = At(t - 1); var c = At(t + 1);
                    int grad = Math.Abs(img.Luma(c.X, c.Y) - img.Luma(a.X, a.Y));
                    if (grad > best) { best = grad; bestT = t; }
                }
                if (best >= GradingThresholds.OutlineWeakStep * 2) { hit = bestT; weak++; }
            }
            points[s] = double.IsNaN(hit) ? double.NaN : Position(hit);
            if (!double.IsNaN(hit)) found++;
        }

        return new SideFit
        {
            Side = side,
            Points = points,
            AtImageBorder = found > 0 && flush > found / 2,
            Weak = found > 0 && weak > found / 2,
        };
    }

    /// <summary>
    /// Straight-line fit over scanlines [from, to] that finds the card's true edge even when much of a side is
    /// worn. Wear only ever moves found points <em>inward</em> (whitening reads as background, a chip is
    /// missing material), so the edge is the outermost line that many points agree on: RANSAC lines through
    /// point pairs are scored by their inliers (within 1.5 px), and among those with at least
    /// <see cref="GradingThresholds.MinEdgeSupport"/> of the best line's support the outermost wins. A least-
    /// squares refit over its inliers gives the final line. <see cref="SideFit.InlierShare"/> counts points on
    /// the line or plausibly inward of it (wear); points outward of it, far inward, or missing count against it.
    /// </summary>
    private static bool Fit(SideFit fit, int from, int to, double pxPerMm)
    {
        from = Math.Max(0, from); to = Math.Min(fit.Points.Length - 1, to);
        var s = new List<double>(); var p = new List<double>();
        for (int i = from; i <= to; i++)
            if (!double.IsNaN(fit.Points[i])) { s.Add(i); p.Add(fit.Points[i]); }
        if (s.Count < Math.Max(10, (to - from + 1) / 5)) return false;

        const double tolerance = 1.5;
        int inward = fit.Inward;
        double mid = (from + to) / 2.0;
        var rng = new Random(s.Count * 31 + from);
        var candidates = new List<(double A, double B, int Support)>();
        for (int iter = 0; iter < 300; iter++)
        {
            int i = rng.Next(s.Count), j = rng.Next(s.Count);
            if (Math.Abs(s[i] - s[j]) < (to - from) * 0.2) continue;
            double a = (p[j] - p[i]) / (s[j] - s[i]);
            if (Math.Abs(a) > 0.1) continue; // a scanned card is never skewed by more than ~6°
            double b = p[i] - a * s[i];
            int support = 0;
            for (int k = 0; k < s.Count; k++)
                if (Math.Abs(p[k] - (a * s[k] + b)) <= tolerance) support++;
            candidates.Add((a, b, support));
        }
        if (candidates.Count == 0) return false;
        int best = candidates.Max(c => c.Support);
        if (best < 5) return false;
        // Outermost = smallest position at the span's middle measured inward.
        var chosen = candidates
            .Where(c => c.Support >= best * GradingThresholds.MinEdgeSupport)
            .MinBy(c => inward * (c.A * mid + c.B));

        double fa = chosen.A, fb = chosen.B;
        for (int iter = 0; iter < 2; iter++)
        {
            double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (int k = 0; k < s.Count; k++)
            {
                if (Math.Abs(p[k] - (fa * s[k] + fb)) > tolerance) continue;
                n++; sx += s[k]; sy += p[k]; sxx += s[k] * s[k]; sxy += s[k] * p[k];
            }
            if (n < 5) break;
            double den = n * sxx - sx * sx;
            fa = Math.Abs(den) < 1e-9 ? 0 : (n * sxy - sx * sy) / den;
            fb = (sy - fa * sx) / n;
        }
        fit.A = fa;
        fit.B = fb;

        double maxWear = GradingThresholds.MaxEdgeWearMm * pxPerMm;
        int span = to - from + 1, explained = 0;
        for (int k = 0; k < s.Count; k++)
        {
            double r = (p[k] - (fa * s[k] + fb)) * inward; // + = inward of the line
            if (r >= -2 && r <= maxWear) explained++;
        }
        fit.InlierShare = (double)explained / span;
        return true;
    }

    private static ((double X, double Y) TL, (double X, double Y) TR, (double X, double Y) BR, (double X, double Y) BL) Corners(
        SideFit top, SideFit right, SideFit bottom, SideFit left)
        => (Cross(left, top), Cross(right, top), Cross(right, bottom), Cross(left, bottom));

    /// <summary>Where a left/right side (x = a·y + b) crosses a top/bottom side (y = c·x + d).</summary>
    private static (double X, double Y) Cross(SideFit vertical, SideFit horizontal)
    {
        double a = vertical.A, b = vertical.B, c = horizontal.A, d = horizontal.B;
        double x = (a * d + b) / (1 - a * c);
        return (x, c * x + d);
    }

    private static double Dist((double X, double Y) p, (double X, double Y) q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));
}
