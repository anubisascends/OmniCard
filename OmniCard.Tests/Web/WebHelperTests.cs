using OmniCard.Web.Services;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Web.Helpers;

namespace OmniCard.Tests.Web;

/// <summary>Unit tests for the web app's presentation helpers (TCGplayer deep-linking + live market
/// price hydration). These outlived the retired Razor pages — they back the SPA API controllers.</summary>
public class WebHelperTests
{
    private static readonly ICardService NoGameServices = new WebCardService([]);

    // --- TcgPlayerLink ---

    [Fact]
    public void TcgPlayerLink_NumericGameCardId_DeepLinksToProduct()
    {
        // TCGCSV games (Pokémon/Yu-Gi-Oh!/FFTCG/Riftbound) store the real TCGplayer product id.
        var url = TcgPlayerLink.Build(CardGame.Pokemon, "12345", "Pikachu", "Base Set");
        Assert.Equal("https://www.tcgplayer.com/product/12345", url);
    }

    [Fact]
    public void TcgPlayerLink_ResolvedProductId_DeepLinksToProduct()
    {
        // MTG stores a Scryfall GUID; the real product id is resolved and passed in explicitly.
        var url = TcgPlayerLink.Build(
            CardGame.Mtg, "9e1a...-guid", "Lightning Bolt", "Alpha", resolvedProductId: 987);
        Assert.Equal("https://www.tcgplayer.com/product/987", url);
    }

    [Fact]
    public void TcgPlayerLink_NonNumericId_NoResolution_FallsBackToScopedSearch()
    {
        // One Piece stores a set code (e.g. OP01-001) and has no TCGplayer id → search.
        var url = TcgPlayerLink.Build(CardGame.OnePiece, "OP01-001", "Monkey D. Luffy", "Romance Dawn");

        Assert.StartsWith("https://www.tcgplayer.com/search/one-piece-card-game/product?q=", url);
        Assert.Contains(Uri.EscapeDataString("Monkey D. Luffy Romance Dawn"), url);
    }

    [Fact]
    public void TcgPlayerLink_SearchWithoutSet_UsesNameOnly()
    {
        var url = TcgPlayerLink.Build(CardGame.OnePiece, "OP01-001", "Nami", setName: null);
        Assert.EndsWith("product?q=" + Uri.EscapeDataString("Nami"), url);
    }

    // --- TcgPlayerLink.Resolve (catalog row lookup) ---

    private static OmniCard.Tests.Fakes.ConfigurableGameService Catalog(object? row) =>
        new() { OnFindCardById = _ => row };

    [Theory]
    [InlineData(false, "https://www.tcgplayer.com/product/100")]
    [InlineData(true, "https://www.tcgplayer.com/product/200")]
    public void Resolve_Mtg_UsesScryfallRow_EtchedPrefersEtchedProduct(bool etched, string expected)
    {
        var row = new Card { Id = Guid.NewGuid(), Name = "Sol Ring", SetName = "Commander", TcgplayerId = 100, TcgplayerEtchedId = 200 };
        var url = TcgPlayerLink.Resolve(Catalog(row), CardGame.Mtg, row.Id.ToString(), null, null, etched);
        Assert.Equal(expected, url);
    }

    [Fact]
    public void Resolve_OnePieceLegacyRow_DeepLinksThroughItsTcgplayerId()
    {
        // Pre-TCGCSV One Piece rows are keyed by card-set id, not the product id: only the row knows it.
        var row = new OptcgCard { CardSetId = "OP01-001", CardName = "Roronoa Zoro", SetName = "Romance Dawn", TcgplayerId = 4321 };
        var url = TcgPlayerLink.Resolve(Catalog(row), CardGame.OnePiece, "OP01-001", null, null, etched: false);
        Assert.Equal("https://www.tcgplayer.com/product/4321", url);
    }

    [Fact]
    public void Resolve_RiftboundLegacyRow_ParsesItsStringTcgplayerId()
    {
        var row = new RiftboundCard { Id = "ogn-001", Name = "Jinx", SetName = "Origins", TcgplayerId = "777" };
        var url = TcgPlayerLink.Resolve(Catalog(row), CardGame.Riftbound, "ogn-001", null, null, etched: false);
        Assert.Equal("https://www.tcgplayer.com/product/777", url);
    }

