using System.Text.Json;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.Pricing;

/// <summary>File-backed <see cref="PricingSettings"/> (<c>pricing-settings.json</c> in the data directory). Values
/// are cleaned on read and write.</summary>
public sealed class PricingSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _filePath;
    private readonly object _lock = new();

    public PricingSettingsService(IDataPathService dataPathService)
    {
        _filePath = Path.Combine(dataPathService.DataDirectory, "pricing-settings.json");
    }

    public PricingSettings Get()
    {
        PricingSettings settings;
        lock (_lock)
        {
            try
            {
                settings = File.Exists(_filePath)
                    ? JsonSerializer.Deserialize<PricingSettings>(File.ReadAllText(_filePath), JsonOptions) ?? new()
                    : new PricingSettings();
            }
            catch (JsonException)
            {
                settings = new PricingSettings();
            }
        }
        Normalize(settings);
        return settings;
    }

    public void Save(PricingSettings settings)
    {
        Normalize(settings);
        lock (_lock)
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
    }

    /// <summary>A deleted site's automatic reprice passes to the site its locations moved to.</summary>
    public void MoveSite(int fromSiteId, int toSiteId)
    {
        lock (_lock)
        {
            var settings = Get();
            if (!settings.AutoRepriceSiteIds.Remove(fromSiteId)) return;
            if (!settings.AutoRepriceSiteIds.Contains(toSiteId)) settings.AutoRepriceSiteIds.Add(toSiteId);
            Save(settings);
        }
    }

    private static void Normalize(PricingSettings settings)
    {
        settings.AutoRepriceSiteIds = (settings.AutoRepriceSiteIds ?? []).Where(id => id > 0).Distinct().Order().ToList();
        settings.MaxChangePercent = settings.MaxChangePercent is > 0 and <= 100m
            ? Math.Round(settings.MaxChangePercent, 2)
            : PricingSettings.DefaultMaxChangePercent;
    }
}
