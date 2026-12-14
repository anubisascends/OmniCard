using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Collection.Pricing;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Mapping;

using OmniCard.Web.Services.Staff;
using OmniCard.Shared.Security;

namespace OmniCard.Web.Services.Pricing;

/// <summary>What a reprice looks at: active listings (of <see cref="Channels"/>; every listing channel when empty)
/// and/or held sealed products' shelf prices, of <see cref="Game"/> (every game when null) with copies in
/// <see cref="SiteIds"/> (every site when null). Hand-set prices are left out unless <see cref="IncludeLocked"/>.</summary>
public sealed record RepriceScope(
    CardGame? Game,
    IReadOnlyCollection<int>? SiteIds,
    bool Listings = true,
    bool Products = false,
    IReadOnlyCollection<SalesChannel>? Channels = null,
    bool IncludeLocked = false);

/// <summary>
/// Reprice: compares each active listing's price (and each held sealed product's shelf price) with what the pricing
/// rules say (<see cref="PricingRuleService"/>), and applies the chosen changes. eBay listings change on eBay first
/// (price only); TCGplayer listings change here and come back as lines to type in on TCGplayer, which OmniCard can't
/// reach. Every apply is logged as a <see cref="RepriceRun"/>. The automatic reprice (<see cref="PricingSettings"/>)
/// runs after scheduled price updates: Manual and eBay listings of the ticked sites (and sealed shelf prices when
/// asked), never a locked price, and each change held to the settings' largest change.
/// </summary>
public sealed class RepriceService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    PricingRuleService rules,
    PricingSettingsService settings,
    ILogger<RepriceService> logger,
    IEbayListingService? ebayListings = null,
    TimeProvider? clock = null)
{
    private static readonly JsonSerializerOptions LineJson = new(JsonSerializerDefaults.Web);
    private static readonly SalesChannel[] ListingChannels = [SalesChannel.Manual, SalesChannel.TcgPlayer, SalesChannel.Ebay];
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ---- Preview ----

    public RepricePreviewDto Preview(RepriceScope scope)
    {
        using var ctx = dbFactory.CreateDbContext();
        var changes = new List<RepriceCandidateDto>();
        int unchanged = 0, noRule = 0, noPrice = 0, locked = 0, auctions = 0;

        void Consider(PricedItem item, (PricingRule? Rule, RulePrice? Price) priced, decimal oldPrice, bool isLocked,
            Func<RulePrice, decimal, RepriceCandidateDto> candidate)
        {
            if (priced.Rule is null) { noRule++; return; }
            if (priced.Price is not { } price) { noPrice++; return; }
            if (price.Price == oldPrice) { unchanged++; return; }
            if (isLocked && !scope.IncludeLocked) { locked++; return; }
            changes.Add(candidate(price, oldPrice));
        }

        if (scope.Listings)
        {
            var channels = scope.Channels is { Count: > 0 } chosen ? chosen.ToHashSet() : ListingChannels.ToHashSet();
            var listings = ActiveListings(ctx, scope.Game, scope.SiteIds)
                .Where(l => channels.Contains(l.Listing.Channel))
                .ToList();
            var auctionLots = ctx.EbayListings.AsNoTracking()
                .Where(e => e.Status == EbayListingStatus.Active && e.ListingType == EbayListingType.Auction)
                .Select(e => e.LotId).ToHashSet();
            auctions = listings.RemoveAll(l => l.Listing.Channel == SalesChannel.Ebay && auctionLots.Contains(l.Listing.LotId));

            var items = rules.SingleItems(ctx, listings.Where(l => l.Single).Select(l => l.Listing.LotId).ToList())
                .Concat(rules.SealedLotItems(ctx, listings.Where(l => !l.Single).Select(l => l.Listing.LotId).ToList()))
                .ToList();
            var byLot = items.ToDictionary(i => i.Card.Id);
            var priced = rules.Price(items);
            var pricedByLot = items.Select((item, i) => (item.Card.Id, priced[i])).ToDictionary(x => x.Id, x => x.Item2);

            foreach (var (listing, single, productId) in listings)
            {
                if (!byLot.TryGetValue(listing.LotId, out var item)) { noRule++; continue; }
                Consider(item, pricedByLot[listing.LotId], listing.ListedPrice, listing.PriceLocked, (price, old) =>
                    Candidate("listing", listing.Id, listing.LotId, productId, item, single, listing.Channel.ToString(),
                        listing.Quantity, old, price, listing.PriceLocked, manual: listing.Channel == SalesChannel.TcgPlayer));
            }
        }

        if (scope.Products)
        {
            var products = PricingRuleService.HeldSealedProducts(ctx, scope.Game, scope.SiteIds);
            var items = rules.ProductItems(products);
            var priced = rules.Price(items);
            var quantities = HeldQuantities(ctx, products.Select(p => p.Id).ToList(), scope.SiteIds);
            for (var i = 0; i < products.Count; i++)
            {
                var product = products[i];
                var item = items[i];
                Consider(item, priced[i], ShelfPrice(product), product.SellPriceLocked, (price, old) =>
                    Candidate("product", product.Id, null, product.Id, item, single: false, channel: null,
                        quantities.GetValueOrDefault(product.Id), old, price, product.SellPriceLocked, manual: false));
            }
        }

        return new RepricePreviewDto(
            changes.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.SetCode).ThenBy(c => c.Id).ToList(),
            unchanged, noRule, noPrice, locked, auctions);
    }

    // ---- Apply ----

    /// <summary>Sets the prices of <paramref name="items"/> whose price is still the one the preview showed, in sites
    /// <paramref name="canWrite"/> allows; eBay listings change on eBay first. Logs the run (even one that changed
    /// nothing) and returns it.</summary>
    public async Task<RepriceRunDto> ApplyAsync(IReadOnlyList<RepriceApplyItem> items, int? userId, Func<int, bool> canWrite,
        bool automatic = false, IReadOnlyDictionary<(string, int), string>? ruleNames = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        var lines = new List<RepriceRunLine>();

        var listingIds = items.Where(i => i.Kind == "listing").Select(i => i.Id).Distinct().ToList();
        var listings = (from l in ctx.Listings
                        where listingIds.Contains(l.Id)
                        join lot in ctx.Lots on l.LotId equals lot.Id
                        join p in ctx.Products on lot.ProductId equals p.Id
                        join c in ctx.StorageContainers on lot.LocationId equals (int?)c.Id into cj
                        from c in cj.DefaultIfEmpty()
                        select new { Listing = l, Lot = lot, Product = p, SiteId = c == null ? Site.DefaultSiteId : c.SiteId })
            .ToList()
            .ToDictionary(x => x.Listing.Id);
        var activeEbay = ctx.EbayListings.AsNoTracking()
            .Where(e => e.Status == EbayListingStatus.Active)
            .Select(e => e.LotId).ToHashSet();
        var productIds = items.Where(i => i.Kind == "product").Select(i => i.Id).Distinct().ToList();
        var products = ctx.Products.Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);

        foreach (var item in items)
        {
            var rule = ruleNames?.GetValueOrDefault((item.Kind, item.Id));
            if (item.Kind == "listing")
            {
                if (!listings.TryGetValue(item.Id, out var row)
                    || row.Listing.Status is not (ListingStatus.Listed or ListingStatus.Picked))
                {
                    lines.Add(Line(item, "Listing", null, null, null, false, null, 0, "failed", "It is no longer listed.", rule));
                    continue;
                }
                var listing = row.Listing;
                var single = row.Product.Category == ProductCategory.Single;
                RepriceRunLine Result(string outcome, string? error = null) => Line(item, row.Product.Name, row.Product.SetCode,
                    single ? row.Product.CollectorNumber : null, single ? row.Lot.Condition : null, single && row.Product.Foil,
                    listing.Channel.ToString(), listing.Quantity, outcome, error, rule);

                if (!canWrite(row.SiteId)) { lines.Add(Result("failed", "You can't change listings in this site.")); continue; }
                if (listing.ListedPrice != item.OldPrice) { lines.Add(Result("failed", "Its price changed since the preview.")); continue; }
                if (item.NewPrice < 0) { lines.Add(Result("failed", "A price can't be negative.")); continue; }

                if (listing.Channel == SalesChannel.Ebay && activeEbay.Contains(listing.LotId))
                {
                    var error = ebayListings is null
                        ? "eBay isn't set up on this server."
                        : await ebayListings.UpdatePriceAsync(listing.LotId, item.NewPrice);
                    if (error is not null) { lines.Add(Result("failed", error)); continue; }
                }
                listing.ListedPrice = item.NewPrice;
                listing.PriceLocked = false;
                lines.Add(Result(listing.Channel == SalesChannel.TcgPlayer ? "manual" : "changed"));
            }
            else if (item.Kind == "product")
            {
                if (!products.TryGetValue(item.Id, out var product) || product.Category == ProductCategory.Single)
                {
                    lines.Add(Line(item, "Product", null, null, null, false, null, 0, "failed", "The product no longer exists.", rule));
                    continue;
                }
                RepriceRunLine Result(string outcome, string? error = null) =>
                    Line(item, product.Name, product.SetCode, null, null, false, null, 0, outcome, error, rule);
                if (ShelfPrice(product) != item.OldPrice) { lines.Add(Result("failed", "Its price changed since the preview.")); continue; }
                if (item.NewPrice < 0) { lines.Add(Result("failed", "A price can't be negative.")); continue; }
                product.SellPrice = item.NewPrice;
                product.SellPriceLocked = false;
                lines.Add(Result("changed"));
            }
        }

        ctx.SaveChanges();
        var run = Record(ctx, lines, userId, automatic);
        var who = automatic ? AuditActor.System
            : new AuditActor(userId, userId is int id ? UserNames(ctx, [run]).GetValueOrDefault(id) ?? "" : "");
        if (run.Changed > 0 || run.Failed > 0)
        {
            AuditLog.Add(ctx, AuditKinds.Reprice, who,
                $"{(automatic ? "Automatic reprice" : "Reprice")} #{run.Id}: {run.Changed} price(s) changed"
                + (run.ManualUpdates > 0 ? $", {run.ManualUpdates} to type in on TCGplayer" : "")
                + (run.Failed > 0 ? $", {run.Failed} failed" : "") + ".",
                details: new { runId = run.Id, run.Changed, run.Failed, run.ManualUpdates, automatic }, at: run.At);
            ctx.SaveChanges();
        }
        return ToDto(run, run.UserId is int u ? UserNames(ctx, [run]).GetValueOrDefault(u) : null, lines);
    }

    // ---- Automatic ----

    /// <summary>The automatic reprice (after a scheduled price update). Null when it is off or nothing would change.</summary>
    public async Task<RepriceRunDto?> RunAutomaticAsync()
    {
        var options = settings.Get();
        if (options.AutoRepriceSiteIds.Count == 0 && !options.AutoRepriceSealed) return null;

        var apply = new List<RepriceApplyItem>();
        var ruleNames = new Dictionary<(string, int), string>();
        void Take(RepricePreviewDto preview)
        {
            foreach (var c in preview.Changes)
            {
                var price = PriceRuleEngine.LimitChange(c.OldPrice, c.NewPrice, options.MaxChangePercent);
                if (price == c.OldPrice) continue;
                apply.Add(new RepriceApplyItem(c.Kind, c.Id, c.OldPrice, price));
                ruleNames[(c.Kind, c.Id)] = c.RuleName;
            }
        }

        List<int> sites;
        using (var ctx = dbFactory.CreateDbContext())
            sites = ctx.Sites.AsNoTracking().Where(s => options.AutoRepriceSiteIds.Contains(s.Id)).Select(s => s.Id).ToList();
        foreach (var site in sites)
            Take(Preview(new RepriceScope(null, [site], Listings: true, Products: false,
                Channels: [SalesChannel.Manual, SalesChannel.Ebay])));
        if (options.AutoRepriceSealed)
            Take(Preview(new RepriceScope(null, null, Listings: false, Products: true)));
        if (apply.Count == 0) return null;

        var run = await ApplyAsync(apply, userId: null, canWrite: _ => true, automatic: true, ruleNames);
        logger.LogInformation("Automatic reprice: {Changed} price(s) changed, {Failed} failed", run.Changed, run.Failed);
        return run;
    }

    // ---- Runs ----

    public IReadOnlyList<RepriceRunDto> Runs(int take = 50)
    {
        using var ctx = dbFactory.CreateDbContext();
        var runs = ctx.RepriceRuns.AsNoTracking().OrderByDescending(r => r.Id).Take(Math.Clamp(take, 1, 200)).ToList();
        var names = UserNames(ctx, runs);
        return runs.Select(r => ToDto(r, r.UserId is int u ? names.GetValueOrDefault(u) : null, [])).ToList();
    }

    public RepriceRunDto? Run(long id)
    {
        using var ctx = dbFactory.CreateDbContext();
        var run = ctx.RepriceRuns.AsNoTracking().FirstOrDefault(r => r.Id == id);
        if (run is null) return null;
        var names = UserNames(ctx, [run]);
        List<RepriceRunLine> lines;
        try { lines = JsonSerializer.Deserialize<List<RepriceRunLine>>(run.Lines, LineJson) ?? []; }
        catch (JsonException) { lines = []; }
        return ToDto(run, run.UserId is int u ? names.GetValueOrDefault(u) : null, lines);
    }

    // ---- Helpers ----

    private sealed record ListingRow(Listing Listing, bool Single, int ProductId);

    /// <summary>Active listings of copies in <paramref name="siteIds"/>; a lot with two active listings counts its newest.</summary>
    private static List<ListingRow> ActiveListings(OmniCardDbContext ctx, CardGame? game, IReadOnlyCollection<int>? siteIds)
    {
        var rows = (from l in ctx.Listings.AsNoTracking()
                    where l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked
                    join lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds) on l.LotId equals lot.Id
                    join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                    where game == null || p.Game == game
                    select new { Listing = l, p.Category, ProductId = p.Id })
            .ToList();
        return rows.GroupBy(r => r.Listing.LotId)
            .Select(g => g.OrderByDescending(r => r.Listing.Id).First())
            .Select(r => new ListingRow(r.Listing, r.Category == ProductCategory.Single, r.ProductId))
            .ToList();
    }

    /// <summary>A sealed product's shelf price as the counter charges it: its own price, else the market price.</summary>
    private static decimal ShelfPrice(Product product) => product.SellPrice ?? product.LastMarketPrice ?? 0m;

    private static Dictionary<int, int> HeldQuantities(OmniCardDbContext ctx, List<int> productIds, IReadOnlyCollection<int>? siteIds) =>
        LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Where(l => productIds.Contains(l.ProductId) && l.Quantity > 0 && !l.IsTraded)
            .GroupBy(l => l.ProductId)
            .Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.Key, x => x.Quantity);

    private static RepriceCandidateDto Candidate(string kind, int id, int? lotId, int productId, PricedItem item, bool single,
        string? channel, int quantity, decimal oldPrice, RulePrice price, bool locked, bool manual)
    {
        var card = item.Card;
        return new RepriceCandidateDto(
            kind, id, lotId, productId, DtoMapping.GameId(card.Game), card.Name, card.SetCode, single ? card.Number : null,
            single ? card.Condition : null, single ? card.Language : null, single && card.IsFoil, channel,
            card.SiteName, quantity, oldPrice, price.Price,
            oldPrice > 0 ? Math.Round((price.Price - oldPrice) / oldPrice, 4) : 0m,
            item.Inputs.Market, item.Inputs.Low, price.Rule.Id, price.Rule.Name, price.BaseUsed.ToString(), locked, manual,
            card.ImageUri);
    }

    private static RepriceRunLine Line(RepriceApplyItem item, string name, string? setCode, string? number, string? condition,
        bool foil, string? channel, int quantity, string outcome, string? error, string? rule) =>
        new(item.Kind, item.Id, name, setCode, number, condition, foil, channel, quantity, item.OldPrice, item.NewPrice,
            outcome, error, rule);

    private RepriceRun Record(OmniCardDbContext ctx, List<RepriceRunLine> lines, int? userId, bool automatic)
    {
        var run = new RepriceRun
        {
            At = Now,
            UserId = userId,
            Automatic = automatic,
            Changed = lines.Count(l => l.Outcome is "changed" or "manual"),
            ManualUpdates = lines.Count(l => l.Outcome == "manual"),
            Failed = lines.Count(l => l.Outcome == "failed"),
            Lines = JsonSerializer.Serialize(lines.Take(RepriceRun.MaxLines), LineJson),
        };
        ctx.RepriceRuns.Add(run);
        ctx.SaveChanges();
        return run;
    }

    private static Dictionary<int, string> UserNames(OmniCardDbContext ctx, IEnumerable<RepriceRun> runs)
    {
        var ids = runs.Select(r => r.UserId).OfType<int>().Distinct().ToList();
        return ids.Count == 0
            ? []
            : ctx.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionary(u => u.Id, u => u.Username);
    }

    private static RepriceRunDto ToDto(RepriceRun run, string? userName, IReadOnlyList<RepriceRunLine> lines) => new(
        run.Id, DateTime.SpecifyKind(run.At, DateTimeKind.Utc), userName, run.Automatic, run.Changed, run.Failed,
        run.ManualUpdates,
        lines.Select(l => new RepriceRunLineDto(l.Kind, l.Id, l.Name, l.SetCode, l.Number, l.Condition, l.Foil, l.Channel,
            l.Quantity, l.OldPrice, l.NewPrice, l.Outcome, l.Error, l.RuleName)).ToList());
}
