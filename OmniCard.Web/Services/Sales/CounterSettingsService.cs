using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.Sales;

/// <summary>File-backed <see cref="CounterSettings"/> (<c>counter-settings.json</c> in the data directory). Values
/// are cleaned on read and write.</summary>
public sealed class CounterSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _filePath;
    private readonly object _lock = new();

    public CounterSettingsService(IDataPathService dataPathService)
    {
        _filePath = Path.Combine(dataPathService.DataDirectory, "counter-settings.json");
    }

    public CounterSettings Get()
    {
        CounterSettings settings;
        lock (_lock)
        {
            try
            {
                settings = File.Exists(_filePath)
                    ? JsonSerializer.Deserialize<CounterSettings>(File.ReadAllText(_filePath), JsonOptions) ?? new()
                    : new CounterSettings();
            }
            catch (JsonException)
            {
                settings = new CounterSettings();
            }
        }
        Normalize(settings);
        return settings;
    }

    public void Save(CounterSettings settings)
    {
        Normalize(settings);
        lock (_lock)
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
    }

    /// <summary>Applies <paramref name="change"/> to the stored settings under the file lock.</summary>
    public CounterSettings Update(Action<CounterSettings> change)
    {
        lock (_lock)
        {
            var settings = Get();
            change(settings);
            Save(settings);
            return settings;
        }
    }

    public const string WalkInName = "Walk-in";

    /// <summary>The walk-in customer's id, when the stored one is still that customer; else null. A settings file
    /// kept across a database swap can name someone else, who must never be treated as the walk-in.</summary>
    public int? WalkInCustomerId(OmniCardDbContext ctx)
    {
        var settings = Get();
        if (settings.WalkInCustomerId is not int id) return null;
        var customer = ctx.Customers.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.Name, c.CreatedAt }).FirstOrDefault();
        if (customer is null) return null;
        if (settings.WalkInCustomerCreatedAt is DateTime createdAt)
            return Math.Abs((customer.CreatedAt - createdAt).TotalSeconds) < 1 ? id : null;
        // Saved before the creation time was kept: trust it only while it's still the walk-in, and remember it.
        if (customer.Name != WalkInName) return null;
        Update(s => s.WalkInCustomerCreatedAt = customer.CreatedAt);
        return id;
    }

    /// <summary>Remembers <paramref name="customer"/> as the walk-in customer.</summary>
    public void SetWalkIn(Customer customer) => Update(s =>
    {
        s.WalkInCustomerId = customer.Id;
        s.WalkInCustomerCreatedAt = customer.CreatedAt;
    });

    /// <summary>A deleted site's tax settings go to <paramref name="toSiteId"/>, unless it has its own.</summary>
    public void MoveSiteTax(int fromSiteId, int toSiteId) => Update(s =>
    {
        if (s.SiteTax.Remove(fromSiteId, out var tax))
            s.SiteTax.TryAdd(toSiteId, tax);
        // A site that had to open its register makes the target need it too.
        if (s.ShiftRequiredSiteIds.Remove(fromSiteId) && !s.ShiftRequiredSiteIds.Contains(toSiteId))
            s.ShiftRequiredSiteIds.Add(toSiteId);
    });

    internal static void Normalize(CounterSettings s)
    {
        var given = s.ConditionPricePercents ?? [];
        s.ConditionPricePercents = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var condition in CounterSettings.Conditions)
            s.ConditionPricePercents[condition] = given.TryGetValue(condition, out var pct)
                ? Math.Round(Math.Clamp(pct, 0m, 200m), 2)
                : 100m;

        s.SiteTax = (s.SiteTax ?? []).Where(e => e.Key > 0 && e.Value is not null).ToDictionary(e => e.Key, e =>
        {
            var tax = e.Value;
            tax.RatePercent = Math.Round(Math.Clamp(tax.RatePercent, 0m, SiteTaxSettings.MaxRatePercent), 4);
            tax.Label = string.IsNullOrWhiteSpace(tax.Label) ? "Sales tax" : tax.Label.Trim();
            if (tax.Label.Length > SiteTaxSettings.MaxLabelLength) tax.Label = tax.Label[..SiteTaxSettings.MaxLabelLength];
            return tax;
        });
        s.ShiftRequiredSiteIds = (s.ShiftRequiredSiteIds ?? []).Where(id => id > 0).Distinct().ToList();
        if (s.WalkInCustomerId is <= 0) s.WalkInCustomerId = null;
    }
}
