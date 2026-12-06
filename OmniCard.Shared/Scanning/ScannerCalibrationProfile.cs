namespace OmniCard.Shared.Scanning;

/// <summary>One line of a profile's scanner-software settings ("Resolution" → "300 dpi").</summary>
public sealed record ScannerSettingLine(string Setting, string Value);

/// <summary>
/// A scanner the app knows how to read: its <see cref="ScannerCalibration"/> plus what a user needs to set
/// the scanner up the same way. Shown to users as a "scanner profile". Built-in profiles ship with the app,
/// can't be edited, and are <see cref="Verified"/> when paired sample scans prove them (a test runs the
/// samples through the normalizer and OCR). Not to be confused with the retired TWAIN desktop app's
/// <see cref="ScannerProfile"/>.
/// </summary>
public sealed record ScannerCalibrationProfile
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>The scanner software the <see cref="Settings"/> are for ("PaperStream Capture + PaperStream IP 3.40").</summary>
    public string? Software { get; init; }

    public required ScannerCalibration Calibration { get; init; }

    /// <summary>The scanner-software settings that produce the framing this calibration expects.</summary>
    public IReadOnlyList<ScannerSettingLine> Settings { get; init; } = [];

    /// <summary>A settings file for the scanner software, served under <c>/downloads/scanner-settings/</c>.</summary>
    public string? SettingsDownload { get; init; }

    public bool BuiltIn { get; init; }

    /// <summary>Proven on paired sample scans (<c>OmniCard.Tests/TestData/ScannerMargins</c>).</summary>
    public bool Verified { get; init; }

    /// <summary>Not a scanner: "detect from the image" (<see cref="ScannerCalibrationProfiles.Auto"/>), which
    /// reads each scan with whichever profile its framing fits.</summary>
    public bool Detect { get; init; }
}

/// <summary>The scanner profiles that ship with the app.</summary>
public static class ScannerCalibrationProfiles
{
    /// <summary>Asks for no normalizing: the image already is in the reference layout. The SPA sends it for
    /// webcam and phone-photo captures, which it pads into that layout itself. Not listed as a profile.</summary>
    public const string ReferenceId = "reference";

    public const string Fi8170Id = "fi-8170";
    public const string Rs40Id = "rs40";

    /// <summary>Picks the profile per scan from its framing (see <see cref="Auto"/>).</summary>
    public const string AutoId = "auto";

    /// <summary>"Detect from the image": each scan is read with the profile whose framing it fits best
    /// (OmniCard.Imaging's ScannerDetection), else used as it is. Chosen like a profile (picker, folder, site or
    /// overall default) but not listed with the scanners, and has no calibration of its own.</summary>
    public static ScannerCalibrationProfile Auto { get; } = new()
    {
        Id = AutoId,
        Name = "Detect from the image",
        Calibration = ScannerCalibration.Reference,
        BuiltIn = true,
        Detect = true,
    };

    /// <summary>Ids a custom profile can't take.</summary>
    public static bool IsReserved(string id) =>
        string.Equals(id, ReferenceId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(id, AutoId, StringComparison.OrdinalIgnoreCase)
        || BuiltIn.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Ricoh / Fujitsu fi-8170: the reference scanner. Its scans pass through untouched.</summary>
    public static ScannerCalibrationProfile Fi8170 { get; } = new()
    {
        Id = Fi8170Id,
        Name = "Ricoh fi-8170",
        Software = "PaperStream Capture + PaperStream IP (TWAIN) 3.40",
        Calibration = ScannerCalibration.Reference,
        BuiltIn = true,
        Verified = true,
        SettingsDownload = "OmniCard_fi-8170_TCG_Default.pav",
        Settings =
        [
            new("Image mode", "Color"),
            new("Paper source", "Feeder (Front Side)"),
            new("Resolution", "300 dpi"),
            new("Paper size", "Letter"),
            new("Cropping", "Automatic Size"),
            new("Background", "White"),
            new("Output size", "Margin, 1 mm"),
            new("Rotation", "0 degrees"),
        ],
    };

    /// <summary>
    /// Canon imageFORMULA RS40 through CaptureOnTouch. It crops 1–2 mm into the card (no margin option),
    /// renders blacks as dark grey and washes out saturated colour. Measured on 75 paired scans: its image
    /// centre sits 0.18 mm left of and 0.30 mm below the card's, it scans 0.15% narrow and 0.44% long, and its
    /// scans cover 95–98% of the card. The tone curve is the median Ricoh level at each RS40 level over the
    /// aligned pairs. With it, OCR reads 65 of 67 sample cards as it reads their Ricoh scans (12 without it).
    /// </summary>
    public static ScannerCalibrationProfile Rs40 { get; } = new()
    {
        Id = Rs40Id,
        Name = "Canon RS40",
        Software = "CaptureOnTouch v4 (Canon RS40 TWAIN)",
        Calibration = new ScannerCalibration
        {
            CenterOffsetXMm = -0.18,
            CenterOffsetYMm = 0.30,
            StretchX = 0.9985,
            StretchY = 1.0044,
            DefaultDpi = 300,
            MinCoverage = 0.92,
            MaxCoverage = 1.00,
            Tone = new ToneCurve(
                Red: [0, 7, 13, 20, 26, 30, 35, 58, 77, 95, 113, 130, 155, 183, 211, 237, 240],
                Green: [0, 9, 19, 28, 37, 39, 47, 70, 86, 101, 116, 132, 151, 181, 206, 233, 240],
                Blue: [0, 12, 24, 36, 47, 47, 47, 65, 82, 99, 115, 133, 148, 167, 200, 229, 240]),
        },
        BuiltIn = true,
        Verified = true,
        // A full CaptureOnTouch backup (the only export it offers), cleaned of the owner's save folder:
        // restoring it replaces every job and setting, and adds the "TCG Cards" job.
        SettingsDownload = "OmniCard_RS40_TCG_Cards.cot",
        Settings =
        [
            new("Job", "Based on Photo scan"),
            new("Color mode", "24-bit Color"),
            new("Resolution", "300 dpi"),
            new("Scanning side", "Simplex"),
            new("Page size", "Auto-detection"),
            new("Deskew", "On"),
            new("File type", "PNG"),
        ],
    };

    public static IReadOnlyList<ScannerCalibrationProfile> BuiltIn { get; } = [Fi8170, Rs40];

    /// <summary>The profile used when nothing else is chosen.</summary>
    public const string FallbackId = Fi8170Id;
}
