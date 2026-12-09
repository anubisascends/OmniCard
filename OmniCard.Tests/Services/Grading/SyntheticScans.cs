using OmniCard.Shared.Cards;
using SkiaSharp;

namespace OmniCard.Tests.Services.Grading;

/// <summary>What to do to a synthetic card before it's "scanned".</summary>
internal sealed record SyntheticWear
{
    /// <summary>Whitened stretches: side ("top"/"right"/"bottom"/"left"), start and end along it (mm from
    /// the top-left end), depth in from the edge (mm).</summary>
    public IReadOnlyList<(string Side, double FromMm, double ToMm, double DepthMm)> Whitening { get; init; } = [];
    /// <summary>Corner radii in mm, clockwise from top-left; null = the game's radius everywhere.</summary>
    public double[]? CornerRadiiMm { get; init; }
    /// <summary>Light scratches: from (x, y) to (x, y) in card mm, width in mm.</summary>
    public IReadOnlyList<(double X0, double Y0, double X1, double Y1, double WidthMm)> Scratches { get; init; } = [];
}

/// <summary>
/// Builds scans of a card the way the Ricoh fi-8170 writes them (a flat light background with a margin round
/// the card, rounded corners, anti-aliased edges) at any resolution, from a face image covering the whole card
/// (the clean MTG back by default: 744 × 1039 px is exactly 63 × 88 mm at 300 dpi). Damage is painted on in
/// millimetres, so a test states the wear it means.
/// </summary>
internal static class SyntheticScans
{
    public const byte Background = 238;

    public static byte[] MtgBack() => CardBackAssetsForTests.Back(CardGame.Mtg)
        ?? throw new InvalidOperationException("card-back-mtg.png not found next to the repo");

    /// <param name="face">The printed face, stretched over the whole card; null = the MTG back.</param>
    /// <param name="marginMm">Background round the card; <paramref name="flushTop"/> puts the card's top edge on
    /// the image's first row (the Ricoh's leading edge).</param>
    public static byte[] Scan(byte[]? face = null, double dpi = 300, SyntheticWear? wear = null, double marginMm = 1.2,
        bool flushTop = false, double radiusMm = 2.81, bool rotate180 = false)
    {
        wear ??= new SyntheticWear();
        double px = dpi / 25.4;
        float cardW = (float)(63 * px), cardH = (float)(88 * px);
        float margin = (float)(marginMm * px);
        int width = (int)Math.Ceiling(cardW + 2 * margin), height = (int)Math.Ceiling(cardH + (flushTop ? margin : 2 * margin));
        float left = margin, top = flushTop ? 0 : margin;

        using var faceBitmap = DarkenCorners(SKBitmap.Decode(face ?? MtgBack()));
        using var faceImage = SKImage.FromBitmap(faceBitmap);
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(Background, Background, Background));
            var rect = new SKRect(left, top, left + cardW, top + cardH);
            var radii = (wear.CornerRadiiMm ?? [radiusMm, radiusMm, radiusMm, radiusMm])
                .Select(r => new SKPoint((float)(r * px), (float)(r * px))).ToArray();
            using var shape = new SKRoundRect();
            shape.SetRectRadii(rect, radii);
            canvas.ClipRoundRect(shape, SKClipOperation.Intersect, antialias: true);
            canvas.DrawImage(faceImage, rect, new SKSamplingOptions(SKCubicResampler.Mitchell));

            using var white = new SKPaint { Color = new SKColor(226, 224, 220), IsAntialias = true };
            foreach (var (side, from, to, depth) in wear.Whitening)
            {
                float f = (float)(from * px), t = (float)(to * px), d = (float)(depth * px);
                var band = side switch
                {
                    "top" => new SKRect(left + f, top, left + t, top + d),
                    "bottom" => new SKRect(left + f, top + cardH - d, left + t, top + cardH),
                    "left" => new SKRect(left, top + f, left + d, top + t),
                    _ => new SKRect(left + cardW - d, top + f, left + cardW, top + t),
                };
                canvas.DrawRect(band, white);
            }
            foreach (var (x0, y0, x1, y1, w) in wear.Scratches)
            {
                using var scratch = new SKPaint
                {
                    Color = new SKColor(236, 236, 232), IsAntialias = true, Style = SKPaintStyle.Stroke,
                    StrokeWidth = (float)(w * px), StrokeCap = SKStrokeCap.Round,
                };
                canvas.DrawLine(left + (float)(x0 * px), top + (float)(y0 * px), left + (float)(x1 * px), top + (float)(y1 * px), scratch);
            }
        }
        if (rotate180)
        {
            using var turned = new SKBitmap(bitmap.Info);
            using (var c = new SKCanvas(turned))
            {
                c.RotateDegrees(180, width / 2f, height / 2f);
                c.DrawBitmap(bitmap, 0, 0);
            }
            return Encode(turned);
        }
        return Encode(bitmap);
    }

    /// <summary>The scan cut <paramref name="insideMm"/> inside the card on every side, as the RS40 crops.</summary>
    public static byte[] CropInside(byte[] scan, double dpi, double marginMm, double insideMm)
    {
        using var bmp = OmniCard.Imaging.ImageOps.Decode(scan);
        int cut = (int)Math.Round((marginMm + insideMm) * dpi / 25.4);
        using var cropped = OmniCard.Imaging.ImageOps.Crop(bmp, new System.Drawing.Rectangle(cut, cut, bmp.Width - 2 * cut, bmp.Height - 2 * cut));
        return OmniCard.Imaging.ImageOps.EncodePng(cropped);
    }

    /// <summary>A plain face with a black border of the given widths (mm) round a coloured panel, for centering.</summary>
    public static byte[] BorderedFace(double leftMm, double rightMm, double topMm, double bottomMm)
    {
        const double px = 300 / 25.4;
        int w = (int)Math.Round(63 * px), h = (int)Math.Round(88 * px);
        using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(18, 18, 20));
            using var panel = new SKPaint { Color = new SKColor(150, 96, 60) };
            canvas.DrawRect(new SKRect((float)(leftMm * px), (float)(topMm * px), (float)(w - rightMm * px), (float)(h - bottomMm * px)), panel);
        }
        return Encode(bitmap);
    }

    /// <summary>Card images come with their own (rounder) corners cut out in white; paint those dark so the
    /// card's corners are the ones the scan clips, at the radius the test asked for.</summary>
    private static SKBitmap DarkenCorners(SKBitmap face)
    {
        int zone = (int)(face.Width / 63.0 * 6);
        var dark = new SKColor(20, 20, 22);
        for (int y = 0; y < face.Height; y++)
            for (int x = 0; x < face.Width; x++)
            {
                bool nearX = x < zone || x >= face.Width - zone, nearY = y < zone || y >= face.Height - zone;
                if (!nearX || !nearY) continue;
                var c = face.GetPixel(x, y);
                if (c.Red * 0.299 + c.Green * 0.587 + c.Blue * 0.114 > 200 || c.Alpha < 128) face.SetPixel(x, y, dark);
            }
        return face;
    }

    private static byte[] Encode(SKBitmap bitmap)
    {
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

/// <summary>The web app's card-back images (<c>OmniCard.Web/wwwroot/img</c>), read from the repo.</summary>
internal static class CardBackAssetsForTests
{
    public static byte[]? Back(CardGame game)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "OmniCard.Web"))) dir = dir.Parent;
        if (dir is null) return null;
        var path = Path.Combine(dir.FullName, "OmniCard.Web", "wwwroot", "img", $"card-back-{CardBackAssets.Slug(game)}.png");
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