    [Fact]
    public void Resolve_RowWithoutProduct_SearchesByTheRowsNameAndSet()
    {
        var row = new OptcgCard { CardSetId = "P-001", CardName = "Nami", SetName = "Promos" };
        var url = TcgPlayerLink.Resolve(Catalog(row), CardGame.OnePiece, "P-001", "ignored", "ignored", etched: false);
        Assert.EndsWith("product?q=" + Uri.EscapeDataString("Nami Promos"), url);
    }

    [Fact]
    public void Resolve_NoCatalogRow_NumericIdIsTheProduct_ElseSearchesTheGivenName()
    {
        Assert.Equal("https://www.tcgplayer.com/product/555",
            TcgPlayerLink.Resolve(Catalog(null), CardGame.Pokemon, "555", "Pikachu", null, etched: false));
        Assert.EndsWith("product?q=" + Uri.EscapeDataString("Luffy OP01"),
            TcgPlayerLink.Resolve(null, CardGame.OnePiece, null, "Luffy", "OP01", etched: false));
    }

    [Fact]
    public void Resolve_CatalogUnreachable_FallsBackToSearch()
    {
        var broken = new OmniCard.Tests.Fakes.ConfigurableGameService
        {
            OnFindCardById = _ => throw new Microsoft.Data.Sqlite.SqliteException("unavailable", 1),
        };
        var url = TcgPlayerLink.Resolve(broken, CardGame.Mtg, Guid.NewGuid().ToString(), "Sol Ring", null, etched: false);
        Assert.StartsWith("https://www.tcgplayer.com/search/magic/product?q=", url);
    }

    // --- TcgPlayerController ---

    [Fact]
    public void TcgPlayerController_Go_RedirectsToTheResolvedLink()
    {
        var row = new Card { Id = Guid.NewGuid(), Name = "Sol Ring", SetName = "Commander", TcgplayerId = 100 };
        var controller = new OmniCard.Web.Api.Controllers.TcgPlayerController([Catalog(row)]);

        var result = Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectResult>(
            controller.Go("Mtg", row.Id.ToString(), null, null));
        Assert.Equal("https://www.tcgplayer.com/product/100", result.Url);
    }

    [Theory]
    [InlineData("NotAGame", "x", null)]
    [InlineData("99", "x", null)]
    [InlineData("Mtg", null, null)]
    public void TcgPlayerController_Go_RejectsUnknownGameOrNothingToLookUp(string game, string? id, string? name)
    {
        var controller = new OmniCard.Web.Api.Controllers.TcgPlayerController([Catalog(null)]);
        Assert.IsType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>(controller.Go(game, id, name, null));
    }

    // --- MarketPriceHydrator ---

    [Fact]
    public void MarketPriceHydrator_Populate_SetsLivePricePerFoilGroup()
    {
        // MTG catalog returns different prices for foil vs non-foil printings of the same id.
        var game = new OmniCard.Tests.Fakes.ConfigurableGameService
        {
            OnGetCurrentPrices = (ids, foil) => ids.ToDictionary(id => id, _ => foil ? 20m : 5m),
        };
        var cardService = new WebCardService([game]);

        var plain = new CollectionCard { Game = CardGame.Mtg, GameCardId = "bolt", IsFoil = false };
        var foilCard = new CollectionCard { Game = CardGame.Mtg, GameCardId = "bolt", IsFoil = true };
        var traded = new CollectionCard { Game = CardGame.Mtg, GameCardId = "bolt", IsFoil = false, IsTraded = true };

        MarketPriceHydrator.Populate(cardService, [plain, foilCard, traded]);

        Assert.Equal(5m, plain.MarketPrice);
        Assert.Equal(20m, foilCard.MarketPrice);
        Assert.Equal(0m, traded.MarketPrice); // traded cards are excluded from live pricing
    }

    [Fact]
    public void MarketPriceHydrator_Populate_UnregisteredGame_LeavesPriceZero()
    {
        // No game services registered → GetGameService throws → cards keep 0 rather than blowing up.
        var card = new CollectionCard { Game = CardGame.Mtg, GameCardId = "x", MarketPrice = 0m };
        MarketPriceHydrator.Populate(NoGameServices, [card]);
        Assert.Equal(0m, card.MarketPrice);
    }
}
