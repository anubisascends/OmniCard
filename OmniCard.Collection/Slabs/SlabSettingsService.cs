using System.Text.Json;
using OmniCard.Shared.Settings;

namespace OmniCard.Collection.Slabs;

public sealed class SlabSettings
{
    public const int MinCacheDays = 1;
    public const int MaxCacheDays = 365;

    /// <summary>How long a certificate's answer is used before the company is asked again.</summary>
    public int CacheDays { get; set; } = 30;
}

/// <summary>Slab verification settings in <c>slab-settings.json</c>. The API token isn't here: it's a credential.</summary>
public sealed class SlabSettingsService(IDataPathService dataPath)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _filePath = Path.Combine(dataPath.DataDirectory, "slab-settings.json");
    private readonly object _lock = new();

    public SlabSettings Get()
    {
        SlabSettings settings;
        lock (_lock)
        {
            try
            {
                settings = File.Exists(_filePath)
                    ? JsonSerializer.Deserialize<SlabSettings>(File.ReadAllText(_filePath), JsonOptions) ?? new()
                    : new();
            }
            catch (JsonException)
            {
                settings = new();
            }
        }
        settings.CacheDays = Math.Clamp(settings.CacheDays, SlabSettings.MinCacheDays, SlabSettings.MaxCacheDays);
        return settings;
    }

    public void Save(SlabSettings settings)
    {
        settings.CacheDays = Math.Clamp(settings.CacheDays, SlabSettings.MinCacheDays, SlabSettings.MaxCacheDays);
        lock (_lock)
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
