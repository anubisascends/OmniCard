using OmniCard.Shared.Pricing;

namespace OmniCard.Tests.Fakes;

/// <summary>Bulk pricing held in memory (no file), for services that take <see cref="IBulkPricingSettingsService"/>.</summary>
public sealed class FakeBulkPricing(params BulkPricingRule[] rules) : IBulkPricingSettingsService
{
    private BulkPricingSettings _settings = new() { Rules = [.. rules] };

    public BulkPricingSettings Get() => _settings;
    public void Save(BulkPricingSettings settings) => _settings = settings;
    public BulkRules Rules => new(_settings);
}
