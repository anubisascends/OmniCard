using OmniCard.Shared.Pricing;

namespace OmniCard.Collection.Pricing;

/// <summary>What a rule prices one copy (or sealed product) from.</summary>
/// <param name="Market">The catalog market price of the copy's printing and finish (a sealed product's market).</param>
/// <param name="Low">The catalog low price, when the source has one.</param>
/// <param name="Condition">The copy's condition (singles; NM, LP, MP, HP, DMG).</param>
/// <param name="Foil">The copy is foil (singles).</param>
/// <param name="Single">A single card (the condition and foil percentages apply); else sealed product.</param>
public sealed record PriceInputs(decimal? Market, decimal? Low, string? Condition = null, bool Foil = false, bool Single = true);

/// <summary>The price a rule gave and how: the base it started from (<see cref="BasePrice"/>, of
/// <see cref="BaseUsed"/>, which is <see cref="PriceBase.Market"/> when a low price was asked for but missing).</summary>
public sealed record RulePrice(decimal Price, PricingRule Rule, decimal BasePrice, PriceBase BaseUsed);

/// <summary>
/// The pricing-rule maths, pure: base price → × percent → × condition and foil percentages (singles) → held
/// between floor and ceiling → rounded (up, to the rounding's ending) → never over the ceiling. Which rule prices
/// a copy is the first of <see cref="InOrder"/> whose search it matches (the caller matches the search).
/// </summary>
public static class PriceRuleEngine
{
    /// <summary>The enabled rules that can price a copy in <paramref name="siteId"/>, in the order they are tried:
    /// that site's rules, then every-site rules, each by position. A null site (a sealed product's shelf price,
    /// which belongs to no one site) takes every-site rules only.</summary>
    public static IReadOnlyList<PricingRule> InOrder(IEnumerable<PricingRule> rules, int? siteId) =>
        rules.Where(r => r.Enabled && (r.SiteId is null || (siteId is not null && r.SiteId == siteId)))
            .OrderBy(r => r.SiteId is null ? 1 : 0)
            .ThenBy(r => r.Position)
            .ThenBy(r => r.Id)
            .ToList();

    /// <summary>The first rule of <paramref name="ordered"/> (from <see cref="InOrder"/>) for singles or sealed product
    /// whose search <paramref name="matches"/> the item; null when none does. That rule decides even when it can't
    /// price the item (no market price): a later, broader rule must not quietly price what it was written for.</summary>
    public static PricingRule? FirstMatch(IEnumerable<PricingRule> ordered, bool single, Func<PricingRule, bool> matches)
    {
        var target = single ? PricingTarget.Singles : PricingTarget.Sealed;
        return ordered.FirstOrDefault(rule => rule.Applies == target && matches(rule));
    }

    /// <summary>The price of the <see cref="FirstMatch"/>; null when no rule matches or it has no base price.</summary>
    public static RulePrice? Price(IEnumerable<PricingRule> ordered, PriceInputs input, Func<PricingRule, bool> matches,
        Func<string?, decimal> counterConditionPercent) =>
        FirstMatch(ordered, input.Single, matches) is { } rule ? Price(rule, input, counterConditionPercent) : null;

    /// <summary>What <paramref name="rule"/> prices <paramref name="input"/> at, or null when there is no base price.</summary>
    public static RulePrice? Price(PricingRule rule, PriceInputs input, Func<string?, decimal> counterConditionPercent)
    {
        var market = Positive(input.Market);
        var low = Positive(input.Low);
        var (basePrice, used) = rule.Base switch
        {
            PriceBase.Low => low is decimal l ? (l, PriceBase.Low) : (market, PriceBase.Market),
            PriceBase.HigherOfMarketAndLow => Pick(market, low, Math.Max),
            PriceBase.LowerOfMarketAndLow => Pick(market, low, Math.Min),
            _ => (market, PriceBase.Market),
        };
        if (basePrice is not decimal b) return null;

        var price = b * rule.Percent / 100m;
        if (input.Single)
        {
            var table = rule.ConditionTable();
            var conditionPercent = table is null
                ? counterConditionPercent(input.Condition)
                : input.Condition is not null && table.TryGetValue(input.Condition.Trim(), out var pct) ? pct : 100m;
            price = price * conditionPercent / 100m;
            if (input.Foil && rule.FoilPercent is decimal foil)
                price = price * foil / 100m;
        }

        if (rule.Floor is decimal floor && price < floor) price = floor;
        if (rule.Ceiling is decimal ceiling && price > ceiling) price = ceiling;
        price = Round(price, rule.Rounding);
        if (rule.Ceiling is decimal cap && price > cap) price = cap;
        return new RulePrice(price, rule, b, used);
    }

    /// <summary><paramref name="price"/> rounded as <paramref name="rounding"/> says: to the cent (half away from
    /// zero), or up to the next price ending in .99, in .49 or .99, in a quarter, or a whole dollar. A price that
    /// already ends that way stays.</summary>
    public static decimal Round(decimal price, PriceRounding rounding)
    {
        var cents = Math.Round(price, 2, MidpointRounding.AwayFromZero);
        if (cents <= 0) return 0m;
        return rounding switch
        {
            PriceRounding.Cents99 => UpToEnding(cents, 1.00m, 0.99m),
            PriceRounding.Cents49And99 => UpToEnding(cents, 0.50m, 0.49m),
            PriceRounding.Quarter => Math.Ceiling(cents * 4m) / 4m,
            PriceRounding.WholeDollar => Math.Ceiling(cents),
            _ => cents,
        };
    }

    /// <summary>The smallest price ≥ <paramref name="cents"/> of the form k × <paramref name="step"/> +
    /// <paramref name="ending"/> (k ≥ 0).</summary>
    private static decimal UpToEnding(decimal cents, decimal step, decimal ending)
    {
        var k = Math.Ceiling((cents - ending) / step);
        if (k < 0) k = 0;
        return k * step + ending;
    }

    /// <summary><paramref name="newPrice"/> held to within <paramref name="maxPercent"/> % of
    /// <paramref name="oldPrice"/> (either way), to the cent. An old price of 0 is not held.</summary>
    public static decimal LimitChange(decimal oldPrice, decimal newPrice, decimal maxPercent)
    {
        if (oldPrice <= 0 || maxPercent <= 0) return newPrice;
        var most = oldPrice * (1m + maxPercent / 100m);
        var least = oldPrice * (1m - Math.Min(maxPercent, 100m) / 100m);
        var held = Math.Clamp(newPrice, least, most);
        return held == newPrice ? newPrice : Math.Round(held, 2, MidpointRounding.AwayFromZero);
    }

    private static decimal? Positive(decimal? value) => value is decimal v && v > 0 ? v : null;

    private static (decimal?, PriceBase) Pick(decimal? market, decimal? low, Func<decimal, decimal, decimal> pick) =>
        (market, low) switch
        {
            (decimal m, decimal l) => (pick(m, l), pick(m, l) == l && l != m ? PriceBase.Low : PriceBase.Market),
            (decimal m, null) => (m, PriceBase.Market),
            (null, decimal l) => (l, PriceBase.Low),
            _ => (null, PriceBase.Market),
        };
}
