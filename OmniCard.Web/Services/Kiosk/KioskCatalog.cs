using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Web.Api.Mapping;

namespace OmniCard.Web.Services.Kiosk;

/// <summary>The local card catalogs as a signed-in kiosk customer searches them (in stock or not), to put cards on their
/// buy list.</summary>
public sealed class KioskCatalog(ICardService cards, TimeProvider time)
{
    public const int MaxResults = 60;
    private const int MaxQueryLength = 100;
    private const int NumberCandidateLimit = 2000;
    private static readonly TimeSpan GamesFor = TimeSpan.FromMinutes(5);

    private (DateTimeOffset At, IReadOnlyList<BrowseGame> Games)? _games;

    public sealed record BrowseGame(string Game, string Name);

    /// <summary>The games whose catalog has been downloaded.</summary>
    public IReadOnlyList<BrowseGame> Games()
    {
        var now = time.GetUtcNow();
        if (_games is { } cached && now - cached.At < GamesFor) return cached.Games;
        var games = Enum.GetValues<CardGame>()
            .Where(HasCatalog)
            .Select(g => new BrowseGame(DtoMapping.GameId(g), DtoMapping.GameDisplayName(g)))
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _games = (now, games);
        return games;
    }

    private bool HasCatalog(CardGame game)
    {
        try
        {
            return cards.GetGameService(game).GetAvailableSets().Count > 0;
        }
        catch (Exception)
        {
            return false; // no catalog yet: the game just isn't offered
        }
    }

    /// <summary>Printings by name, or by collector number (those first).</summary>
    public IReadOnlyList<KioskCatalogCardDto> Search(CardGame game, string? q)
    {
        var text = (q ?? "").Trim();
        if (text.Length < 2) return [];
        if (text.Length > MaxQueryLength) text = text[..MaxQueryLength];

        var service = cards.GetGameService(game);
        var language = service is ICatalogLanguageAware ? " lang:en" : "";
        var seen = new HashSet<string>();
        var found = new List<CardMatch>();
        if (CollectorNumberQuery.TryParse(text, out var number))
            foreach (var term in number.CandidateTerms())
                found.AddRange(service.SearchCards(term + language, NumberCandidateLimit)
                    .Where(m => number.Matches(m.SetCode, m.CollectorNumber) && seen.Add(m.GameSpecificId)));
        found.AddRange(service.SearchCards(text + language, MaxResults).Where(m => seen.Add(m.GameSpecificId)));
        var id = DtoMapping.GameId(game);
        return found.Take(MaxResults)
            .Select(m => new KioskCatalogCardDto(id, m.GameSpecificId, m.Name, m.SetCode, m.SetName, m.CollectorNumber, m.Rarity, m.ImageUri))
            .ToList();
    }

    /// <summary>The catalog's own record of a card the kiosk names (its name only narrows the look-up), or null.</summary>
    public CardMatch? Find(CardGame game, string? cardId, string? name)
    {
        if (string.IsNullOrWhiteSpace(cardId) || string.IsNullOrWhiteSpace(name) || name.Length > 512) return null;
        return cards.GetGameService(game).GetPrintings(name).FirstOrDefault(m => m.GameSpecificId == cardId);
    }
}
