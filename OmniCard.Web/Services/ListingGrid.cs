using System.Text.RegularExpressions;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Ebay;

namespace OmniCard.Web.Services;

/// <summary>An active listing with the card it sells. The card's <see cref="CollectionCard.Quantity"/> is
/// the listed quantity and its <see cref="CollectionCard.ListingStatus"/> the listing's status, so the
/// shared row grouping totals what's on the market.</summary>
public sealed record ListingGridItem(Listing Listing, CollectionCard Card, string? EbayItemId, string? EbayStatus,
    ListingEngagement? Engagement = null);

/// <summary>What eBay reports about a listing: watchers (Trading API) and the last
/// <see cref="OmniCard.Shared.Ebay.EbayEngagement.WindowDays"/> days of traffic (Analytics API). eBay never says
/// who watched or viewed.</summary>
public sealed record ListingEngagement(
    int? WatchCount, int? ViewCount, int? ImpressionCount, decimal? ConversionRate,
    string? ViewSourcesJson, bool OfferEligible, DateTime? OfferSentAt, DateTime? SyncedAt);

/// <summary>
/// The Sales ▸ Listings grid's search, sort, grouping and paging, done in memory over every active
/// listing the search matched (listings are few next to the collection, and market price / the
/// listed-vs-market difference aren't DB columns). The card part of a search goes through the same
/// <c>CollectionQueryBuilder</c> as the Collection grid; <c>channel:</c> and <c>status:</c> are listing
/// tokens, taken out of the query here before it reaches the builder.
/// </summary>
public static partial class ListingGrid
{
    /// <summary>Columns the Listings grid can group by, in menu order (the client's
    /// <c>LISTING_GROUPABLE_FIELDS</c>).</summary>
    public static readonly IReadOnlyList<string> GroupFields =
        ["channel", "listingStatus", "setCode", "rarity", "condition", "language", "isFoil", "game", "containerName", "siteName"];

    /// <summary>Listing-only tokens of a search: each field matches any of its included values and none
    /// of its excluded ones. An unrecognized value matches nothing (so a typo shows no rows, not all).</summary>
    public sealed record TokenFilter(
        IReadOnlyList<string> Channels, IReadOnlyList<string> NotChannels,
        IReadOnlyList<string> Statuses, IReadOnlyList<string> NotStatuses)
    {
        public static readonly TokenFilter None = new([], [], [], []);

        /// <summary><c>watchers:N</c>: at least N eBay watchers.</summary>
        public int? MinWatchers { get; init; }
        /// <summary><c>views:N</c>: at least N eBay views in the traffic window.</summary>
        public int? MinViews { get; init; }
        /// <summary><c>drift:N</c>: listed price more than N % above or below market.</summary>
        public decimal? DriftPercent { get; init; }

        /// <summary>The tokens that need the market price or eBay's figures, checked after hydration.</summary>
        public bool Matches(ListingGridItem i) =>
            (MinWatchers is not int w || (i.Engagement?.WatchCount ?? 0) >= w)
            && (MinViews is not int v || (i.Engagement?.ViewCount ?? 0) >= v)
            && (DriftPercent is not decimal d || EbayDrift.IsDrifting(i.Listing.ListedPrice, i.Card.MarketPrice, d));

        public bool Matches(Listing l)
        {
            static bool In(IReadOnlyList<string> values, string v) =>
                values.Any(x => string.Equals(x, v, StringComparison.OrdinalIgnoreCase));
            var channel = l.Channel.ToString();
            var status = l.Status.ToString();
            return (Channels.Count == 0 || In(Channels, channel)) && !In(NotChannels, channel)
                && (Statuses.Count == 0 || In(Statuses, status)) && !In(NotStatuses, status);
        }
    }

    [GeneratedRegex(@"(?<=^|\s)(-?)(channel|status):(""[^""]*""|\S+)", RegexOptions.IgnoreCase)]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"(?<=^|\s)(watchers|views|drift)(?::|>=)(\d+(?:\.\d+)?)(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex NumberTokenRegex();

    /// <summary>Splits a Listings search into the card search (for <c>CollectionQueryBuilder</c>) and
    /// the listing tokens. Values are matched to <see cref="SalesChannel"/> / <see cref="ListingStatus"/>
    /// names, ignoring case ("tcgplayer", "picked").</summary>
    public static (string CardQuery, TokenFilter Filter) ParseQuery(string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
            return ("", TokenFilter.None);

        List<string> channels = [], notChannels = [], statuses = [], notStatuses = [];
        int? minWatchers = null, minViews = null;
        decimal? drift = null;
        q = NumberTokenRegex().Replace(q, m =>
        {
            var n = decimal.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            switch (m.Groups[1].Value.ToLowerInvariant())
            {
                case "watchers": minWatchers = (int)Math.Min(n, int.MaxValue); break;
                case "views": minViews = (int)Math.Min(n, int.MaxValue); break;
                default: drift = n; break;
            }
            return " ";
        });
        var rest = TokenRegex().Replace(q, m =>
        {
            var negate = m.Groups[1].Value == "-";
            var isChannel = string.Equals(m.Groups[2].Value, "channel", StringComparison.OrdinalIgnoreCase);
            var raw = m.Groups[3].Value.Trim('"').Trim();
            var value = isChannel ? CanonicalName<SalesChannel>(raw) : CanonicalName<ListingStatus>(raw);
            // Unknown values stay as typed: they then match no listing.
            (isChannel ? negate ? notChannels : channels : negate ? notStatuses : statuses).Add(value ?? raw);
            return " ";
        });
        return (Regex.Replace(rest, @"\s+", " ").Trim(), new TokenFilter(channels, notChannels, statuses, notStatuses)
        {
            MinWatchers = minWatchers, MinViews = minViews, DriftPercent = drift,
        });
    }

