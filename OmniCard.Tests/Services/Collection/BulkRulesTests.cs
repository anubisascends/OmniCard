using OmniCard.Shared.Cards;
using OmniCard.Shared.Pricing;
using OmniCard.Web.Services.Pricing;

namespace OmniCard.Tests.Services.Collection;

public class BulkRulesTests
{
    private static BulkPricingRule Rule(CardGame? game, BulkFinish finish, decimal threshold, decimal price = 5m, int per = 1000,
        string? foilType = null) =>
        new() { Game = game, Finish = finish, FoilType = foilType, Threshold = threshold, Price = price, PerCards = per };

    [Fact]
    public void RuleFor_PicksTheMostSpecificRule()
    {
        var gameFoilType = Rule(CardGame.Mtg, BulkFinish.FoilType, 2m, foilType: "Etched");
        var gameFoil = Rule(CardGame.Mtg, BulkFinish.Foil, 1m);
        var gameNonFoil = Rule(CardGame.Mtg, BulkFinish.NonFoil, 0.25m);
        var allFoilType = Rule(null, BulkFinish.FoilType, 3m, foilType: "Galaxy");
        var allFoil = Rule(null, BulkFinish.Foil, 0.5m);
        var allNonFoil = Rule(null, BulkFinish.NonFoil, 0.1m);
        var rules = new BulkRules([allNonFoil, allFoil, allFoilType, gameNonFoil, gameFoil, gameFoilType]);

        Assert.Same(gameFoilType, rules.RuleFor(CardGame.Mtg, true, "etched"));
        Assert.Same(gameFoil, rules.RuleFor(CardGame.Mtg, true, "Rainbow"));
        Assert.Same(gameFoil, rules.RuleFor(CardGame.Mtg, true, null));
        // A game's any-foil rule beats an all-games foil-type rule.
        Assert.Same(gameFoil, rules.RuleFor(CardGame.Mtg, true, "Galaxy"));
        Assert.Same(gameNonFoil, rules.RuleFor(CardGame.Mtg, false, null));
        // A game with no rules of its own falls back to the all-games ones.
        Assert.Same(allFoilType, rules.RuleFor(CardGame.Pokemon, true, "galaxy"));
        Assert.Same(allFoil, rules.RuleFor(CardGame.Pokemon, true, "Holofoil"));
        Assert.Same(allNonFoil, rules.RuleFor(CardGame.Pokemon, false, "Holofoil"));
    }

    [Fact]
    public void RuleFor_NoRule_IsNeverBulk()
    {
        var rules = new BulkRules([Rule(CardGame.Mtg, BulkFinish.NonFoil, 0.25m)]);

        Assert.Null(rules.RuleFor(CardGame.Mtg, true, null));
        Assert.False(rules.IsBulk(CardGame.Pokemon, false, null, 0.01m));
        Assert.Equal(0.01m, rules.UnitValue(CardGame.Pokemon, false, null, 0.01m));
        Assert.True(BulkRules.None.IsEmpty);
    }

    [Theory]
    [InlineData(0.24, true)]
    [InlineData(0.25, false)] // strictly below the threshold
    [InlineData(3.00, false)]
    [InlineData(0.00, true)]  // no price = bulk
    public void IsBulk_BelowTheThresholdOrUnpriced(double price, bool bulk)
    {
        var rules = new BulkRules([Rule(CardGame.Mtg, BulkFinish.NonFoil, 0.25m)]);
        Assert.Equal(bulk, rules.IsBulk(CardGame.Mtg, false, null, (decimal)price));
    }

    [Fact]
    public void Evaluate_ProRatesTheBulkPrice_AndFlagsUnpriced()
    {
        var rules = new BulkRules([Rule(CardGame.Mtg, BulkFinish.NonFoil, 0.25m, price: 5m, per: 1000)]);

        var cheap = rules.Evaluate(CardGame.Mtg, false, null, 0.10m);
        Assert.True(cheap.IsBulk);
        Assert.False(cheap.Unpriced);
        Assert.Equal(0.005m, cheap.UnitValue);

        var none = rules.Evaluate(CardGame.Mtg, false, null, null);
        Assert.True(none.IsBulk);
        Assert.True(none.Unpriced);

        // The price climbed: no longer bulk, worth its own price again.
        var spiked = rules.Evaluate(CardGame.Mtg, false, null, 4.50m);
        Assert.False(spiked.IsBulk);
        Assert.Equal(4.50m, spiked.UnitValue);
    }

    [Fact]
    public void Use_OverridesCurrentForThisFlowOnly()
    {
        var rules = new BulkRules([Rule(CardGame.Mtg, BulkFinish.NonFoil, 0.25m)]);
        var before = BulkRules.Current;
        using (BulkRules.Use(rules))
            Assert.Same(rules, BulkRules.Current);
        Assert.Same(before, BulkRules.Current);
    }

    [Fact]
    public void Normalize_DropsBrokenAndDuplicateRules_AndOrdersAllGamesFirst()
    {
        var settings = new BulkPricingSettings
        {
            Rules =
            [
                Rule(CardGame.Pokemon, BulkFinish.Foil, 0.5m),
                Rule(CardGame.Mtg, BulkFinish.NonFoil, 0.254m, price: 5.005m, per: 0),
                Rule(CardGame.Mtg, BulkFinish.NonFoil, 1m),                       // duplicate: the first wins
                Rule(CardGame.Mtg, BulkFinish.FoilType, 1m, foilType: "  "),      // foil type missing
                Rule(CardGame.Mtg, BulkFinish.FoilType, 1m, foilType: " Etched "),
                Rule(CardGame.Mtg, BulkFinish.FoilType, 2m, foilType: "ETCHED"),  // same foil type
                Rule(null, BulkFinish.NonFoil, -1m, price: -3m, foilType: "ignored"),
            ],
        };

        BulkPricingSettingsService.Normalize(settings);

        Assert.Equal(4, settings.Rules.Count);
        Assert.Null(settings.Rules[0].Game);
        Assert.Equal(0m, settings.Rules[0].Threshold);
        Assert.Equal(0m, settings.Rules[0].Price);
        Assert.Null(settings.Rules[0].FoilType);
        var mtg = settings.Rules[1];
        Assert.Equal((CardGame.Mtg, BulkFinish.NonFoil), (mtg.Game!.Value, mtg.Finish));
        Assert.Equal(0.25m, mtg.Threshold);
        Assert.Equal(5.00m, mtg.Price);
        Assert.Equal(BulkPricingRule.DefaultPerCards, mtg.PerCards);
        Assert.Equal("Etched", settings.Rules[2].FoilType);
        Assert.Equal(CardGame.Pokemon, settings.Rules[3].Game);
    }
}
