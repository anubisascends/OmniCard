using OmniCard.CardMatching.Search;
using OmniCard.Shared.Cards;

namespace OmniCard.Tests.Services.Games;

/// <summary>Per-game rarity ladders behind every rarity search (see <see cref="RarityScale"/>).</summary>
public class RarityScaleTests
{
    [Theory]
    // FFTCG: Common < Rare < Hero < Legend, Starter/Promo unranked.
    [InlineData(CardGame.FinalFantasy, "Rare", ComparisonOp.LessThan, "hero", true)]
    [InlineData(CardGame.FinalFantasy, "Hero", ComparisonOp.LessThan, "hero", false)]
    [InlineData(CardGame.FinalFantasy, "Legend", ComparisonOp.GreaterThan, "h", true)]
    [InlineData(CardGame.FinalFantasy, "Promo", ComparisonOp.LessThan, "legend", false)]
    [InlineData(CardGame.FinalFantasy, "Promo", ComparisonOp.NotEqual, "hero", true)]
    [InlineData(CardGame.FinalFantasy, "Starter", ComparisonOp.Contains, "s", true)]
    // One Piece: C < UC < R < SR < SEC, and the words work.
    [InlineData(CardGame.OnePiece, "SR", ComparisonOp.GreaterOrEqual, "r", true)]
    [InlineData(CardGame.OnePiece, "UC", ComparisonOp.GreaterOrEqual, "rare", false)]
    [InlineData(CardGame.OnePiece, "SEC", ComparisonOp.GreaterThan, "super rare", true)]
    [InlineData(CardGame.OnePiece, "L", ComparisonOp.Contains, "leader", true)]
    [InlineData(CardGame.OnePiece, "SR", ComparisonOp.Contains, "r", false)] // r is Rare, not "contains r"
    // Riftbound: Common < Uncommon < Rare < Epic < Showcase.
    [InlineData(CardGame.Riftbound, "Epic", ComparisonOp.GreaterThan, "rare", true)]
    [InlineData(CardGame.Riftbound, "Showcase", ComparisonOp.LessThan, "epic", false)]
    // MTG (and games without a ladder): Scryfall's shorthands; a 3+ letter unranked word is a substring.
    [InlineData(CardGame.Mtg, "mythic", ComparisonOp.Contains, "m", true)]
    [InlineData(CardGame.Mtg, "common", ComparisonOp.Contains, "m", false)]
    [InlineData(CardGame.Mtg, "special", ComparisonOp.NotEqual, "common", true)]
    [InlineData(CardGame.Pokemon, "Shiny Holo Rare", ComparisonOp.Contains, "holo", true)]
    [InlineData(CardGame.Pokemon, "Shiny Holo Rare", ComparisonOp.Exact, "holo", false)]
    [InlineData(CardGame.Pokemon, "Uncommon", ComparisonOp.LessThan, "rare", true)]
    public void Matches(CardGame game, string rarity, ComparisonOp op, string value, bool expected) =>
        Assert.Equal(expected, RarityScale.Matches(game, rarity, op, value));

    [Fact]
    public void FinalFantasyLadder() =>
        Assert.Equal(["Common", "Rare", "Hero", "Legend"], RarityScale.OrderFor(CardGame.FinalFantasy));
}
