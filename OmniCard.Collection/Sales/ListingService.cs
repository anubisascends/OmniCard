using OmniCard.Data.Locations;
using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Inventory;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Games;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;

namespace OmniCard.Collection.Sales;

public class ListingService(
    IDbContextFactory<OmniCardDbContext> dbContextFactory,
    ISalesSettingsService salesSettings) : IListingService
{
    private static readonly ListingStatus[] ActiveStatuses = [ListingStatus.Listed, ListingStatus.Picked];

    public int ListForSale(IEnumerable<int> lotIds, SalesChannel channel, decimal price, int quantity, string? note = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var ids = lotIds.Distinct().ToList();

        var alreadyListed = ctx.Listings
            .Where(l => ids.Contains(l.LotId) && ActiveStatuses.Contains(l.Status))
            .Select(l => l.LotId)
            .ToHashSet();
        // A whole-lot listing would take copies held for a customer: those lots are skipped (release the hold first).
        alreadyListed.UnionWith(StockAvailability.CustomerHeldCopies(ctx, ids).Keys);

        var lotLocations = ctx.Lots
            .Where(l => ids.Contains(l.Id))
            .ToDictionary(l => l.Id, l => l.LocationId);

        var created = 0;
        foreach (var lotId in ids)
        {
            if (alreadyListed.Contains(lotId) || !lotLocations.ContainsKey(lotId))
                continue;

            ctx.Listings.Add(new Listing
            {
                LotId = lotId,
                Channel = channel,
                Status = ListingStatus.Listed,
                ListedPrice = price,
                Quantity = quantity,
                OriginalLocationId = lotLocations[lotId],
                ListedAt = DateTime.UtcNow,
                Note = note,
            });
            created++;
        }

        ctx.SaveChanges();
        return created;
    }

    public int ListForSaleSplitting(int lotId, SalesChannel channel, decimal price, int quantity, string? note = null)
    {
        int targetLotId;
        using (var ctx = dbContextFactory.CreateDbContext())
        {
            // Singles and sealed product alike (a sealed lot lists its units).
            var lot = ctx.Lots.FirstOrDefault(l => l.Id == lotId);
            if (lot is null) return 0;
            if (quantity < 1 || quantity > lot.Quantity)
                throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be between 1 and the lot's quantity.");
            // Copies already on an open order are promised: only the rest can be listed (a split must leave the
            // order's copies in the lot it points at).
            var onOrders = StockAvailability.CommittedCopies(ctx, [lotId]).GetValueOrDefault(lotId);
            var held = StockAvailability.CustomerHeldCopies(ctx, [lotId]).GetValueOrDefault(lotId);
            if (quantity > lot.Quantity - onOrders - held)
                throw new ArgumentOutOfRangeException(nameof(quantity), held > 0
                    ? $"Only {Math.Max(0, lot.Quantity - onOrders - held)} of these copies can be listed: {held} are held for a customer (release the hold first) and {onOrders} are on open orders."
                    : $"Only {Math.Max(0, lot.Quantity - onOrders)} of these copies can be listed: the rest are on open orders.");

            // Reject re-listing a lot that already has an active listing (Listed or Picked). Without this
            // the split path below would carve off a fresh sibling lot and create a *second* active listing
            // for cards that are already listed (and possibly already picked into the for-sale location).
            if (ctx.Listings.Any(l => l.LotId == lotId && ActiveStatuses.Contains(l.Status)))
                throw new InvalidOperationException("This card is already listed for sale.");

            if (quantity == lot.Quantity)
            {
                targetLotId = lot.Id;
            }
            else
            {
                // Split off the listed copies into a sibling lot in the same location (loose, no page/slot)
                // so marking it picked later moves only those copies to the for-sale location.
                lot.Quantity -= quantity;
                var split = new InventoryLot
                {
                    ProductId = lot.ProductId,
                    Quantity = quantity,
                    UnitCost = lot.UnitCost,
                    AcquisitionDate = lot.AcquisitionDate,
                    Source = lot.Source,
                    LocationId = lot.LocationId,
                    Condition = lot.Condition,
                    Language = lot.Language,
                    Section = lot.Section,
                };
                ctx.Lots.Add(split);
                ctx.SaveChanges();

                ctx.Movements.Add(new InventoryMovement
                {
                    ProductId = split.ProductId,
                    LotId = split.Id,
                    Type = MovementType.Move,
                    Quantity = quantity,
                    Note = "Split for listing",
                });
                ctx.SaveChanges();
                targetLotId = split.Id;
            }
        }

        ListForSale([targetLotId], channel, price, quantity, note);
        return targetLotId;
    }

    public void Unlist(IEnumerable<int> lotIds)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var ids = lotIds.Distinct().ToList();

        var listings = ctx.Listings
            .Where(l => ids.Contains(l.LotId) && ActiveStatuses.Contains(l.Status))
            .ToList();

        foreach (var listing in listings)
        {
            // If already picked, physically return it to its original location.
            if (listing.Status == ListingStatus.Picked && listing.OriginalLocationId is not null)
            {
                var lot = ctx.Lots.FirstOrDefault(l => l.Id == listing.LotId);
                if (lot is not null && lot.LocationId != listing.OriginalLocationId)
                {
                    // The original container may have been deleted since the listing was
                    // created (InventoryLot.LocationId has an enforced FK to
                    // StorageContainers.Id). Restore to unassigned rather than a dangling
                    // id, which would FK-violate on SaveChanges. The same when its type no longer takes the item.
                    var product = ctx.Products.AsNoTracking().First(p => p.Id == lot.ProductId);
                    var canGoBack = ctx.StorageContainers.Any(c => c.Id == listing.OriginalLocationId)
                        && LocationTypeRules.Load(ctx).Refused(ctx, listing.OriginalLocationId.Value, [LocationDepartments.Of(product)]) is null;
                    lot.LocationId = canGoBack ? listing.OriginalLocationId : null;
                    ctx.Movements.Add(new InventoryMovement
                    {
                        ProductId = lot.ProductId,
                        LotId = lot.Id,
                        Type = MovementType.Move,
                        Quantity = lot.Quantity,
                        Timestamp = DateTime.UtcNow,
                        Note = "Unlisted — returned to original location",
                    });
                }
            }
            listing.Status = ListingStatus.Cancelled;
        }

        ctx.SaveChanges();
    }

    public int MarkPicked(IEnumerable<int> lotIds)
    {
        // When the "move picked cards" setting is off, picking is purely a status change — the card
        // stays put — so we neither require nor validate a for-sale location.
        var move = salesSettings.MovePickedToForSaleLocation;

        using var ctx = dbContextFactory.CreateDbContext();

        var ids = lotIds.Distinct().ToList();

        var listings = ctx.Listings
            .Where(l => ids.Contains(l.LotId) && l.Status == ListingStatus.Listed)
            .ToList();

        // Each copy goes to the for-sale location of its own site — never to another building. Every site
        // involved must have one before anything moves.
        var forSaleBySite = new Dictionary<int, int>();
        if (move && listings.Count > 0)
        {
            var listedLotIds = listings.Select(l => l.LotId).ToList();
            var sites = (from l in ctx.Lots.AsNoTracking()
                         where listedLotIds.Contains(l.Id)
                         join c in ctx.StorageContainers.AsNoTracking() on l.LocationId equals c.Id into j
                         from c in j.DefaultIfEmpty()
                         select c == null ? Site.DefaultSiteId : c.SiteId).Distinct().ToList();
            foreach (var site in sites)
            {
                var target = ForSaleLocation(ctx, site);
                if (target is null)
                {
                    var siteName = ctx.Sites.AsNoTracking().Where(s => s.Id == site).Select(s => s.Name).FirstOrDefault();
                    var where = ctx.Sites.Count() > 1 && siteName is not null ? $" for {siteName}" : "";
                    throw new InvalidOperationException(
                        $"No 'For Sale' location is configured{where}. Set one in Sales settings before picking.");
                }
                forSaleBySite[site] = target.Value;
            }
        }

        var picked = 0;
        var lanes = new LanePlacer(ctx);
        foreach (var listing in listings)
        {
            var lot = ctx.Lots.Include(l => l.Product).FirstOrDefault(l => l.Id == listing.LotId);
            if (lot is null) continue;

            listing.Status = ListingStatus.Picked;
            listing.PickedAt = DateTime.UtcNow;

            int? forSaleLocationId = null;
            if (move)
            {
                var site = lot.LocationId is int from
                    ? ctx.StorageContainers.AsNoTracking().Where(c => c.Id == from).Select(c => (int?)c.SiteId).FirstOrDefault() ?? Site.DefaultSiteId
                    : Site.DefaultSiteId;
                forSaleLocationId = forSaleBySite.TryGetValue(site, out var target) ? target : null;
            }

            if (move && forSaleLocationId is not null && lot.LocationId != forSaleLocationId)
            {
                // A multi-lane for-sale location files the copy in a lane (its old one when the location has a
                // lane of that name); elsewhere the section is kept as before.
                if (lot.Product.Game is { } laneGame && lanes.Load(forSaleLocationId!.Value)?.HasLanes == true)
                    lot.Section = lanes.SectionFor(forSaleLocationId, laneGame, lot.Section, LaneChoice.Lenient);
                lot.LocationId = forSaleLocationId;
                ctx.Movements.Add(new InventoryMovement
                {
                    ProductId = lot.ProductId,
                    LotId = lot.Id,
                    Type = MovementType.Move,
                    Quantity = lot.Quantity,
                    Timestamp = DateTime.UtcNow,
                    Note = "Picked for sale",
                });
            }
            picked++;
        }

        ctx.SaveChanges();
        return picked;
    }

    public List<PickListEntry> GetPickList(CardGame? game = null, IReadOnlyCollection<int>? siteIds = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var siteNames = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var query =
            from listing in ctx.Listings.AsNoTracking()
            where listing.Status == ListingStatus.Listed
            join lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds) on listing.LotId equals lot.Id
            join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
            join sc in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals sc.Id into scj
            from sc in scj.DefaultIfEmpty()
            where game == null || p.Game == game
            orderby sc != null ? sc.Name : "(unassigned)", lot.Section, lot.Page, lot.Slot
            select new
            {
                SiteId = sc != null ? sc.SiteId : Site.DefaultSiteId,
                Entry = new PickListEntry(
                lot.Id,
                p.Name,
                p.SetName ?? "",
                p.SetCode ?? "",
                lot.Condition,
                p.Foil,
                sc != null ? sc.Name : "(unassigned)",
                lot.Section,
                lot.Page,
                lot.Slot,
                listing.ListedPrice,
                listing.Quantity),
            };

        var rows = query.ToList();
        // Several sites on one list: group by site and say which site each location is in.
        if (rows.Select(r => r.SiteId).Distinct().Count() < 2)
            return rows.Select(r => r.Entry with { SiteName = siteNames.GetValueOrDefault(r.SiteId) }).ToList();
        return rows
            .Select(r => (Site: siteNames.GetValueOrDefault(r.SiteId) ?? "", r.Entry))
            .OrderBy(r => r.Site, StringComparer.OrdinalIgnoreCase)
            .Select(r => r.Entry with { SiteName = r.Site, LocationName = $"{r.Site} ▸ {r.Entry.LocationName}" })
            .ToList();
    }

    /// <summary>The for-sale location of a site: its own setting, else the one from before sites when that
    /// location is in this site. Null when the site has none (or it was deleted).</summary>
    private int? ForSaleLocation(OmniCardDbContext ctx, int siteId)
    {
        if ((salesSettings.SiteForSaleLocationIds ?? new Dictionary<int, int>()).TryGetValue(siteId, out var own)
            && ctx.StorageContainers.Any(c => c.Id == own && c.SiteId == siteId))
            return own;
        return salesSettings.ForSaleLocationId is int legacy && ctx.StorageContainers.Any(c => c.Id == legacy && c.SiteId == siteId)
            ? legacy
            : null;
    }

    public Dictionary<int, ListingStatus> GetActiveListingStatusByLot(IEnumerable<int> lotIds)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var ids = lotIds.Distinct().ToHashSet();

        // Filter by lot id in memory rather than a SQL "IN" clause: callers can pass the whole
        // collection's lot ids (e.g. a cross-game top-value scan), which would otherwise blow
        // SQLite's per-statement bound-parameter cap. Active listings are normally a small
        // fraction of all lots, so loading them unfiltered is cheap.
        return ctx.Listings.AsNoTracking()
            .Where(l => ActiveStatuses.Contains(l.Status))
            .ToList()
            .Where(l => ids.Contains(l.LotId))
            .GroupBy(l => l.LotId)
            .ToDictionary(g => g.Key, g => g.Max(l => l.Status));
    }

    public List<ActiveListing> GetActiveListings(CardGame? game = null, IReadOnlyCollection<int>? siteIds = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();

        // A lot already sitting on an active (Created/Packed) order's line is "committed" and
        // must not be offered again in the picker — otherwise it could be added to a second
        // order, and the second ship would silently drop it. Cancelled orders free the lot;
        // Shipped/Completed orders already flip the listing to Sold (excluded by
        // ActiveStatuses below), so only Created/Packed need to be excluded here.
        var committedLotIds = StockAvailability.OpenLines(ctx).Select(l => l.LotId!.Value).ToHashSet();

        var query =
            from listing in ctx.Listings.AsNoTracking()
            where ActiveStatuses.Contains(listing.Status)
            join lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds) on listing.LotId equals lot.Id
            join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
            where game == null || p.Game == game
            orderby p.Name
            select new ActiveListing(
                lot.Id,
                p.Name,
                p.SetName ?? "",
                p.SetCode ?? "",
                lot.Condition,
                p.Foil,
                listing.ListedPrice,
                listing.Status);
        return query.ToList().Where(a => !committedLotIds.Contains(a.LotId)).ToList();
    }

    public List<ListingDetail> GetListingDetails(CardGame? game = null, IReadOnlyCollection<int>? siteIds = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();

        var query =
            from listing in ctx.Listings.AsNoTracking()
            where ActiveStatuses.Contains(listing.Status)
            join lot in LotSiteScope.Apply(ctx.Lots.AsNoTracking(), ctx, siteIds) on listing.LotId equals lot.Id
            join p in ctx.Products.AsNoTracking() on lot.ProductId equals p.Id
            // Left-join the eBay listing (if any) so the row can offer "View on eBay" / "Update on eBay".
            join e in ctx.EbayListings.AsNoTracking() on lot.Id equals e.LotId into ebayGroup
            from ebay in ebayGroup.DefaultIfEmpty()
            where game == null || p.Game == game
            orderby p.Name
            select new ListingDetail(
                listing.Id,
                lot.Id,
                p.Name,
                p.SetName ?? "",
                p.SetCode ?? "",
                lot.Condition,
                p.Foil,
                listing.Channel,
                listing.Status,
                listing.ListedPrice,
                listing.Quantity,
                listing.Note,
                listing.ListedAt,
                listing.PickedAt,
                ebay != null && ebay.EbayItemId != "" ? ebay.EbayItemId : null,
                ebay != null ? ebay.Status.ToString() : null);

        return query.ToList();
    }

    public void UpdateListing(int listingId, decimal price, SalesChannel channel, int quantity, string? note,
        bool? priceLocked = null)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var listing = ctx.Listings.FirstOrDefault(l => l.Id == listingId && ActiveStatuses.Contains(l.Status))
            ?? throw new InvalidOperationException("Listing not found or is no longer active.");

        // A price someone types in is kept by reprices (Listing.PriceLocked) unless they say otherwise.
        if (priceLocked is bool locked) listing.PriceLocked = locked;
        else if (price != listing.ListedPrice) listing.PriceLocked = true;
        listing.ListedPrice = price;
        listing.Channel = channel;
        listing.Quantity = quantity;
        listing.Note = note;
        ctx.SaveChanges();
    }

    public void MarkSold(int lotId, int orderLineId, int fromListing)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var listing = ctx.Listings
            .Where(l => l.LotId == lotId && ActiveStatuses.Contains(l.Status))
            .OrderByDescending(l => l.Status)
            .FirstOrDefault();
        if (listing is null) return;

        var left = ctx.Lots.Where(l => l.Id == lotId).Select(l => (int?)l.Quantity).FirstOrDefault() ?? 0;
        var stays = Math.Min(left, listing.Quantity - Math.Max(0, fromListing));
        if (stays > 0)
        {
            if (listing.Quantity != stays)
            {
                listing.Quantity = stays;
                ctx.SaveChanges();
            }
            return;
        }
        listing.Status = ListingStatus.Sold;
        listing.OrderLineId = orderLineId;
        ctx.SaveChanges();
    }

    public void MarkSold(int lotId, int orderLineId)
    {
        using var ctx = dbContextFactory.CreateDbContext();
        var listing = ctx.Listings
            .Where(l => l.LotId == lotId && ActiveStatuses.Contains(l.Status))
            .OrderByDescending(l => l.Status)
            .FirstOrDefault();
        if (listing is null) return;

        // Copies left in the lot after the sale: a listing never covers more than that. The unlisted copies
        // of a lot go first, so a listing only shrinks once the sale reaches into it; it is Sold when the lot
        // has none left.
        var left = ctx.Lots.Where(l => l.Id == lotId).Select(l => (int?)l.Quantity).FirstOrDefault() ?? 0;
        if (left > 0)
        {
            if (listing.Quantity > left)
            {
                listing.Quantity = left;
                ctx.SaveChanges();
            }
            return;
        }
        listing.Status = ListingStatus.Sold;
        listing.OrderLineId = orderLineId;
        ctx.SaveChanges();
    }
}
