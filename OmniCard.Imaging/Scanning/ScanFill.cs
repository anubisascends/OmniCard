using System.Drawing;

namespace OmniCard.Imaging.Scanning;

/// <summary>How many columns / rows of flat fill each edge of a scan carries.</summary>
public readonly record struct FillMargins(int Left, int Top, int Right, int Bottom)
{
    public bool Any => Left + Top + Right + Bottom > 0;
}

/// <summary>
/// Flat fill a scanner's software pads a scan with: whole columns or rows of one exact colour, with none of
/// the grain real scanner bed has. PaperStream has written Gundam scans (white-bordered cards on its white
/// background) with 30–100 px of luminance-240 fill down the left and ~10 px along the bottom, the card flush
/// right. The card then sits off-centre in an image wider than the reference layout, and the whole-image pHash
/// misses by 14–22 bits (9 of 70 reviewed cards matched; cropped back to the card, 67 did).
/// Sorcery scans carry the same padding (131 of 150 sampled, median 41 px); the dark-bordered games' don't.
/// <para>Real side bed is never this flat (the fi-8170's runs p10–p90 213–226 with grain): none of the 75 reference
/// Ricoh scans in <c>TestData/ScannerMargins</c> has side fill, so they pass through the normalizer untouched.
/// Their bottom margin is flat, which is why only side fill marks a padded scan (<see cref="CardIn"/>).</para>
/// </summary>
public static class ScanFill
{
    /// <summary>Fewer columns or rows than this on a side don't count as padding.</summary>
    public const int MinFillPx = 8;

    /// <summary>How far (luminance) a pixel may stray from the edge's colour and still be fill.</summary>
    private const int Tolerance = 2;

    /// <summary>Share of an edge's pixels allowed to stray (JPEG ringing beside the card).</summary>
    private const double StrayShare = 0.01;

    /// <summary>Share of each end of an edge left unread: the card's top edge (and its shadow) runs into the
    /// corners of the fill.</summary>
    private const double EndShare = 0.03;

    /// <summary>The flat fill on each edge (BGRA, <paramref name="width"/> × <paramref name="height"/>). A side
    /// counts only from <see cref="MinFillPx"/> on, and no side is read past a quarter of the image.</summary>
    public static FillMargins Find(byte[] bgra, int width, int height)
    {
        int Lum(int x, int y)
        {
            int i = (y * width + x) * 4;
            return (bgra[i] * 29 + bgra[i + 1] * 150 + bgra[i + 2] * 77) >> 8;
        }

        bool Flat(int from, int to, Func<int, int> lum, int value)
        {
            int allowed = (int)((to - from) / 2 * StrayShare), stray = 0;
            for (int i = from; i < to; i += 2)
                if (Math.Abs(lum(i) - value) > Tolerance && ++stray > allowed) return false;
            return true;
        }

        int y0 = (int)(height * EndShare), y1 = height - y0, x0 = (int)(width * EndShare), x1 = width - x0;
        bool FlatColumn(int x, int value) => Flat(y0, y1, y => Lum(x, y), value);
        bool FlatRow(int y, int value) => Flat(x0, x1, x => Lum(x, y), value);

        int left = 0, right = 0, top = 0, bottom = 0;
        int v = Lum(0, height / 2);
        while (left < width / 4 && FlatColumn(left, v)) left++;
        v = Lum(width - 1, height / 2);
        while (right < width / 4 && FlatColumn(width - 1 - right, v)) right++;
        v = Lum(width / 2, 0);
        while (top < height / 4 && FlatRow(top, v)) top++;
        v = Lum(width / 2, height - 1);
        while (bottom < height / 4 && FlatRow(height - 1 - bottom, v)) bottom++;

        static int Keep(int n) => n >= MinFillPx ? n : 0;
        return new(Keep(left), Keep(top), Keep(right), Keep(bottom));
    }

    /// <summary>
    /// The part of a padded scan that is the reference layout: the image's full height, and as much of its width
    /// as the layout's shape gives that height (<see cref="ScanLayout.Width"/> : <see cref="ScanLayout.Height"/>),
    /// taken from the side away from the fill. Padding only widens the scan: the far side, top and bottom keep the
    /// margins the reference scanner gives them, so the strip next to the fill is all that's extra. Only fill down
    /// a side counts: the reference layout's own bottom margin is flat fill too (10–14 rows on every fi-8170
    /// scan), so a scan with fill only above or below is in the layout already. Null when the scan carries no side
    /// fill, is flat all over (a blank page) or isn't wider than the layout.
    /// </summary>
    public static Rectangle? LayoutIn(byte[] bgra, int width, int height, ScanLayout layout)
    {
        var fill = Find(bgra, width, height);
        if (fill.Left + fill.Right == 0) return null;
        // Fill as far as Find looks (a quarter of the image) is a blank page or a flat image, not a padded card.
        if (Math.Max(fill.Left, fill.Right) >= width / 4 || Math.Max(fill.Top, fill.Bottom) >= height / 4) return null;

        int w = (int)Math.Round(height * (double)layout.Width / layout.Height);
        if (w >= width) return null;
        int x = fill.Left > fill.Right
            ? width - fill.Right - w
            : fill.Right > fill.Left ? fill.Left : (width - w) / 2;
        return new Rectangle(Math.Clamp(x, 0, width - w), 0, w, height);
    }
}
