using SkiaSharp;

namespace OmniCard.Imaging;

/// <summary>
/// Tells a Final Fantasy TCG Premium foil from a plain print by comparing the scan with the matched card's
/// catalog art (TCGplayer's image, a clean render with no foil). Measured on a 988-card fi-8170 batch:
/// <list type="bullet">
/// <item>A foil scans <b>darker</b> than its art: the metal under the ink throws the scanner's lamp away from
/// the sensor. A plain card scans about 25 levels brighter than TCGplayer's image, a foil about level with it
/// (<see cref="FoilEvidence.Brightness"/>).</item>
/// <item>A foil <b>sparkles</b>: a grain of bright, coloured specks over the whole card, strongest where the art
/// itself is smooth. It is measured only where the catalog art is flat, so busy art and halftone grain don't
/// count (<see cref="FoilEvidence.Sparkle"/>).</item>
/// </list>
/// A colour-speckle measure alone misses the dark foils (green sparkle on green art) and catches busy plain art;
/// the two together called 86 of 88 foils foil and none of 897 plain cards (6 were left undecided). The scan must be in the
/// reference layout and tone (<c>ScanNormalizer</c>): a phone or webcam photo's brightness depends on the room,
/// so captures aren't judged.
/// </summary>
public static class FinalFantasyFoilDetector
{
    /// <summary>Both images are compared at this size (portrait card, the reference scan's aspect).</summary>
    public const int Width = 400, Height = 556;

    // Logistic weights over the evidence, fitted on the batch above (see the class summary).
    internal const double BrightnessWeight = -0.179, SparkleWeight = 0.7175, Bias = -1.339;

    /// <summary>A score above this is a foil. The most foil-like plain card of the fitting batch scored -1.76,
    /// the faintest foil it called -0.74.</summary>
    public const double FoilAbove = -1.2;

    /// <summary>A score below this is a plain card; between the two it is left to the scan's foil setting.</summary>
    public const double PlainBelow = -2.5;

    // The card's inside, past the rounded corners and the bed margin the reference layout keeps.
    private const double MarginX = 0.05, MarginY = 0.04;

    // Catalog art whose 9×9 neighbourhood varies less than this (luminance standard deviation) is "flat".
    private const double FlatStdDev = 3.0;

    // Fewer flat pixels than this (a busy full art) → the flattest quarter of the card instead.
    private const int MinFlatPixels = 2000;

    /// <summary>Foil (true), plain (false) or can't tell (null) for a scan and its card's catalog art.</summary>
    public static bool? Detect(SKBitmap scan, SKBitmap catalogArt) => Decide(Measure(scan, catalogArt));

    /// <summary>The verdict for <paramref name="evidence"/>: foil above <see cref="FoilAbove"/>, plain below
    /// <see cref="PlainBelow"/>, else null.</summary>
    public static bool? Decide(FoilEvidence evidence) =>
        evidence.Score > FoilAbove ? true : evidence.Score < PlainBelow ? false : null;

    /// <summary>Measures how much brighter the scan is than its catalog art and how much it sparkles where the
    /// art is flat.</summary>
    public static FoilEvidence Measure(SKBitmap scan, SKBitmap catalogArt)
    {
        var s = Luma(scan, out var sBlueShift);
        var r = Luma(catalogArt, out var rBlueShift);
        var rStd = LocalStdDev(r, Width, Height, radius: 4);
        var sBlur = GaussianBlur(s, Width, Height);

        int x0 = (int)(Width * MarginX), x1 = (int)(Width * (1 - MarginX));
        int y0 = (int)(Height * MarginY), y1 = (int)(Height * (1 - MarginY));
        double brightness = 0, blue = 0, flatSum = 0;
        int count = 0, flatCount = 0;
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            var i = y * Width + x;
            brightness += s[i] - r[i];
            blue += sBlueShift[i] - rBlueShift[i];
            count++;
            if (rStd[i] < FlatStdDev)
            {
                flatSum += Math.Abs(s[i] - sBlur[i]);
                flatCount++;
            }
        }

