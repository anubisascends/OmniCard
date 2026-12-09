namespace OmniCard.Imaging.Grading;

/// <summary>What the surface check found on one face. <see cref="Correlation"/> is how well the reference
/// lined up (below <see cref="GradingThresholds.ReferenceMinCorrelation"/> nothing is measured).</summary>
internal sealed record SurfaceResult(bool Measured, double Wear, double Correlation, IReadOnlyList<GradingDefect> Defects);

/// <summary>A rectangle of the card in millimetres from its top-left corner.</summary>
internal readonly record struct CardArea(double X, double Y, double W, double H);

/// <summary>
/// Surface marks on one face, by difference from a clean image of the same card. Both are resampled onto a
/// millimetre grid of the part of the card the scan shows (the whole card through its outline, or the middle
/// of it for a scanner that crops into the card), lined up by searching small shifts and scales (and a half
/// turn) for the best correlation, and tone-matched with a straight-line fit. What's left after blurring both,
/// minus an allowance near the reference's own strong edges (misregistration shows there first), is
/// marks: scratches, scuffs, creases, stains, print lines. Wear = their area (mm²) +
/// <see cref="GradingThresholds.SurfaceLengthWeight"/> × the longest one's length (mm). The strip along the
/// edges and the corners (which catalog images cut out in white or black) are left to the edge and corner checks.
/// </summary>
internal static class SurfaceAnalyzer
{
    /// <param name="map">Card millimetres (from its top-left) → scan pixels.</param>
    /// <param name="view">The part of the card the scan shows; null = all of it.</param>
    /// <param name="shiftMm">How far off the reference may sit (a crop's position is only roughly known).</param>
    public static SurfaceResult Analyze(GradingRaster scan, Func<double, double, (double X, double Y)> map,
        GradingRaster reference, double cardWmm, double cardHmm, GradedFace face, CardArea? view = null, double shiftMm = 1)
    {
        var area = view ?? new CardArea(0, 0, cardWmm, cardHmm);
        double g = GradingThresholds.SurfaceGridPxPerMm;
        int gw = (int)Math.Round(area.W * g), gh = (int)Math.Round(area.H * g);
        if (gw < 20 || gh < 20) return new SurfaceResult(false, 0, 0, []);
        double CardU(int u) => area.X + (u + 0.5) / g;
        double CardV(int v) => area.Y + (v + 0.5) / g;

        // Compared points: clear of the view's edges and of the card's corners.
        double inset = GradingThresholds.SurfaceInsetMm, corner = GradingThresholds.SurfaceCornerZoneMm;
        var valid = new bool[gw * gh];
        int validCount = 0;
        for (int v = 0; v < gh; v++)
            for (int u = 0; u < gw; u++)
            {
                double cu = CardU(u), cv = CardV(v);
                bool inside = cu >= area.X + inset && cu <= area.X + area.W - inset && cv >= area.Y + inset && cv <= area.Y + area.H - inset;
                bool nearCorner = (cu < corner || cu > cardWmm - corner) && (cv < corner || cv > cardHmm - corner);
                if (inside && !nearCorner) { valid[v * gw + u] = true; validCount++; }
            }
        if (validCount < 400) return new SurfaceResult(false, 0, 0, []);

        var s = new double[gw * gh];
        for (int v = 0; v < gh; v++)
            for (int u = 0; u < gw; u++)
            {
                var (x, y) = map(CardU(u), CardV(v));
                s[v * gw + u] = scan.LumaAt(x, y);
            }

        double refPerMmX = reference.Width / cardWmm, refPerMmY = reference.Height / cardHmm;
        double SampleRef(int u, int v, double sc, double dx, double dy, bool turned)
        {
            double um = (CardU(u) - cardWmm / 2) * sc + cardWmm / 2 + dx;
            double vm = (CardV(v) - cardHmm / 2) * sc + cardHmm / 2 + dy;
            double rx = um * refPerMmX, ry = vm * refPerMmY;
            if (turned) { rx = reference.Width - 1 - rx; ry = reference.Height - 1 - ry; }
            return reference.LumaAt(rx, ry);
        }
        double Ncc(double sc, double dx, double dy, bool turned, int step)
        {
            double n = 0, sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
            for (int v = 0; v < gh; v += step)
                for (int u = 0; u < gw; u += step)
                {
                    if (!valid[v * gw + u]) continue;
                    double a = s[v * gw + u], b = SampleRef(u, v, sc, dx, dy, turned);
                    n++; sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b;
                }
            if (n < 10) return 0;
            double cov = sab / n - sa / n * (sb / n);
            double va = saa / n - sa / n * (sa / n), vb = sbb / n - sb / n * (sb / n);
            return va <= 1e-6 || vb <= 1e-6 ? 0 : cov / Math.Sqrt(va * vb);
        }

        // Coarse search (upright first; upside down only when upright doesn't line up), then a finer one.
        double[] scales = [0.985, 1.0, 1.015];
        double coarseStep = shiftMm <= 1 ? 1.0 / 3 : 0.5;
        (double Sc, double Dx, double Dy, bool Turned, double R) best = (1, 0, 0, false, double.MinValue);
        foreach (bool turned in new[] { false, true })
        {
            if (turned && best.R >= GradingThresholds.ReferenceMinCorrelation) break;
            foreach (double sc in scales)
                for (double dx = -shiftMm; dx <= shiftMm + 0.001; dx += coarseStep)
                    for (double dy = -shiftMm; dy <= shiftMm + 0.001; dy += coarseStep)
                    {
                        double r = Ncc(sc, dx, dy, turned, 4);
                        if (r > best.R) best = (sc, dx, dy, turned, r);
                    }
        }
        var coarse = best;
        double fineStep = coarseStep / 4;
        for (double sc = coarse.Sc - 0.005; sc <= coarse.Sc + 0.0051; sc += 0.005)
            for (double dx = coarse.Dx - coarseStep / 2; dx <= coarse.Dx + coarseStep / 2 + 0.001; dx += fineStep)
                for (double dy = coarse.Dy - coarseStep / 2; dy <= coarse.Dy + coarseStep / 2 + 0.001; dy += fineStep)
                {
                    double r = Ncc(sc, dx, dy, coarse.Turned, 2);
                    if (r > best.R) best = (sc, dx, dy, coarse.Turned, r);
                }
        if (best.R < GradingThresholds.ReferenceMinCorrelation)
            return new SurfaceResult(false, 0, best.R, []);

        var rf = new double[gw * gh];
        for (int v = 0; v < gh; v++)
            for (int u = 0; u < gw; u++)
                rf[v * gw + u] = SampleRef(u, v, best.Sc, best.Dx, best.Dy, best.Turned);
        s = Blur(Blur(s, gw, gh), gw, gh);
        rf = Blur(Blur(rf, gw, gh), gw, gh);

        // Tone match: scan ≈ gain × reference + offset over the compared area.
        double n2 = 0, mx = 0, my = 0, mxx = 0, mxy = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (!valid[i]) continue;
            double x = rf[i], y = s[i];
            n2++; mx += x; my += y; mxx += x * x; mxy += x * y;
        }
        double den = n2 * mxx - mx * mx;
        double gain = Math.Abs(den) < 1e-9 ? 1 : (n2 * mxy - mx * my) / den;
        double offset = (my - gain * mx) / n2;

