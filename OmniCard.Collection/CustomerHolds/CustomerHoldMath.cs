using OmniCard.Shared.BuyList;
using OmniCard.Shared.Cards;
using OmniCard.Shared.CustomerHolds;

namespace OmniCard.Collection.CustomerHolds;

/// <summary>Copies of one lot that could be held for a customer: a card coming into stock, or copies a released hold
/// freed. <see cref="FreeCopies"/> leaves out copies already on orders, listed, or held for someone else.
/// <see cref="MarketPrice"/> is one copy's (null = unknown, which never fails a price limit; a slab's is always unknown).</summary>
public sealed record HoldCandidate(
    int LotId,
    CardGame Game,
    string GameCardId,
    string Name,
    bool IsFoil,
    string? Condition,
    int SiteId,
    int FreeCopies,
    decimal? MarketPrice = null,
    bool IsSlab = false);

/// <summary>Copies of <see cref="LotId"/> claimed for one customer's request.</summary>
public sealed record HoldClaim(int ItemId, int CustomerId, int LotId, int Copies);

/// <summary>
/// The rules for holding cards for customers, kept pure so they can be tested on their own: which requests take a
/// copy, who gets it first (priority, then the oldest request), how many each still wants, and the hold window.
/// </summary>
public static class CustomerHoldMath
{
    /// <summary>Conditions from best to worst.</summary>
    public static readonly string[] Conditions = ["NM", "LP", "MP", "HP", "DMG"];