        double sparkle;
        if (flatCount >= MinFlatPixels)
            sparkle = flatSum / flatCount;
        else
        {
            // Busy art everywhere: take the flattest quarter of it.
            var inner = new List<(float Std, float Grain)>(count);
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                var i = y * Width + x;
                inner.Add((rStd[i], Math.Abs(s[i] - sBlur[i])));
            }
            inner.Sort((a, b) => a.Std.CompareTo(b.Std));
            var quarter = Math.Max(1, inner.Count / 4);
            sparkle = inner.Take(quarter).Average(p => (double)p.Grain);
        }

        return new FoilEvidence(brightness / count, sparkle, blue / count);
    }

    /// <summary>The image at <see cref="Width"/>×<see cref="Height"/> as luminance (BT.601), and each pixel's
    /// blue-minus-red.</summary>
    private static float[] Luma(SKBitmap source, out float[] blueShift)
    {
        byte[] bgra;
        if (source.Width == Width && source.Height == Height)
            bgra = ImageOps.GetBgra(source);
        else
            bgra = GdiPlusResampler.Resize(ImageOps.GetBgra(source), source.Width, source.Height, source.Width * 4, Width, Height);
        var luma = new float[Width * Height];
        blueShift = new float[Width * Height];
        for (int i = 0, p = 0; i < luma.Length; i++, p += 4)
        {
            float b = bgra[p], g = bgra[p + 1], r = bgra[p + 2];
            luma[i] = 0.299f * r + 0.587f * g + 0.114f * b;
            blueShift[i] = b - r;
        }
        return luma;
    }

    /// <summary>Each pixel's luminance standard deviation over the (2·radius+1)² square around it (edges clamped).</summary>
    private static float[] LocalStdDev(float[] v, int w, int h, int radius)
    {
        var sq = new float[v.Length];
        for (int i = 0; i < v.Length; i++) sq[i] = v[i] * v[i];
        var mean = BoxBlur(v, w, h, radius);
        var meanSq = BoxBlur(sq, w, h, radius);
        var std = new float[v.Length];
        for (int i = 0; i < v.Length; i++)
            std[i] = MathF.Sqrt(MathF.Max(meanSq[i] - mean[i] * mean[i], 0));
        return std;
    }

    private static float[] BoxBlur(float[] v, int w, int h, int radius)
    {
        var n = 2 * radius + 1;
        var kernel = new float[n];
        Array.Fill(kernel, 1f / n);
        return Separable(v, w, h, kernel);
    }

    // σ = 1, radius 3, normalized.
    private static readonly float[] Gaussian = MakeGaussian(1.0, 3);

    private static float[] MakeGaussian(double sigma, int radius)
    {
        var k = new float[2 * radius + 1];
        double sum = 0;
        for (int i = -radius; i <= radius; i++) sum += k[i + radius] = (float)Math.Exp(-0.5 * i * i / (sigma * sigma));
        for (int i = 0; i < k.Length; i++) k[i] = (float)(k[i] / sum);
        return k;
    }

    private static float[] GaussianBlur(float[] v, int w, int h) => Separable(v, w, h, Gaussian);

    /// <summary>A separable filter: <paramref name="kernel"/> across each row, then down each column (edges clamped).</summary>
    private static float[] Separable(float[] v, int w, int h, float[] kernel)
    {
        var r = kernel.Length / 2;
        var tmp = new float[v.Length];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float acc = 0;
            for (int k = -r; k <= r; k++)
                acc += kernel[k + r] * v[y * w + Math.Clamp(x + k, 0, w - 1)];
            tmp[y * w + x] = acc;
        }
        var outp = new float[v.Length];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float acc = 0;
            for (int k = -r; k <= r; k++)
                acc += kernel[k + r] * tmp[Math.Clamp(y + k, 0, h - 1) * w + x];
            outp[y * w + x] = acc;
        }
        return outp;
    }
}

/// <summary>What <see cref="FinalFantasyFoilDetector"/> measured on one scan.</summary>
/// <param name="Brightness">Mean luminance of the scan minus its catalog art (plain ≈ +25, foil ≈ 0 on an fi-8170).</param>
/// <param name="Sparkle">Mean fine grain (|pixel − its σ1 blur|) of the scan where the catalog art is flat.</param>
/// <param name="BlueShift">Mean blue-minus-red of the scan minus the art's (foils lean blue; reported, not scored).</param>
public sealed record FoilEvidence(double Brightness, double Sparkle, double BlueShift)
{
    /// <summary>The logistic score: higher = more foil-like.</summary>
    public double Score => FinalFantasyFoilDetector.BrightnessWeight * Brightness
        + FinalFantasyFoilDetector.SparkleWeight * Sparkle + FinalFantasyFoilDetector.Bias;
}
