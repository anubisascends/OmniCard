using System.Text.RegularExpressions;
using OmniCard.Shared.Inventory;

namespace OmniCard.CardMatching.Sealed;

/// <summary>
/// Guesses a sealed product's <see cref="ProductCategory"/> from its TCGplayer name. Only a starting point
/// for a new product: the user can change it, and a linked product keeps its own.
/// Order matters: a "Booster Box Case" is a case, an "Elite Trainer Box" a bundle (not a booster box), a
/// "Booster Pack Art Bundle" a bundle, a "Collector Booster Display" a box.
/// </summary>
public static partial class SealedCategoryGuesser
{
    public static ProductCategory Guess(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return ProductCategory.Other;
        var n = name;
        if (Case().IsMatch(n)) return ProductCategory.Case;
        if (BoosterBox().IsMatch(n)) return ProductCategory.Box;
        if (Deck().IsMatch(n)) return ProductCategory.Deck;
        if (Bundle().IsMatch(n)) return ProductCategory.Bundle;
        if (Pack().IsMatch(n)) return ProductCategory.Pack;
        return ProductCategory.Other;
    }

    // "Case", "Display Case", "Master Case"; not "Showcase" / "Briefcase".
    [GeneratedRegex(@"\bcase\b", RegexOptions.IgnoreCase)]
    private static partial Regex Case();

    // Boxes of packs: "Booster Box", "Half Booster Box", "Booster Display", "Collector Booster Display",
    // a "Display" of anything (starter set display), "Draft Booster Box".
    [GeneratedRegex(@"\bbooster\s+box\b|\bdisplay\b", RegexOptions.IgnoreCase)]
    private static partial Regex BoosterBox();

    [GeneratedRegex(@"\bbundle\b|\belite\s+trainer\s+box\b|\bcollection\b|\bgift\b|\btrove\b|\bbuild\s*&\s*battle\b|\bprerelease\b|\bscene\s+box\b|\btin\b|\bkit\b|\bfat\s+pack\b|\bbox\s+set\b|\bbox\b", RegexOptions.IgnoreCase)]
    private static partial Regex Bundle();

    [GeneratedRegex(@"\bdeck\b|\bprecon\b|\bstarter\b|\bstructure\b", RegexOptions.IgnoreCase)]
    private static partial Regex Deck();

    [GeneratedRegex(@"\bpack\b|\bblister\b|\bbooster\b|\bsachet\b", RegexOptions.IgnoreCase)]
    private static partial Regex Pack();
}
