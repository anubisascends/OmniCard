using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OmniCard.Api.Contracts;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.eBay;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Helpers;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Ebay;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Active for-sale listings, unlisting, the printable pick list, and pushing listings to eBay. A
/// listing belongs to the site its copy is in: reads show readable sites only (narrowed by the site
/// picker's <c>siteId</c>), and changing a listing needs write access to its copy's site.</summary>
public sealed class ListingsController(
    IListingService listings,
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IPickListPdfExporter pickListPdf,
    IEbayListingService ebayListings,
    IEbayAuthService ebayAuth,
    ICardService cards,
    IOptions<EbaySettings> ebaySettings,
    IEnumerable<ICardGameService> gameServices,
    CardImageCacheService imageCache,
    RequestSiteAccess siteAccess) : ApiControllerBase
{
    private readonly IReadOnlyDictionary<CardGame, ICardGameService> _gameServices = gameServices.ToDictionary(s => s.Game);

    /// <summary>Loads a single-card lot (with its product) as a <see cref="CollectionCard"/>, or null.
    /// The card's image is hydrated from the game catalog when the stored one is missing so the eBay
    /// listing always has a public photo URL (eBay rejects a publish with no photo — errorId 25002).</summary>
    private CollectionCard? LoadSingleCard(int lotId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var lot = ctx.Lots.AsNoTracking()
            .Include(l => l.Product)
            .FirstOrDefault(l => l.Id == lotId && l.Product.Category == ProductCategory.Single);
        if (lot is null)
            return null;

        var card = CollectionCardMapper.ToDto(lot, lot.Product, 0m);
        // Resolve a public CDN image from the catalog when the lot has none stored (scanned/imported
        // cards often do). eBay fetches listing photos from public URLs, so this is what lets a
        // relist/first-list actually publish instead of failing with "Add at least 1 photo".
        CardArtHydrator.HydrateMissingImageUris(cards, [card]);
        return card;
    }

    [HttpGet]
    [RequirePermission(Permissions.SalesListingsView)]
    public ActionResult<IReadOnlyList<ActiveListingDto>> Get([FromQuery] string? game, [FromQuery] int? siteId = null) =>
        listings.GetActiveListings(LocationsController.ParseGame(game), siteAccess.Current.ScopeTo(siteId))
            .Select(DtoMapping.ToDto).ToList();

    /// <summary>Full detail (including listing id and editable sale properties) for the Manage Listings screen.</summary>
    [HttpGet("details")]
    [RequirePermission(Permissions.SalesListingsView)]
    public ActionResult<IReadOnlyList<ListingDetailDto>> GetDetails([FromQuery] string? game, [FromQuery] int? siteId = null)
    {
        var webBase = ebaySettings.Value.WebBaseUrl;
        return listings.GetListingDetails(LocationsController.ParseGame(game), siteAccess.Current.ScopeTo(siteId))
            .Select(l => DtoMapping.ToDto(l, webBase)).ToList();
    }

    /// <summary>The Listings grid: active listings searched with the Collection grid's syntax (plus
    /// <c>channel:</c> / <c>status:</c>), each priced at the card's current market price, then sorted,
    /// grouped and paged over the whole filtered set — see <see cref="ListingGrid"/>. Only copies in sites
    /// the user can read are searched (just <see cref="ListingSearchRequest.SiteId"/> when given).</summary>
    [HttpPost("search")]
    [RequirePermission(Permissions.SalesListingsView)]
    public ActionResult<ListingSearchResultDto> Search([FromBody] ListingSearchRequest req)
    {
        var take = Math.Clamp(req.Take, 1, 500);
        var skip = Math.Max(0, req.Skip);
        var sort = ListingGrid.NormalizeSort(req.Sort);
        var desc = string.Equals(req.Dir, "desc", StringComparison.OrdinalIgnoreCase);
        var groupBy = CollectionGrouping.Canonicalize(req.GroupBy, ListingGrid.GroupFields);
        var (cardQuery, tokens) = ListingGrid.ParseQuery(req.Q);

        using var ctx = dbFactory.CreateDbContext();
        var active =
            (from listing in ctx.Listings.AsNoTracking()
             where listing.Status == ListingStatus.Listed || listing.Status == ListingStatus.Picked
             join e in ctx.EbayListings.AsNoTracking() on listing.LotId equals e.LotId into ebayGroup
             from ebay in ebayGroup.DefaultIfEmpty()
             select new
             {
                 Listing = listing,
                 EbayItemId = ebay != null && ebay.EbayItemId != "" ? ebay.EbayItemId : null,
                 EbayStatus = ebay != null ? (EbayListingStatus?)ebay.Status : null,
                 Engagement = ebay != null && listing.Channel == SalesChannel.Ebay
                     ? new ListingEngagement(ebay.WatchCount, ebay.ViewCount, ebay.ImpressionCount, ebay.ConversionRate,
                         ebay.ViewSourcesJson, ebay.OfferEligible, ebay.OfferSentAt, ebay.EngagementSyncedAt)
                     : null,
             })
            .AsEnumerable()
            .Where(a => tokens.Matches(a.Listing))
            // A lot has one active listing; should two ever coexist, the newest stands for the lot.
            .GroupBy(a => a.Listing.LotId)
            .Select(g => g.OrderByDescending(a => a.Listing.Id).First())
            .ToList();

        var lotIds = active.Select(a => a.Listing.LotId).ToList();
        var cardsByLot = lotIds.Count == 0
            ? []
            : CollectionQueryBuilder.BuildFilteredQuery(ctx, cardQuery, LocationsController.ParseGame(req.Game),
                    containerFilter: null, filterPreset: null, _gameServices, siteIds: siteAccess.Current.ScopeTo(req.SiteId))
                .Where(c => lotIds.Contains(c.Id))
                .ToList()
                .ToDictionary(c => c.Id);
        var sealedLots = SealedListedCards(ctx, lotIds.Where(id => !cardsByLot.ContainsKey(id)).ToList(),
            cardQuery, LocationsController.ParseGame(req.Game), siteAccess.Current.ScopeTo(req.SiteId));
        foreach (var card in sealedLots)
            cardsByLot[card.Id] = card;
        var sealedIds = sealedLots.Select(c => c.Id).ToHashSet();
        var sealedCategory = sealedLots.ToDictionary(c => c.Id, c => c.CardType ?? "Other");
        CollectionQueryBuilder.PopulateSiteNames(ctx, cardsByLot.Values.ToList());

        var items = new List<ListingGridItem>();
        foreach (var a in active)
        {
            if (!cardsByLot.TryGetValue(a.Listing.LotId, out var card)) continue;
            card.Quantity = a.Listing.Quantity;
            card.ListingStatus = a.Listing.Status;
            card.StackedIds = [card.Id];
            items.Add(new ListingGridItem(a.Listing, card, a.EbayItemId, a.EbayStatus?.ToString(), a.Engagement));
        }
        // Singles take the catalog's market price; sealed product keeps its own (set by the sealed catalog).
        MarketPriceHydrator.Populate(cards, items.Select(i => i.Card).Where(c => !sealedIds.Contains(c.Id)).ToList());
        // watchers: / views: / drift: need eBay's figures and the market price.
        items = items.Where(tokens.Matches).ToList();

        var (total, rows) = ListingGrid.Page(items, groupBy, sort, desc, req.CollapsedByDefault,
            req.Toggled.ToHashSet(), skip, take);

        var pageCards = rows.Where(r => r.Item is not null).Select(r => r.Item!.Card).ToList();
        CardArtHydrator.HydrateMissingImageUris(cards, pageCards);
        imageCache.PreferCached(pageCards);

        var webBase = ebaySettings.Value.WebBaseUrl;
        ListingRowDto ToRow(ListingGridItem i)
        {
            var c = i.Card;
            var container = c.Container;
            return new ListingRowDto
            {
                Id = i.Listing.Id,
                LotId = i.Listing.LotId,
                Game = DtoMapping.GameId(c.Game),
                GameCardId = c.GameCardId,
                Name = c.Name,
                SetName = c.SetName,
                SetCode = c.SetCode,
                Number = c.Number,
                Rarity = c.Rarity,
                Category = sealedIds.Contains(c.Id) ? sealedCategory.GetValueOrDefault(c.Id, "Other") : "Single",
                Condition = c.Condition,
                Language = c.Language,
                IsFoil = c.IsFoil,
                FoilType = c.FoilType,
                ImageUri = c.ImageUri,
                ContainerName = container?.Name,
                SiteName = c.SiteName,
                Channel = i.Listing.Channel.ToString(),
                Status = i.Listing.Status.ToString(),
                ListedPrice = i.Listing.ListedPrice,
                PriceLocked = i.Listing.PriceLocked,
                Quantity = i.Listing.Quantity,
                MarketPrice = c.MarketPrice,
                Note = i.Listing.Note,
                ListedAt = DateTime.SpecifyKind(i.Listing.ListedAt, DateTimeKind.Utc),
                PickedAt = i.Listing.PickedAt is DateTime picked ? DateTime.SpecifyKind(picked, DateTimeKind.Utc) : null,
                EbayItemId = i.EbayItemId,
                EbayStatus = i.EbayStatus,
                EbayViewUrl = string.IsNullOrEmpty(i.EbayItemId) || string.IsNullOrEmpty(webBase)
                    ? null
                    : $"{webBase}/itm/{i.EbayItemId}",
                WatchCount = i.Engagement?.WatchCount,
                ViewCount = i.Engagement?.ViewCount,
                ImpressionCount = i.Engagement?.ImpressionCount,
                ConversionRate = i.Engagement?.ConversionRate,
                ViewSources = ViewSources(i.Engagement?.ViewSourcesJson),
                OfferEligible = i.Engagement?.OfferEligible ?? false,
                OfferSentAt = i.Engagement?.OfferSentAt is DateTime sent ? DateTime.SpecifyKind(sent, DateTimeKind.Utc) : null,
                EngagementSyncedAt = i.Engagement?.SyncedAt is DateTime synced ? DateTime.SpecifyKind(synced, DateTimeKind.Utc) : null,
                MarketDrift = EbayDrift.Off(i.Listing.ListedPrice, c.MarketPrice),
            };
        }

        return new ListingSearchResultDto(
            total, skip, take,
            rows.Select(r => new ListingGridRowDto(r.Group, r.Item is null ? null : ToRow(r.Item))).ToList(),
            Listings: items.Count,
            Copies: items.Sum(i => i.Listing.Quantity),
            ListedValue: items.Sum(i => i.Listing.ListedPrice * i.Listing.Quantity),
            // Bulk singles count at the bulk rate (a total, like every holdings total).
            MarketValue: items.Sum(i => i.Card.ValueUnit * i.Listing.Quantity),
            ListedLotIds: items.Where(i => i.Listing.Status == ListingStatus.Listed).Select(i => i.Listing.LotId).ToList());
    }

    /// <summary>The traffic sources the Analytics sync stored (<c>{search, direct, store, offEbay, otherEbay}</c>);
    /// null when there are none or the JSON can't be read.</summary>
    internal static Dictionary<string, int>? ViewSources(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(json); }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>Edit an active listing's sale properties (price, channel, quantity, note) in place.</summary>
    [HttpPut("{listingId:int}")]
    [RequirePermission(Permissions.SalesListingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Listing = "listingId")]
    public IActionResult Update(int listingId, [FromBody] UpdateListingRequest req)
    {
        if (!Enum.TryParse<SalesChannel>(req.Channel, ignoreCase: true, out var channel) || !SalesChannels.IsListingChannel(channel))
            return BadRequest(new { error = $"Invalid channel '{req.Channel}'" });

        try
        {
            listings.UpdateListing(listingId, req.ListedPrice, channel, req.Quantity, req.Note, req.PriceLocked);
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        return NoContent();
    }

    /// <summary>Listed sealed-product lots (which the collection search never returns) as cards for the Listings
    /// grid: in <paramref name="siteIds"/>, of <paramref name="game"/>, matching the card part of the search in
    /// memory. Condition and language are blank; <see cref="CollectionCard.CardType"/> carries the product
    /// category and <see cref="CollectionCard.MarketPrice"/> the product's market price.</summary>
    private static List<CollectionCard> SealedListedCards(OmniCardDbContext ctx, List<int> lotIds, string cardQuery,
        CardGame? game, IReadOnlyCollection<int>? siteIds)
    {
        if (lotIds.Count == 0) return [];
        var rows = (from lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds)
                    where lotIds.Contains(lot.Id)
                    join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
                    where p.Category != ProductCategory.Single && (game == null || p.Game == game)
                    join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                    from c in cj.DefaultIfEmpty()
                    select new { Lot = lot, Product = p, Container = c })
            .ToList();
        var cards = rows.Select(r =>
        {
            var card = CollectionCardMapper.ToDto(r.Lot, r.Product, r.Product.LastMarketPrice ?? 0m);
            card.Condition = "";
            card.Language = "";
            card.CardType = r.Product.Category.ToString();
            card.Container = r.Container;
            return card;
        }).ToList();
        return CollectionCardMatcher.Filter(cards, cardQuery);
    }

    /// <summary>List a single card lot for sale, splitting the lot when only part of a stack is listed.</summary>
    [HttpPost]
    [RequirePermission(Permissions.SalesListingsCreate)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotId")]
    public IActionResult Create([FromBody] CreateListingRequest req)
    {
        if (!Enum.TryParse<SalesChannel>(req.Channel, ignoreCase: true, out var channel) || !SalesChannels.IsListingChannel(channel))
            return BadRequest(new { error = $"Invalid channel '{req.Channel}'" });
        if (req.Quantity <= 0 || req.Price < 0)
            return BadRequest(new { error = "Quantity must be positive and price non-negative." });

        try
        {
            var listedLotId = listings.ListForSaleSplitting(req.LotId, channel, req.Price, req.Quantity, req.Note);
            if (listedLotId == 0)
                return NotFound(new { error = "Card lot not found." });
            return Ok(new { lotId = listedLotId });
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // e.g. the lot is already listed for sale (possibly already picked).
            return Conflict(new { error = ex.Message });
        }
    }

    /// <summary>Build a draft eBay listing for a lot — server-suggested title/description, the lot's
    /// current condition/foil, and eBay category candidates from the eBay catalog search — to prefill
    /// the eBay section of the List for Sale dialog when the user picks the eBay channel.</summary>
    [HttpGet("ebay/prepare")]
    [RequirePermission(Permissions.SalesListingsCreate)]
    [RequireSiteAccess(SiteAccessLevel.Read, Lots = "lotId")]
    public ActionResult<EbayListingDraftDto> PrepareEbay([FromQuery] int lotId)
    {
        var card = LoadSingleCard(lotId);
        if (card is null)
            return NotFound(new { error = "Card lot not found." });

        // Card singles list in eBay's "CCG Individual Cards" leaf category — the one the inventory
        // item's "Card Condition" descriptor is built for. We deliberately do NOT derive the listing
        // category from a browse search: that returns other sellers' listing categories, which are
        // often a parent node or an unrelated leaf and make publishing fail with a BadRequest.
        var categories = new List<EbayCategoryOptionDto>
        {
            new(EbayListingService.SinglesCategoryId, "Collectible Card Games — Individual Cards", null),
        };

        return new EbayListingDraftDto(
            BuildEbayTitle(card), BuildEbayDescription(card),
            card.Condition, card.IsFoil, card.Game.ToString(), categories);
    }

    /// <summary>List a lot for sale and push it to eBay as a published offer. Splits the lot like the
    /// normal list-for-sale path, lists the copies locally (channel eBay), then creates/publishes an
    /// eBay offer. The local listing is kept even if the eBay push fails — the result reports the
    /// error so the user can fix setup and retry from the Manage Listings screen.</summary>
    [HttpPost("ebay")]
    [RequirePermission(Permissions.SalesListingsCreate)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotId")]
    public async Task<ActionResult<EbayListingResultDto>> CreateEbay([FromBody] CreateEbayListingRequest req)
    {
        if (req.Quantity <= 0 || req.Price < 0)
            return BadRequest(new { error = "Quantity must be positive and price non-negative." });
        if (!ebayAuth.IsConnected)
            return BadRequest(new { error = "Connect to eBay first (Settings ▸ eBay)." });
        // eBay listings are built for single cards (card-grade descriptor, CCG singles category); sealed
        // product lists in store or on TCGplayer.
        using (var lotCtx = dbFactory.CreateDbContext())
        {
            if (lotCtx.Lots.AsNoTracking().Any(l => l.Id == req.LotId && l.Product.Category != ProductCategory.Single))
                return BadRequest(new { error = "Only single cards can be listed on eBay from here." });
            var slab = lotCtx.Lots.AsNoTracking().FirstOrDefault(l => l.Id == req.LotId && l.GradingCompany != null);
            if (slab is not null && EbayListingService.EbayGradeId(slab) is null)
                return BadRequest(new { error = $"eBay has no grade \"{slab.Grade}\": correct the slab's grade first." });
        }

        // eBay forbids two identical listings from the same seller (errorId 25002): multiple copies of
        // the same card must be one multi-quantity listing. If an identical item (same product +
        // condition) is already actively listed on eBay under a different lot, grow that listing's
        // quantity instead of creating a duplicate.
        var identical = FindIdenticalEbayListing(req.LotId);
        if (identical is not null)
            return await MergeIntoEbayListingAsync(req, identical.Value.TargetLotId, identical.Value.ListedPrice);

        int listedLotId;
        try
        {
            listedLotId = listings.ListForSaleSplitting(req.LotId, SalesChannel.Ebay, req.Price, req.Quantity, req.Note);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            // e.g. the lot is already listed for sale (possibly already picked).
            return Conflict(new { error = ex.Message });
        }
        if (listedLotId == 0)
            return NotFound(new { error = "Card lot not found." });

        var card = LoadSingleCard(listedLotId);
        if (card is null)
            return NotFound(new { error = "Listed lot not found." });

        var options = new EbayListingOptions
        {
            Price = req.Price,
            Quantity = req.Quantity, // list all copies as one multi-quantity listing
            Condition = string.IsNullOrWhiteSpace(req.Condition) ? card.Condition : req.Condition,
            Title = string.IsNullOrWhiteSpace(req.Title) ? BuildEbayTitle(card) : req.Title.Trim(),
            Description = req.Description?.Trim() ?? "",
            ListingType = string.Equals(req.ListingType, "Auction", StringComparison.OrdinalIgnoreCase)
                ? EbayListingType.Auction
                : EbayListingType.FixedPrice,
            AuctionDuration = req.AuctionDuration,
            EbayCategoryId = string.IsNullOrWhiteSpace(req.CategoryId) ? null : req.CategoryId,
        };

        var ok = await ebayListings.CreateListingAsync(card, options);

        // The lot is listed locally regardless of the eBay outcome; read back the eBay listing row
        // the service wrote for the published item id (on success) or the error message (on failure).
        using var ctx = dbFactory.CreateDbContext();
        var ebay = ctx.EbayListings.AsNoTracking().FirstOrDefault(l => l.LotId == listedLotId);
        return new EbayListingResultDto(
            listedLotId,
            ok,
            ebay?.EbayItemId,
            ok ? null : ebay?.ErrorMessage ?? "eBay listing failed. Check the server logs for details.");
    }

    /// <summary>If a card identical to <paramref name="sourceLotId"/> (same product + condition, a
    /// different lot) is already actively listed on eBay, returns that lot and its listed price so the
    /// new copies can be folded into it as a multi-quantity listing; otherwise null.</summary>
    private (int TargetLotId, decimal ListedPrice)? FindIdenticalEbayListing(int sourceLotId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var source = ctx.Lots.AsNoTracking().FirstOrDefault(l => l.Id == sourceLotId);
        // Every slab is its own item (its certificate), so it is never identical to another copy.
        if (source is null || source.IsSlab())
            return null;

        // A live eBay listing has a published item id and isn't ended/sold. It may carry Status=Error
        // if a prior operation on it failed (e.g. a transient quantity update) even though the listing
        // is still live, so match on the item id + not-ended/sold rather than strictly Active — else a
        // retry would try to create a duplicate and hit eBay's "identical item" error (25002).
        var match =
            (from e in ctx.EbayListings.AsNoTracking()
             where e.EbayItemId != "" && e.Status != EbayListingStatus.Ended && e.Status != EbayListingStatus.Sold
             join l in ctx.Lots.AsNoTracking() on e.LotId equals l.Id
             where l.Id != sourceLotId && l.ProductId == source.ProductId && l.Condition == source.Condition && l.GradingCompany == null
             select new { l.Id, e.ListedPrice }).FirstOrDefault();

        return match is null ? null : (match.Id, match.ListedPrice);
    }

    /// <summary>Adds the new copies to an existing identical eBay listing as a multi-quantity listing.
    /// The copies stay in their own lot (so each card keeps its binder slot — we do NOT merge lots): they
    /// are listed locally on the eBay channel, and the eBay listing's quantity is bumped to the total of
    /// all identical copies now listed. Only the <paramref name="backingLotId"/> lot owns the eBay
    /// inventory item (its SKU); the other copies are covered by that one listing.</summary>
    private async Task<ActionResult<EbayListingResultDto>> MergeIntoEbayListingAsync(
        CreateEbayListingRequest req, int backingLotId, decimal existingPrice)
    {
        int productId, sourceQty;
        string? condition;
        bool alreadyListed;
        using (var ctx = dbFactory.CreateDbContext())
        {
            var src = ctx.Lots.AsNoTracking().FirstOrDefault(l => l.Id == req.LotId);
            if (src is null)
                return NotFound(new { error = "Card lot not found." });
            productId = src.ProductId; condition = src.Condition; sourceQty = src.Quantity;
            alreadyListed = ctx.Listings.AsNoTracking().Any(l => l.LotId == req.LotId
                && l.Channel == SalesChannel.Ebay
                && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked));
        }
        if (req.Quantity < 1 || req.Quantity > sourceQty)
            return BadRequest(new { error = "Quantity must be between 1 and the lot's quantity." });

        // List the copies locally (a whole-card list keeps the card in its binder slot; a partial list
        // splits a sibling as usual). Skip if a prior attempt already listed them (idempotent retry).
        if (!alreadyListed)
        {
            try
            {
                listings.ListForSaleSplitting(req.LotId, SalesChannel.Ebay, existingPrice, req.Quantity, req.Note);
            }
            catch (ArgumentOutOfRangeException ex) { return BadRequest(new { error = ex.Message }); }
            catch (InvalidOperationException ex) { return Conflict(new { error = ex.Message }); }
        }

        var backing = LoadSingleCard(backingLotId);
        if (backing is null)
            return NotFound(new { error = "Existing listed lot not found." });

        // eBay quantity = every identical copy now listed on the Ebay channel.
        var newQuantity = SumActiveEbayQuantity(productId, condition);
        var options = new EbayListingOptions
        {
            Price = existingPrice,   // keep the live listing's price; adding a copy shouldn't reprice it
            Quantity = newQuantity,
            Condition = backing.Condition,
            Title = BuildEbayTitle(backing),
            Description = BuildEbayDescription(backing),
            EbayCategoryId = EbayListingService.SinglesCategoryId,
        };

        // Quantity-only change on an already-published listing: update the inventory item's quantity,
        // not the whole offer (re-publishing here fails with errorId 25604 "Availability not found").
        var ok = await ebayListings.UpdateQuantityAsync(backing, options);

        using var read = dbFactory.CreateDbContext();
        var ebay = read.EbayListings.AsNoTracking().FirstOrDefault(l => l.LotId == backingLotId);
        return new EbayListingResultDto(
            backingLotId, ok, ebay?.EbayItemId,
            ok ? null : ebay?.ErrorMessage ?? "eBay quantity update failed. Check the server logs for details.");
    }

    /// <summary>Total quantity of every lot of the same printing + condition currently listed on the
    /// eBay channel (optionally excluding one lot) — i.e. the quantity the eBay multi-quantity listing
    /// should show.</summary>
    private int SumActiveEbayQuantity(int productId, string? condition, int? excludeLotId = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        return (from listing in ctx.Listings.AsNoTracking()
                where listing.Channel == SalesChannel.Ebay
                    && (listing.Status == ListingStatus.Listed || listing.Status == ListingStatus.Picked)
                join lot in ctx.Lots.AsNoTracking() on listing.LotId equals lot.Id
                where lot.ProductId == productId && lot.Condition == condition && lot.GradingCompany == null
                    && (excludeLotId == null || lot.Id != excludeLotId)
                select (int?)listing.Quantity).Sum() ?? 0;
    }

    /// <summary>The lot whose SKU backs the live eBay listing for a printing + condition (the one that
    /// owns the eBay inventory item), plus its listed price; null if none.</summary>
    private (int BackingLotId, decimal Price)? FindBackingEbayListing(int productId, string? condition)
    {
        using var ctx = dbFactory.CreateDbContext();
        var match =
            (from e in ctx.EbayListings.AsNoTracking()
             where e.EbayItemId != "" && e.Status != EbayListingStatus.Ended && e.Status != EbayListingStatus.Sold
             join l in ctx.Lots.AsNoTracking() on e.LotId equals l.Id
             where l.ProductId == productId && l.Condition == condition && l.GradingCompany == null
             select new { l.Id, e.ListedPrice }).FirstOrDefault();
        return match is null ? null : (match.Id, match.ListedPrice);
    }

    /// <summary>Update (revise) an already-published eBay listing: re-pushes the offer with the edited
    /// price/title/description/condition/category (creating-or-updating the existing offer and
    /// republishing) and keeps the local listing's price in sync. Requires the lot to already have an
    /// active eBay listing.</summary>
    [HttpPost("ebay/revise")]
    [RequirePermission(Permissions.SalesListingsEdit)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotId")]
    public async Task<ActionResult<EbayListingResultDto>> ReviseEbay([FromBody] ReviseEbayListingRequest req)
    {
        if (req.Price < 0)
            return BadRequest(new { error = "Price must be non-negative." });
        if (!ebayAuth.IsConnected)
            return BadRequest(new { error = "Connect to eBay first (Settings ▸ eBay)." });

        // Require an existing active eBay listing for this lot — revise is not a first-time list.
        Listing? listing;
        using (var ctx = dbFactory.CreateDbContext())
        {
            var hasActiveEbay = ctx.EbayListings.AsNoTracking()
                .Any(l => l.LotId == req.LotId && l.Status == EbayListingStatus.Active);
            if (!hasActiveEbay)
                return NotFound(new { error = "No active eBay listing found for this lot." });
            listing = ctx.Listings.AsNoTracking().FirstOrDefault(l => l.Id == req.ListingId);
        }

        var card = LoadSingleCard(req.LotId);
        if (card is null)
            return NotFound(new { error = "Card lot not found." });

        var options = new EbayListingOptions
        {
            Price = req.Price,
            Quantity = Math.Max(1, listing?.Quantity ?? 1), // preserve a multi-quantity listing's count
            Condition = string.IsNullOrWhiteSpace(req.Condition) ? card.Condition : req.Condition,
            Title = string.IsNullOrWhiteSpace(req.Title) ? BuildEbayTitle(card) : req.Title.Trim(),
            Description = req.Description?.Trim() ?? "",
            ListingType = string.Equals(req.ListingType, "Auction", StringComparison.OrdinalIgnoreCase)
                ? EbayListingType.Auction
                : EbayListingType.FixedPrice,
            AuctionDuration = req.AuctionDuration,
            EbayCategoryId = string.IsNullOrWhiteSpace(req.CategoryId) ? null : req.CategoryId,
        };

        // CreateListingAsync updates the existing offer (price/policies/category) and republishes — a
        // full revise of the live listing. It also idempotently re-lists locally (a no-op here).
        var ok = await ebayListings.CreateListingAsync(card, options);

        // Keep the local listing's price aligned with the eBay revision (preserve its qty/note).
        if (ok && listing is not null)
            listings.UpdateListing(listing.Id, req.Price, SalesChannel.Ebay, listing.Quantity, listing.Note);

        using var read = dbFactory.CreateDbContext();
        var ebay = read.EbayListings.AsNoTracking().FirstOrDefault(l => l.LotId == req.LotId);
        return new EbayListingResultDto(
            req.LotId,
            ok,
            ebay?.EbayItemId,
            ok ? null : ebay?.ErrorMessage ?? "eBay update failed. Check the server logs for details.");
    }

    // eBay listing titles are capped at 80 characters.
    private static string BuildEbayTitle(CollectionCard card)
    {
        var parts = new List<string> { card.Name };
        // The grade goes first: a long set name must not push it past the title limit.
        if (card.GradingCompany is { } company) parts.Insert(0, $"{GradingCompanies.Label(company)} {card.Grade}".Trim());
        if (!string.IsNullOrWhiteSpace(card.SetName)) parts.Add(card.SetName);
        if (!string.IsNullOrWhiteSpace(card.Number)) parts.Add($"#{card.Number}");
        if (card.IsFoil) parts.Add("Foil");
        // Buyers filter on language — call out a non-English copy in the title as well as the aspect.
        if (!CardLanguages.IsEnglish(card.Language)) parts.Add(EbayListingService.EbayLanguageAspect(card.Language));
        if (!card.IsSlab() && !string.IsNullOrWhiteSpace(card.Condition)) parts.Add(card.Condition);
        var title = string.Join(" ", parts);
        return title.Length <= 80 ? title : title[..80];
    }

    private static string BuildEbayDescription(CollectionCard card)
    {
        var foil = card.IsFoil
            ? (string.IsNullOrWhiteSpace(card.FoilType) ? "Foil" : card.FoilType)
            : "Non-foil";
        var set = string.IsNullOrWhiteSpace(card.SetName) ? "" : $" — {card.SetName}";
        var num = string.IsNullOrWhiteSpace(card.Number) ? "" : $" (#{card.Number})";
        var rarity = string.IsNullOrWhiteSpace(card.Rarity) ? "" : $" {card.Rarity}.";
        var state = card.GradingCompany is { } company
            ? $"graded {GradingCompanies.Label(company)} {card.GradeDescription ?? card.Grade}{(card.CertNumber is null ? "" : $", certification number {card.CertNumber}")}"
            : $"condition {card.Condition}";
        return $"{card.Name}{set}{num}. {foil}, {state}.{rarity}".Trim();
    }

    /// <summary>List several whole lots for sale at once, each at its own price.</summary>
    [HttpPost("bulk")]
    [RequirePermission(Permissions.SalesListingsCreate)]
    public IActionResult CreateBulk([FromBody] BulkListingRequest req)
    {
        if (!Enum.TryParse<SalesChannel>(req.Channel, ignoreCase: true, out var channel) || !SalesChannels.IsListingChannel(channel))
            return BadRequest(new { error = $"Invalid channel '{req.Channel}'" });

        var ids = req.Items.Select(i => i.LotId).Distinct().ToList();
        if (!siteAccess.Current.IsUnrestricted
            && RequireSiteAccessAttribute.Check(siteAccess.Current, siteAccess.SitesOfLots(ids), SiteAccessLevel.Write) is { } denied)
            return denied;
        using var ctx = dbFactory.CreateDbContext();
        var quantities = ctx.Lots.Where(l => ids.Contains(l.Id)).ToDictionary(l => l.Id, l => l.Quantity);

        var listed = 0;
        foreach (var item in req.Items)
        {
            if (item.Price < 0 || !quantities.TryGetValue(item.LotId, out var qty)) continue;
            // Whole-lot listings never split; ListForSale already skips lots that are already listed.
            listed += listings.ListForSale([item.LotId], channel, item.Price, qty, req.Note) > 0 ? 1 : 0;
        }
        return Ok(new { listed });
    }

    /// <summary>Mark the given lots' active listings as picked — moves each lot to the configured
    /// for-sale location (a 400 is returned if no such location is configured).</summary>
    [HttpPost("pick")]
    [RequirePermission(Permissions.SalesListingsPick)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "LotIds")]
    public IActionResult Pick([FromBody] LotIdsRequest req)
    {
        try
        {
            var picked = listings.MarkPicked(req.LotIds);
            return Ok(new { picked });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Cancel the active listing on a lot (returns it to not-listed). When the lot is part of an
    /// eBay listing, the eBay side is reconciled first: if other identical copies are still listed the
    /// multi-quantity listing is reduced; if this was the last copy the whole eBay listing is ended. The
    /// local unlist proceeds regardless of the eBay outcome.</summary>
    [HttpDelete("lot/{lotId:int}")]
    [RequirePermission(Permissions.SalesListingsDelete)]
    [RequireSiteAccess(SiteAccessLevel.Write, Lots = "lotId")]
    public async Task<IActionResult> Unlist(int lotId)
    {
        int? productId = null;
        string? condition = null;
        bool onEbay = false, slab = false;
        using (var ctx = dbFactory.CreateDbContext())
        {
            var lot = ctx.Lots.AsNoTracking().FirstOrDefault(l => l.Id == lotId);
            if (lot is not null) { productId = lot.ProductId; condition = lot.Condition; slab = lot.IsSlab(); }
            onEbay = ctx.Listings.AsNoTracking().Any(l => l.LotId == lotId
                && l.Channel == SalesChannel.Ebay
                && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked));
        }

        if (onEbay && productId is int pid)
        {
            // A slab has an eBay listing of its own; raw copies of one card share theirs.
            var backing = slab ? (BackingLotId: lotId, Price: 0m) : FindBackingEbayListing(pid, condition);
            if (backing is not null)
            {
                var remaining = slab ? 0 : SumActiveEbayQuantity(pid, condition, excludeLotId: lotId);
                if (remaining > 0)
                {
                    // Other identical copies remain — reduce the multi-quantity listing, don't end it.
                    var card = LoadSingleCard(backing.Value.BackingLotId);
                    if (card is not null)
                        await ebayListings.UpdateQuantityAsync(card, new EbayListingOptions
                        {
                            Price = backing.Value.Price,
                            Quantity = remaining,
                            Condition = card.Condition,
                            Title = BuildEbayTitle(card),
                            Description = BuildEbayDescription(card),
                            EbayCategoryId = EbayListingService.SinglesCategoryId,
                        });
                }
                else
                {
                    // Last copy — end the eBay listing (removes the item from the marketplace).
                    using var ctx = dbFactory.CreateDbContext();
                    var ebay = ctx.EbayListings.AsNoTracking().FirstOrDefault(l => l.LotId == backing.Value.BackingLotId);
                    if (ebay is not null)
                        await ebayListings.EndListingAsync(ebay);
                }
            }
        }

        listings.Unlist([lotId]);
        return NoContent();
    }

    /// <summary>Printable pick list (cards to pull for active listings), optionally game-filtered, of the
    /// readable sites (or just <paramref name="siteId"/>).</summary>
    [HttpGet("picklist.pdf")]
    [RequirePermission(Permissions.SalesListingsView)]
    public IActionResult PickListPdf([FromQuery] string? game, [FromQuery] int? siteId = null)
    {
        var entries = listings.GetPickList(LocationsController.ParseGame(game), siteAccess.Current.ScopeTo(siteId));
        var bytes = TempFile.Produce(".pdf", p => pickListPdf.Export(entries, p));
        return File(bytes, "application/pdf", "pick-list.pdf");
    }
}
