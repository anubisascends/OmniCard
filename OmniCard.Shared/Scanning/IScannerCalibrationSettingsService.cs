namespace OmniCard.Shared.Scanning;

/// <summary>Which scanner profile (<see cref="ScannerCalibrationProfile"/>) scans are read with when the
/// scan itself doesn't say, plus the administrator's own profiles. Persisted to <c>scanner-calibration.json</c>.</summary>
public sealed class ScannerCalibrationSettings
{
    /// <summary>The default profile's id; null or unknown = <see cref="ScannerCalibrationProfiles.FallbackId"/>.</summary>
    public string? DefaultProfileId { get; set; }

    /// <summary>Per-site defaults (site id → profile id): the scanner at that site. A site without one uses
    /// <see cref="DefaultProfileId"/>.</summary>
    public Dictionary<int, string> SiteDefaults { get; set; } = [];

    /// <summary>Profiles an administrator made (copied from a built-in one and adjusted). Never Verified.</summary>
    public List<ScannerCalibrationProfile> CustomProfiles { get; set; } = [];
}

/// <summary>Reads and persists <see cref="ScannerCalibrationSettings"/> and lists the profiles to choose from.</summary>
public interface IScannerCalibrationSettingsService
{
    /// <summary>The current settings (never null): an unknown default is reported as the fallback, and
    /// site defaults naming an unknown profile are left out.</summary>
    ScannerCalibrationSettings Get();

    /// <summary>Every profile that can be chosen: the built-in ones, then the custom ones by name.</summary>
    IReadOnlyList<ScannerCalibrationProfile> Profiles { get; }

    /// <summary>The profile with this id (case-insensitive), or null.</summary>
    ScannerCalibrationProfile? Find(string? id);

    /// <summary>The profile scans are read with at a site (null = no site known): the site's default, else
    /// the overall default.</summary>
    ScannerCalibrationProfile DefaultFor(int? siteId);

    /// <summary>Sets the overall default. Returns the validation errors; nothing is saved unless empty.</summary>
    IReadOnlyList<string> SetDefault(string? profileId);

    /// <summary>Sets (or, with a null/blank id, clears) a site's default. Returns the validation errors.</summary>
    IReadOnlyList<string> SetSiteDefault(int siteId, string? profileId);

    /// <summary>Creates (<paramref name="id"/> null) or replaces a custom profile. The id, BuiltIn and
    /// Verified of <paramref name="profile"/> are ignored. Returns the saved profile, or the errors.</summary>
    (ScannerCalibrationProfile? Profile, IReadOnlyList<string> Errors) SaveCustom(string? id, ScannerCalibrationProfile profile);

    /// <summary>Deletes a custom profile and the site defaults that named it (a default that named it falls
    /// back). False when there's no such custom profile.</summary>
    bool DeleteCustom(string id);
}
