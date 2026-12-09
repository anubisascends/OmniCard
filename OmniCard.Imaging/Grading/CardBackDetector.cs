using OmniCard.Shared.Cards;

namespace OmniCard.Imaging.Grading;

/// <summary>How closely an image matched a game's card back.</summary>
public sealed record CardBackMatch(bool IsBack, double Correlation, double ColourDifference);

/// <summary>
/// Tells a duplex scan's back apart from card fronts, so it is paired with the front before it instead of
/// being matched. The card (found by its outline, else the middle of the image) and the game's clean back
/// image are shrunk to small colour thumbnails and compared both ways up: a back correlates strongly with
/// the clean back and has nearly the same colours; fronts differ in one or both.
/// </summary>
public static class CardBackDetector
{
    private const int ThumbW = 24, ThumbH = 34;

    public static CardBackMatch Detect(byte[] image, byte[] backReference, CardGame game)
    {
        var scan = GradingRaster.Decode(image);
        var reference = GradingRaster.Decode(backReference);
        return Detect(scan, reference, game);
    }

    internal static CardBackMatch Detect(GradingRaster scan, GradingRaster reference, CardGame game)
    {
        var outline = CardOutlineLocator.Locate(scan, game, null);
        Func<double, double, (double, double)> map = outline is not null
            ? (fu, fv) => outline.MapMm(fu * 100, fv * 100, 100, 100)
            : (fu, fv) => (scan.Width * (0.03 + fu * 0.94), scan.Height * (0.03 + fv * 0.94));
        var a = Thumb((fu, fv) => scan.RgbAt(map(fu, fv).Item1, map(fu, fv).Item2));
        var b = Thumb((fu, fv) => reference.RgbAt(reference.Width * fu, reference.Height * fv));
        var turned = Thumb((fu, fv) => reference.RgbAt(reference.Width * (1 - fu), reference.Height * (1 - fv)));

        var (r1, c1) = Compare(a, b);
        var (r2, c2) = Compare(a, turned);
        var (r, c) = r2 > r1 ? (r2, c2) : (r1, c1);
        return new CardBackMatch(
            r >= GradingThresholds.BackMinCorrelation && c <= GradingThresholds.BackMaxColourDiff,
            Math.Round(r, 3), Math.Round(c, 1));
    }

    /// <summary>A thumbnail sampled over the card's inner 90% (a worn edge shouldn't decide it).</summary>
    private static (double R, double G, double B)[] Thumb(Func<double, double, (double R, double G, double B)> sample)
    {
        var t = new (double R, double G, double B)[ThumbW * ThumbH];
        for (int y = 0; y < ThumbH; y++)
            for (int x = 0; x < ThumbW; x++)
            {
                // Average a 3 × 3 spread of points per cell, so print detail doesn't alias.
                double r = 0, g = 0, b = 0;
                for (int j = 0; j < 3; j++)
                    for (int i = 0; i < 3; i++)
                    {
                        double fu = 0.05 + 0.9 * (x + (i + 0.5) / 3) / ThumbW;
                        double fv = 0.05 + 0.9 * (y + (j + 0.5) / 3) / ThumbH;
                        var c = sample(fu, fv);
                        r += c.R; g += c.G; b += c.B;
                    }
                t[y * ThumbW + x] = (r / 9, g / 9, b / 9);
            }
        return t;
    }

    /// <summary>Luminance correlation and mean per-channel colour difference.</summary>
    private static (double Correlation, double ColourDiff) Compare((double R, double G, double B)[] a, (double R, double G, double B)[] b)
    {
        int n = a.Length;
        double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0, diff = 0;
        for (int i = 0; i < n; i++)
        {
            double la = a[i].R * 0.299 + a[i].G * 0.587 + a[i].B * 0.114;
            double lb = b[i].R * 0.299 + b[i].G * 0.587 + b[i].B * 0.114;
            sa += la; sb += lb; saa += la * la; sbb += lb * lb; sab += la * lb;
            diff += (Math.Abs(a[i].R - b[i].R) + Math.Abs(a[i].G - b[i].G) + Math.Abs(a[i].B - b[i].B)) / 3;
        }
        double cov = sab / n - sa / n * (sb / n);
        double va = saa / n - sa / n * (sa / n), vb = sbb / n - sb / n * (sb / n);
        double r = va <= 1e-6 || vb <= 1e-6 ? 0 : cov / Math.Sqrt(va * vb);
        return (r, diff / n);
    }
}
