using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Pricing;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Helpers;

namespace OmniCard.Web.Services.Dashboard;

/// <summary>
/// Works out a Dashboard widget's data as a table (<see cref="DashboardDataDto"/>), whatever it will be
/// drawn as. Widgets never follow the game picked in the top bar: a card search names its own game (or
/// none, for every game). They do follow the site picked there: the caller passes it as <c>siteIds</c>.
/// <list type="bullet">
/// <item><c>metric</c> / <c>breakdown</c> — the holdings valuation and realized sales (net of shrinkage; the
/// <c>pnl</c> breakdown lists the P&amp;L's lines) already behind the
/// classic Dashboard over <c>siteIds</c> (the sites the user can read; <c>site</c> / <c>salesSite</c>
/// break them down per site), cached per set of sites for <see cref="AnalyticsTtl"/> so a page of
/// widgets computes them once.</item>
/// <item><c>search</c> — owned singles (not traded away) matching the widget's Scryfall-style search,
/// limited to <c>siteIds</c>.</item>
/// <item><c>sql</c> — <see cref="DashboardSqlRunner"/>. Who may run it is the caller's check.</item>
/// </list>
/// Column keys of the built-in sources are stable names the page translates.
/// </summary>
public sealed class DashboardDataService(
    IAnalyticsService analytics,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    ICardService cardService,
    IEnumerable<ICardGameService> gameServices,
    DashboardSqlRunner sql,
    TimeProvider time,
    PriceHistoryService? priceHistory = null,
    Purchasing.PurchasingService? purchasing = null,
    IBulkPricingSettingsService? bulkPricing = null,
    OmniCard.Web.Data.AppEdition? edition = null)
{
    public static readonly TimeSpan AnalyticsTtl = TimeSpan.FromSeconds(30);

    private readonly IReadOnlyDictionary<CardGame, ICardGameService> _gameServices = gameServices.ToDictionary(s => s.Game);
    private readonly Lock _cacheLock = new();
    private readonly Dictionary<string, (DateTimeOffset At, HoldingsValuation Value)> _holdings = [];
    private readonly Dictionary<string, (DateTimeOffset At, RealizedSummary Value)> _realized = [];

    public async Task<DashboardDataDto> GetAsync(DashboardWidgetDto widget, IReadOnlyCollection<int>? siteIds, CancellationToken ct) =>
        widget.Type switch
        {
            "metric" => Metric(widget.Metric, siteIds),
            "breakdown" => Breakdown(widget.GroupBy, siteIds),
            "search" => Search(widget, siteIds),
            "sql" => await sql.RunAsync(widget.Database, widget.Sql, ct),
            "movers" => Movers(widget, siteIds),
            "lowStock" => LowStock(widget, siteIds),
            _ => throw new DashboardException(DashboardErrorKind.BadRequest, "This widget has no data."),
        };

    // --- price movers -------------------------------------------------------------------------------

    /// <summary>Held items whose market moved most over the widget's window (<see cref="PriceHistoryService.Movers"/>);
    /// the change is a fraction (0.25 = +25%) like every percent column.</summary>
    private DashboardDataDto Movers(DashboardWidgetDto widget, IReadOnlyCollection<int>? siteIds)
    {
        if (priceHistory is null) throw new DashboardException(DashboardErrorKind.BadRequest, "Price history isn't available.");
        var movers = priceHistory.Movers(new PriceMoversQuery
        {
            Game = Enum.TryParse<CardGame>(widget.Game, out var g) ? g : null,
            Days = widget.Days ?? 7,
            MinPercent = widget.MinPercent ?? 10m,
            Direction = widget.Direction switch { "up" => PriceMoveDirection.Up, "down" => PriceMoveDirection.Down, _ => PriceMoveDirection.Both },
            Bulk = widget.Bulk switch { "hide" => PriceMoversBulk.Hide, "left" => PriceMoversBulk.Left, _ => PriceMoversBulk.All },
            Limit = widget.Limit ?? 10,
        }, siteIds, bulkPricing?.Rules);
        return new DashboardDataDto
        {
            Columns =
            [
                new("name", "text"), new("set", "text"), new("foil", "bool"), new("was", "money"), new("now", "money"), new("change", "percent"),
                new("copies", "number"), new("listedAt", "money"),
            ],
            Rows = movers.Select(m => new List<object?>
            {
                m.Name, m.SetCode ?? m.SetName, m.Key.Foil, m.OldPrice, m.NewPrice, m.ChangePercent / 100m,
                m.Copies, m.ListedPrice,
            }).ToList(),
        };
    }

    // --- low stock ----------------------------------------------------------------------------------

    /// <summary>Sealed products at or below their reorder level (<see cref="Purchasing.PurchasingService.LowStock"/>).</summary>
    private DashboardDataDto LowStock(DashboardWidgetDto widget, IReadOnlyCollection<int>? siteIds)
    {
        if (purchasing is null) throw new DashboardException(DashboardErrorKind.BadRequest, "Purchasing isn't available.");
        var rows = purchasing.LowStock(siteIds, widget.Game).Take(widget.Limit ?? 10).ToList();
        return new DashboardDataDto
        {
            Columns =
            [
                new("name", "text"), new("set", "text"), new("site", "text"), new("onHand", "number"), new("onOrder", "number"),
                new("reorderAt", "number"), new("suggested", "number"), new("supplier", "text"),
            ],
            Rows = rows.Select(r => new List<object?>
            {
                r.Name, r.SetCode, r.SiteName, r.OnHand, r.OnOrder, r.ReorderAt, r.Suggested, r.SupplierName,
            }).ToList(),
        };
    }

    // --- holdings & sales ---------------------------------------------------------------------------

    private DashboardDataDto Metric(string? metric, IReadOnlyCollection<int>? siteIds)
    {
        var key = metric ?? "totalMarket";
        decimal? Holdings(Func<HoldingsValuation, decimal> pick) => pick(GetHoldings(siteIds));
        decimal? Realized(Func<RealizedSummary, decimal> pick) => pick(GetRealized(siteIds));

        var (value, kind) = key switch
        {
            "totalUnits" => (Holdings(h => h.TotalUnits), "number"),
            "totalCost" => (Holdings(h => h.TotalCost), "money"),
            "totalMarket" => (Holdings(h => h.TotalMarket), "money"),
            "unrealized" => (Holdings(h => h.TotalMarket - h.TotalCost), "money"),
            "bulkUnits" => (Holdings(h => h.BulkUnits), "number"),
            "bulkValue" => (Holdings(h => h.BulkValue), "money"),
            "realizedProfit" => (Realized(r => r.NetProfit), "money"),
            "realizedProceeds" => (Realized(r => r.TotalProceeds), "money"),
            "realizedCost" => (Realized(r => r.TotalCost), "money"),
            "realizedFees" => (Realized(r => r.TotalFees), "money"),
            "totalSold" => (Realized(r => r.TotalSold), "number"),
            "shippingCost" => (Realized(r => r.TotalShippingCost), "money"),
            "shippingCharged" => (Realized(r => r.TotalShippingCharged), "money"),
            "marketplaceRefunds" => (Realized(r => r.TotalMarketplaceRefunds), "money"),
            "shrinkageLoss" => (Realized(r => r.TotalShrinkage), "money"),
            "shrinkageUnits" => (Realized(r => r.ShrinkageUnits), "number"),
            _ => throw new DashboardException(DashboardErrorKind.BadRequest, $"Unknown total '{metric}'."),
        };
        return new DashboardDataDto { Columns = [new(key, kind)], Rows = [[value]] };
    }

    private DashboardDataDto Breakdown(string? groupBy, IReadOnlyCollection<int>? siteIds)
    {
        if (groupBy == "pnl")
        {
            // The realized P&L as lines: sales − cost of goods − fees − CardNexus refunds (when there are any) − shrinkage = net. Line keys are stable names the
            // page translates; costs are negative so the column adds up. OmniCard Personal has no shrinkage line
            // (its realized profit doesn't count any).
            var r = GetRealized(siteIds);
            List<List<object?>> rows =
            [
                ["proceeds", r.TotalProceeds],
                ["cost", -r.TotalCost],
                ["fees", -r.TotalFees],
            ];
            if (edition?.IsPersonal != true && r.TotalMarketplaceRefunds != 0m) rows.Add(["marketplaceRefunds", -r.TotalMarketplaceRefunds]);
            if (edition?.IsPersonal != true) rows.Add(["shrinkage", -r.TotalShrinkage]);
            rows.Add(["netProfit", r.NetProfit]);
            return new DashboardDataDto { Columns = [new("line", "text"), new("amount", "money")], Rows = rows };
        }

        if (groupBy is "salesGame" or "salesSite")
        {
            var realized = GetRealized(siteIds);
            var sales = groupBy == "salesGame"
                ? realized.ByGame.Select(l => l with { Key = GameLabel(l.Key) })
                : realized.BySite ?? [];
            return new DashboardDataDto
            {
                Columns = [new("group", "text"), new("sold", "number"), new("proceeds", "money"), new("cost", "money"), new("profit", "money")],
                Rows = sales
                    .Select(l => new List<object?> { l.Key, l.Count, l.Proceeds, l.Cost, l.Proceeds - l.Cost })
                    .ToList(),
            };
        }

        var holdings = GetHoldings(siteIds);
        var lines = groupBy switch
        {
            "game" or null => holdings.ByGame.Select(l => l with { Key = GameLabel(l.Key) }),
            "category" => holdings.ByCategory,
            "site" => holdings.BySite ?? [],
            _ => throw new DashboardException(DashboardErrorKind.BadRequest, $"Unknown breakdown '{groupBy}'."),
        };
        return new DashboardDataDto
        {
            Columns = [new("group", "text"), new("units", "number"), new("cost", "money"), new("market", "money")],
            Rows = lines.Select(l => new List<object?> { l.Key, l.Units, l.Cost, l.Market }).ToList(),
        };
    }

    private static string GameLabel(string key) =>
        Enum.TryParse<CardGame>(key, out var game) ? DtoMapping.GameDisplayName(game) : key;

    private HoldingsValuation GetHoldings(IReadOnlyCollection<int>? siteIds)
    {
        var key = ScopeKey(siteIds);
        lock (_cacheLock)
        {
            var now = time.GetUtcNow();
            if (_holdings.TryGetValue(key, out var h) && now - h.At < AnalyticsTtl) return h.Value;
            var value = analytics.GetHoldings(siteIds);
            _holdings[key] = (now, value);
            return value;
        }
    }

    private RealizedSummary GetRealized(IReadOnlyCollection<int>? siteIds)
    {
        var key = ScopeKey(siteIds);
        lock (_cacheLock)
        {
            var now = time.GetUtcNow();
            if (_realized.TryGetValue(key, out var r) && now - r.At < AnalyticsTtl) return r.Value;
            var value = analytics.GetRealized(null, siteIds);
            _realized[key] = (now, value);
            return value;
        }
    }

    /// <summary>The cache key of a set of sites (null = every site).</summary>
    private static string ScopeKey(IReadOnlyCollection<int>? siteIds) =>
        siteIds is null ? "*" : string.Join(',', siteIds.Order());

    // --- card search --------------------------------------------------------------------------------

    private DashboardDataDto Search(DashboardWidgetDto widget, IReadOnlyCollection<int>? siteIds)
    {
        var game = Enum.TryParse<CardGame>(widget.Game, ignoreCase: true, out var g) && Enum.IsDefined(g) ? g : (CardGame?)null;
        List<CollectionCard> lots;
        try
        {
            using var ctx = dbFactory.CreateDbContext();
            lots = CollectionQueryBuilder.BuildFilteredQuery(ctx, widget.Query ?? "", game, containerFilter: null,
                    filterPreset: null, _gameServices, siteIds)
                .Where(c => !c.IsTraded)
                .ToList();
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException)
        {
            throw new DashboardException(DashboardErrorKind.BadRequest, $"The search couldn't be run: {ex.Message}");
        }
        MarketPriceHydrator.Populate(cardService, lots);

        return widget.Output switch
        {
            "cards" => TopCards(lots, widget.Sort, widget.Limit ?? 10),
            "groups" => Groups(lots, widget.GroupBy ?? "setCode", widget.Sort, widget.Limit ?? 10),
            _ => Summary(lots),
        };
    }

    private static DashboardDataDto Summary(IReadOnlyCollection<CollectionCard> lots) => new()
    {
        Columns = [new("cards", "number"), new("units", "number"), new("cost", "money"), new("market", "money")],
        Rows = [[lots.Count, lots.Sum(c => c.Quantity), lots.Sum(Cost), lots.Sum(Value)]],
    };

    private static DashboardDataDto TopCards(List<CollectionCard> lots, string? sort, int limit)
    {
        var stacks = CollectionController.StackRows(lots);
        var ordered = (sort switch
        {
            "price" => stacks.OrderByDescending(c => c.MarketPrice),
            "quantity" => stacks.OrderByDescending(c => c.Quantity),
            "name" => stacks.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase),
            "added" => stacks.OrderByDescending(c => c.DateAdded),
            _ => stacks.OrderByDescending(Value),
        }).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase);
        return new DashboardDataDto
        {
            Columns =
            [
                new("name", "text"), new("set", "text"), new("number", "text"),
                new("quantity", "number"), new("price", "money"), new("value", "money"),
            ],
            Rows = ordered.Take(limit)
                .Select(c => new List<object?> { c.Name, c.SetCode, c.Number, c.Quantity, c.MarketPrice, Value(c) })
                .ToList(),
            Truncated = stacks.Count > limit,
        };
    }

    private static DashboardDataDto Groups(List<CollectionCard> lots, string groupBy, string? sort, int limit)
    {
        var groups = lots
            .Select(c => (Card: c, Group: CollectionGrouping.KeyOf(groupBy, c)))
            .GroupBy(x => x.Group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(grp => new
            {
                grp.First().Group.Label,
                grp.First().Group.Rank,
                Cards = grp.Count(),
                Units = grp.Sum(x => x.Card.Quantity),
                Market = grp.Sum(x => Value(x.Card)),
                Cost = grp.Sum(x => Cost(x.Card)),
            })
            .ToList();

        var ordered = sort switch
        {
            "units" => groups.OrderByDescending(x => x.Units),
            "cards" => groups.OrderByDescending(x => x.Cards),
            "group" => groups.OrderBy(x => x.Label.Length == 0 ? 1 : 0).ThenBy(x => x.Rank),
            _ => groups.OrderByDescending(x => x.Market),
        };
        return new DashboardDataDto
        {
            Columns = [new("group", "text"), new("cards", "number"), new("units", "number"), new("market", "money"), new("cost", "money")],
            Rows = ordered.ThenBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase)
                .Take(limit)
                .Select(x => new List<object?> { x.Label.Length == 0 ? null : x.Label, x.Cards, x.Units, x.Market, x.Cost })
                .ToList(),
            Truncated = groups.Count > limit,
        };
    }

    /// <summary>What the copies count for in a total: bulk copies at the bulk rate.</summary>
    private static decimal Value(CollectionCard c) => c.ValueUnit * c.Quantity;
    private static decimal Cost(CollectionCard c) => (c.PurchasePrice ?? 0m) * c.Quantity;
}
