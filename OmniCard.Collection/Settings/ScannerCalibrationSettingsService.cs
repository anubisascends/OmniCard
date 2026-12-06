using System.Text.Json;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Settings;

namespace OmniCard.Collection.Settings;

/// <summary>
/// File-backed <see cref="IScannerCalibrationSettingsService"/>, persisting to <c>scanner-calibration.json</c> in
/// the data directory (mirrors <see cref="ScanFolderSettingsService"/>). Not <c>scanner-profiles.json</c>:
/// that file belongs to the retired TWAIN desktop app's per-scanner settings.
/// </summary>
public sealed class ScannerCalibrationSettingsService : IScannerCalibrationSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly object _lock = new();

    public ScannerCalibrationSettingsService(IDataPathService dataPathService)
    {
        _filePath = Path.Combine(dataPathService.DataDirectory, "scanner-calibration.json");
    }

    public IReadOnlyList<ScannerCalibrationProfile> Profiles => ScannerCalibrationProfiles.BuiltIn;

    public ScannerCalibrationProfile? Find(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? null
            : Profiles.FirstOrDefault(p => string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    public ScannerCalibrationSettings Get()
    {
        ScannerCalibrationSettings? settings = null;
        lock (_lock)
        {
            if (File.Exists(_filePath))
            {
                try
                {
                    settings = JsonSerializer.Deserialize<ScannerCalibrationSettings>(File.ReadAllText(_filePath), JsonOptions);
                }
                catch (JsonException)
                {
                    settings = null;
                }
            }
        }
        settings ??= new ScannerCalibrationSettings();
        settings.DefaultProfileId = Find(settings.DefaultProfileId)?.Id ?? ScannerCalibrationProfiles.FallbackId;
        return settings;
    }

    public IReadOnlyList<string> Save(ScannerCalibrationSettings settings)
    {
        if (Find(settings.DefaultProfileId) is not { } profile)
            return [$"Unknown scanner profile '{settings.DefaultProfileId}'."];
        lock (_lock)
            File.WriteAllText(_filePath, JsonSerializer.Serialize(
                new ScannerCalibrationSettings { DefaultProfileId = profile.Id }, JsonOptions));
        return [];
    }
}
