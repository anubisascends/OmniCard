using System.Text.Json;
using OmniCard.Collection.Events;
using OmniCard.Shared.Events;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.Events;

/// <summary>Store-wide event settings, kept in <c>event-settings.json</c> in the data directory.</summary>
public sealed class EventSettingsService(IDataPathService dataPath, TimeProvider? clock = null)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _path = Path.Combine(dataPath.DataDirectory, "event-settings.json");
    private readonly object _lock = new();

    public EventSettings Get()
    {
        lock (_lock)
        {
            try
            {
                return File.Exists(_path) ? JsonSerializer.Deserialize<EventSettings>(File.ReadAllText(_path), Json) ?? new() : new();
            }
            catch (JsonException)
            {
                return new();
            }
        }
    }

    /// <exception cref="EventException">400: an unknown time zone or an impossible hold.</exception>
    public EventSettings Save(EventSettings settings)
    {
        settings.TimeZoneId = string.IsNullOrWhiteSpace(settings.TimeZoneId) ? null : settings.TimeZoneId.Trim();
        if (settings.TimeZoneId is string id)
            settings.TimeZoneId = EventSchedule.IanaId(EventSchedule.Zone(id) ?? throw new EventException(400, "bad-zone", $"Unknown time zone '{id}'."));
        if (settings.ReservationHoldHours is < 1 or > EventSettings.MaxHoldHours)
            throw new EventException(400, "bad-hold", $"Unpaid seats are kept 1 to {EventSettings.MaxHoldHours} hours.");
        lock (_lock)
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, Json));
        return settings;
    }

    public TimeZoneInfo ServerZone => (clock ?? TimeProvider.System).LocalTimeZone;

    /// <summary>The store's zone: the one set, else the server's.</summary>
    public TimeZoneInfo Zone() => EventSchedule.Zone(Get().TimeZoneId) ?? ServerZone;
}