        var grad = new double[gw * gh];
        for (int v = 1; v < gh - 1; v++)
            for (int u = 1; u < gw - 1; u++)
            {
                int i = v * gw + u;
                double gx = (rf[i + 1] - rf[i - 1]) / 2 * gain, gy = (rf[i + gw] - rf[i - gw]) / 2 * gain;
                grad[i] = Math.Sqrt(gx * gx + gy * gy);
            }
        var diff = new double[gw * gh];
        var compared = new List<double>(validCount);
        for (int v = 2; v < gh - 2; v++)
            for (int u = 2; u < gw - 2; u++)
            {
                int i = v * gw + u;
                if (!valid[i]) continue;
                double localGrad = 0;
                for (int dv = -2; dv <= 2; dv++)
                    for (int du = -2; du <= 2; du++)
                        localGrad = Math.Max(localGrad, grad[i + dv * gw + du]);
                double d = Math.Abs(s[i] - (gain * rf[i] + offset)) - GradingThresholds.SurfaceEdgeAllowance * localGrad;
                diff[i] = d;
                compared.Add(d);
            }
        double median = GradingRaster.Median([.. compared]);
        double mad = GradingRaster.Median(compared.Select(d => Math.Abs(d - median)).ToList());
        double threshold = Math.Max(GradingThresholds.SurfaceMinDiff, median + 6 * 1.4826 * mad);

