using OmniCard.Shared.Cards;

namespace OmniCard.Shared.BuyList;

/// <summary>Admin settings for the Buy Lists (<c>buy-list-settings.json</c> in the data directory).</summary>
public sealed class BuyListSettings
{
    /// <summary>Per game, the location wanted copies go to (before sites had their own; see
    /// <see cref="SiteSetAsideLocationIds"/>). Still used for copies coming into the site that location is in,
    /// when that site has no set-aside location of its own for the game. Never used across sites.</summary>
    public Dictionary<CardGame, int> SetAsideLocationIds { get; set; } = [];

    /// <summary>Per site, then per game: the location in that site that wanted copies coming into the site go
    /// to when committed or bought, instead of the normal scan or intake location. No entry = they stay with
    /// the rest.</summary>
    public Dictionary<int, Dictionary<CardGame, int>> SiteSetAsideLocationIds { get; set; } = [];

    /// <summary>Every set-aside location id with its game (both maps), for repointing and reporting.</summary>
    public IEnumerable<(CardGame Game, int LocationId)> AllSetAsideLocations() =>
        SetAsideLocationIds.Select(kv => (kv.Key, kv.Value))
            .Concat(SiteSetAsideLocationIds.Values.SelectMany(m => m.Select(kv => (kv.Key, kv.Value))));

    /// <summary>Points every set-aside location in <paramref name="from"/> at <paramref name="to"/> (a merge
    /// keeps one location of the same site). Returns whether anything changed.</summary>
    public bool RepointLocations(IReadOnlyCollection<int> from, int to)
    {
        var changed = false;
        foreach (var map in SiteSetAsideLocationIds.Values.Append(SetAsideLocationIds))
            foreach (var game in map.Where(kv => from.Contains(kv.Value)).Select(kv => kv.Key).ToList())
            {
                map[game] = to;
                changed = true;
            }
        return changed;
    }
}

/// <summary>Reads and writes <see cref="BuyListSettings"/>.</summary>
public interface IBuyListSettingsService
{
    BuyListSettings Get();
    void Save(BuyListSettings settings);
}
