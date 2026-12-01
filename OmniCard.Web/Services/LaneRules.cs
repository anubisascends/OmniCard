using OmniCard.CardMatching;
using OmniCard.CardMatching.Search;
using OmniCard.Collection;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Services;

/// <summary>
/// Lane rules: a lane's optional <see cref="StorageLane.RuleQuery"/> is a collection search (the strict tag-rule
/// syntax) that sends matching <b>new</b> cards — scans, imports, Add card — to that lane when no lane was chosen.
/// <see cref="Prepare"/> gives <see cref="Collection.Inventory.LanePlacer.SectionFor"/> its per-card rule check.
/// Rules never re-sort cards already stored.
/// </summary>
public static class LaneRules
{
    /// <summary>Problems with a lane rule for <paramref name="game"/> (empty = valid).</summary>
    public static IReadOnlyList<string> Validate(CardGame game, string? query,
        IReadOnlyDictionary<CardGame, ICardGameService>? games) =>
        TagRuleQueryValidator.Validate(game, query, SchemaFor(game, games));

    /// <summary>Per card (parallel to <paramref name="cards"/>), whether a lane's rule matches it. Rules are parsed
    /// once per game and query; a rule that no longer validates never matches.</summary>
    public static Func<StorageLane, bool>[] Prepare(IReadOnlyList<CollectionCard> cards,
        IReadOnlyDictionary<CardGame, ICardGameService>? games)
    {
        var services = games ?? new Dictionary<CardGame, ICardGameService>();
        CollectionCardMatcher.GameFieldResolve? resolve = null;
        var nodes = new Dictionary<(CardGame, string), FilterNode?>();
        var filled = new HashSet<int>();

        FilterNode? Node(CardGame game, string query)
        {
            if (nodes.TryGetValue((game, query), out var node)) return node;
            var schema = SchemaFor(game, games);
            node = TagRuleQueryValidator.Validate(game, query, schema).Count == 0
                ? ScryfallQueryParser.ParseFilter(query, schema)
                : null;
            nodes[(game, query)] = node;
            return node;
        }

        bool Matches(int index, StorageLane lane)
        {
            var card = cards[index];
            if (string.IsNullOrWhiteSpace(lane.RuleQuery) || !lane.Accepts(card.Game)) return false;
            if (Node(card.Game, lane.RuleQuery.Trim()) is not { } node) return false;
            // t:/c: rules need the printing's type and colours; some card-in paths don't carry them.
            if (filled.Add(index) && (card.CardType is null || card.Color is null) && services.TryGetValue(card.Game, out var svc))
                CardAttributeExtractor.FillFromCatalog(card, svc);
            resolve ??= CollectionCardMatcher.CreateResolver(services, cards);
            return CollectionCardMatcher.Matches(card, node, resolve);
        }

        return cards.Select((_, i) => (Func<StorageLane, bool>)(lane => Matches(i, lane))).ToArray();
    }

    private static SearchSchema SchemaFor(CardGame game, IReadOnlyDictionary<CardGame, ICardGameService>? games) =>
        games is not null && games.TryGetValue(game, out var svc) && svc is IGameFieldResolver r
            ? r.SearchSchema
            : SharedSearchSchema.Default;
}