    /// <summary>A condition's place on <see cref="Conditions"/> (0 = NM), or null when it isn't one of them.</summary>
    public static int? ConditionRank(string? condition)
    {
        var c = condition?.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "");
        return c switch
        {
            null or "" => null,
            "NM" or "M" or "MINT" or "NEARMINT" => 0,
            "LP" or "SP" or "EX" or "EXCELLENT" or "LIGHTLYPLAYED" or "SLIGHTLYPLAYED" => 1,
            "MP" or "PL" or "PLAYED" or "MODERATELYPLAYED" => 2,
            "HP" or "HEAVILYPLAYED" => 3,
            "DMG" or "D" or "DM" or "PO" or "POOR" or "DAMAGED" => 4,
            _ => null,
        };
    }

    /// <summary>The stored spelling of a minimum condition (one of <see cref="Conditions"/>), or null for any.</summary>
    public static string? NormalizeCondition(string? condition) =>
        ConditionRank(condition) is int rank ? Conditions[rank] : null;

    /// <summary>Whether a copy in <paramref name="condition"/> is good enough for <paramref name="min"/>. A copy whose
    /// condition isn't on the ladder passes (staff see it before confirming the hold).</summary>
    public static bool MeetsCondition(string? condition, string? min) =>
        ConditionRank(min) is not int floor || ConditionRank(condition) is not int rank || rank <= floor;

    /// <summary>Whether the request still takes copies at all: not fulfilled or cancelled, and not lapsed.</summary>
    public static bool IsOpen(CustomerBuyListItem item, DateTime now) =>
        item.Status is CustomerBuyListItemStatus.Active or CustomerBuyListItemStatus.PartiallyMatched
        && (item.ExpiresAt is not DateTime expires || expires > now);

    /// <summary>Copies the request still wants: desired − had − held now.</summary>
    public static int Remaining(CustomerBuyListItem item, int heldNow) =>
        Math.Max(0, item.DesiredQuantity - item.FulfilledQuantity - heldNow);

    /// <summary>Whether <paramref name="item"/> takes the card in <paramref name="candidate"/> (ignoring how many it
    /// still wants).</summary>
    public static bool Takes(CustomerBuyListItem item, HoldCandidate candidate, DateTime now)
    {
        if (item.Game != candidate.Game || !IsOpen(item, now)) return false;
        if (item.SiteId is int site && site != candidate.SiteId) return false;
        if (item.Finish == CustomerBuyListFinish.Foil && !candidate.IsFoil) return false;
        if (item.Finish == CustomerBuyListFinish.NonFoil && candidate.IsFoil) return false;
        if (candidate.IsSlab ? !item.IncludeSlabs : !MeetsCondition(candidate.Condition, item.MinCondition)) return false;
        if (item.MaxPrice is decimal max && candidate.MarketPrice is decimal price && price > max) return false;
        if (string.Equals(item.GameCardId, candidate.GameCardId, StringComparison.OrdinalIgnoreCase)) return true;
        return item.MatchSpecificity == CustomerBuyListMatchSpecificity.AnyPrinting
            && string.Equals(item.MatchName, BuyListMatcher.BaseName(candidate.Name), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Who gets a copy first: highest priority, then the oldest request.</summary>
    public static IEnumerable<CustomerBuyListItem> InMatchOrder(IEnumerable<CustomerBuyListItem> items) =>
        items.OrderByDescending(i => i.Priority).ThenBy(i => i.CreatedAt).ThenBy(i => i.Id);

    /// <summary>
    /// Works through <paramref name="candidates"/> in order and gives each copy to the first request (in
    /// <see cref="InMatchOrder"/>) that takes it and still wants one. <paramref name="heldPerItem"/> is what each
    /// request holds already; <paramref name="excluded"/> are request + lot pairs that were let go before (a declined
    /// copy isn't offered to the same customer again).
    /// </summary>
    public static List<HoldClaim> Allocate(
        IReadOnlyList<HoldCandidate> candidates,
        IEnumerable<CustomerBuyListItem> items,
        IReadOnlyDictionary<int, int> heldPerItem,
        IReadOnlySet<(int ItemId, int LotId)> excluded,
        DateTime now)
    {
        var ordered = InMatchOrder(items.Where(i => IsOpen(i, now))).ToList();
        var remaining = ordered.ToDictionary(i => i.Id, i => Remaining(i, heldPerItem.GetValueOrDefault(i.Id)));
        var claims = new List<HoldClaim>();
        foreach (var candidate in candidates)
        {
            var free = candidate.FreeCopies;
            foreach (var item in ordered)
            {
                if (free <= 0) break;
                if (remaining[item.Id] <= 0 || excluded.Contains((item.Id, candidate.LotId)) || !Takes(item, candidate, now))
                    continue;
                var take = Math.Min(free, remaining[item.Id]);
                remaining[item.Id] -= take;
                free -= take;
                claims.Add(new HoldClaim(item.Id, item.CustomerId, candidate.LotId, take));
            }
        }
        // One claim per request and lot.
        return claims.GroupBy(c => (c.ItemId, c.LotId))
            .Select(g => g.First() with { Copies = g.Sum(c => c.Copies) })
            .ToList();
    }

    /// <summary>The request's status from what it has had and holds now. A cancelled request stays cancelled.</summary>
    public static CustomerBuyListItemStatus StatusOf(CustomerBuyListItem item, int heldNow)
    {
        if (item.Status == CustomerBuyListItemStatus.Cancelled) return CustomerBuyListItemStatus.Cancelled;
        if (item.FulfilledQuantity >= item.DesiredQuantity) return CustomerBuyListItemStatus.Fulfilled;
        return item.FulfilledQuantity > 0 || heldNow > 0
            ? CustomerBuyListItemStatus.PartiallyMatched
            : CustomerBuyListItemStatus.Active;
    }

    /// <summary>When a hold confirmed at <paramref name="now"/> expires: <paramref name="until"/> when staff chose a
    /// time, else the window from now when the timer starts on hold, else (starts on contact, or no window) never yet.</summary>
    public static DateTime? ExpiryOnConfirm(CustomerHoldSettings settings, DateTime now, DateTime? until = null) =>
        until ?? (settings.TimerStartsOn == HoldTimerStart.OnHold && settings.Window is TimeSpan w ? now + w : null);

    /// <summary>When a hold expires once the customer is contacted at <paramref name="now"/>: unchanged when staff set
    /// it by hand or it already runs; with the timer starting on contact, the window from now.</summary>
    public static DateTime? ExpiryOnContact(CustomerBuyListMatch match, CustomerHoldSettings settings, DateTime now)
    {
        if (match.ExpiresSetByHand || match.HoldExpiresAt is not null) return match.HoldExpiresAt;
        return settings.Window is TimeSpan w ? now + w : null;
    }

    /// <summary>A hold kept longer: <paramref name="by"/> past its expiry (or past now when it has none or has
    /// passed).</summary>
    public static DateTime Extend(CustomerBuyListMatch match, DateTime now, TimeSpan by)
    {
        var from = match.HoldExpiresAt is DateTime e && e > now ? e : now;
        return from + by;
    }

    /// <summary>A held (confirmed) hold whose time is up. Pending holds never expire.</summary>
    public static bool IsExpired(CustomerBuyListMatch match, DateTime now) =>
        match.Status is CustomerHoldStatus.OnHold or CustomerHoldStatus.Contacted
        && match.HoldExpiresAt is DateTime e && e <= now;

    /// <summary>A held hold that expires within <paramref name="soon"/>.</summary>
    public static bool IsExpiringSoon(CustomerBuyListMatch match, DateTime now, TimeSpan soon) =>
        !IsExpired(match, now) && match.Status is CustomerHoldStatus.OnHold or CustomerHoldStatus.Contacted
        && match.HoldExpiresAt is DateTime e && e - now <= soon;
}
