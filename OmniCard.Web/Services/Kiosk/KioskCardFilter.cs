using OmniCard.Api.Contracts;
using OmniCard.Shared.Intake;

namespace OmniCard.Web.Services.Kiosk;

/// <summary>The kiosk's and the public browsing page's filters. A blank value filters nothing.</summary>
public sealed record KioskCardFilter(string? Set, string? Condition, string? Rarity, decimal? MinPrice, decimal? MaxPrice)
{
    public bool HasPrice => MinPrice is not null || MaxPrice is not null;

    public KioskCardFilter WithoutPrices() => this with { MinPrice = null, MaxPrice = null };

    internal bool MatchesCard(KioskService.CardGroup group) =>
        Is(Set, SetKey(group.Card.SetName, group.Card.SetCode)) && Is(Condition, KioskService.ConditionOf(group.Card)) && Is(Rarity, group.Card.Rarity);

    /// <summary>Needs the group's price loaded. A card without a price matches no price range.</summary>
    internal bool MatchesPrice(KioskService.CardGroup group)
    {
        if (!HasPrice) return true;
        var price = group.Card.MarketPrice;
        return price > 0 && price >= (MinPrice ?? 0) && price <= (MaxPrice ?? decimal.MaxValue);
    }

    /// <summary>The choices for a list of cards: sets by name, conditions best first, rarities by name.</summary>
    internal static BrowseFiltersDto Options(IEnumerable<(string SetName, string SetCode, string Condition, string Rarity)> cards)
    {
        var all = cards.ToList();
        return new BrowseFiltersDto(
            all.Where(c => SetKey(c.SetName, c.SetCode).Length > 0)
                .GroupBy(c => SetKey(c.SetName, c.SetCode), StringComparer.OrdinalIgnoreCase)
                .Select(g => new BrowseSetDto(g.Key, g.First().SetCode))
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            all.Select(c => c.Condition).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => Array.IndexOf(IntakeSettings.Conditions, c) is var i && i < 0 ? int.MaxValue : i)
                .ThenBy(c => c, StringComparer.OrdinalIgnoreCase).ToList(),
            all.Select(c => c.Rarity).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(r => r, StringComparer.OrdinalIgnoreCase).ToList());
    }

    private static string SetKey(string setName, string setCode) => setName.Length > 0 ? setName : setCode;

    private static bool Is(string? wanted, string value) =>
        string.IsNullOrWhiteSpace(wanted) || string.Equals(wanted.Trim(), value, StringComparison.OrdinalIgnoreCase);
}
