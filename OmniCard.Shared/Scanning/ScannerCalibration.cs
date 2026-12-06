namespace OmniCard.Shared.Scanning;

/// <summary>
/// What the scan normalizer needs to turn one scanner's images into the reference layout (Ricoh / Fujitsu
/// fi-8170 through PaperStream, 300 dpi, 1 mm margin) that every OCR region and reader is calibrated on:
/// where the scanner's image sits on the card (framing), at what scale, and how its colours map onto the
/// reference scanner's (tone). Physical units, so a calibration holds at any resolution and card size.
/// Measured by aligning paired scans of the same cards (OmniCard.Tests/TestData/ScannerMargins).
/// </summary>
public sealed record ScannerCalibration
{
    /// <summary>The scanner's output already is the reference layout: scans pass through untouched.</summary>
    public bool IsReference { get; init; }

    /// <summary>Where the scan image's centre sits relative to the card's centre, in mm (+ = right).
    /// A scanner that crops evenly on both sides has 0 here, however much it crops.</summary>
    public double CenterOffsetXMm { get; init; }

    /// <summary>As <see cref="CenterOffsetXMm"/>, vertically (+ = down).</summary>
    public double CenterOffsetYMm { get; init; }

    /// <summary>The scanner's real pixels-per-mm across, relative to the resolution it records
    /// (sensor scale). 1 = exactly as stated.</summary>
    public double StretchX { get; init; } = 1;

    /// <summary>As <see cref="StretchX"/>, along the feed (sheet-fed scanners stretch cards slightly).</summary>
    public double StretchY { get; init; } = 1;

    /// <summary>Resolution assumed when the image file doesn't record one.</summary>
    public int DefaultDpi { get; init; } = 300;

    /// <summary>Maps the scanner's colours onto the reference scanner's. Null = leave colours alone.</summary>
    public ToneCurve? Tone { get; init; }

    /// <summary>The smallest share of the card (each axis, at this scanner's scale) one of its scans
    /// covers. A scan outside <see cref="MinCoverage"/>–<see cref="MaxCoverage"/> isn't this scanner's
    /// output (a webcam capture or a reference scan sent under the wrong profile, a photo of several cards)
    /// and passes through untouched. Scanners that crop into the card cover a little under 1; ones that keep
    /// a margin, a little over.</summary>
    public double MinCoverage { get; init; } = 0.85;

    /// <summary>The largest share of the card one of this scanner's scans covers; see <see cref="MinCoverage"/>.</summary>
    public double MaxCoverage { get; init; } = 1.15;

    /// <summary>Already in the reference layout: the reference scanner itself, and the SPA's webcam /
    /// photo captures, which pad each card into that layout before upload. Its coverage window is only used
    /// to recognise its scans (scanner detection): measured on 75 fi-8170 scans at 1.025–1.036 of the card
    /// across and 0.996–1.031 down, where the RS40's cover at most 0.974 and 0.972.</summary>
    public static ScannerCalibration Reference { get; } = new()
    {
        IsReference = true,
        MinCoverage = 0.985,
        MaxCoverage = 1.08,
    };
}

/// <summary>
/// A per-channel tone curve: output levels at inputs 0, 16, 32 … 240 and 255 (<see cref="Points"/> values
/// each), linearly interpolated between. Fitted from paired scans as the median reference level seen at
/// each of the scanner's levels, so it corrects contrast, black level and colour cast together.
/// </summary>
public sealed record ToneCurve(int[] Red, int[] Green, int[] Blue)
{
    /// <summary>Control points per channel.</summary>
    public const int Points = 17;

    /// <summary>The input level of control point <paramref name="k"/>.</summary>
    public static int InputAt(int k) => Math.Min(255, k * 16);

    /// <summary>Expands one channel's control points to a 256-entry lookup table.</summary>
    public static byte[] Expand(int[] points)
    {
        if (points.Length != Points)
            throw new ArgumentException($"A tone curve channel needs {Points} points, not {points.Length}.", nameof(points));
        var lut = new byte[256];
        for (int v = 0; v < 256; v++)
        {
            int k = Math.Min(Points - 2, v / 16);
            int x0 = InputAt(k), x1 = InputAt(k + 1);
            double t = (double)(v - x0) / (x1 - x0);
            lut[v] = (byte)Math.Clamp((int)Math.Round(points[k] + (points[k + 1] - points[k]) * t), 0, 255);
        }
        return lut;
    }
}
