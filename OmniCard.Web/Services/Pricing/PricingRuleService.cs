using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardMatching;
using OmniCard.CardMatching.Search;
using OmniCard.Collection;
using OmniCard.Collection.Pricing;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sites;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.TagRules;
using OmniCard.Shared.Slabs;

namespace OmniCard.Web.Services.Pricing;

/// <summary>A rule failed its checks; maps to HTTP 400.</summary>
public sealed class PricingRuleValidationException(IReadOnlyList<string> errors) : Exception(string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>A copy (or sealed product) to price: the card the rules' searches look at, the site whose rules apply
/// (null = every-site rules only) and what the price is made from.</summary>
public sealed record PricedItem(CollectionCard Card, int? SiteId, PriceInputs Inputs);

/// <summary>
/// The store's pricing rules (<see cref="PricingRule"/>): CRUD and order, the editor's preview, and pricing items —
/// the first matching enabled rule of the item's game prices it (<see cref="PriceRuleEngine"/>). Searches are
/// matched in memory by <see cref="CollectionCardMatcher"/> on cards loaded with what they need (tags, site name,
/// market price), so <c>tag:</c>, <c>loc:</c>, <c>site:</c> and <c>price:</c> work.
/// </summary>
public sealed class PricingRuleService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IEnumerable<ICardGameService> gameServices,
    CounterSettingsService? counterSettings = null,
    ISealedCatalogService? sealedCatalog = null,
    TimeProvider? clock = null)
{
    private const int PreviewSampleSize = 10;
    private static readonly string[] ConditionCodes = ["NM", "LP", "MP", "HP", "DMG"];

    private readonly IReadOnlyDictionary<CardGame, ICardGameService> _games = gameServices.ToDictionary(s => s.Game);
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ---- CRUD ----

    public IReadOnlyList<PricingRuleDto> List(CardGame? game)
    {
        using var ctx = dbFactory.CreateDbContext();
        var rules = ctx.PricingRules.AsNoTracking();
        if (game is { } g) rules = rules.Where(r => r.Game == g);
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        return rules.ToList()
            .OrderBy(r => r.Game).ThenBy(r => r.Position).ThenBy(r => r.Id)
            .Select(r => ToDto(r, siteNames)).ToList();
    }

    public PricingRuleDto Create(PricingRuleInput input)
    {
        using var ctx = dbFactory.CreateDbContext();
        var rule = new PricingRule { CreatedAt = Now };
        Fill(ctx, rule, input);
        rule.Position = (ctx.PricingRules.Where(r => r.Game == rule.Game).Max(r => (int?)r.Position) ?? 0) + 1;
        ctx.PricingRules.Add(rule);
        ctx.SaveChanges();
        return ToDto(rule, ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name));
    }

    public PricingRuleDto? Update(int id, PricingRuleInput input)
    {
        using var ctx = dbFactory.CreateDbContext();
        var rule = ctx.PricingRules.FirstOrDefault(r => r.Id == id);
        if (rule is null) return null;
        var oldGame = rule.Game;
        Fill(ctx, rule, input);
        if (rule.Game != oldGame)
            rule.Position = (ctx.PricingRules.Where(r => r.Game == rule.Game && r.Id != id).Max(r => (int?)r.Position) ?? 0) + 1;
        ctx.SaveChanges();
        return ToDto(rule, ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name));
    }

    public bool Delete(int id)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.PricingRules.Where(r => r.Id == id).ExecuteDelete() > 0;
    }

    /// <summary>Puts <paramref name="game"/>'s rules in the order of <paramref name="ids"/> (first tried first); rules
    /// left out keep their order after them.</summary>
    public void Reorder(CardGame game, IReadOnlyList<int> ids)
    {
        using var ctx = dbFactory.CreateDbContext();
        var rules = ctx.PricingRules.Where(r => r.Game == game).ToList();
        var ordered = ids.Distinct().Select(id => rules.FirstOrDefault(r => r.Id == id)).OfType<PricingRule>()
            .Concat(rules.Where(r => !ids.Contains(r.Id)).OrderBy(r => r.Position).ThenBy(r => r.Id))
            .ToList();
        for (var i = 0; i < ordered.Count; i++) ordered[i].Position = i + 1;
        ctx.SaveChanges();
    }

    public IReadOnlyList<string> Validate(CardGame game, string? query) =>
        TagRuleQueryValidator.ValidatePricing(game, query, SchemaFor(game));

    // ---- Preview (the rule editor) ----

    /// <summary>What an unsaved rule would price among what the store holds (in the rule's site, when it has one).</summary>
    public PricingRulePreviewDto Preview(PricingRuleInput input)
    {
        PricingRule rule;
        using var ctx = dbFactory.CreateDbContext();
        try
        {
            rule = new PricingRule();
            Fill(ctx, rule, input);
        }
        catch (PricingRuleValidationException ex)
        {
            return new PricingRulePreviewDto(ex.Errors, 0, []);
        }

        var siteIds = rule.SiteId is int site ? new[] { site } : null;
        List<PricedItem> sample;
        int count;
        if (rule.Applies == PricingTarget.Singles)
        {
            var ids = CollectionQueryBuilder.BuildFilteredQuery(ctx, rule.Query, rule.Game, null, null, _games, siteIds)
                .Where(c => !c.IsTraded && c.Quantity > 0 && c.GradingCompany == null)
                .Select(c => c.Id).ToList();
            count = ids.Count;
            sample = SingleItems(ctx, ids.Take(PreviewSampleSize).ToList());
        }
        else
        {
            var products = HeldSealedProducts(ctx, rule.Game, siteIds);
            var items = ProductItems(products);
            var node = Parse(rule);
            var resolve = CollectionCardMatcher.CreateResolver(_games, items.Select(i => i.Card));
            var matching = items.Where(i => node is null || CollectionCardMatcher.Matches(i.Card, node, resolve)).ToList();
            count = matching.Count;
            sample = matching.Take(PreviewSampleSize).ToList();
        }

        var condition = ConditionPercent();
        return new PricingRulePreviewDto([], count, sample
            .OrderBy(i => i.Card.Name, StringComparer.OrdinalIgnoreCase)
            .Select(i => new PricingRuleSampleDto(i.Card.Name, i.Card.SetCode, i.Card.Number,
                i.Inputs.Single ? i.Card.Condition : null, i.Inputs.Single && i.Card.IsFoil,
                i.Inputs.Market, i.Inputs.Low, PriceRuleEngine.Price(rule, i.Inputs, condition)?.Price))
            .ToList());
    }

    // ---- Pricing ----

    /// <summary>Whether any enabled rule prices <paramref name="target"/> (lets callers skip loading prices).</summary>
    public bool HasRules(PricingTarget target)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.PricingRules.Any(r => r.Enabled && r.Applies == target);
    }

    /// <summary>Per item (parallel to <paramref name="items"/>), the rule that matched it (null = none) and its
    /// price (null when that rule has no base price for the item). Slabs match no rule.</summary>
    public IReadOnlyList<(PricingRule? Rule, RulePrice? Price)> Price(IReadOnlyList<PricedItem> items)
    {
        var result = new (PricingRule?, RulePrice?)[items.Count];
        if (items.Count == 0) return result;
        List<PricingRule> rules;
        using (var ctx = dbFactory.CreateDbContext())
            rules = ctx.PricingRules.AsNoTracking().Where(r => r.Enabled).ToList();
        if (rules.Count == 0) return result;

        var condition = ConditionPercent();
        // A slab sells for its grade, which the raw card's catalog price knows nothing about: only by hand.
        foreach (var game in items.Select((item, index) => (item, index)).Where(x => !x.item.Card.IsSlab()).GroupBy(x => x.item.Card.Game))
        {
            var gameRules = rules.Where(r => r.Game == game.Key).ToList();
            if (gameRules.Count == 0) continue;
            var schema = SchemaFor(game.Key);
            // A rule a schema change has broken is skipped rather than falling back to a name search.
            var nodes = gameRules
                .Where(r => TagRuleQueryValidator.ValidatePricing(game.Key, r.Query, schema).Count == 0)
                .ToDictionary(r => r.Id, r => string.IsNullOrWhiteSpace(r.Query) ? null : ScryfallQueryParser.ParseFilter(r.Query, schema));
            var usable = gameRules.Where(r => nodes.ContainsKey(r.Id)).ToList();
            var resolve = CollectionCardMatcher.CreateResolver(_games, game.Select(x => x.item.Card));
            var bySite = new Dictionary<int, IReadOnlyList<PricingRule>>();

            foreach (var (item, index) in game)
            {
                var siteKey = item.SiteId ?? 0;
                if (!bySite.TryGetValue(siteKey, out var ordered))
                    bySite[siteKey] = ordered = PriceRuleEngine.InOrder(usable, item.SiteId);
                var rule = PriceRuleEngine.FirstMatch(ordered, item.Inputs.Single,
                    r => nodes[r.Id] is not { } node || CollectionCardMatcher.Matches(item.Card, node, resolve));
                result[index] = (rule, rule is null ? null : PriceRuleEngine.Price(rule, item.Inputs, condition));
            }
        }
        return result;
    }

    /// <summary>The rule price of each unlisted single among <paramref name="lotIds"/> that a rule prices (the counter's
    /// shelf price); lots no rule prices are left out.</summary>
    public Dictionary<int, decimal> ShelfPrices(IReadOnlyCollection<int> lotIds)
    {
        if (lotIds.Count == 0 || !HasRules(PricingTarget.Singles)) return [];
        using var ctx = dbFactory.CreateDbContext();
        var items = SingleItems(ctx, lotIds);
        var prices = Price(items);
        var result = new Dictionary<int, decimal>();
        for (var i = 0; i < items.Count; i++)
            if (prices[i].Price is { } p)
                result[items[i].Card.Id] = p.Price;
        return result;
    }

    // ---- Loading what rules look at ----

    /// <summary>Single-card lots as items: tags, site name and type/colour filled, market and low prices of the
    /// printing and finish looked up.</summary>
    public List<PricedItem> SingleItems(OmniCardDbContext ctx, IReadOnlyCollection<int> lotIds)
    {
        if (lotIds.Count == 0) return [];
        var ids = lotIds.Distinct().ToList();
        var cards = CollectionQueryBuilder.BuildFilteredQuery(ctx, "", null, null, null)
            .Where(c => ids.Contains(c.Id)).ToList();
        FillTags(ctx, cards);
        CollectionQueryBuilder.PopulateSiteNames(ctx, cards);

        var market = new Dictionary<(CardGame, bool, string), decimal>();
        var low = new Dictionary<(CardGame, bool, string), decimal>();
        foreach (var group in cards.GroupBy(c => (c.Game, c.IsFoil)))
        {
            if (!_games.TryGetValue(group.Key.Game, out var service)) continue;
            // Some import paths store no type/colour; look them up so t:/c: rules still apply.
            foreach (var card in group.Where(c => c.CardType is null || c.Color is null))
                CardAttributeExtractor.FillFromCatalog(card, service);
            var printings = group.Select(c => c.GameCardId).Where(id => id.Length > 0).Distinct().ToList();
            try
            {
                foreach (var (id, price) in service.GetCurrentPrices(printings, group.Key.IsFoil))
                    market[(group.Key.Game, group.Key.IsFoil, id)] = price;
                if (service is ILowPriceSource lows)
                    foreach (var (id, price) in lows.GetLowPrices(printings, group.Key.IsFoil))
                        low[(group.Key.Game, group.Key.IsFoil, id)] = price;
            }
            catch (Exception)
            {
                // The catalog is missing or locked: these copies have no price, so no rule can price them.
            }
        }

        return cards.Select(c =>
        {
            var key = (c.Game, c.IsFoil, c.GameCardId);
            decimal? m = market.TryGetValue(key, out var mv) ? mv : null;
            decimal? l = low.TryGetValue(key, out var lv) ? lv : null;
            c.MarketPrice = m ?? 0m;
            c.ApplyBulk(BulkRules.Current); // for is:bulk in a rule's query
            return new PricedItem(c, c.Container?.SiteId ?? Site.DefaultSiteId, new PriceInputs(m, l, c.Condition, c.IsFoil));
        }).ToList();
    }

    /// <summary>Sealed-product lots as items (a listed box, pack…): the product's name, set and category, priced
    /// from its market price and the sealed catalog's low price.</summary>
    public List<PricedItem> SealedLotItems(OmniCardDbContext ctx, IReadOnlyCollection<int> lotIds)
    {
        if (lotIds.Count == 0) return [];
        var ids = lotIds.Distinct().ToList();
        var rows = (from lot in ctx.Lots.AsNoTracking()
                    where ids.Contains(lot.Id)
                    join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                    where p.Category != ProductCategory.Single
                    join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                    from c in cj.DefaultIfEmpty()
                    select new { Lot = lot, Product = p, Container = c })
            .ToList();
        var lows = SealedLows(rows.Select(r => r.Product));
        var cards = rows.Select(r =>
        {
            var card = SealedCard(r.Product, r.Lot);
            card.Container = r.Container;
            return card;
        }).ToList();
        FillTags(ctx, cards);
        CollectionQueryBuilder.PopulateSiteNames(ctx, cards);
        return rows.Select((r, i) => new PricedItem(cards[i], r.Container?.SiteId ?? Site.DefaultSiteId,
            new PriceInputs(r.Product.LastMarketPrice, LowOf(lows, r.Product), Single: false))).ToList();
    }

    /// <summary>Sealed products as items for their shelf price: every-site rules only, no lot fields.</summary>
    public List<PricedItem> ProductItems(IReadOnlyList<Product> products)
    {
        var lows = SealedLows(products);
        return products.Select(p => new PricedItem(SealedCard(p, lot: null), null,
            new PriceInputs(p.LastMarketPrice, LowOf(lows, p), Single: false))).ToList();
    }

    /// <summary>Sealed products of <paramref name="game"/> (any game when null) with copies in stock in
    /// <paramref name="siteIds"/> (every site when null).</summary>
    public static List<Product> HeldSealedProducts(OmniCardDbContext ctx, CardGame? game, IReadOnlyCollection<int>? siteIds)
    {
        var held = LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
            .Where(l => l.Quantity > 0 && !l.IsTraded)
            .Select(l => l.ProductId);
        var products = ctx.Products.AsNoTracking()
            .Where(p => p.Category != ProductCategory.Single && held.Contains(p.Id));
        if (game is { } g) products = products.Where(p => p.Game == g);
        return products.OrderBy(p => p.Name).ToList();
    }

    // ---- Helpers ----

    private Func<string?, decimal> ConditionPercent()
    {
        var settings = counterSettings?.Get();
        return settings is null ? _ => 100m : settings.ConditionPercent;
    }

    private SearchSchema SchemaFor(CardGame game) =>
        _games.TryGetValue(game, out var svc) && svc is IGameFieldResolver r ? r.SearchSchema : SharedSearchSchema.Default;

    private FilterNode? Parse(PricingRule rule) =>
        string.IsNullOrWhiteSpace(rule.Query) ? null : ScryfallQueryParser.ParseFilter(rule.Query, SchemaFor(rule.Game));

    private static void FillTags(OmniCardDbContext ctx, List<CollectionCard> cards)
    {
        var lotIds = cards.Select(c => c.Id).Where(id => id > 0).Distinct().ToList();
        if (lotIds.Count == 0) return;
        var tagsByLot = ctx.LotTags.AsNoTracking()
            .Where(lt => lotIds.Contains(lt.LotId))
            .Select(lt => new { lt.LotId, lt.Tag.Name })
            .AsEnumerable()
            .GroupBy(x => x.LotId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Name).ToList());
        foreach (var card in cards)
            card.Tags = tagsByLot.GetValueOrDefault(card.Id) ?? [];
    }

    /// <summary>A sealed product as the card a search looks at: name, set, game and category (as the type).</summary>
    private static CollectionCard SealedCard(Product product, InventoryLot? lot)
    {
        var card = lot is null
            ? new CollectionCard { Game = product.Game ?? default, Name = product.Name, SetCode = product.SetCode ?? "", SetName = product.SetName ?? "" }
            : CollectionCardMapper.ToDto(lot, product, product.LastMarketPrice ?? 0m);
        card.Condition = "";
        card.Language = "";
        card.CardType = product.Category.ToString();
        card.MarketPrice = product.LastMarketPrice ?? 0m;
        return card;
    }

    private IReadOnlyDictionary<int, SealedCatalogProduct> SealedLows(IEnumerable<Product> products)
    {
        var ids = products.Select(p => p.TcgplayerProductId).OfType<int>().Distinct().ToList();
        if (ids.Count == 0 || sealedCatalog is null) return new Dictionary<int, SealedCatalogProduct>();
        try { return sealedCatalog.GetMany(ids); }
        catch (Exception) { return new Dictionary<int, SealedCatalogProduct>(); }
    }

    private static decimal? LowOf(IReadOnlyDictionary<int, SealedCatalogProduct> lows, Product product) =>
        product.TcgplayerProductId is int id && lows.TryGetValue(id, out var catalog) ? catalog.LowPrice : null;

    private void Fill(OmniCardDbContext ctx, PricingRule rule, PricingRuleInput input)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(input.Name)) errors.Add("Enter a name.");
        else if (input.Name.Trim().Length > PricingRule.MaxNameLength)
            errors.Add($"The name is too long (max {PricingRule.MaxNameLength} characters).");
        if (Enum.TryParse<CardGame>(input.Game, ignoreCase: true, out var game) is false) errors.Add($"Unknown game '{input.Game}'.");
        if (!Enum.TryParse<PricingTarget>(input.Applies, ignoreCase: true, out var applies)) errors.Add("Choose what the rule prices.");
        if (!Enum.TryParse<PriceBase>(input.Base, ignoreCase: true, out var basePrice)) errors.Add("Choose the price the rule starts from.");
        if (!Enum.TryParse<PriceRounding>(input.Rounding, ignoreCase: true, out var rounding)) errors.Add("Choose how prices are rounded.");
        if (input.Percent is <= 0 or > PricingRule.MaxPercent)
            errors.Add($"The percentage must be more than 0 and at most {PricingRule.MaxPercent:0}.");
        if (input.FoilPercent is <= 0 or > PricingRule.MaxPercent)
            errors.Add($"The foil percentage must be more than 0 and at most {PricingRule.MaxPercent:0}.");
        if (input.Floor is < 0 || input.Ceiling is < 0) errors.Add("Limits can't be negative.");
        if (input.Floor is decimal floor && input.Ceiling is decimal ceiling && floor > ceiling)
            errors.Add("The lowest price is above the highest price.");
        if (input.SiteId is int siteId && !ctx.Sites.Any(s => s.Id == siteId)) errors.Add("That site no longer exists.");

        Dictionary<string, decimal>? conditions = null;
        if (input.ConditionPercents is { Count: > 0 } table)
        {
            conditions = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var (code, pct) in table)
            {
                var known = ConditionCodes.FirstOrDefault(c => c.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));
                if (known is null) { errors.Add($"Unknown condition '{code}'."); continue; }
                if (pct is <= 0 or > PricingRule.MaxPercent)
                {
                    errors.Add($"The {known} percentage must be more than 0 and at most {PricingRule.MaxPercent:0}.");
                    continue;
                }
                conditions[known] = Math.Round(pct, 2);
            }
        }

        var query = (input.Query ?? "").Trim();
        if (errors.Count == 0) errors.AddRange(Validate(game, query));
        if (errors.Count > 0) throw new PricingRuleValidationException(errors);

        rule.Game = game;
        rule.SiteId = input.SiteId;
        rule.Name = input.Name.Trim();
        rule.Query = query;
        rule.Applies = applies;
        rule.Base = basePrice;
        rule.Percent = Math.Round(input.Percent, 2);
        rule.Floor = input.Floor is decimal f ? Math.Round(f, 2) : null;
        rule.Ceiling = input.Ceiling is decimal c ? Math.Round(c, 2) : null;
        rule.Rounding = rounding;
        rule.ConditionPercents = applies == PricingTarget.Singles && conditions is { Count: > 0 }
            ? JsonSerializer.Serialize(conditions)
            : null;
        rule.FoilPercent = applies == PricingTarget.Singles && input.FoilPercent is decimal foil ? Math.Round(foil, 2) : null;
        rule.Enabled = input.Enabled;
        rule.UpdatedAt = Now;
    }

    private static PricingRuleDto ToDto(PricingRule r, IReadOnlyDictionary<int, string> siteNames) => new(
        r.Id, DtoMapping.GameId(r.Game), r.SiteId, r.SiteId is int s ? siteNames.GetValueOrDefault(s) : null, r.Position,
        r.Name, r.Query, r.Applies.ToString(), r.Base.ToString(), r.Percent, r.Floor, r.Ceiling, r.Rounding.ToString(),
        r.ConditionTable(), r.FoilPercent, r.Enabled, DateTime.SpecifyKind(r.UpdatedAt, DateTimeKind.Utc));
}
