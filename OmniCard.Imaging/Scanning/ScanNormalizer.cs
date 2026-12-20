using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;

namespace OmniCard.Imaging.Scanning;

/// <summary>What <see cref="ScanNormalizer.Normalize"/> did. <see cref="Image"/> is the input itself when
/// nothing was applied (<see cref="Applied"/> false, with the <see cref="Reason"/>).</summary>
public sealed record NormalizedScan(byte[] Image, bool Applied, string Reason, double? DpiX = null, double? DpiY = null);

/// <summary>How the card strips a tight scanner cut off are filled back in.</summary>
public enum MissingEdgeFill
{
    /// <summary>Repeat the nearest scanned pixel: the card's own border colour runs on to the card edge.</summary>
    Extend,
    /// <summary>Scanner-bed grey.</summary>
    Bed,
}

/// <summary>
/// Turns a scan from any scanner into the reference layout (<see cref="ScanLayout"/>) the OCR regions and
/// readers are calibrated on, so one step fixes every region instead of each reader learning every scanner.
/// The scanner's <see cref="ScannerCalibration"/> says where its image sits on the card, at what scale, and
/// how its colours map onto the reference scanner's; the scan is rescaled to reference pixels, tone-mapped,
/// placed on a bed-grey canvas of the reference size, and any card edge the scanner cut off is filled back
/// in (<see cref="MissingEdgeFill"/>). Reference-layout input
/// (the reference scanner, webcam captures) passes through byte-for-byte, unless the scanner padded it with flat
/// fill (<see cref="ScanFill"/>): then the card is cut back out and placed where the layout puts it
/// (<see cref="Reframe"/>). Anything that doesn't look like
/// one card of the game at the scanner's scale (landscape images, a scan far larger or smaller than the
/// card) also passes through untouched: the normalizer never makes a scan it doesn't understand worse.
/// </summary>
public static class ScanNormalizer
{
    public static NormalizedScan Normalize(byte[] image, CardGame game, ScannerCalibration calibration,
        MissingEdgeFill fill = MissingEdgeFill.Extend)
    {
        if (calibration.IsReference) return Reframe(image, game) ?? new(image, false, "reference layout");

        using var src = ImageOps.Decode(image);
        int w = src.Width, h = src.Height;
        if (w > h) return new(image, false, "landscape image");

        var stated = ImageResolution.Read(image);
        double dpiX = stated?.X ?? calibration.DefaultDpi, dpiY = stated?.Y ?? calibration.DefaultDpi;
        double pxPerMmX = dpiX / 25.4 * calibration.StretchX, pxPerMmY = dpiY / 25.4 * calibration.StretchY;

        var layout = ScanLayout.For(game);
        var (coverX, coverY) = ScannerDetection.Coverage(w, h, dpiX, dpiY, game, calibration);
        // How far the scan's physical size may stray from the card's is the scanner's own: outside it, this
        // isn't that scanner's output (see ScannerCalibration.MinCoverage) and is left alone.
        double min = calibration.MinCoverage, max = calibration.MaxCoverage;
        if (coverX < min || coverX > max || coverY < min || coverY > max)
            return new(image, false,
                FormattableString.Invariant($"not this scanner's framing ({coverX:0.000} × {coverY:0.000} of the card, expected {min:0.00}–{max:0.00})"),
                dpiX, dpiY);

        // Scale to reference pixels. Every resize goes through the GDI+-compatible resampler.
        int tw = (int)Math.Round(w * ScanLayout.PxPerMmX / pxPerMmX);
        int th = (int)Math.Round(h * ScanLayout.PxPerMmY / pxPerMmY);
        var bgra = tw == w && th == h
            ? ImageOps.GetBgra(src)
            : GdiPlusResampler.Resize(ImageOps.GetBgra(src), w, h, w * 4, tw, th);
        if (calibration.Tone is { } tone) ApplyTone(bgra, tone);

        // Place the image centre where it sits on the card, in reference pixels.
        double centreX = ScanLayout.PadLeft + (layout.CardWidthMm / 2 + calibration.CenterOffsetXMm) * ScanLayout.PxPerMmX;
        double centreY = ScanLayout.PadTop + (layout.CardHeightMm / 2 + calibration.CenterOffsetYMm) * ScanLayout.PxPerMmY;
        int x0 = (int)Math.Round(centreX - tw / 2.0), y0 = (int)Math.Round(centreY - th / 2.0);

        var output = Compose(bgra, tw, th, x0, y0, layout, fill);
        using var bmp = ImageOps.FromBgra(output, layout.Width, layout.Height);
        return new(ImageOps.EncodePng(bmp), true, "normalized", dpiX, dpiY);
    }

