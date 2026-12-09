namespace OmniCard.Imaging.Grading;

/// <summary>What the edge check found on one face.</summary>
internal sealed record EdgeResult(bool Measured, double Wear, int Nicks, bool LowContrast, bool SkippedSides, IReadOnlyList<GradingDefect> Defects);

/// <summary>
/// Edge wear on one face: along each side (clear of the corners), a thin band just inside the fitted edge is
/// compared with the border's own colour a little deeper in. Pixels much lighter than the border are
/// whitening; the found edge sitting well inside its straight line is missing material (a nick or chip).
/// Points whose border is light or busy (art running to the edge) can't show whitening and aren't counted.
/// Wear = share of the measured perimeter that is worn + <see cref="GradingThresholds.NickWeight"/> per nick.
/// </summary>
internal static class EdgeWearAnalyzer
{
    private static readonly Dictionary<CardSide, string> Names = new()
    {
        [CardSide.Top] = "top", [CardSide.Right] = "right", [CardSide.Bottom] = "bottom", [CardSide.Left] = "left",
    };

    /// <summary>Whitening is exposed card stock: much lighter than the border, pale and nearly colourless
    /// (bright printed art is saturated).</summary>
    internal static bool IsWhitened(GradingRaster img, double x, double y, double borderLuma)
    {
        var (r, g, b) = img.RgbAt(x, y);
        double luma = r * 0.299 + g * 0.587 + b * 0.114;
        double chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        return luma - borderLuma > GradingThresholds.WhiteningLift
            && luma >= GradingThresholds.WhiteningMinLuma
            && chroma <= GradingThresholds.WhiteningMaxChroma;
    }

    public static EdgeResult Analyze(GradingRaster img, CardOutline outline, GradedFace face)
    {
        int measured = 0, worn = 0, nicks = 0, lightPoints = 0, scanned = 0, unreadable = 0;
        var defects = new List<GradingDefect>();

        foreach (var side in outline.Sides)
        {
            double across = outline.PxPerMmAcross(side), along = outline.PxPerMmAlong(side);
            var (spanFrom, spanTo) = outline.Span(side);
            int zone = (int)Math.Ceiling(GradingThresholds.CornerZoneMm * along);
            int from = Math.Max(0, spanFrom + zone), to = Math.Min(side.Points.Length - 1, spanTo - zone);
            if (to - from < 10) continue;
            if (!side.Readable)
            {
                unreadable++;
                continue;
            }

            int n = to - from + 1;
            var refLuma = new double[n];
            var refSpread = new double[n];
            double refFrom = GradingThresholds.EdgeReferenceFromMm * across, refTo = GradingThresholds.EdgeReferenceToMm * across;
            // Flatness is judged from the end of the band to the end of the reference: a border keeps its
            // colour there, art running to the edge usually doesn't.
            double flatFrom = GradingThresholds.EdgeBandMm * across;
            for (int i = 0; i < n; i++)
            {
                double sum = 0; int count = 0;
                for (double d = refFrom; d <= refTo; d += 1)
                {
                    var (x, y) = side.PointAt(from + i, d);
                    sum += img.LumaAt(x, y); count++;
                }
                refLuma[i] = sum / count;
                double sumSq = 0; int flatN = 0;
                for (double d = flatFrom; d <= refTo; d += 1)
                {
                    var (x, y) = side.PointAt(from + i, d);
                    double dl = img.LumaAt(x, y) - refLuma[i];
                    sumSq += dl * dl; flatN++;
                }
                refSpread[i] = Math.Sqrt(sumSq / Math.Max(1, flatN));
            }

            // The border colour each point is judged against: the median over ±1.5 mm along the side, so a
            // single dark or light print detail doesn't move it.
            int window = Math.Max(3, (int)(1.5 * along));
            var smoothRef = new double[n];
            var smoothSpread = new double[n];
            for (int i = 0; i < n; i++)
            {
                var vals = new List<double>(); var spreads = new List<double>();
                for (int j = Math.Max(0, i - window); j <= Math.Min(n - 1, i + window); j += 2) { vals.Add(refLuma[j]); spreads.Add(refLuma[j]); }
                smoothRef[i] = GradingRaster.Median(vals);
                // The border is busy when the reference itself swings along the side (art) or across (texture).
                double mean = spreads.Average();
                smoothSpread[i] = Math.Max(refSpread[i], Math.Sqrt(spreads.Average(v => (v - mean) * (v - mean))));
            }

            int wornPx = Math.Max(2, (int)Math.Ceiling(GradingThresholds.WornDepthMm * across));
            double bandEnd = GradingThresholds.EdgeBandMm * across;
            double nickPx = GradingThresholds.NickDepthMm * across;
            var flags = new bool[n];
            var nickFlags = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int s = from + i;
                scanned++;
                bool nick = side.InwardResidual(s) > nickPx;
                bool uniform = smoothSpread[i] <= GradingThresholds.BorderUniformity;
                bool light = smoothRef[i] > GradingThresholds.LightBorderLuma;
                if (light) lightPoints++;
                // A light or busy border can't show whitening, and its edge against the background is too faint
                // to place reliably, so a "nick" found there is usually art taken for the edge.
                if (!uniform || light) continue;
                measured++;
                int whitened = 0;
                for (double d = 1; d <= bandEnd; d += 1)
                {
                    var (x, y) = side.PointAt(s, d);
                    if (IsWhitened(img, x, y, smoothRef[i])) whitened++;
                }
                if (whitened >= wornPx || nick)
                {
                    flags[i] = true;
                    nickFlags[i] = nick;
                }
            }

            // Runs of worn points (gaps of up to 2 scanlines bridged) become defects; a run with a nick is one
            // nick. Runs shorter than MinRunMm are scanner noise and don't count.
            int run = -1, gap = 0;
            bool runNick = false;
            int minRun = Math.Max(2, (int)Math.Ceiling(GradingThresholds.MinRunMm * along));
            void Close(int end)
            {
                if (run < 0) return;
                int len = end - run + 1;
                if (len < minRun) { run = -1; runNick = false; return; }
                double lenMm = len / along;
                worn += len;
                if (runNick) nicks++;
                var (x0, y0) = side.PointAt(from + run, 0);
                var (x1, y1) = side.PointAt(from + end, bandEnd);
                int left = (int)Math.Min(x0, x1), top = (int)Math.Min(y0, y1);
                defects.Add(new GradingDefect(GradeAxis.Edges, face, Names[side.Side], Math.Round(lenMm, 2),
                    left, top, Math.Max(1, (int)Math.Abs(x1 - x0)), Math.Max(1, (int)Math.Abs(y1 - y0))));
                run = -1; runNick = false;
            }
            for (int i = 0; i < n; i++)
            {
                if (flags[i])
                {
                    if (run < 0) run = i;
                    runNick |= nickFlags[i];
                    gap = 0;
                }
                else if (run >= 0 && ++gap > 2)
                {
                    Close(i - gap);
                    gap = 0;
                }
            }
            if (run >= 0) Close(n - 1 - gap);
        }

        bool ok = scanned > 0 && measured >= scanned * 0.3;
        double wear = measured == 0 ? 0 : (double)worn / measured + GradingThresholds.NickWeight * nicks;
        return new EdgeResult(ok, wear, nicks, scanned > 0 && lightPoints > scanned / 2, unreadable > 0, defects);
    }
}
