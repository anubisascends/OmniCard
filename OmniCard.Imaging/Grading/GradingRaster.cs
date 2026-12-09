using SkiaSharp;

namespace OmniCard.Imaging.Grading;

/// <summary>A decoded image as plain RGB + luminance planes, the form every grading measurement reads.
/// Pixels outside the image read as the nearest edge pixel.</summary>
internal sealed class GradingRaster
{
    public int Width { get; }
    public int Height { get; }
    private readonly byte[] _r, _g, _b, _luma;

    private GradingRaster(int width, int height, byte[] r, byte[] g, byte[] b)
    {
        Width = width; Height = height; _r = r; _g = g; _b = b;
        _luma = new byte[r.Length];
        for (int i = 0; i < r.Length; i++)
            _luma[i] = (byte)((r[i] * 299 + g[i] * 587 + b[i] * 114 + 500) / 1000);
    }

    /// <summary>From a bitmap; transparent pixels are composited over <paramref name="matte"/>.</summary>
    public static GradingRaster From(SKBitmap bitmap, byte matte = 255)
    {
        var bgra = ImageOps.GetBgra(bitmap);
        int n = bitmap.Width * bitmap.Height;
        var r = new byte[n]; var g = new byte[n]; var b = new byte[n];
        for (int i = 0; i < n; i++)
        {
            int a = bgra[i * 4 + 3];
            if (a == 255)
            {
                b[i] = bgra[i * 4]; g[i] = bgra[i * 4 + 1]; r[i] = bgra[i * 4 + 2];
            }
            else
            {
                b[i] = (byte)((bgra[i * 4] * a + matte * (255 - a) + 127) / 255);
                g[i] = (byte)((bgra[i * 4 + 1] * a + matte * (255 - a) + 127) / 255);
                r[i] = (byte)((bgra[i * 4 + 2] * a + matte * (255 - a) + 127) / 255);
            }
        }
        return new GradingRaster(bitmap.Width, bitmap.Height, r, g, b);
    }

    public static GradingRaster Decode(byte[] data, byte matte = 255)
    {
        using var bmp = ImageOps.Decode(data);
        return From(bmp, matte);
    }

    /// <summary>The image turned 180° (cards are often fed upside down).</summary>
    public GradingRaster Rotated180()
    {
        int n = _r.Length;
        var r = new byte[n]; var g = new byte[n]; var b = new byte[n];
        for (int i = 0; i < n; i++) { r[n - 1 - i] = _r[i]; g[n - 1 - i] = _g[i]; b[n - 1 - i] = _b[i]; }
        return new GradingRaster(Width, Height, r, g, b);
    }

    private int Index(int x, int y) => Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1);

    public bool Contains(double x, double y) => x >= 0 && y >= 0 && x <= Width - 1 && y <= Height - 1;

    public int Luma(int x, int y) => _luma[Index(x, y)];

    public (int R, int G, int B) Rgb(int x, int y)
    {
        int i = Index(x, y);
        return (_r[i], _g[i], _b[i]);
    }

    /// <summary>Sum of absolute channel differences between a pixel and a colour.</summary>
    public int Distance(int x, int y, (int R, int G, int B) c)
    {
        int i = Index(x, y);
        return Math.Abs(_r[i] - c.R) + Math.Abs(_g[i] - c.G) + Math.Abs(_b[i] - c.B);
    }

    /// <summary>Bilinear luminance at a fractional position.</summary>
    public double LumaAt(double x, double y)
    {
        x = Math.Clamp(x, 0, Width - 1); y = Math.Clamp(y, 0, Height - 1);
        int x0 = (int)x, y0 = (int)y;
        int x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1);
        double fx = x - x0, fy = y - y0;
        double top = _luma[y0 * Width + x0] * (1 - fx) + _luma[y0 * Width + x1] * fx;
        double bottom = _luma[y1 * Width + x0] * (1 - fx) + _luma[y1 * Width + x1] * fx;
        return top * (1 - fy) + bottom * fy;
    }

    /// <summary>Bilinear colour at a fractional position.</summary>
    public (double R, double G, double B) RgbAt(double x, double y)
    {
        x = Math.Clamp(x, 0, Width - 1); y = Math.Clamp(y, 0, Height - 1);
        int x0 = (int)x, y0 = (int)y;
        int x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1);
        double fx = x - x0, fy = y - y0;
        double Lerp(byte[] p) =>
            (p[y0 * Width + x0] * (1 - fx) + p[y0 * Width + x1] * fx) * (1 - fy)
            + (p[y1 * Width + x0] * (1 - fx) + p[y1 * Width + x1] * fx) * fy;
        return (Lerp(_r), Lerp(_g), Lerp(_b));
    }

    internal static double Median(List<double> values)
    {
        if (values.Count == 0) return double.NaN;
        values.Sort();
        int m = values.Count / 2;
        return values.Count % 2 == 1 ? values[m] : (values[m - 1] + values[m]) / 2;
    }
}
