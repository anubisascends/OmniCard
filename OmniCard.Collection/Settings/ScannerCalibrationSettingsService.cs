using System.Text;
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

    /// <summary>Limits on a custom profile's numbers: wide enough for any sheet-fed scanner, narrow enough
    /// that a typo can't turn every scan into something unreadable.</summary>
    internal const double MaxOffsetMm = 10, MinStretch = 0.8, MaxStretch = 1.2, MinCoverage = 0.5, MaxCoverage = 1.5;
    internal const int MaxSettingLines = 40, MaxNameLength = 80;

    private readonly string _filePath;
    private readonly object _lock = new();

    public ScannerCalibrationSettingsService(IDataPathService dataPathService)
    {
        _filePath = Path.Combine(dataPathService.DataDirectory, "scanner-calibration.json");
    }

    public IReadOnlyList<ScannerCalibrationProfile> Profiles
    {
        get
        {
            var custom = Load().CustomProfiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase);
            return [.. ScannerCalibrationProfiles.BuiltIn, ScannerCalibrationProfiles.Auto, .. custom];
        }
    }

    public ScannerCalibrationProfile? Find(string? id) => Find(Load(), id);

    private static ScannerCalibrationProfile? Find(ScannerCalibrationSettings s, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        id = id.Trim();
        if (Same(id, ScannerCalibrationProfiles.AutoId)) return ScannerCalibrationProfiles.Auto;
        return ScannerCalibrationProfiles.BuiltIn.FirstOrDefault(p => Same(p.Id, id))
            ?? s.CustomProfiles.FirstOrDefault(p => Same(p.Id, id));
    }

    public ScannerCalibrationSettings Get()
    {
        var s = Load();
        s.DefaultProfileId = Find(s, s.DefaultProfileId)?.Id ?? ScannerCalibrationProfiles.FallbackId;
        s.SiteDefaults = s.SiteDefaults
            .Select(kv => (kv.Key, Profile: Find(s, kv.Value)))
            .Where(x => x.Profile is not null)
            .ToDictionary(x => x.Key, x => x.Profile!.Id);
        return s;
    }

    public ScannerCalibrationProfile DefaultFor(int? siteId)
    {
        var s = Load();
        if (siteId is { } site && s.SiteDefaults.TryGetValue(site, out var siteProfile) && Find(s, siteProfile) is { } p)
            return p;
        return Find(s, s.DefaultProfileId) ?? ScannerCalibrationProfiles.Fi8170;
    }

    public IReadOnlyList<string> SetDefault(string? profileId)
    {
        lock (_lock)
        {
            var s = Load();
            if (Find(s, profileId) is not { } profile)
                return [$"Unknown scanner profile '{profileId}'."];
            s.DefaultProfileId = profile.Id;
            Write(s);
            return [];
        }
    }

    public IReadOnlyList<string> SetSiteDefault(int siteId, string? profileId)
    {
        if (siteId <= 0) return ["Unknown site."];
        lock (_lock)
        {
            var s = Load();
            if (string.IsNullOrWhiteSpace(profileId))
                s.SiteDefaults.Remove(siteId);
            else if (Find(s, profileId) is { } profile)
                s.SiteDefaults[siteId] = profile.Id;
            else
                return [$"Unknown scanner profile '{profileId}'."];
            Write(s);
            return [];
        }
    }

    public (ScannerCalibrationProfile? Profile, IReadOnlyList<string> Errors) SaveCustom(string? id, ScannerCalibrationProfile profile)
    {
        lock (_lock)
        {
            var s = Load();
            ScannerCalibrationProfile? existing = null;
            if (id is not null)
            {
                existing = s.CustomProfiles.FirstOrDefault(p => Same(p.Id, id));
                if (existing is null)
                    return (null, [ScannerCalibrationProfiles.IsReserved(id)
                        ? "Built-in scanner profiles can't be changed. Copy one instead."
                        : $"Unknown scanner profile '{id}'."]);
            }

            var cleaned = Clean(profile);
            var errors = Validate(cleaned);
            var name = cleaned.Name;
            if (ScannerCalibrationProfiles.BuiltIn.Append(ScannerCalibrationProfiles.Auto).Concat(s.CustomProfiles)
                .Any(p => p != existing && string.Equals(p.Name.Trim(), name, StringComparison.CurrentCultureIgnoreCase)))
                errors.Add($"A scanner profile named '{name}' already exists.");
            if (errors.Count > 0) return (null, errors);

            var saved = cleaned with
            {
                Id = existing?.Id ?? NewId(s, name), BuiltIn = false, Verified = false, Detect = false, SettingsDownload = null,
            };
            if (existing is not null) s.CustomProfiles.Remove(existing);
            s.CustomProfiles.Add(saved);
            Write(s);
            return (saved, []);
        }
    }

    public bool DeleteCustom(string id)
    {
        lock (_lock)
        {
            var s = Load();
            var existing = s.CustomProfiles.FirstOrDefault(p => Same(p.Id, id));
            if (existing is null) return false;
            s.CustomProfiles.Remove(existing);
            foreach (var site in s.SiteDefaults.Where(kv => Same(kv.Value, existing.Id)).Select(kv => kv.Key).ToList())
                s.SiteDefaults.Remove(site);
            if (Same(s.DefaultProfileId, existing.Id)) s.DefaultProfileId = null;
            Write(s);
            return true;
        }
    }

    private static ScannerCalibrationProfile Clean(ScannerCalibrationProfile p) => p with
    {
        Name = (p.Name ?? "").Trim(),
        Software = string.IsNullOrWhiteSpace(p.Software) ? null : p.Software.Trim(),
        Settings = (p.Settings ?? [])
            .Where(l => !string.IsNullOrWhiteSpace(l.Setting))
            .Select(l => new ScannerSettingLine(l.Setting.Trim(), (l.Value ?? "").Trim()))
            .ToList(),
        // A reference profile uses its scans as they are; the numbers would only mislead.
        Calibration = p.Calibration is null ? ScannerCalibration.Reference
            : p.Calibration.IsReference ? ScannerCalibration.Reference
            : p.Calibration,
    };

    /// <summary>Checks a custom profile's name, numbers and tone curve.</summary>
    internal static List<string> Validate(ScannerCalibrationProfile p)
    {
        var errors = new List<string>();
        if (p.Name.Length == 0) errors.Add("Give the scanner profile a name.");
        else if (p.Name.Length > MaxNameLength) errors.Add($"The name can be at most {MaxNameLength} characters.");
        if (p.Settings.Count > MaxSettingLines) errors.Add($"At most {MaxSettingLines} scanner settings.");

        var c = p.Calibration;
        if (c.IsReference) return errors;
        if (!Finite(c.CenterOffsetXMm, c.CenterOffsetYMm, c.StretchX, c.StretchY, c.MinCoverage, c.MaxCoverage))
            errors.Add("Every number must be a number.");
        else
        {
            if (Math.Abs(c.CenterOffsetXMm) > MaxOffsetMm || Math.Abs(c.CenterOffsetYMm) > MaxOffsetMm)
                errors.Add($"The centre offsets must be within ±{MaxOffsetMm} mm.");
            if (c.StretchX is < MinStretch or > MaxStretch || c.StretchY is < MinStretch or > MaxStretch)
                errors.Add($"The stretch must be between {MinStretch} and {MaxStretch}.");
            if (c.MinCoverage < MinCoverage || c.MaxCoverage > MaxCoverage || c.MinCoverage >= c.MaxCoverage)
                errors.Add($"The coverage range must lie within {MinCoverage}–{MaxCoverage}, smallest first.");
        }
        if (c.DefaultDpi is < 50 or > 4800) errors.Add("The default resolution must be between 50 and 4800 dpi.");
        if (c.Tone is { } tone)
        {
            foreach (var channel in new[] { tone.Red, tone.Green, tone.Blue })
                if (channel is null || channel.Length != ToneCurve.Points || channel.Any(v => v is < 0 or > 255)
                    || channel.Zip(channel.Skip(1)).Any(x => x.First > x.Second))
                {
                    errors.Add($"Each colour curve needs {ToneCurve.Points} levels from 0 to 255 that never go down.");
                    break;
                }
        }
        return errors;
    }

    private static bool Finite(params double[] values) => values.All(double.IsFinite);

    private static string NewId(ScannerCalibrationSettings s, string name)
    {
        var slug = new StringBuilder();
        foreach (var ch in name.ToLowerInvariant())
            if (char.IsAsciiLetterOrDigit(ch)) slug.Append(ch);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        var stem = "custom-" + (slug.ToString().Trim('-') is { Length: > 0 } x ? x[..Math.Min(x.Length, 40)] : "scanner");
        var id = stem;
        for (int n = 2; Find(s, id) is not null || ScannerCalibrationProfiles.IsReserved(id); n++)
            id = $"{stem}-{n}";
        return id;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private ScannerCalibrationSettings Load()
    {
        lock (_lock)
        {
            if (!File.Exists(_filePath)) return new();
            try
            {
                var s = JsonSerializer.Deserialize<ScannerCalibrationSettings>(File.ReadAllText(_filePath), JsonOptions) ?? new();
                s.SiteDefaults ??= [];
                // A hand-edited file can't smuggle in an unvalidated or "built-in" profile.
                s.CustomProfiles = (s.CustomProfiles ?? [])
                    .Where(p => !string.IsNullOrWhiteSpace(p?.Id) && p.Calibration is not null
                        && !ScannerCalibrationProfiles.IsReserved(p.Id) && Validate(Clean(p)).Count == 0)
                    .Select(p => Clean(p) with { BuiltIn = false, Verified = false, Detect = false, SettingsDownload = null })
                    .ToList();
                return s;
            }
            catch (JsonException)
            {
                return new();
            }
        }
    }

    private void Write(ScannerCalibrationSettings s)
    {
        lock (_lock)
            File.WriteAllText(_filePath, JsonSerializer.Serialize(s, JsonOptions));
    }
}
