using OmniCard.CardMatching.Sealed;
using OmniCard.Shared.Inventory;

namespace OmniCard.Tests.Services.Inventory;

/// <summary>The category guessed for TCGplayer sealed product names (real names from TCGCSV, 2026-12).</summary>
public class SealedCategoryGuesserTests
{
    [Theory]
    // Cases first: a case of anything is a case.
    [InlineData("Disney Lorcana: Wilds Unknown Booster Box Case", ProductCategory.Case)]
    [InlineData("Marvel: Darkhold Destiny - Collector Booster Display Master Case", ProductCategory.Case)]
    [InlineData("Delta Reign Elite Trainer Box Case", ProductCategory.Case)]
    [InlineData("Marvel: Darkhold Destiny - Bundle Case", ProductCategory.Case)]
    // Boxes of packs.
    [InlineData("Disney Lorcana: Wilds Unknown Booster Box", ProductCategory.Box)]
    [InlineData("Delta Reign Half Booster Box", ProductCategory.Box)]
    [InlineData("Marvel: Darkhold Destiny - Booster Display", ProductCategory.Box)]
    [InlineData("Marvel: Darkhold Destiny - Collector Booster Display", ProductCategory.Box)]
    [InlineData("Disney Lorcana: Wilds Unknown 2-Player Starter Set Display", ProductCategory.Box)]
    [InlineData("Immortal Phoenix Booster Box  [1st Edition]", ProductCategory.Box)]
    // Decks.
    [InlineData("Disney Lorcana: Wilds Unknown 2-Player Starter Set", ProductCategory.Deck)]
    [InlineData("Structure Deck: HERO Force", ProductCategory.Deck)]
    [InlineData("Commander Deck - Animated Army", ProductCategory.Deck)]
    // Bundles and other boxed products.
    [InlineData("Delta Reign Elite Trainer Box", ProductCategory.Bundle)]
    [InlineData("Marvel: Darkhold Destiny - Bundle", ProductCategory.Bundle)]
    [InlineData("Delta Reign Booster Pack Art Bundle [Set of 4]", ProductCategory.Bundle)]
    [InlineData("Disney Lorcana: Wilds Unknown Illumineer's Trove", ProductCategory.Bundle)]
    [InlineData("Delta Reign Build & Battle Box", ProductCategory.Bundle)]
    [InlineData("Disney Lorcana: Wilds Unknown Prerelease Box", ProductCategory.Bundle)]
    [InlineData("Marvel: Darkhold Destiny - Scene Box (Assault on Asgard)", ProductCategory.Bundle)]
    // Packs.
    [InlineData("Disney Lorcana: Wilds Unknown Booster Pack", ProductCategory.Pack)]
    [InlineData("Disney Lorcana: Wilds Unknown Sleeved Booster Pack", ProductCategory.Pack)]
    [InlineData("Marvel: Darkhold Destiny - Collector Booster", ProductCategory.Pack)]
    [InlineData("Delta Reign 3 Pack Blister [Seel]", ProductCategory.Pack)]
    [InlineData("Double Pack Set Vol. 14", ProductCategory.Pack)]
    // Nothing recognisable.
    [InlineData("Ultra Pro Playmat", ProductCategory.Other)]
    [InlineData("", ProductCategory.Other)]
    public void Guess(string name, ProductCategory expected) =>
        Assert.Equal(expected, SealedCategoryGuesser.Guess(name));

    [Fact]
    public void Showcase_IsNotACase() =>
        Assert.NotEqual(ProductCategory.Case, SealedCategoryGuesser.Guess("Showcase Booster Pack"));
}