    /// <summary>
    /// A reference-layout scan the scanner padded with flat fill, cut back to the reference layout
    /// (<see cref="ScanFill.LayoutIn"/>) and brought to its size. Null when the scan carries no side fill (or isn't
    /// a portrait card), so it passes through untouched.
    /// </summary>
    public static NormalizedScan? Reframe(byte[] image, CardGame game)
    {
        if (ImageOps.ReadSize(image) is not { } size || size.Width >= size.Height) return null;
        using var src = ImageOps.Decode(image);
        int w = src.Width, h = src.Height;
        var bgra = ImageOps.GetBgra(src);
        var layout = ScanLayout.For(game);
        if (ScanFill.LayoutIn(bgra, w, h, layout) is not { } frame) return null;

        var cut = new byte[frame.Width * frame.Height * 4];
        for (int y = 0; y < frame.Height; y++)
            Buffer.BlockCopy(bgra, ((frame.Y + y) * w + frame.X) * 4, cut, y * frame.Width * 4, frame.Width * 4);
        var output = frame.Width == layout.Width && frame.Height == layout.Height
            ? cut
            : GdiPlusResampler.Resize(cut, frame.Width, frame.Height, frame.Width * 4, layout.Width, layout.Height);
        for (int i = 3; i < output.Length; i += 4) output[i] = 255; // the resampler leaves partial alpha on edges

        using var bmp = ImageOps.FromBgra(output, layout.Width, layout.Height);
        return new(ImageOps.EncodePng(bmp), true,
            FormattableString.Invariant($"padded scan cut back to the layout (columns {frame.X}–{frame.Right} of {w}×{h})"));
    }

    /// <summary>Maps the scanner's colours onto the reference scanner's, in place (BGRA).</summary>
    private static void ApplyTone(byte[] bgra, ToneCurve tone)
    {
        var b = ToneCurve.Expand(tone.Blue);
        var g = ToneCurve.Expand(tone.Green);
        var r = ToneCurve.Expand(tone.Red);
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = b[bgra[i]];
            bgra[i + 1] = g[bgra[i + 1]];
            bgra[i + 2] = r[bgra[i + 2]];
        }
    }

    /// <summary>The reference canvas: the placed scan where it lands; inside the card body but outside the
    /// scan, the fill; elsewhere the bed.</summary>
    private static byte[] Compose(byte[] img, int iw, int ih, int x0, int y0, ScanLayout layout, MissingEdgeFill fill)
    {
        int cw = layout.Width, ch = layout.Height;
        int cardL = ScanLayout.PadLeft, cardT = ScanLayout.PadTop;
        int cardR = cardL + layout.CardWidthPx, cardB = cardT + layout.CardHeightPx;
        var dst = new byte[cw * ch * 4];
        for (int y = 0; y < ch; y++)
        {
            int sy = y - y0;
            bool rowIn = sy >= 0 && sy < ih;
            for (int x = 0; x < cw; x++)
            {
                int sx = x - x0, d = (y * cw + x) * 4;
                bool inImage = rowIn && sx >= 0 && sx < iw;
                bool inCard = x >= cardL && x < cardR && y >= cardT && y < cardB;
                if (inImage || (inCard && fill == MissingEdgeFill.Extend))
                {
                    int s = (Math.Clamp(sy, 0, ih - 1) * iw + Math.Clamp(sx, 0, iw - 1)) * 4;
                    dst[d] = img[s]; dst[d + 1] = img[s + 1]; dst[d + 2] = img[s + 2];
                }
                else
                {
                    dst[d] = dst[d + 1] = dst[d + 2] = ScanLayout.BedGrey;
                }
                dst[d + 3] = 255; // the resampler leaves partial alpha on edge pixels; the output is opaque
            }
        }
        return dst;
    }
}
