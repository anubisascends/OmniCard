using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;

namespace OmniCard.Imaging.Scanning;

/// <summary>An image's pixel size and the resolution its file records (null = not recorded).</summary>
public sealed record ScanMeasure(int Width, int Height, double? DpiX, double? DpiY);

/// <summary>
/// Which scanner a scan looks like it came from, judged by how much of the card it covers: its size in mm
/// (pixels over the recorded resolution, at each scanner's own scale) against the game's card. Scanners crop
/// consistently (the Ricoh fi-8170 keeps a margin, so its scans cover a little more than the card; the Canon
/// RS40 crops into the card, so its cover a little less), and a profile's
/// <see cref="ScannerCalibration.MinCoverage"/>–<see cref="ScannerCalibration.MaxCoverage"/> is that
/// scanner's range. Looking at the image's edges instead was considered and dropped: a tight crop of a
/// white-bordered card has uniform pale edges just like a margin of white scanner bed.
/// </summary>
public static class ScannerDetection
{
    /// <summary>Reads the size and resolution from the file header (no decode). Null when unreadable.</summary>
    public static ScanMeasure? Measure(byte[] image)
    {
        if (ImageOps.ReadSize(image) is not { } size) return null;
        var dpi = ImageResolution.Read(image);
        return new(size.Width, size.Height, dpi?.X, dpi?.Y);
    }

    /// <summary>The share of the card's width and height the scan covers, read at this scanner's scale
    /// (the recorded resolution, else the scanner's default, times its stretch).</summary>
    public static (double X, double Y) Coverage(int width, int height, double? dpiX, double? dpiY, CardGame game,
        ScannerCalibration calibration)
    {
        var layout = ScanLayout.For(game);
        double pxPerMmX = (dpiX ?? calibration.DefaultDpi) / 25.4 * calibration.StretchX;
        double pxPerMmY = (dpiY ?? calibration.DefaultDpi) / 25.4 * calibration.StretchY;
        return (width / pxPerMmX / layout.CardWidthMm, height / pxPerMmY / layout.CardHeightMm);
    }

    /// <summary>Whether the scan is framed the way this scanner frames a card (portrait, both axes in its
    /// coverage window).</summary>
    public static bool Fits(ScanMeasure scan, CardGame game, ScannerCalibration calibration) =>
        Distance(scan, game, calibration) is not null;

    /// <summary>The profiles whose scanner frames cards the way this scan is framed, best fit first (nearest
    /// the middle of its window; built-in, then verified profiles first on a tie). Empty when none does.</summary>
    public static IReadOnlyList<ScannerCalibrationProfile> Rank(ScanMeasure scan, CardGame game,
        IEnumerable<ScannerCalibrationProfile> profiles) =>
        profiles
            .Select(p => (Profile: p, Distance: Distance(scan, game, p.Calibration)))
            .Where(x => x.Distance is not null)
            .OrderBy(x => Math.Round(x.Distance!.Value, 3))
            .ThenByDescending(x => x.Profile.BuiltIn)
            .ThenByDescending(x => x.Profile.Verified)
            .Select(x => x.Profile)
            .ToList();

    /// <summary>How far from the middle of the scanner's window the scan's coverage lies, as a share of the
    /// window's half-width (0 = dead centre, 1 = at an edge), the worse axis; null when outside it.</summary>
    private static double? Distance(ScanMeasure scan, CardGame game, ScannerCalibration c)
    {
        if (scan.Width <= 0 || scan.Height <= 0 || scan.Width > scan.Height) return null;
        if (c.MaxCoverage <= c.MinCoverage) return null;
        var (x, y) = Coverage(scan.Width, scan.Height, scan.DpiX, scan.DpiY, game, c);
        double mid = (c.MinCoverage + c.MaxCoverage) / 2, half = (c.MaxCoverage - c.MinCoverage) / 2;
        if (x < c.MinCoverage || x > c.MaxCoverage || y < c.MinCoverage || y > c.MaxCoverage) return null;
        return Math.Max(Math.Abs(x - mid), Math.Abs(y - mid)) / half;
    }
}
