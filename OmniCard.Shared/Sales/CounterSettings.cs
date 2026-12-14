namespace OmniCard.Shared.Sales;

/// <summary>How one site taxes counter sales.</summary>
public sealed class SiteTaxSettings
{
    public const int MaxLabelLength = 64;
    public const decimal MaxRatePercent = 50m;

    /// <summary>The tax rate in percent (e.g. 8.25). 0 = no tax.</summary>
    public decimal RatePercent { get; set; }
    /// <summary>What the receipt calls it.</summary>
    public string Label { get; set; } = "Sales tax";
    /// <summary>Shelf prices already include the tax (VAT-style); otherwise it is added at checkout.</summary>
    public bool PricesIncludeTax { get; set; }
    /// <summary>Whether single cards are taxed (each cart line can still be switched).</summary>
    public bool TaxSingles { get; set; } = true;
    /// <summary>Whether sealed product (boxes, packs, decks…) is taxed.</summary>
    public bool TaxSealed { get; set; } = true;
}

/// <summary>Settings of the store's register, Sales ▸ Counter (<c>counter-settings.json</c> in the data
/// directory): each site's tax, the shelf price of an unlisted single by condition, and the shared walk-in
/// customer that sales without a named customer are made to.</summary>
public sealed class CounterSettings
{
    public static readonly string[] Conditions = ["NM", "LP", "MP", "HP", "DMG"];

    /// <summary>Each site's tax (site id → settings). A site with none charges no tax.</summary>
    public Dictionary<int, SiteTaxSettings> SiteTax { get; set; } = [];

    /// <summary>An unlisted single's shelf price as a percentage of its market price, per condition (NM, LP, MP,
    /// HP, DMG). A missing condition sells at 100 %. A listed copy sells at its listed price.</summary>
    public Dictionary<string, decimal> ConditionPricePercents { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NM"] = 100m, ["LP"] = 90m, ["MP"] = 75m, ["HP"] = 60m, ["DMG"] = 40m,
    };

    /// <summary>Sites whose counter sells only while the register is open (off for every site by default).</summary>
    public List<int> ShiftRequiredSiteIds { get; set; } = [];

    /// <summary>On a register, minutes without input before the counter locks back to the PIN pad (0 = never).</summary>
    public int IdleLockMinutes { get; set; } = DefaultIdleLockMinutes;
    public const int DefaultIdleLockMinutes = 5;
    public const int MaxIdleLockMinutes = 240;

    /// <summary>A sale whose discounts are more than this percentage of what can be discounted needs
    /// <c>sales.counter.largediscount</c> (or a manager's approval) to be paid, and is written to the audit log.
    /// Null = no limit.</summary>
    public decimal? DiscountLimitPercent { get; set; }

    /// <summary>The customer a counter sale is made to when the cashier names nobody (made on first use).</summary>
    public int? WalkInCustomerId { get; set; }
    /// <summary>When the walk-in customer was made: with the id, it tells that customer apart from another one that
    /// got the same id (a settings file kept across a database swap).</summary>
    public DateTime? WalkInCustomerCreatedAt { get; set; }

    /// <summary>The percentage of market an unlisted single in <paramref name="condition"/> sells at.</summary>
    public decimal ConditionPercent(string? condition) =>
        condition is not null && ConditionPricePercents.TryGetValue(condition.Trim(), out var pct) ? pct : 100m;

    public bool RequiresShift(int siteId) => ShiftRequiredSiteIds.Contains(siteId);

    public SiteTaxSettings TaxFor(int siteId) => SiteTax.GetValueOrDefault(siteId) ?? new SiteTaxSettings { RatePercent = 0m };
}
