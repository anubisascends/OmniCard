using System.Collections.Concurrent;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Kiosk;

namespace OmniCard.Web.Services.PublicBrowse;

/// <summary>
/// The public browsing page (<c>/browse</c>): the kiosk's cards, read-only, for anyone. What is on show comes from
/// <see cref="KioskService.PublicGroups"/>, so the locations and the free copies are always the kiosk's.
///
/// <para><b>Snapshots.</b> Each game's cards are loaded once and kept for <see cref="SnapshotLifetime"/>; searching,
/// filtering and paging run in memory on that copy. So visitors' input never reaches the database, and however many
/// visitors there are, a game costs one load per lifetime. A change to the locations takes effect at once (they are part
/// of the snapshot's key); a sold copy disappears within the lifetime.</para>
/// </summary>
public sealed class PublicBrowseService(IKioskSettingsService settingsService, KioskService kiosk, TimeProvider time,
    OmniCard.Web.Services.Events.EventService? events = null)
{
    public static readonly TimeSpan SnapshotLifetime = TimeSpan.FromSeconds(30);

    private readonly Snapshot<IReadOnlyList<PublicGameDto>> _games = new();
    private readonly ConcurrentDictionary<CardGame, Snapshot<GameCards>> _cards = new();

    private readonly Snapshot<IReadOnlyList<PublicEventDto>> _events = new();

    private sealed record GameCards(IReadOnlyList<KioskService.CardGroup> Groups, IReadOnlyDictionary<int, string> SiteNames, BrowseFiltersDto Filters, BrowseFiltersDto GradedFilters);

    public bool Enabled => settingsService.Get().PublicBrowsing;

    public PublicBrowseInfoDto GetInfo()
    {
        var s = settingsService.Get();
        return new PublicBrowseInfoDto(s.PublicTitle, s.PublicMessage, s.ShowPrices, s.ShowSlabs);
    }

    public IReadOnlyList<PublicGameDto> GetGames() =>
        _games.Get(Key(settingsService.Get()), time,
            () => kiosk.GetGames().Select(g => new PublicGameDto(g.Id, g.DisplayName)).ToList());

    /// <summary>Upcoming store events (none when Settings ▸ Events keeps them off this page).</summary>
    public IReadOnlyList<PublicEventDto> GetEvents() =>
        events is null ? [] : _events.Get(events.IsPublic.ToString(), time, () => events.ForPublic());

    public BrowseFiltersDto GetFilters(CardGame game, bool graded = false)
    {
        var cards = Cards(game, settingsService.Get());
        return graded ? cards.GradedFilters : cards.Filters;
    }

    /// <summary>One page of a game's cards. <paramref name="sort"/> as for <see cref="KioskService.Sorted"/>;
    /// <paramref name="graded"/> lists the slabs instead of the raw cards.</summary>
    public PagedResult<PublicCardDto> Search(CardGame game, string? q, KioskCardFilter filter, string sort, int skip, int take,
        bool graded = false)
    {
        var settings = settingsService.Get();
        var cards = Cards(game, settings);
        // Hidden prices can't be worked out by sorting or filtering on them.
        if (!settings.ShowPrices)
        {
            filter = filter.WithoutPrices();
            if (sort.StartsWith("price", StringComparison.Ordinal)) sort = "name";
        }

        var words = KioskService.Words(q);
        var found = cards.Groups
            .Where(g => g.Card.IsSlab() == graded && KioskService.MatchesWords(g.Card, words) && filter.MatchesCard(g) && filter.MatchesPrice(g))
            .ToList();
        var items = KioskService.Sorted(found, sort).Skip(skip).Take(take)
            .Select(g => new PublicCardDto
            {
                Id = g.Key,
                Name = g.Card.Name,
                Game = DtoMapping.GameId(g.Card.Game),
                SetCode = g.Card.SetCode,
                SetName = g.Card.SetName,
                CollectorNumber = g.Card.Number,
                Rarity = g.Card.Rarity,
                Condition = KioskService.ConditionOf(g.Card),
                Language = g.Card.Language,
                IsFoil = g.Card.IsFoil,
                FoilType = g.Card.FoilType,
                AvailableQuantity = g.Available,
                DisplayPrice = settings.ShowPrices && g.Card.MarketPrice > 0 ? g.Card.MarketPrice : null,
                ImageUrl = PublicImageUrl(g.Card.ImageUri),
                PublicLocationName = cards.SiteNames.GetValueOrDefault(g.Lots[0].SiteId),
            })
            .ToList();
        return new PagedResult<PublicCardDto>(found.Count, skip, take, items);
    }

    private GameCards Cards(CardGame game, KioskSettings settings) =>
        _cards.GetOrAdd(game, _ => new()).Get(Key(settings), time, () =>
        {
            var groups = kiosk.PublicGroups(game);
            return new GameCards(groups, kiosk.SiteNames(), Options(groups.Where(g => !g.Card.IsSlab())), Options(groups.Where(g => g.Card.IsSlab())));
        });

    private static BrowseFiltersDto Options(IEnumerable<KioskService.CardGroup> groups) =>
        KioskCardFilter.Options(groups.Select(g => (g.Card.SetName, g.Card.SetCode, KioskService.ConditionOf(g.Card), g.Card.Rarity)));

    private static string Key(KioskSettings settings) => $"{settings.ShowSlabs}:{string.Join(',', settings.LocationIds)}";

    /// <summary>Catalog art only: the server's own copy or an https CDN address. Anything else a card may carry (a scan,
    /// a file path) stays private.</summary>
    internal static string? PublicImageUrl(string? uri) =>
        uri is not null && (PublicBrowseSecurity.IsCardImagePath(uri)
            || (Uri.TryCreate(uri, UriKind.Absolute, out var absolute) && absolute.Scheme == Uri.UriSchemeHttps))
            ? uri
            : null;

    /// <summary>A value reloaded at most once per lifetime. While one request reloads an expired value the others are
    /// given the old one; only the first load, or one for new settings, makes them wait.</summary>
    private sealed class Snapshot<T> where T : class
    {
        private sealed record Entry(string Key, DateTimeOffset Expires, T Value);

        private readonly object _loading = new();
        private volatile Entry? _entry;

        public T Get(string key, TimeProvider time, Func<T> load)
        {
            var entry = _entry;
            if (entry?.Key == key)
            {
                if (time.GetUtcNow() < entry.Expires || !Monitor.TryEnter(_loading)) return entry.Value;
            }
            else
            {
                Monitor.Enter(_loading);
            }
            try
            {
                entry = _entry; // someone else may have loaded it meanwhile
                if (entry?.Key == key && time.GetUtcNow() < entry.Expires) return entry.Value;
                var value = load();
                _entry = new Entry(key, time.GetUtcNow() + SnapshotLifetime, value);
                return value;
            }
            finally
            {
                Monitor.Exit(_loading);
            }
        }
    }
}
