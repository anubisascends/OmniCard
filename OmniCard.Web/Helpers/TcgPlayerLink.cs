using Microsoft.EntityFrameworkCore;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;

namespace OmniCard.Web.Helpers;

/// <summary>
/// Builds a TCGPlayer URL for a card. When a real TCGplayer product id is known it deep-links to
/// the exact product page; otherwise it falls back to a name search scoped to the game's product
/// line.
///
/// For the TCGCSV-backed games (Pokémon, Yu-Gi-Oh!, FFTCG, Cyberpunk, Lorcana, Star Wars: Unlimited, Union Arena, Flesh and Blood, Gundam, Sorcery, Digimon, Dragon Ball Super, Riftbound) the card's
/// <see cref="Product.GameCardId"/> <em>is</em> the TCGplayer product id, so no extra lookup is
/// needed. MTG stores the Scryfall id in <c>GameCardId</c>, so its real product id is resolved
/// separately (from scryfall.db) and passed in via <paramref name="resolvedProductId"/>. One Piece
/// stores a set code (e.g. "OP01-001") with no TCGplayer id, so it always falls back to a search.
/// </summary>
public static class TcgPlayerLink
{
    public static string Build(CardGame game, string? gameCardId, string name, string? setName, int? resolvedProductId = null)
    {
        var productId = resolvedProductId
            ?? (int.TryParse(gameCardId, out var p) ? p : (int?)null);

        if (productId is int id)
            return $"https://www.tcgplayer.com/product/{id}";

        var query = string.IsNullOrWhiteSpace(setName) ? name : $"{name} {setName}";
        return $"https://www.tcgplayer.com/search/{LineSlug(game)}/product?q={Uri.EscapeDataString(query)}";
    }

    /// <summary>The TCGplayer product id (when known) and link for each owned card, keyed by lot id. MTG
    /// product ids come from the Scryfall catalog (etched foils prefer the etched id); the TCGCSV games'
    /// card id is the product id.</summary>
    public static Dictionary<int, (string Url, int? ProductId)> ForCards(
        IReadOnlyCollection<CollectionCard> cards, IDbContextFactory<ScryfallDbContext>? scryfallFactory)
    {
        var mtg = ScryfallTcgIdResolver.Resolve(scryfallFactory,
            cards.Where(c => c.Game == CardGame.Mtg).Select(c => c.GameCardId));
        var result = new Dictionary<int, (string, int?)>();
        foreach (var c in cards)
        {
            int? productId = null;
            if (c.Game == CardGame.Mtg)
            {
                var etched = c.IsFoil && (c.FoilType?.Contains("Etched", StringComparison.OrdinalIgnoreCase) ?? false);
                productId = mtg.GetValueOrDefault(c.GameCardId).Pick(etched);
            }
            else if (int.TryParse(c.GameCardId, out var p))
            {
                productId = p;
            }
            result[c.Id] = (Build(c.Game, c.GameCardId, c.Name, c.SetName, productId), productId);
        }
        return result;
    }

    /// <summary>The TCGplayer link for one catalog printing, looked up through the game's own catalog
    /// row so every game deep-links when the source knows the product: MTG's Scryfall row (etched foils
    /// prefer the etched product), One Piece's and Riftbound's pre-TCGCSV rows (their stored
    /// TCGplayer id) and the TCGCSV games' rows (the product id itself). Without a catalog row (no
    /// <paramref name="gameCardId"/>, an unknown id, an unreachable catalog) a numeric id is still taken
    /// as the product id, else it falls back to a name + set search. <paramref name="name"/> /
    /// <paramref name="setName"/> fill the search when the catalog row doesn't.</summary>
    public static string Resolve(
        ICardGameService? service, CardGame game, string? gameCardId, string? name, string? setName, bool etched)
    {
        object? row = null;
        if (service is not null && !string.IsNullOrWhiteSpace(gameCardId))
        {
            try { row = service.FindCardById(gameCardId); }
            catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
            {
                // Catalog missing or unreachable: a search link still gets the user there.
            }
        }

        var (rowName, rowSet) = NameAndSetOf(row);
        return Build(game, gameCardId, rowName ?? name ?? "", rowSet ?? setName, ProductIdOf(row, etched));
    }

    /// <summary>The TCGplayer product id a catalog row (as <see cref="ICardGameService.FindCardById"/>
    /// returns it) carries, or null when it has none.</summary>
    public static int? ProductIdOf(object? catalogRow, bool etched) => catalogRow switch
    {
        Card c => new ScryfallTcgIdResolver.Ids(c.TcgplayerId, c.TcgplayerEtchedId).Pick(etched),
        OptcgCard o => o.TcgplayerId,
        RiftboundCard r => int.TryParse(r.TcgplayerId, out var id) ? id : null,
        TcgCsvCard t => t.ProductId > 0 ? t.ProductId : null,
        _ => null,
    };

    private static (string? Name, string? SetName) NameAndSetOf(object? catalogRow) => catalogRow switch
    {
        Card c => (c.Name, c.SetName),
        OptcgCard o => (o.CardName, o.SetName),
        RiftboundCard r => (r.Name, r.SetName),
        TcgCsvCard t => (t.Name, t.SetName),
        _ => (null, null),
    };

    private static string LineSlug(CardGame game) => game switch
    {
        CardGame.Mtg => "magic",
        CardGame.OnePiece => "one-piece-card-game",
        CardGame.Riftbound => "riftbound",
        CardGame.Pokemon => "pokemon",
        CardGame.YuGiOh => "yugioh",
        CardGame.FinalFantasy => "final-fantasy-tcg",
        CardGame.Cyberpunk => "cyberpunk-tcg",
        CardGame.Lorcana => "lorcana-tcg",
        CardGame.StarWarsUnlimited => "star-wars-unlimited",
        CardGame.UnionArena => "union-arena",
        CardGame.FleshAndBlood => "flesh-and-blood-tcg",
        CardGame.Gundam => "gundam-card-game",
        CardGame.Sorcery => "sorcery-contested-realm",
        CardGame.Digimon => "digimon-card-game",
        CardGame.DragonBallSuper => "dragon-ball-super-ccg",
        _ => "all",
    };
}
