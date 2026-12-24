using System.Globalization;
using System.Text;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Slabs;

namespace OmniCard.Collection.Slabs;

/// <summary>Catalog cards a certificate may be for, best first; <see cref="Confident"/> when the first stands out.</summary>
public sealed record SlabCatalogMatch(CardGame? Game, string? Language, IReadOnlyList<CardMatch> Candidates, bool Confident);

/// <summary>Finds a graded card in the game catalogs from the words on its label. Best effort: PSA names sets its own way
/// ("POKEMON GAME" for Base Set), so the collector number and the name count most and the user picks.</summary>
public static class SlabCatalogMatcher
{
    private const int MaxCandidates = 8;
    private const int SearchLimit = 500;

    // A label can name two of these ("MAGIC … FINAL FANTASY", "YU-GI-OH! MAGIC RULER"): the game itself comes first on it.
    private static readonly (string Text, CardGame Game)[] Games =
    [
        ("MAGIC", CardGame.Mtg), ("POKEMON", CardGame.Pokemon), ("YU-GI-OH", CardGame.YuGiOh), ("YUGIOH", CardGame.YuGiOh),
        ("ONE PIECE", CardGame.OnePiece), ("LORCANA", CardGame.Lorcana), ("DIGIMON", CardGame.Digimon),
        ("FLESH AND BLOOD", CardGame.FleshAndBlood), ("FLESH & BLOOD", CardGame.FleshAndBlood), ("RIFTBOUND", CardGame.Riftbound),
        ("UNION ARENA", CardGame.UnionArena), ("GUNDAM", CardGame.Gundam), ("SORCERY", CardGame.Sorcery),
        ("CYBERPUNK", CardGame.Cyberpunk), ("FINAL FANTASY", CardGame.FinalFantasy),
    ];

    private static readonly (string Text, string Code)[] Languages =
    [
        ("JAPANESE", "ja"), ("KOREAN", "ko"), ("GERMAN", "de"), ("FRENCH", "fr"), ("ITALIAN", "it"), ("SPANISH", "es"),
        ("PORTUGUESE", "pt"),
    ];

    /// <summary>Label words that say how a card is printed, not what it's called.</summary>
    private static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase)
        { "fa", "holo", "rev", "reverse", "foil", "or", "and", "not", "the", "of" };

    public static CardGame? GuessGame(SlabVerificationResult cert)
    {
        var text = Plain($"{cert.SetName} {cert.Category}").ToUpperInvariant();
        // "DRAGON BALL SUPER …", but not the separate game Fusion World nor the older Dragon Ball Z games.
        if (text.Contains("DRAGON BALL SUPER") && !text.Contains("FUSION WORLD")) return CardGame.DragonBallSuper;
        if (text.Contains("STAR WARS") && text.Contains("UNLIMITED")) return CardGame.StarWarsUnlimited;
        return Games
            .Select(g => (g.Game, At: text.IndexOf(g.Text, StringComparison.Ordinal)))
            .Where(g => g.At >= 0)
            .OrderBy(g => g.At)
            .Select(g => (CardGame?)g.Game)
            .FirstOrDefault();
    }

    public static string? GuessLanguage(SlabVerificationResult cert)
    {
        var text = $"{cert.SetName} {cert.Variety}".ToUpperInvariant();
        return Languages.Where(l => text.Contains(l.Text)).Select(l => l.Code).FirstOrDefault();
    }

    /// <param name="game">The game to look in; null = the one the label names.</param>
    public static SlabCatalogMatch Match(SlabVerificationResult cert, IReadOnlyDictionary<CardGame, ICardGameService> games, CardGame? game = null)
    {
        game ??= GuessGame(cert);
        var language = GuessLanguage(cert);
        var name = Words(cert.CardName).Where(w => !Noise.Contains(w)).ToList();
        if (game is not { } g || !games.TryGetValue(g, out var service) || name.Count == 0)
            return new SlabCatalogMatch(game, language, [], false);

        var number = CollectorNumberQuery.TryParse(cert.CardNumber?.TrimStart('#'), out var parsed) ? parsed : null;
        var longest = name.OrderByDescending(w => w.Length).First();
        var found = new Dictionary<string, CardMatch>();
        void Search(string query)
        {
            foreach (var m in service.SearchCards(query, SearchLimit)) found.TryAdd(m.GameSpecificId, m);
        }
        if (number is not null)
            foreach (var term in number.CandidateTerms()) Search($"{term} {longest}");
        if (number is null || !found.Values.Any(m => number.Matches(m.SetCode, m.CollectorNumber))) Search(string.Join(' ', name));
        if (found.Count == 0) Search(longest);

        var set = Words($"{cert.SetName} {cert.Variety}").ToHashSet();
        var ranked = found.Values
            .Select(m => (Card: m, Score: Score(m)))
            .Where(x => x.Score.Name > 0)
            .OrderByDescending(x => x.Score.Total)
            .ThenBy(x => x.Card.SetName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Card.CollectorNumber, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var confident = ranked.Count > 0 && ranked[0].Score is { Number: true, Name: >= 0.99 }
            && (ranked.Count == 1 || ranked[0].Score.Total - ranked[1].Score.Total >= 0.5);
        return new SlabCatalogMatch(game, language, ranked.Take(MaxCandidates).Select(x => x.Card).ToList(), confident);

        (bool Number, double Name, double Total) Score(CardMatch m)
        {
            var sameNumber = number?.Matches(m.SetCode, m.CollectorNumber) == true;
            var words = Words(m.Name).ToHashSet();
            var nameShare = (double)name.Count(words.Contains) / name.Count;
            var setWords = Words(m.SetName).Append(Plain(m.SetCode).ToLowerInvariant()).Where(w => w.Length > 0).ToHashSet();
            var setShare = setWords.Count == 0 ? 0 : (double)setWords.Count(set.Contains) / setWords.Count;
            var otherLanguage = m.Language is { } l && l != (language ?? CardLanguages.English);
            return (sameNumber, nameShare, (sameNumber ? 5 : 0) + 4 * nameShare + 3 * setShare - (otherLanguage ? 1 : 0));
        }
    }

    private static IEnumerable<string> Words(string? text) =>
        new string(Plain(text).Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : c is '\'' or '’' ? '\0' : ' ').Where(c => c != '\0').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct();

    /// <summary>Without accents: labels print "POKEMON" and "FLABEBE".</summary>
    private static string Plain(string? text) => new((text ?? "").Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
}
