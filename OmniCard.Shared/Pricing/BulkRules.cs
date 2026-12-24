using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Pricing;

/// <summary>
/// The one bulk rule: which <see cref="BulkPricingRule"/> covers a copy, whether the copy is bulk, and what it
/// is worth in a value total. The most specific rule wins: the game's rule for the copy's foil type, then the
/// game's non-foil / any-foil rule, then the all-games foil-type rule, then the all-games non-foil / any-foil
/// rule. A copy is bulk when a rule covers it and its market price is under the threshold, or it has none.
/// Decided from the price at hand, never stored, so a card whose price climbs leaves bulk on its own.
/// </summary>
public sealed class BulkRules
{
    public static readonly BulkRules None = new([]);

    private static BulkRules _global = None;
    private static readonly AsyncLocal<BulkRules?> Override = new();

    private readonly Dictionary<(CardGame? Game, BulkFinish Finish, string FoilType), BulkPricingRule> _rules = [];

    public BulkRules(IEnumerable<BulkPricingRule> rules)
    {
        foreach (var rule in rules)
            _rules.TryAdd(KeyOf(rule.Game, rule.Finish, rule.FoilType), rule);
    }

    public BulkRules(BulkPricingSettings settings) : this(settings.Rules) { }

    /// <summary>The rules in force, for code with no service to ask (search, price hydration). Set by the
    /// settings service; <see cref="Use"/> overrides it for the current async flow.</summary>
    public static BulkRules Current => Override.Value ?? Volatile.Read(ref _global);

    public static void SetCurrent(BulkRules rules) => Volatile.Write(ref _global, rules);

    /// <summary>Makes <paramref name="rules"/> current for this async flow until disposed (tests).</summary>
    public static IDisposable Use(BulkRules rules)
    {
        var previous = Override.Value;
        Override.Value = rules;
        return new Restore(() => Override.Value = previous);
    }

    public bool IsEmpty => _rules.Count == 0;

    public IReadOnlyCollection<BulkPricingRule> All => _rules.Values;

    /// <summary>The rule covering a copy of <paramref name="game"/> in this finish, or null.</summary>
    public BulkPricingRule? RuleFor(CardGame game, bool foil, string? foilType)
    {
        if (_rules.Count == 0) return null;
        foreach (var g in (CardGame?[])[game, null])
        {
            if (foil && !string.IsNullOrWhiteSpace(foilType)
                && _rules.TryGetValue(KeyOf(g, BulkFinish.FoilType, foilType), out var typed))
                return typed;
            if (_rules.TryGetValue(KeyOf(g, foil ? BulkFinish.Foil : BulkFinish.NonFoil, null), out var plain))
                return plain;
        }
        return null;
    }

    /// <summary>Whether a copy priced <paramref name="unitMarket"/> (null or ≤ 0 = no price) is bulk.</summary>
    public bool IsBulk(CardGame game, bool foil, string? foilType, decimal? unitMarket) =>
        RuleFor(game, foil, foilType) is { } rule && IsBulk(rule, unitMarket);

    public static bool IsBulk(BulkPricingRule rule, decimal? unitMarket) =>
        unitMarket is not > 0m || unitMarket < rule.Threshold;

    /// <summary>What one copy counts for in a value total: the bulk rate when it's bulk, else its market price.</summary>
    public decimal UnitValue(CardGame game, bool foil, string? foilType, decimal? unitMarket, bool graded = false) =>
        Evaluate(game, foil, foilType, unitMarket, graded).UnitValue;

    /// <summary>Whether a copy is bulk and what one copy counts for in a value total. A <paramref name="graded"/>
    /// copy (a slab) is never bulk.</summary>
    public BulkValue Evaluate(CardGame game, bool foil, string? foilType, decimal? unitMarket, bool graded = false)
    {
        var market = unitMarket is > 0m ? unitMarket.Value : 0m;
        return !graded && RuleFor(game, foil, foilType) is { } rule && IsBulk(rule, unitMarket)
            ? new BulkValue(true, market <= 0m, rule.UnitValue)
            : new BulkValue(false, false, market);
    }

    private static (CardGame?, BulkFinish, string) KeyOf(CardGame? game, BulkFinish finish, string? foilType) =>
        (game, finish, finish == BulkFinish.FoilType ? (foilType ?? "").Trim().ToUpperInvariant() : "");

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}

/// <summary>A copy's bulk verdict: <see cref="IsBulk"/>, whether it had no price (<see cref="Unpriced"/>), and what
/// one copy counts for in a value total.</summary>
public readonly record struct BulkValue(bool IsBulk, bool Unpriced, decimal UnitValue);
