namespace OmniCard.Shared.Scanning;

/// <summary>Which scanner profile (<see cref="ScannerCalibrationProfile"/>) scans are read with when
/// nothing more specific is chosen. Persisted to <c>scanner-calibration.json</c>.</summary>
public sealed class ScannerCalibrationSettings
{
    /// <summary>The default profile's id; null or unknown = <see cref="ScannerCalibrationProfiles.FallbackId"/>.</summary>
    public string? DefaultProfileId { get; set; }
}

/// <summary>Reads and persists <see cref="ScannerCalibrationSettings"/> and lists the profiles to choose from.</summary>
public interface IScannerCalibrationSettingsService
{
    /// <summary>The current settings (never null); an unknown default is reported as the fallback.</summary>
    ScannerCalibrationSettings Get();

    /// <summary>Validates and persists. Returns the validation errors; nothing is saved unless empty.</summary>
    IReadOnlyList<string> Save(ScannerCalibrationSettings settings);

    /// <summary>Every profile that can be chosen.</summary>
    IReadOnlyList<ScannerCalibrationProfile> Profiles { get; }

    /// <summary>The profile with this id, or null.</summary>
    ScannerCalibrationProfile? Find(string? id);
}
