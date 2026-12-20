namespace OmniCard.Shared.CustomerHolds;

/// <summary>Admin settings for holding copies for customers (<c>customer-hold-settings.json</c> in the data directory).</summary>
public sealed class CustomerHoldSettings
{
    public const int MaxHoldHours = 24 * 365;

    /// <summary>How long a hold lasts once its timer starts, in hours; null or 0 = holds don't expire.</summary>
    public int? DefaultHoldHours { get; set; } = 48;

    /// <summary>When the countdown starts: when the hold is confirmed, or when the customer is contacted.</summary>
    public HoldTimerStart TimerStartsOn { get; set; } = HoldTimerStart.OnHold;

    /// <summary>Release expired holds on their own (and offer the copies to the next customer); otherwise they stay
    /// "Expired — ready to release" until staff do it.</summary>
    public bool AutoReleaseExpired { get; set; }

    /// <summary>A hold this close to expiring (hours) is shown as expiring soon.</summary>
    public int ExpiringSoonHours { get; set; } = 12;

    /// <summary>Per site, the location held copies may be moved to when a hold is confirmed. No entry = they stay
    /// where they are.</summary>
    public Dictionary<int, int> SiteHoldLocationIds { get; set; } = [];

    /// <summary>The hold window, or null when holds don't expire.</summary>
    public TimeSpan? Window => DefaultHoldHours is int h and > 0 ? TimeSpan.FromHours(Math.Min(h, MaxHoldHours)) : null;

    /// <summary>Points every hold location in <paramref name="from"/> at <paramref name="to"/> (a location merge).
    /// Returns whether anything changed.</summary>
    public bool RepointLocations(IReadOnlyCollection<int> from, int to)
    {
        var sites = SiteHoldLocationIds.Where(kv => from.Contains(kv.Value)).Select(kv => kv.Key).ToList();
        foreach (var site in sites) SiteHoldLocationIds[site] = to;
        return sites.Count > 0;
    }
}

/// <summary>Reads and writes <see cref="CustomerHoldSettings"/>.</summary>
public interface ICustomerHoldSettingsService
{
    CustomerHoldSettings Get();
    void Save(CustomerHoldSettings settings);
}