        // Connected marks.
        var seen = new bool[gw * gh];
        var marks = new List<(int Count, int U0, int V0, int U1, int V1)>();
        var queue = new Queue<int>();
        for (int start = 0; start < diff.Length; start++)
        {
            if (seen[start] || !valid[start] || diff[start] <= threshold) continue;
            seen[start] = true;
            queue.Enqueue(start);
            int count = 0, u0 = start % gw, u1 = u0, v0 = start / gw, v1 = v0;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                count++;
                int cu = i % gw, cv = i / gw;
                u0 = Math.Min(u0, cu); u1 = Math.Max(u1, cu); v0 = Math.Min(v0, cv); v1 = Math.Max(v1, cv);
                foreach (int nb in new[] { cu > 0 ? i - 1 : -1, cu < gw - 1 ? i + 1 : -1, i - gw, i + gw })
                {
                    if (nb < 0 || nb >= diff.Length || seen[nb] || !valid[nb] || diff[nb] <= threshold) continue;
                    seen[nb] = true;
                    queue.Enqueue(nb);
                }
            }
            marks.Add((count, u0, v0, u1, v1));
        }

        double minArea = GradingThresholds.SurfaceMinAreaMm2 * g * g;
        var kept = marks.Where(m => m.Count >= minArea).OrderByDescending(m => m.Count).ToList();
        double markArea = kept.Sum(m => m.Count) / (g * g);
        double longest = kept.Count == 0 ? 0 : kept.Max(m => Math.Sqrt(Math.Pow(m.U1 - m.U0 + 1, 2) + Math.Pow(m.V1 - m.V0 + 1, 2)) / g);
        var defects = kept.Take(12).Select(m =>
        {
            var (x0, y0) = map(area.X + m.U0 / g, area.Y + m.V0 / g);
            var (x1, y1) = map(area.X + (m.U1 + 1) / g, area.Y + (m.V1 + 1) / g);
            return new GradingDefect(GradeAxis.Surface, face, "surface", Math.Round(m.Count / (g * g), 2),
                (int)Math.Min(x0, x1), (int)Math.Min(y0, y1), Math.Max(1, (int)Math.Abs(x1 - x0)), Math.Max(1, (int)Math.Abs(y1 - y0)));
        }).ToList();
        return new SurfaceResult(true, markArea + GradingThresholds.SurfaceLengthWeight * longest, best.R, defects);
    }

    private static double[] Blur(double[] src, int w, int h)
    {
        var tmp = new double[src.Length];
        var dst = new double[src.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int l = Math.Max(0, x - 1), r = Math.Min(w - 1, x + 1);
                tmp[y * w + x] = (src[y * w + l] + src[y * w + x] + src[y * w + r]) / 3;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int t = Math.Max(0, y - 1), b = Math.Min(h - 1, y + 1);
                dst[y * w + x] = (tmp[t * w + x] + tmp[y * w + x] + tmp[b * w + x]) / 3;
            }
        return dst;
    }
}
