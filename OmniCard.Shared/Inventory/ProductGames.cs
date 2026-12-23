using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Inventory;

/// <summary>Reading a product's game where one is certain. Every single has a game; a store product (sealed,
/// supplies, board games, snacks…) may have none (<see cref="Product.Game"/> null = general retail).</summary>
public static class ProductGames
{
    /// <summary>The game of a product that must have one (a single, or a product on a game-only path).</summary>
    /// <exception cref="InvalidOperationException">The product has no game.</exception>
    public static CardGame RequiredGame(this Product product) =>
        product.Game ?? throw new InvalidOperationException(
            $"Product {product.Id} (\"{product.Name}\") has no game, but this path needs one.");
}
