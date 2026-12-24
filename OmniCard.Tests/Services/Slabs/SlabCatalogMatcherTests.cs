using Moq;
using OmniCard.Collection.Slabs;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Slabs;

namespace OmniCard.Tests.Services.Slabs;

public class SlabCatalogMatcherTests
{
    [Theory]
    [InlineData("POKEMON GAME", CardGame.Pokemon)]
    [InlineData("POKÉMON SWORD & SHIELD", CardGame.Pokemon)]
    [InlineData("MAGIC THE GATHERING ALPHA", CardGame.Mtg)]
    [InlineData("MAGIC THE GATHERING FINAL FANTASY", CardGame.Mtg)]
    [InlineData("YU-GI-OH! MAGIC RULER 1ST EDITION", CardGame.YuGiOh)]
    [InlineData("STAR WARS UNLIMITED SPARK OF REBELLION", CardGame.StarWarsUnlimited)]
    [InlineData("STAR WARS TOPPS", null)]
    [InlineData("TOPPS BASEBALL", null)]
    public void Game_ComesFromTheBrand(string brand, CardGame? expected) =>
        Assert.Equal(expected, SlabCatalogMatcher.GuessGame(new SlabVerificationResult { SetName = brand }));

    [Fact]
    public void Match_NumberAndName_PutTheRightPrintingFirst()
    {
        var match = Match(new() { SetName = "POKEMON BASE SET", CardName = "CHARIZARD-HOLO", CardNumber = "4" },
            Card("a", "Charizard", "Base Set", "4/102"),
            Card("b", "Charizard", "Base Set 2", "4/130"),
            Card("c", "Dark Charizard", "Team Rocket", "4/82"),
            Card("d", "Charizard", "Expedition", "6/165"),
            Card("e", "Clefairy Doll", "Base Set", "70/102"));

        Assert.Equal(CardGame.Pokemon, match.Game);
        Assert.Equal("a", match.Candidates[0].GameSpecificId);
        Assert.DoesNotContain(match.Candidates, c => c.GameSpecificId == "e");
    }

    [Fact]
    public void Match_IsConfident_OnlyWhenOneStandsOut()
    {
        var cert = new SlabVerificationResult { SetName = "POKEMON GAME", CardName = "CHARIZARD", CardNumber = "4" };
        Assert.True(Match(cert, Card("a", "Charizard", "Base Set", "4/102"), Card("d", "Charizard", "Expedition", "6/165")).Confident);
        Assert.False(Match(cert, Card("a", "Charizard", "Base Set", "4/102"), Card("b", "Charizard", "Base Set 2", "4/130")).Confident);
    }

    [Fact]
    public void Match_AJapaneseLabel_PrefersTheJapanesePrinting()
    {
        var match = Match(new() { SetName = "MAGIC WAR OF THE SPARK JAPANESE", CardName = "LILIANA, DREADHORDE GENERAL", CardNumber = "97" },
            Card("en", "Liliana, Dreadhorde General", "War of the Spark", "97", "en"),
            Card("ja", "Liliana, Dreadhorde General", "War of the Spark", "97", "ja"));
        Assert.Equal(("ja", "ja"), (match.Language, match.Candidates[0].GameSpecificId));
    }

    [Fact]
    public void Match_AnUnknownGame_OffersNothing()
    {
        var match = Match(new() { SetName = "TOPPS BASEBALL", CardName = "MICKEY MANTLE", CardNumber = "311" }, Card("a", "Mickey", "X", "311"));
        Assert.Null(match.Game);
        Assert.Empty(match.Candidates);
        Assert.False(match.Confident);
    }

    private static CardMatch Card(string id, string name, string set, string number, string? language = null) =>
        new() { GameSpecificId = id, Name = name, SetName = set, SetCode = id, CollectorNumber = number, Language = language };

    /// <summary>A catalog whose search finds cards holding every word that isn't the collector number.</summary>
    private static SlabCatalogMatch Match(SlabVerificationResult cert, params CardMatch[] cards)
    {
        var game = new Mock<ICardGameService>();
        game.Setup(g => g.SearchCards(It.IsAny<string>(), It.IsAny<int>())).Returns((string q, int limit) => cards
            .Where(c => q.Split(' ').Where(w => !w.Any(char.IsDigit)).All(w => c.Name.Contains(w.Trim(','), StringComparison.OrdinalIgnoreCase)))
            .Take(limit).ToList());
        return SlabCatalogMatcher.Match(cert, new Dictionary<CardGame, ICardGameService>
            { [CardGame.Pokemon] = game.Object, [CardGame.Mtg] = game.Object });
    }
}
