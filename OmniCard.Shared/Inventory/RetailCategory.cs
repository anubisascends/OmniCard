namespace OmniCard.Shared.Inventory;

/// <summary>
/// What kind of store product a <see cref="Product"/> is: TCG sealed product or general retail (supplies, board
/// games, snacks…). Separate from <see cref="ProductCategory"/>, which is a sealed product's packaging type (box,
/// pack…). Every product made before general retail existed is <see cref="SealedTcg"/>; singles are always
/// <see cref="SealedTcg"/> too and never read it. Stored as its name.
/// </summary>
public enum RetailCategory
{
    /// <summary>Booster boxes, packs, cases, starter decks, bundles. Needs a game.</summary>
    SealedTcg,
    /// <summary>Sleeves, deck boxes, playmats, binders, toploaders.</summary>
    Supplies,
    BoardGames,
    /// <summary>Miniatures, paints, RPG books, dice.</summary>
    MiniaturesAndRpg,
    SnacksAndBeverages,
    ApparelAndMerch,
    Other,
}

public static class RetailCategories
{
    /// <summary>Whether a product of <paramref name="category"/> must name a card game (only TCG sealed product).</summary>
    public static bool NeedsGame(RetailCategory category) => category == RetailCategory.SealedTcg;

    /// <summary>The seeded department (<see cref="Departments"/> system key) a product of <paramref name="category"/>
    /// most likely sells under: what the product editor suggests when no department is picked.</summary>
    public static string DepartmentKey(RetailCategory category) => category switch
    {
        RetailCategory.SealedTcg => Departments.TcgSealed,
        RetailCategory.Supplies => Departments.Accessories,
        RetailCategory.BoardGames or RetailCategory.MiniaturesAndRpg => Departments.Tabletop,
        RetailCategory.SnacksAndBeverages => Departments.Concessions,
        _ => Departments.Misc,
    };
}
