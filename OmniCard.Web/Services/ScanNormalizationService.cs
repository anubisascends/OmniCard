using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Imaging.Scanning;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;

namespace OmniCard.Web.Services;

/// <summary>A scan brought into the reference layout, with the scanner profile it was read as
/// (<see cref="Profile"/>; null for captures, which are in that layout already) and, when its framing fits
/// another scanner's and not that one, the <see cref="Suggested"/> profile.</summary>
public sealed record ScannerReading(
    NormalizedScan Scan,
    ScannerCalibrationProfile? Profile = null,
    bool Detected = false,
    ScannerCalibrationProfile? Suggested = null)
{
    public byte[] Image => Scan.Image;
    public bool Applied => Scan.Applied;

    /// <summary>For the match result; null when no profile was involved.</summary>
    public ScanScannerDto? ToDto() => Profile is null
        ? null
        : new ScanScannerDto(Profile.Id, Profile.Name, Detected, Suggested?.Id, Suggested?.Name);
}

/// <summary>Brings an uploaded scan into the reference layout the OCR is calibrated on, for the scanner
/// that produced it, before it is matched.</summary>
public interface IScanNormalizer
{
    /// <summary>
    /// <paramref name="profileId"/> is the scanner profile the scan came from:
    /// <see cref="ScannerCalibrationProfiles.ReferenceId"/> for images already in the reference layout
    /// (webcam / photo captures), <see cref="ScannerCalibrationProfiles.AutoId"/> to detect it from the
    /// scan's framing, null for the default. The default is the scanner of the site that
    /// <paramref name="locationId"/> (where the cards are going) belongs to, else the overall default. Never
    /// throws for a bad image or an unknown profile: the input comes back unchanged
    /// (<see cref="ScannerReading.Applied"/> false).
    /// </summary>
    ScannerReading Normalize(byte[] image, CardGame game, string? profileId, int? locationId = null);
}

/// <summary>
/// <see cref="IScanNormalizer"/> over <see cref="ScanNormalizer"/>: resolves the scanner profile (the one
/// asked for, else the default of the destination's site, else the overall default), detects which scanners'
/// framing the scan fits (<see cref="ScannerDetection"/>) to pick one for "detect from the image" or to flag a
/// scan read as the wrong scanner, and logs what was done, so a scan that matched badly can be traced to its
/// framing.
/// </summary>
public sealed class ScanNormalizationService(
    IScannerCalibrationSettingsService settings,
    ILogger<ScanNormalizationService> logger,
    IDbContextFactory<OmniCardDbContext>? dbFactory = null) : IScanNormalizer
{
    public ScannerReading Normalize(byte[] image, CardGame game, string? profileId, int? locationId = null)
    {
        if (string.Equals(profileId, ScannerCalibrationProfiles.ReferenceId, StringComparison.OrdinalIgnoreCase))
            return new(new(image, false, "reference layout (capture)"));

        var asked = Resolve(profileId, SiteOf(locationId));
        var measure = ScannerDetection.Measure(image);
        var fits = measure is null
            ? []
            : ScannerDetection.Rank(measure, game, settings.Profiles.Where(p => !p.Detect));

        ScannerCalibrationProfile? use = asked;
        ScannerCalibrationProfile? suggested = null;
        if (asked.Detect)
            use = fits.FirstOrDefault();
        else if (fits.Count > 0 && fits.All(p => p.Id != asked.Id))
            suggested = fits[0];

        if (use is null)
        {
            // Padding makes a scan too wide for every scanner's window; cut back to the card, it is in the layout.
            if (TryReframe(image, game) is { } reframed)
            {
                logger.LogInformation("No scanner profile fits the scan's framing; {Reason}", reframed.Reason);
                return new(reframed, asked);
            }
            logger.LogInformation("No scanner profile fits the scan's framing; used as it is");
            return new(new(image, false, "no scanner's framing fits"), asked);
        }
        if (suggested is not null)
            logger.LogInformation("Scan read as {Profile} looks like {Suggested}'s framing", use.Id, suggested.Id);

        try
        {
            var result = ScanNormalizer.Normalize(image, game, use.Calibration);
            if (result.Applied && use.Calibration.IsReference)
                logger.LogDebug("Scan under scanner profile {Profile}: {Reason}", use.Id, result.Reason);
            else if (result.Applied)
                logger.LogDebug("Scan normalized with scanner profile {Profile} ({DpiX:0}×{DpiY:0} dpi)", use.Id, result.DpiX, result.DpiY);
            else if (!use.Calibration.IsReference)
                logger.LogInformation("Scan left as is under scanner profile {Profile}: {Reason}", use.Id, result.Reason);
            return new(result, use, asked.Detect, suggested);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Undecodable here means undecodable for the matcher too; let it report the error.
            logger.LogWarning(ex, "Scan could not be normalized with scanner profile {Profile}", use.Id);
            return new(new(image, false, "not decodable"), use, asked.Detect);
        }
    }

    private NormalizedScan? TryReframe(byte[] image, CardGame game)
    {
        try { return ScanNormalizer.Reframe(image, game); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            logger.LogDebug(ex, "Scan could not be read for padding");
            return null;
        }
    }

    /// <summary>The profile asked for, else the site's default, else the overall default.</summary>
    internal ScannerCalibrationProfile Resolve(string? profileId, int? siteId = null)
    {
        if (settings.Find(profileId) is { } asked)
            return asked;
        if (!string.IsNullOrWhiteSpace(profileId))
            logger.LogWarning("Unknown scanner profile {Profile}; using the default", profileId);
        return settings.DefaultFor(siteId);
    }

    private int? SiteOf(int? locationId)
    {
        if (locationId is not > 0 || dbFactory is null) return null;
        using var db = dbFactory.CreateDbContext();
        return db.StorageContainers.Where(c => c.Id == locationId).Select(c => (int?)c.SiteId).FirstOrDefault();
    }
}
