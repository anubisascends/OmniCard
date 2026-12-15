using System.Text.Json;
using System.Text.Json.Serialization;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.Pricing;

/// <summary>File-backed <see cref="BulkPricingSettings"/> (<c>bulk-pricing.json</c> in the data directory). Rules are
/// cleaned on read and write, and the current set is published as <see cref="BulkRules.Current"/> for the code
/// that has no service to ask (search, price hydration).</summary>
public sealed class BulkPricingSettingsService : IBulkPricingSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;
    private readonly object _lock = new();
    private BulkRules _rules;

    public BulkPricingSettingsService(IDataPathService dataPathService)
    {
        _filePath = Path.Combine(dataPathService.DataDirectory, "bulk-pricing.json");
        _rules = new BulkRules(Get());
        BulkRules.SetCurrent(_rules);
    }

    public BulkRules Rules => Volatile.Read(ref _rules);

    public BulkPricingSettings Get()
    {
        BulkPricingSettings settings;
        lock (_lock)
        {
            try
            {
                settings = File.Exists(_filePath)
                    ? JsonSerializer.Deserialize<BulkPricingSettings>(File.ReadAllText(_filePath), JsonOptions) ?? new()
                    : new BulkPricingSettings();
            }
            catch (JsonException)
            {
                settings = new BulkPricingSettings();
            }
        }
        Normalize(settings);
        return settings;
    }

    public void Save(BulkPricingSettings settings)
    {
        Normalize(settings);
        lock (_lock)
        {
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
            var rules = new BulkRules(settings);
            Volatile.Write(ref _rules, rules);
            BulkRules.SetCurrent(rules);
        }
    }

    /// <summary>Drops broken rules, rounds money to the cent and keeps the first rule of each game × finish
    /// (× foil type). Rules are ordered all games first, then by game and finish.</summary>
    public static void Normalize(BulkPricingSettings settings)
    {
        var seen = new HashSet<(Shared.Cards.CardGame?, BulkFinish, string)>();
        var kept = new List<BulkPricingRule>();
        foreach (var rule in settings.Rules ?? [])
        {
            if (rule is null || !Enum.IsDefined(rule.Finish)) continue;
            if (rule.Game is { } g && !Enum.IsDefined(g)) continue;
            rule.FoilType = rule.Finish == BulkFinish.FoilType ? rule.FoilType?.Trim() : null;
            if (rule.Finish == BulkFinish.FoilType && string.IsNullOrEmpty(rule.FoilType)) continue;
            if (rule.FoilType is { Length: > 100 }) rule.FoilType = rule.FoilType[..100];
            rule.Threshold = Math.Round(Math.Clamp(rule.Threshold, 0m, 100_000m), 2);
            rule.Price = Math.Round(Math.Clamp(rule.Price, 0m, 1_000_000m), 2);
            rule.PerCards = rule.PerCards > 0 ? Math.Min(rule.PerCards, 1_000_000) : BulkPricingRule.DefaultPerCards;
            if (!seen.Add((rule.Game, rule.Finish, (rule.FoilType ?? "").ToUpperInvariant()))) continue;
            kept.Add(rule);
        }
        settings.Rules = kept
            .OrderBy(r => r.Game.HasValue)
            .ThenBy(r => r.Game)
            .ThenBy(r => r.Finish)
            .ThenBy(r => r.FoilType, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
