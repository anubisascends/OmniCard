using OmniCard.Data.Locations;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Storage;

namespace OmniCard.Collection;

public sealed class CollectionQueryService(
    IDbContextFactory<OmniCardDbContext> dbContextFactory,
    IStorageContainerService containerService,
    ICardService cardService,
    IListingService listingService,
    IBulkPricingSettingsService? bulk = null) : ICollectionQueryService
{
    public async Task<List<LocationTileSummary>> GetLocationOverviewsAsync(CardGame? gameFilter = null)
    {
        var summaries = await Task.Run(() =>
        {
            var containers = containerService.GetAll();
            using var context = dbContextFactory.CreateDbContext();

            // Lanes of the multi-lane boxes (a box with lanes has 2+ rows).
            var lanesByContainer = context.StorageLanes.AsNoTracking()
                .OrderBy(l => l.Position).ThenBy(l => l.Id)
                .ToList()
                .GroupBy(l => l.ContainerId)
                .Where(g => g.Count() >= 2)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<StorageLane>)g.ToList());

            // A location fixed to a game (every deck box, and any binder/box given one) is hidden by the
            // active game filter when it's for another game. A location with no game holds any game — unless
            // it's a box whose lanes are all fixed to other games — and an always-available location is never
            // hidden by the game filter (by definition).
            if (gameFilter is { } filterGame)
                containers = containers
                    .Where(c => c.IsAlwaysAvailable
                        || (c.Game is null
                            ? !lanesByContainer.TryGetValue(c.Id, out var lanes) || lanes.Any(l => l.Accepts(filterGame))
                            : c.Game == filterGame))
                    .ToList();

            // Deck-type id → display name, to label deck-box tiles. Small reference table; one read.
            var deckTypeNames = context.DeckTypes.AsNoTracking()
                .Select(d => new { d.Id, d.Name })
                .ToDictionary(d => d.Id, d => d.Name);
            var typeNames = context.LocationTypeDefinitions.AsNoTracking()
                .Select(t => new { t.Id, t.Name })
                .ToDictionary(t => t.Id, t => t.Name);
            var typeRules = LocationTypeRules.Load(context);
            IQueryable<CollectionCard> cardsQuery =
                from l in context.Lots.AsNoTracking()
                join p in context.Products.AsNoTracking() on l.ProductId equals p.Id
                where p.Category == ProductCategory.Single
                select new CollectionCard
                {
                    Id = l.Id,
                    Game = p.Game!.Value,
                    GameCardId = p.GameCardId ?? "",
                    IsFoil = p.Foil,
                    FoilType = p.FoilType,
                    ImageUri = p.ImageUri,
                    PurchasePrice = l.UnitCost,
                    Quantity = l.Quantity,
                    ContainerId = l.LocationId,
                    Section = l.Section,
                    GradingCompany = l.GradingCompany,
                };

            if (gameFilter.HasValue)
                cardsQuery = cardsQuery.Where(c => c.Game == gameFilter.Value);

            // Only lots that actually sit in a container contribute to a container summary; dropping
            // the null-location lots up front also lets the per-container groupings key on a non-null id.
            cardsQuery = cardsQuery.Where(c => c.ContainerId != null);

            // SQL aggregate per container: copies (a lot holds Quantity of them) + distinct printings + what
            // the copies cost.
            var aggregates = cardsQuery
                .GroupBy(c => c.ContainerId)
                .Select(g => new
                {
                    ContainerId = g.Key,
                    Count = g.Sum(c => c.Quantity),
                    UniquePrints = g.Select(c => c.GameCardId).Distinct().Count(),
                    PurchaseTotal = g.Sum(c => (c.PurchasePrice ?? 0m) * c.Quantity)
                })
                .ToDictionary(a => a.ContainerId!.Value);

            // Lightweight projection for price data (no full card materialization)
            var priceData = cardsQuery
                .Select(c => new { c.ContainerId, c.GameCardId, c.IsFoil, c.FoilType, c.Game, c.Quantity, c.GradingCompany })
                .ToList();

            // Batch price lookup grouped by (Game, IsFoil)
            var allPrices = new Dictionary<(string GameCardId, bool IsFoil), decimal>();
            foreach (var gameGroup in priceData.GroupBy(c => c.Game))
            {
                var gameService = cardService.GetGameService(gameGroup.Key);
                foreach (var foilGroup in gameGroup.GroupBy(c => c.IsFoil))
                {
                    var batchPrices = gameService.GetCurrentPrices(
                        foilGroup.Select(c => c.GameCardId).Distinct(), foilGroup.Key);
                    foreach (var kvp in batchPrices)
                        allPrices.TryAdd((kvp.Key, foilGroup.Key), kvp.Value);
                }
            }

            // Market totals per container, bulk cards at the bulk rate.
            var bulkRules = bulk?.Rules ?? BulkRules.None;
            var marketTotals = priceData
                .GroupBy(c => c.ContainerId)
                .ToDictionary(
                    g => g.Key!.Value,
                    g =>
                    {
                        var values = g.Select(c => (c.Quantity, Value: bulkRules.Evaluate(c.Game, c.IsFoil, c.FoilType,
                            allPrices.GetValueOrDefault((c.GameCardId, c.IsFoil)), c.GradingCompany is not null))).ToList();
                        return (Market: values.Sum(v => v.Value.UnitValue * v.Quantity),
                            BulkCards: values.Where(v => v.Value.IsBulk).Sum(v => v.Quantity),
                            BulkValue: values.Where(v => v.Value.IsBulk).Sum(v => v.Value.UnitValue * v.Quantity));
                    });

            // Cover images: only fetch the specific cards needed
            var coverCardIds = containers
                .Where(c => c.CoverCardId.HasValue)
                .Select(c => c.CoverCardId!.Value)
                .ToList();
            var coverImages = coverCardIds.Count > 0
                ? cardsQuery
                    .Where(c => coverCardIds.Contains(c.Id))
                    .Select(c => new { c.Id, c.ImageUri })
                    .ToDictionary(c => c.Id, c => c.ImageUri)
                : new Dictionary<int, string?>();
            // Fallback cover images: first card per container
            var fallbackCovers = cardsQuery
                .GroupBy(c => c.ContainerId)
                .Select(g => new { ContainerId = g.Key, ImageUri = g.Select(c => c.ImageUri).FirstOrDefault() })
                .ToDictionary(c => c.ContainerId!.Value, c => c.ImageUri);

            // Copies per lane of each multi-lane box (same scope as the location counts).
            var laneIds = lanesByContainer.Keys.ToList();
            var laneCounts = laneIds.Count == 0
                ? []
                : cardsQuery
                    .Where(c => laneIds.Contains(c.ContainerId!.Value))
                    .GroupBy(x => new { x.ContainerId, x.Section })
                    .Select(g => new { g.Key.ContainerId, g.Key.Section, Count = g.Sum(c => c.Quantity) })
                    .AsEnumerable()
                    .GroupBy(x => x.ContainerId!.Value)
                    .ToDictionary(
                        g => g.Key,
                        g => (IReadOnlyDictionary<string, int>)g
                            .GroupBy(x => StorageLane.NameKey(x.Section))
                            .ToDictionary(s => s.Key, s => s.Sum(x => x.Count)));

            // Store products per container and department. A game filter keeps products of no game (sleeves serve any).
            var products = context.Lots.AsNoTracking()
                .Where(l => l.LocationId != null && l.Quantity > 0 && l.Product.Category != ProductCategory.Single);
            if (gameFilter is { } productGame)
                products = products.Where(l => l.Product.Game == null || l.Product.Game == productGame);
            var productCounts = products
                .GroupBy(l => new { l.LocationId, l.Product.Category, l.Product.RetailCategory })
                .Select(g => new { g.Key.LocationId, g.Key.Category, g.Key.RetailCategory, Units = g.Sum(l => l.Quantity) })
                .AsEnumerable()
                .GroupBy(x => x.LocationId!.Value)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyDictionary<LocationDepartment, int>)g
                        .GroupBy(x => LocationDepartments.Of(x.Category, x.RetailCategory))
                        .ToDictionary(d => d.Key, d => d.Sum(x => x.Units)));

            var summaries = new List<LocationTileSummary>();
            foreach (var container in containers)
            {
                var agg = aggregates.GetValueOrDefault(container.Id);
                var cardCount = agg?.Count ?? 0;
                var uniquePrints = agg?.UniquePrints ?? 0;
                var totalPurchase = agg?.PurchaseTotal ?? 0m;
                var market = marketTotals.GetValueOrDefault(container.Id);
                var totalMarket = market.Market;

                var delta = totalMarket - totalPurchase;
                var deltaPercent = totalPurchase > 0 ? (double)(delta / totalPurchase) * 100 : 0;

                // Resolve cover image
                string? coverUri = null;
                if (container.CoverCardId.HasValue)
                    coverImages.TryGetValue(container.CoverCardId.Value, out coverUri);
                coverUri ??= fallbackCovers.GetValueOrDefault(container.Id);

                summaries.Add(new LocationTileSummary
                {
                    Container = container,
                    CardCount = cardCount,
                    UniquePrintCount = uniquePrints,
                    ProductCounts = productCounts.GetValueOrDefault(container.Id) ?? new Dictionary<LocationDepartment, int>(),
                    TotalMarketValue = totalMarket,
                    BulkCards = market.BulkCards,
                    BulkValue = market.BulkValue,
                    TotalPurchaseCost = totalPurchase,
                    PriceDelta = delta,
                    PriceDeltaPercent = deltaPercent,
                    CoverImageUri = coverUri,
                    LocationTypeName = typeNames.GetValueOrDefault(container.LocationTypeId ?? LocationTypes.IdOf(container.ContainerType)),
                    RefusedDepartments = typeRules.RefusedBy(container.LocationTypeId ?? LocationTypes.IdOf(container.ContainerType)),
                    DeckTypeName = container.DeckTypeId is int dt ? deckTypeNames.GetValueOrDefault(dt) : null,
                    Lanes = lanesByContainer.GetValueOrDefault(container.Id) ?? [],
                    LaneCardCounts = laneCounts.GetValueOrDefault(container.Id) ?? new Dictionary<string, int>(),
                });
            }

            return summaries;
        });

        return summaries;
    }

    public List<CollectionCard> GetTopValueCards(int take)
    {
        using var context = dbContextFactory.CreateDbContext();
        var lots = context.Lots.AsNoTracking()
            .Include(l => l.Product)
            .Where(l => !l.IsTraded && l.Product.Category == ProductCategory.Single)
            .ToList();

        var listedLotIds = listingService.GetActiveListingStatusByLot(lots.Select(l => l.Id)).Keys.ToHashSet();
        var unlisted = lots.Where(l => !listedLotIds.Contains(l.Id)).ToList();

        var containers = containerService.GetAll().ToDictionary(c => c.Id);

        var cards = new List<CollectionCard>(unlisted.Count);
        foreach (var gameGroup in unlisted.GroupBy(l => l.Product.RequiredGame()))
        {
            var gameService = cardService.GetGameService(gameGroup.Key);
            foreach (var foilGroup in gameGroup.GroupBy(l => l.Product.Foil))
            {
                var gameCardIds = foilGroup
                    .Select(l => l.Product.GameCardId)
                    .Where(id => !string.IsNullOrEmpty(id))
                    .Distinct()
                    .ToList();
                var prices = gameService.GetCurrentPrices(gameCardIds!, foilGroup.Key);

                foreach (var lot in foilGroup)
                {
                    var price = lot.Product.GameCardId is { Length: > 0 } id
                        ? prices.GetValueOrDefault(id)
                        : 0m;
                    var card = CollectionCardMapper.ToDto(lot, lot.Product, price);
                    card.Container = card.ContainerId.HasValue
                        ? containers.GetValueOrDefault(card.ContainerId.Value)
                        : null;
                    cards.Add(card);
                }
            }
        }

        return cards.OrderByDescending(c => c.MarketPrice).Take(take).ToList();
    }
}