    private static string? CanonicalName<T>(string value) where T : struct, Enum =>
        Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value, StringComparison.OrdinalIgnoreCase));

    /// <summary>Sortable column keys (the client's grid fields, lower-cased); anything else sorts by name.</summary>
    public static string NormalizeSort(string? sort) => (sort ?? "").Trim().ToLowerInvariant() switch
    {
        "game" or "setcode" or "number" or "rarity" or "condition" or "language" or "isfoil" or "containername"
            or "channel" or "status" or "quantity" or "listedprice" or "marketprice" or "difference"
            or "listedat" or "note" or "watchers" or "views" or "impressions" or "conversion" or "drift"
            => sort!.Trim().ToLowerInvariant(),
        _ => "name",
    };

    /// <summary>Listed price minus market price per copy; null when the card has no market price.</summary>
    public static decimal? Difference(ListingGridItem i) =>
        i.Card.MarketPrice > 0 ? i.Listing.ListedPrice - i.Card.MarketPrice : null;

    /// <summary>Orders listings by one column; rows without a value for it (no market price for the
    /// difference, no note…) go last either way. Ties break by name, set, number, then listing id.</summary>
    public static List<ListingGridItem> Sort(IEnumerable<ListingGridItem> items, string sort, bool desc)
    {
        Func<ListingGridItem, IComparable?> key = sort switch
        {
            "game" => i => i.Card.Game.ToString(),
            "setcode" => i => i.Card.SetCode,
            "number" => i => i.Card.Number,
            "rarity" => i => i.Card.Rarity,
            "condition" => i => i.Card.Condition,
            "language" => i => i.Card.Language,
            "isfoil" => i => i.Card.IsFoil,
            "containername" => i => i.Card.Container?.Name,
            "channel" => i => i.Listing.Channel.ToString(),
            "status" => i => (int)i.Listing.Status,
            "quantity" => i => i.Listing.Quantity,
            "listedprice" => i => i.Listing.ListedPrice,
            "marketprice" => i => i.Card.MarketPrice,
            "difference" => i => Difference(i),
            "listedat" => i => i.Listing.ListedAt,
            "note" => i => string.IsNullOrWhiteSpace(i.Listing.Note) ? null : i.Listing.Note,
            "watchers" => i => i.Engagement?.WatchCount,
            "views" => i => i.Engagement?.ViewCount,
            "impressions" => i => i.Engagement?.ImpressionCount,
            "conversion" => i => i.Engagement?.ConversionRate,
            "drift" => i => EbayDrift.Off(i.Listing.ListedPrice, i.Card.MarketPrice) is decimal off ? Math.Abs(off) : null,
            _ => i => i.Card.Name,
        };
        var comparer = Comparer<IComparable?>.Create((a, b) => a switch
        {
            string sa when b is string sb => string.Compare(sa, sb, StringComparison.OrdinalIgnoreCase),
            null => b is null ? 0 : -1,
            _ => b is null ? 1 : a.CompareTo(b),
        });

        var list = items.ToList();
        var known = list.Where(i => key(i) is not null);
        var primary = desc ? known.OrderByDescending(key, comparer) : known.OrderBy(key, comparer);
        return primary
            .ThenBy(i => i.Card.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Card.SetCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Card.Number, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => i.Listing.Id)
            .Concat(list.Where(i => key(i) is null)
                .OrderBy(i => i.Card.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Listing.Id))
            .ToList();
    }

    /// <summary>
    /// One page of the grid: listings sorted by <paramref name="sort"/>, optionally grouped (nested,
    /// outermost first) through <see cref="CollectionGrouping"/> with the listing's channel as an extra
    /// group column. Group values are market value × listed copies. Returns the total row count
    /// (group headers included) and the page's rows, each a group header or a listing.
    /// </summary>
    public static (int Total, List<(CardGroupDto? Group, ListingGridItem? Item)> Rows) Page(
        IReadOnlyList<ListingGridItem> items, IReadOnlyList<string> groupBy, string sort, bool desc,
        bool collapsedByDefault, IReadOnlySet<string> toggled, int skip, int take)
    {
        if (groupBy.Count == 0)
        {
            var sorted = Sort(items, sort, desc);
            return (sorted.Count, sorted.Skip(skip).Take(take).Select(i => ((CardGroupDto?)null, (ListingGridItem?)i)).ToList());
        }

        // Grouping works on cards; a lot carries at most one active listing, so the lot id finds it again.
        var byLot = items.ToDictionary(i => i.Card.Id);
        (string Key, string Label, int Rank) KeyOf(string field, CollectionCard c) =>
            field == "channel"
                ? (byLot[c.Id].Listing.Channel.ToString(), byLot[c.Id].Listing.Channel.ToString(), (int)byLot[c.Id].Listing.Channel)
                : CollectionGrouping.KeyOf(field, c);

        // Sorting by status / channel must order their groups the same way the grid names the columns.
        var groupSort = sort switch { "status" => "listingStatus", "channel" => "channel", _ => sort };
        var (total, rows) = CollectionGrouping.Page(
            items.Select(i => i.Card).ToList(), groupBy,
            leaf => Sort(leaf.Select(c => byLot[c.Id]), sort, desc).Select(i => i.Card).ToList(),
            collapsedByDefault, toggled, skip, take, groupSort, desc, KeyOf);
        return (total, rows.Select(r => (r.Group, r.Card is null ? null : byLot[r.Card.Id])).ToList());
    }
}
