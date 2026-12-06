using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;

namespace OmniCard.Web.Services;

/// <summary>Brings an uploaded scan into the reference layout the OCR is calibrated on, for the scanner
/// that produced it, before it is matched.</summary>
public interface IScanNormalizer
{
    /// <summary>
    /// <paramref name="profileId"/> is the scanner profile the scan came from:
    /// <see cref="ScannerCalibrationProfiles.ReferenceId"/> for images already in the reference layout
    /// (webcam / photo captures), null for the default profile. Never throws for a bad image or an unknown
    /// profile: the input comes back unchanged (<see cref="NormalizedScan.Applied"/> false).
    /// </summary>
    NormalizedScan Normalize(byte[] image, CardGame game, string? profileId);
}

/// <summary>
/// <see cref="IScanNormalizer"/> over <see cref="ScanNormalizer"/>: resolves the scanner profile (the one
/// asked for, else the admin's default) and logs what was done, so a scan that matched badly can be traced
/// to its framing.
/// </summary>
public sealed class ScanNormalizationService(
    IScannerCalibrationSettingsService settings,
    ILogger<ScanNormalizationService> logger) : IScanNormalizer
{
    public NormalizedScan Normalize(byte[] image, CardGame game, string? profileId)
    {
        if (string.Equals(profileId, ScannerCalibrationProfiles.ReferenceId, StringComparison.OrdinalIgnoreCase))
            return new(image, false, "reference layout (capture)");

        var profile = Resolve(profileId);
        try
        {
            var result = ScanNormalizer.Normalize(image, game, profile.Calibration);
            if (result.Applied)
                logger.LogDebug("Scan normalized with scanner profile {Profile} ({DpiX:0}×{DpiY:0} dpi)", profile.Id, result.DpiX, result.DpiY);
            else if (!profile.Calibration.IsReference)
                logger.LogInformation("Scan left as is under scanner profile {Profile}: {Reason}", profile.Id, result.Reason);
            return result;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Undecodable here means undecodable for the matcher too; let it report the error.
            logger.LogWarning(ex, "Scan could not be normalized with scanner profile {Profile}", profile.Id);
            return new(image, false, "not decodable");
        }
    }

    /// <summary>The profile asked for, else the default one.</summary>
    internal ScannerCalibrationProfile Resolve(string? profileId)
    {
        if (settings.Find(profileId) is { } asked)
            return asked;
        if (!string.IsNullOrWhiteSpace(profileId))
            logger.LogWarning("Unknown scanner profile {Profile}; using the default", profileId);
        return settings.Find(settings.Get().DefaultProfileId) ?? ScannerCalibrationProfiles.Fi8170;
    }
}
