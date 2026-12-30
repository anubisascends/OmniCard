using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Data.Locations;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Security;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.CustomerHolds;
using OmniCard.Web.Services.Ebay;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Services.Inventory;

/// <summary>Some of the copies a dispatch needs are listed for sale: <c>EndListings</c> says to end those listings.</summary>
public sealed class TransferListedException(string message) : Exception(message);

/// <summary>
/// Stock transfers between two sites (Inventory ▸ Transfers), OmniCard Server only: a sending site puts one together
/// and dispatches it, or a receiving site requests one that the sending site dispatches; the receiving site counts it
/// in. Dispatch takes the copies out of their lots onto the transfer's items (<see cref="StockTransfer"/>), so neither
/// site can sell them, and records what they were. Receiving makes their lots at the receiving site with the same cost
/// and acquired date: a move, never a purchase or a sale. Copies that didn't arrive are written off as shrinkage at
/// their cost; copies too many come out of the sending lot where it still has them. Calling a transfer back puts the
/// copies where they were. Every step is all-or-nothing under one lock, and drafts and requests reserve nothing: free
/// copies are checked when they leave.
/// </summary>
public sealed class StockTransferService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SellableStockService stock,
    ListingEnder? listingEnder = null,
    TagRuleService? tagRules = null,
    CustomerHoldService? customerHolds = null,
    PreOrderService? preOrders = null,
    TimeProvider? clock = null)
{
    public const int MaxItems = 500;
    private const string Gone = "Transfer not found.";

    private readonly object _lock = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    private static readonly StockTransferStatus[] Open =
        [StockTransferStatus.Draft, StockTransferStatus.Requested, StockTransferStatus.InTransit];

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Every site, for picking the other end of a transfer: stock can go to a site the caller can't look into.</summary>
    public IReadOnlyList<TransferSiteDto> Sites(SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.Sites.AsNoTracking().OrderBy(s => s.Name).Select(s => new { s.Id, s.Name }).ToList()
            .Select(s => new TransferSiteDto(s.Id, s.Name, access.CanRead(s.Id), access.CanWrite(s.Id))).ToList();
    }

    /// <summary>Transfers touching <paramref name="siteIds"/> (null = every site), newest first. <paramref name="view"/>:
    /// <c>incoming</c> (open, to one of them), <c>outgoing</c> (open, from one), <c>transit</c> or <c>history</c>.</summary>
    public IReadOnlyList<StockTransferSummaryDto> List(string? view, IReadOnlyCollection<int>? siteIds, string? search = null, int take = 200)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.StockTransfers.AsNoTracking();
        bool from = true, to = true;
        switch ((view ?? "").Trim().ToLowerInvariant())
        {
            case "incoming": query = query.Where(t => Open.Contains(t.Status)); from = false; break;
            case "outgoing": query = query.Where(t => Open.Contains(t.Status)); to = false; break;
            case "transit": query = query.Where(t => t.Status == StockTransferStatus.InTransit); break;
            case "history": query = query.Where(t => !Open.Contains(t.Status)); break;
            case "": break;
            default: throw new InventoryActionException(400, $"Unknown view '{view}'.");
        }
        if (siteIds is not null)
        {
            var ids = siteIds.ToList();
            query = query.Where(t => (from && ids.Contains(t.FromSiteId)) || (to && ids.Contains(t.ToSiteId)));
        }
        if (InventoryActions.Text(search, 200) is { } text)
            query = query.Where(t => t.TransferNumber.Contains(text) || (t.TrackingNumber != null && t.TrackingNumber.Contains(text))
                || t.Items.Any(i => i.ProductName.Contains(text)));
        var rows = query.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).Take(Math.Clamp(take, 1, 500))
            .Select(t => new
            {
                Transfer = t, Lines = t.Items.Count,
                Asked = t.Items.Sum(i => (int?)i.QuantityRequested) ?? 0, Sent = t.Items.Sum(i => (int?)i.QuantityDispatched) ?? 0,
            }).ToList();
        var names = InventoryActions.SiteNames(ctx);
        return rows.Select(r => Fill(new StockTransferSummaryDto(), r.Transfer, names, r.Lines, r.Transfer.DispatchedAt is null ? r.Asked : r.Sent)).ToList();
    }

    /// <summary>Transfers on their way to a site in <paramref name="siteIds"/> (null = every site): the badge.</summary>
    public int IncomingCount(IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.StockTransfers.AsNoTracking().Where(t => t.Status == StockTransferStatus.InTransit);
        if (siteIds is not null) query = query.Where(t => siteIds.Contains(t.ToSiteId));
        return query.Count();
    }

    /// <summary>Copies in transit from or to a site in <paramref name="siteIds"/> (null = every site).</summary>
    public IReadOnlyList<InTransitItemDto> InTransit(IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var transfers = ctx.StockTransfers.AsNoTracking().Where(t => t.Status == StockTransferStatus.InTransit);
        if (siteIds is not null) transfers = transfers.Where(t => siteIds.Contains(t.FromSiteId) || siteIds.Contains(t.ToSiteId));
        var rows = (from t in transfers
                    join i in ctx.StockTransferItems.AsNoTracking() on t.Id equals i.StockTransferId
                    where i.QuantityDispatched > 0
                    orderby t.Id, i.Position
                    select new { t.Id, t.TransferNumber, t.FromSiteId, t.ToSiteId, i.ProductId, i.ProductName, i.ItemType, i.Game, i.QuantityDispatched })
            .ToList();
        var names = InventoryActions.SiteNames(ctx);
        return rows.Select(r => new InTransitItemDto(r.Id, r.TransferNumber, r.ProductId, r.ProductName, r.ItemType == StockTransferItemType.Card,
            DtoMapping.GameId(r.Game), r.QuantityDispatched, NameOf(names, r.FromSiteId), NameOf(names, r.ToSiteId))).ToList();
    }

    public StockTransferDto Get(int id, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ToDto(ctx, Load(ctx, id, access, tracked: false), access);
    }

    /// <summary>The transfer with its items and its two sites' names, for the PDFs.</summary>
    public (StockTransfer Transfer, string FromSite, string ToSite) ForPdf(int id, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        var transfer = Load(ctx, id, access, tracked: false);
        var names = InventoryActions.SiteNames(ctx);
        return (transfer, NameOf(names, transfer.FromSiteId), NameOf(names, transfer.ToSiteId));
    }

    /// <summary>
    /// The items of a transfer that a scan names: a card label's link (the lot the copy came out of), a slab's
    /// certificate number, or a store product's barcode or SKU. Empty when it isn't on the transfer.
    /// </summary>
    public IReadOnlyList<int> FindItems(int id, string? code, SiteAccess access)
    {
        var text = (code ?? "").Trim();
        if (text.Length == 0) return [];
        using var ctx = dbFactory.CreateDbContext();
        var transfer = Load(ctx, id, access, tracked: false);
        if (SellableStockService.LabelLotId(text) is int lotId)
            return transfer.Items.Where(i => i.SourceLotId == lotId).Select(i => i.Id).ToList();
        var slabs = transfer.Items.Where(i => i.SlabLabel is not null && InTransitStock.Snapshot(i.LotSnapshot)?.Slab?.CertNumber == text)
            .Select(i => i.Id).ToList();
        if (slabs.Count > 0) return slabs;
        var products = ProductCodes.FindIds(ctx, text);
        return transfer.Items.Where(i => products.Contains(i.ProductId)).OrderBy(i => i.Position).Select(i => i.Id).ToList();
    }

    // ── Stock to send ────────────────────────────────────────────────────────────────────────────────

    /// <summary>Stock at <paramref name="siteId"/> matching a search or a scanned code (barcode, SKU, card label).</summary>
    public IReadOnlyList<TransferStockDto> FindStock(int siteId, string? query, string? code, SiteAccess access)
    {
        if (!access.CanRead(siteId)) throw new InventoryActionException(404, "Site not found.");
        var ids = !string.IsNullOrWhiteSpace(code)
            ? stock.ByCode(code, siteId).Select(s => s.LotId).ToList()
            : string.IsNullOrWhiteSpace(query) ? []
            : stock.Search(new SellableStockQuery(query, null, [siteId], ListedOnly: false, Take: 40)).Select(s => s.LotId).ToList();
        return Stock(ids, access);
    }

    /// <summary>Lots as stock to send, in the order asked; ones gone, missing, traded or unreadable are left out.</summary>
    public IReadOnlyList<TransferStockDto> Stock(IReadOnlyCollection<int> lotIds, SiteAccess access)
    {
        var ids = lotIds.Distinct().Take(MaxItems).ToList();
        if (ids.Count == 0) return [];
        using var ctx = dbFactory.CreateDbContext();
        var lots = ctx.Lots.AsNoTracking().Include(l => l.Product)
            .Where(l => ids.Contains(l.Id) && l.Quantity > 0 && !l.IsMissing && !l.IsTraded).ToDictionary(l => l.Id);
        var locations = InventoryActions.Locations(ctx, lots.Values.Select(l => l.LocationId));
        var reserved = stock.ReservedCopies(ctx);
        var listed = InventoryActions.ListedCopies(ctx, ids);
        var result = new List<TransferStockDto>();
        foreach (var id in ids)
        {
            if (!lots.TryGetValue(id, out var lot)) continue;
            var place = lot.LocationId is int loc && locations.TryGetValue(loc, out var found) ? found : (OmniCard.Shared.Sites.Site.DefaultSiteId, null!);
            if (!access.CanRead(place.Item1)) continue;
            var p = lot.Product;
            result.Add(new TransferStockDto(lot.Id, p.Id, p.Name, p.SetCode, p.CollectorNumber, p.Foil, lot.Condition, lot.Language,
                lot.SlabLabel(), p.Category.ToString(), DtoMapping.GameId(p.Game), place.Item1, Place(place.Item2, lot.Section), lot.Quantity,
                Math.Max(0, lot.Quantity - reserved.GetValueOrDefault(id)), Math.Min(lot.Quantity, listed.GetValueOrDefault(id)), lot.UnitCost));
        }
        return result;
    }

    // ── Drafts and requests ──────────────────────────────────────────────────────────────────────────

    /// <summary>A new draft: made by the sending site, or a request by the receiving one.</summary>
    public StockTransferDto Create(StockTransferCreateRequest request, SiteAccess access, InventoryActor who)
    {
        if (request.FromSiteId == request.ToSiteId)
            throw new InventoryActionException(400, "Both ends are the same site. Move stock within a site on Locations, Collection or Inventory instead.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var sites = InventoryActions.SiteNames(ctx);
            if (sites.Count < 2)
                throw new InventoryActionException(409, "Configure at least two Sites in Settings to create Inter-Site Stock Transfers.");
            if (!sites.ContainsKey(request.FromSiteId) || !sites.ContainsKey(request.ToSiteId))
                throw new InventoryActionException(404, "Site not found.");
            if (!access.CanRead(request.FromSiteId)) throw new InventoryActionException(404, "Site not found.");
            if (!access.CanWrite(request.IsRequest ? request.ToSiteId : request.FromSiteId))
                throw new InventoryActionException(403, request.IsRequest
                    ? "You can't ask for stock for that site." : "You can't send stock from that site.");

            var now = Now;
            var transfer = new StockTransfer
            {
                TransferNumber = NextNumber(ctx, now.Year), FromSiteId = request.FromSiteId, ToSiteId = request.ToSiteId,
                Status = StockTransferStatus.Draft, IsRequest = request.IsRequest, CreatedAt = now, CreatedByUserId = who.UserId,
                CreatedByName = who.Name, Notes = InventoryActions.Text(request.Notes, StockTransfer.MaxNotesLength),
            };
            SetCarrier(transfer, request.CarrierOrCourier, request.TrackingNumber);
            SetItems(ctx, transfer, request.Items ?? []);
            ctx.StockTransfers.Add(transfer);
            ctx.SaveChanges();
            tx.Commit();
            return ToDto(ctx, transfer, access);
        }
    }

    public StockTransferDto Update(int id, StockTransferUpdateRequest request, SiteAccess access) =>
        Change(id, request.Revision, access, (ctx, transfer) =>
        {
            CheckEditable(transfer, access);
            SetCarrier(transfer, request.CarrierOrCourier, request.TrackingNumber);
            transfer.Notes = InventoryActions.Text(request.Notes, StockTransfer.MaxNotesLength);
            SetItems(ctx, transfer, request.Items ?? []);
        });

    /// <summary>Sends a request to the sending site, whose staff are told.</summary>
    public StockTransferDto Submit(int id, int revision, SiteAccess access) =>
        Change(id, revision, access, (ctx, transfer) =>
        {
            CheckEditable(transfer, access);
            if (!transfer.IsRequest) throw new InventoryActionException(409, "The sending site made this transfer: dispatch it instead.");
            if (transfer.Status != StockTransferStatus.Draft) throw new InventoryActionException(409, "This request has already been sent.");
            if (transfer.Items.Count == 0) throw new InventoryActionException(400, "Add at least one item first.");
            transfer.Status = StockTransferStatus.Requested;
            var names = InventoryActions.SiteNames(ctx);
            Notifier.Add(ctx, NotificationKinds.TransferRequested,
                new { number = transfer.TransferNumber, site = NameOf(names, transfer.ToSiteId), count = transfer.Items.Sum(i => i.QuantityRequested) },
                Link(transfer), Permissions.TransfersManage, transfer.FromSiteId, at: Now);
        });

    /// <summary>The next free number of the year: <c>TRF-2026-0042</c>.</summary>
    private static string NextNumber(OmniCardDbContext ctx, int year)
    {
        var prefix = $"{StockTransfer.NumberPrefix}{year}-";
        var last = ctx.StockTransfers.AsNoTracking().Where(t => t.TransferNumber.StartsWith(prefix)).Select(t => t.TransferNumber).ToList()
            .Select(n => int.TryParse(n[prefix.Length..], out var value) ? value : 0).DefaultIfEmpty().Max();
        return $"{prefix}{last + 1:0000}";
    }

    private static void SetCarrier(StockTransfer transfer, string? carrier, string? tracking)
    {
        transfer.CarrierOrCourier = InventoryActions.Text(carrier, StockTransfer.MaxCarrierLength);
        transfer.TrackingNumber = InventoryActions.Text(tracking, StockTransfer.MaxTrackingLength);
    }

    /// <summary>Makes the transfer's items exactly <paramref name="wanted"/>, each a lot at the sending site.</summary>
    private static void SetItems(OmniCardDbContext ctx, StockTransfer transfer, IReadOnlyList<StockTransferItemRequest> wanted)
    {
        if (wanted.Count > MaxItems) throw new InventoryActionException(400, $"A transfer holds at most {MaxItems} items.");
        if (wanted.Select(w => w.LotId).Distinct().Count() != wanted.Count) throw new InventoryActionException(400, "The same item is on the transfer twice.");
        if (wanted.Any(w => w.Quantity is < 1 or > InventoryActions.MaxQuantity)) throw new InventoryActionException(400, "Send at least one copy of each item.");

        transfer.Items.RemoveAll(i => wanted.All(w => w.LotId != i.SourceLotId));
        var ids = wanted.Select(w => w.LotId).ToList();
        var lots = ctx.Lots.AsNoTracking().Include(l => l.Product).Where(l => ids.Contains(l.Id)).ToDictionary(l => l.Id);
        var locations = InventoryActions.Locations(ctx, lots.Values.Select(l => l.LocationId));
        for (var n = 0; n < wanted.Count; n++)
        {
            var (lotId, quantity) = wanted[n];
            var item = transfer.Items.FirstOrDefault(i => i.SourceLotId == lotId);
            if (!lots.TryGetValue(lotId, out var lot) || lot.IsMissing || lot.IsTraded)
                throw new InventoryActionException(409, $"{item?.ProductName ?? "An item"} is no longer in stock: take it off the transfer.");
            CheckAt(ctx, lot, transfer.FromSiteId);
            if (quantity > lot.Quantity)
                throw new InventoryActionException(409, $"{lot.Product.Name}: there {(lot.Quantity == 1 ? "is 1 copy" : $"are {lot.Quantity} copies")}, not {quantity}.");
            if (item is null) transfer.Items.Add(item = new StockTransferItem { SourceLotId = lotId });
            item.Position = n;
            item.QuantityRequested = quantity;
            Describe(item, lot, lot.LocationId is int loc && locations.TryGetValue(loc, out var place) ? place.Name : null);
        }
    }

    /// <summary>What the item is and where it is, as read from its lot now.</summary>
    private static void Describe(StockTransferItem item, InventoryLot lot, string? locationName)
    {
        var p = lot.Product;
        item.ItemType = p.Category == ProductCategory.Single ? StockTransferItemType.Card : StockTransferItemType.InventoryProduct;
        item.ProductId = p.Id;
        item.ProductName = Clip(p.Name, 500)!;
        item.Category = p.Category;
        item.Game = p.Game;
        item.SetCode = Clip(p.SetCode, 64);
        item.CollectorNumber = Clip(p.CollectorNumber, 50);
        item.Foil = p.Foil;
        item.Condition = Clip(lot.Condition, 50);
        item.Language = Clip(lot.Language, 16);
        item.SlabLabel = Clip(lot.SlabLabel(), 100);
        item.Code = Clip(p.Upc ?? p.Sku, 64);
        item.FromLocationId = locationName is null ? null : lot.LocationId;
        item.FromLocationName = Clip(locationName, 256);
        item.FromSection = locationName is null ? null : Clip(lot.Section, 100);
        item.UnitCostSnapshot = lot.UnitCost;
        item.AcquiredDateSnapshot = lot.AcquisitionDate;
    }

    private static void CheckAt(OmniCardDbContext ctx, InventoryLot lot, int siteId)
    {
        if (InventoryActions.SiteOf(ctx, lot.LocationId) != siteId)
            throw new InventoryActionException(409, $"{lot.Product.Name} isn't at the sending site.");
    }

    // ── Dispatch ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sends the copies off. Copies on an order or hold can't go; copies listed for sale only with
    /// <see cref="StockTransferDispatchRequest.EndListings"/>, which ends their listings first (on eBay too: when eBay
    /// refuses, nothing is sent).
    /// </summary>
    /// <exception cref="TransferListedException">Listed copies are needed and ending listings wasn't asked for.</exception>
    public async Task<StockTransferDto> DispatchAsync(int id, StockTransferDispatchRequest request, SiteAccess access, InventoryActor who)
    {
        List<int> toEnd;
        using (var ctx = dbFactory.CreateDbContext())
        {
            var transfer = Load(ctx, id, access, tracked: false);
            CheckDispatch(transfer, request, access);
            var needed = CheckCopies(ctx, transfer, Quantities(transfer, request), listedStop: false);
            if (needed.Count > 0 && !request.EndListings)
                throw new TransferListedException(needed.Count == 1
                    ? $"{needed[0].Product.Name} is listed for sale. Its listing has to end before it can go."
                    : $"{needed.Count} items are listed for sale: {string.Join(", ", needed.Take(5).Select(l => l.Product.Name))}{(needed.Count > 5 ? "…" : "")}. Their listings have to end before they can go.");
            foreach (var lot in needed)
                CheckSharedListing(ctx, lot, Quantities(transfer, request).First(q => q.Item.SourceLotId == lot.Id).Quantity);
            toEnd = needed.Select(l => l.Id).ToList();
        }
        foreach (var lotId in toEnd)
        {
            if (listingEnder is null || !await listingEnder.EndAsync(lotId, requireEbay: true))
                throw new InventoryActionException(409, "eBay didn't end the listing of an item, so nothing was sent. Check the eBay connection, or end it on Sales ▸ Listings, and try again.");
        }

        return Change(id, request.Revision, access, (ctx, transfer) => Dispatch(ctx, transfer, request, access, who));
    }

    private void Dispatch(OmniCardDbContext ctx, StockTransfer transfer, StockTransferDispatchRequest request, SiteAccess access, InventoryActor who)
    {
        CheckDispatch(transfer, request, access);
        var quantities = Quantities(transfer, request);
        CheckCopies(ctx, transfer, quantities, listedStop: true);
        var now = Now;
        var names = InventoryActions.SiteNames(ctx);
        foreach (var (item, quantity) in quantities)
        {
            if (quantity == 0) continue;
            var lot = ctx.Lots.Include(l => l.Product).First(l => l.Id == item.SourceLotId);
            Describe(item, lot, lot.LocationId is int loc
                ? ctx.StorageContainers.AsNoTracking().Where(c => c.Id == loc).Select(c => c.Name).FirstOrDefault() : null);
            item.LotSnapshot = InventoryWriteOffService.SnapshotOf(ctx, lot);
            item.QuantityDispatched = quantity;
            // The picture goes with the copy; while copies stay behind it's theirs.
            item.ScanImagePath = quantity == lot.Quantity ? lot.ScanImagePath : null;
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = lot.ProductId, LotId = lot.Id, Type = MovementType.Move, Quantity = quantity, UnitValue = lot.UnitCost,
                Timestamp = now, Note = $"{transfer.TransferNumber}: sent to {NameOf(names, transfer.ToSiteId)}",
            });
            ctx.SaveChanges();
            if (quantity == lot.Quantity) CheckSharedListing(ctx, lot, quantity);
            lot.Quantity -= quantity;
            if (lot.Quantity <= 0) RemoveLot(ctx, lot);
            ctx.SaveChanges();
        }

        if (request.CarrierOrCourier is not null || request.TrackingNumber is not null)
            SetCarrier(transfer, request.CarrierOrCourier ?? transfer.CarrierOrCourier, request.TrackingNumber ?? transfer.TrackingNumber);
        transfer.Status = StockTransferStatus.InTransit;
        transfer.DispatchedAt = now;
        transfer.DispatchedByUserId = who.UserId;
        transfer.DispatchedByName = who.Name;

        var copies = transfer.Items.Sum(i => i.QuantityDispatched);
        Audit(ctx, transfer, who, $"Dispatched {transfer.TransferNumber}: {Copies(copies)} from {NameOf(names, transfer.FromSiteId)} to {NameOf(names, transfer.ToSiteId)}",
            transfer.FromSiteId, copies, now);
        Notifier.Add(ctx, NotificationKinds.TransferDispatched,
            new { number = transfer.TransferNumber, site = NameOf(names, transfer.FromSiteId), count = copies },
            Link(transfer), Permissions.TransfersReceive, transfer.ToSiteId, at: now);
    }

    private static void CheckDispatch(StockTransfer transfer, StockTransferDispatchRequest request, SiteAccess access)
    {
        if (!access.CanWrite(transfer.FromSiteId)) throw new InventoryActionException(403, "Only the sending site can dispatch this transfer.");
        if (transfer.Status is not (StockTransferStatus.Draft or StockTransferStatus.Requested))
            throw new InventoryActionException(409, "This transfer has already been dispatched or cancelled.");
        if (transfer.Status == StockTransferStatus.Draft && transfer.IsRequest)
            throw new InventoryActionException(409, "The receiving site hasn't sent this request yet.");
        CheckRevision(transfer, request.Revision);
    }

    /// <summary>How many copies of each item go.</summary>
    private static List<(StockTransferItem Item, int Quantity)> Quantities(StockTransfer transfer, StockTransferDispatchRequest request)
    {
        var lines = (request.Lines ?? []).ToList();
        if (lines.Select(l => l.ItemId).Distinct().Count() != lines.Count || lines.Any(l => transfer.Items.All(i => i.Id != l.ItemId)))
            throw new InventoryActionException(400, "An item isn't on this transfer. Reload and try again.");
        if (lines.Any(l => l.Quantity is < 0 or > InventoryActions.MaxQuantity)) throw new InventoryActionException(400, "Enter a quantity of 0 or more.");
        var result = transfer.Items.OrderBy(i => i.Position)
            .Select(i => (i, lines.FirstOrDefault(l => l.ItemId == i.Id)?.Quantity ?? i.QuantityRequested)).ToList();
        if (result.All(r => r.Item2 == 0)) throw new InventoryActionException(400, "Add at least one item to send.");
        return result;
    }

    /// <summary>Checks every item has the copies that go: in stock at the sending site and not on an order or hold.
    /// Returns the lots whose listed copies are needed (an error with <paramref name="listedStop"/>).</summary>
    private List<InventoryLot> CheckCopies(OmniCardDbContext ctx, StockTransfer transfer, List<(StockTransferItem Item, int Quantity)> quantities, bool listedStop)
    {
        var ids = quantities.Where(q => q.Quantity > 0).Select(q => q.Item.SourceLotId).ToList();
        var lots = ctx.Lots.AsNoTracking().Include(l => l.Product).Where(l => ids.Contains(l.Id)).ToDictionary(l => l.Id);
        var reserved = stock.ReservedCopies(ctx);
        var listed = InventoryActions.ListedCopies(ctx, ids);
        var needed = new List<InventoryLot>();
        foreach (var (item, quantity) in quantities)
        {
            if (quantity == 0) continue;
            if (!lots.TryGetValue(item.SourceLotId, out var lot) || lot.IsMissing || lot.IsTraded)
                throw new InventoryActionException(409, $"{item.ProductName} is no longer in stock: take it off the transfer.");
            CheckAt(ctx, lot, transfer.FromSiteId);
            var held = reserved.GetValueOrDefault(lot.Id);
            var onSale = listed.GetValueOrDefault(lot.Id);
            if (quantity > lot.Quantity - held)
                throw new InventoryActionException(409, $"{lot.Product.Name}: {ProductOpeningService.FreeMessage(lot.Quantity, InventoryActions.Free(lot.Quantity, held, 0), held, 0)}");
            if (quantity <= InventoryActions.Free(lot.Quantity, held, onSale)) continue;
            if (listedStop)
                throw new InventoryActionException(409, $"{lot.Product.Name}: {ProductOpeningService.FreeMessage(lot.Quantity, InventoryActions.Free(lot.Quantity, held, onSale), held, onSale)}");
            needed.Add(lot);
        }
        return needed;
    }

    /// <summary>An eBay listing of several copies hangs on one of their lots. That lot can't be emptied while the listing
    /// is live for the others: it would go on selling with nothing here behind it.</summary>
    private static void CheckSharedListing(OmniCardDbContext ctx, InventoryLot lot, int quantity)
    {
        if (quantity < lot.Quantity || lot.IsSlab()) return;
        if (!ListingEnder.LiveOnEbay(ctx).Any(e => e.LotId == lot.Id)) return;
        var othersListed = (from l in ctx.Listings.AsNoTracking()
                            join o in ctx.Lots.AsNoTracking() on l.LotId equals o.Id
                            where l.Channel == Shared.Sales.SalesChannel.Ebay && o.Id != lot.Id && o.ProductId == lot.ProductId
                                && o.Condition == lot.Condition && o.GradingCompany == null
                                && (l.Status == Shared.Sales.ListingStatus.Listed || l.Status == Shared.Sales.ListingStatus.Picked)
                            select l.Id).Any();
        if (othersListed)
            throw new InventoryActionException(409, $"{lot.Product.Name} shares its eBay listing with other copies. End that listing on Sales ▸ Listings, or keep one copy back.");
    }

    // ── Cancelling ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Calls the transfer off. Nothing has moved before dispatch; a transfer in transit gives its copies back, into the
    /// lots they left when those are still the same stock, else into lots made again where they were
    /// (<paramref name="mayRecall"/>: the caller may do that).
    /// </summary>
    public StockTransferDto Cancel(int id, StockTransferCancelRequest request, SiteAccess access, InventoryActor who, bool mayRecall)
    {
        var back = new List<int>();
        var unplaced = 0;
        var result = Change(id, request.Revision, access, (ctx, transfer) =>
        {
            var now = Now;
            if (transfer.Status == StockTransferStatus.InTransit)
            {
                if (!mayRecall) throw new InventoryActionException(403, "You can't cancel a transfer that's on its way.");
                if (!access.CanWrite(transfer.FromSiteId)) throw new InventoryActionException(403, "Only the sending site can call this transfer back.");
                foreach (var item in transfer.Items.Where(i => i.QuantityDispatched > 0).OrderBy(i => i.Position))
                {
                    var (lot, isNew) = GiveBack(ctx, transfer, item, access, now);
                    if (isNew) back.Add(lot.Id);
                    if (lot.LocationId is null && item.FromLocationId is not null) unplaced += item.QuantityDispatched;
                }
                var copies = transfer.Items.Sum(i => i.QuantityDispatched);
                Audit(ctx, transfer, who, $"Called back {transfer.TransferNumber}: {Copies(copies)}", transfer.FromSiteId, copies, now, request.Reason);
            }
            else CheckEditable(transfer, access);

            transfer.Status = StockTransferStatus.Cancelled;
            transfer.CancelledAt = now;
            transfer.CancelledByUserId = who.UserId;
            transfer.CancelledByName = who.Name;
            transfer.CancelReason = InventoryActions.Text(request.Reason, StockTransfer.MaxReasonLength);
        });
        // Copies back in stock may be what a customer is waiting for (like any copies coming in).
        if (back.Count > 0) customerHolds?.MatchNewLots(back, access);
        return result with { Unplaced = unplaced };
    }

    private static (InventoryLot Lot, bool IsNew) GiveBack(OmniCardDbContext ctx, StockTransfer transfer, StockTransferItem item, SiteAccess access, DateTime now)
    {
        var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == item.ProductId)
                      ?? throw new InventoryActionException(409, $"{item.ProductName} has been deleted, so its copies can't come back.");
        var snapshot = InTransitStock.Snapshot(item.LotSnapshot);
        var lot = ctx.Lots.FirstOrDefault(l => l.Id == item.SourceLotId && l.ProductId == item.ProductId && !l.IsMissing && !l.IsTraded);
        // Only into the same stock: a lot since moved, repriced or regraded isn't what these copies were.
        var same = lot is not null && !lot.IsSlab() && snapshot?.Slab is null && lot.LocationId == item.FromLocationId
                   && lot.UnitCost == item.UnitCostSnapshot && lot.Condition == snapshot?.Condition && lot.Language == snapshot?.Language;
        if (same) lot!.Quantity += item.QuantityDispatched;
        else
        {
            lot = InventoryWriteOffService.Remake(ctx, product, item.QuantityDispatched, item.UnitCostSnapshot, item.FromLocationId,
                item.FromSection, snapshot, transfer.TransferNumber, access, now);
            lot.ScanImagePath = item.ScanImagePath;
        }
        item.ScanImagePath = null;
        item.QuantityReceived = 0;
        ctx.SaveChanges();
        ctx.Movements.Add(new InventoryMovement
        {
            ProductId = item.ProductId, LotId = lot!.Id, Type = MovementType.Move, Quantity = item.QuantityDispatched,
            UnitValue = item.UnitCostSnapshot, Timestamp = now, Note = $"{transfer.TransferNumber}: called back",
        });
        return (lot, !same);
    }

    // ── Receiving ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Counts a transfer in. Without <see cref="StockTransferReceiveRequest.Complete"/> the counts, locations and
    /// reasons are only saved. Completing makes the lots at the receiving site (through the location rules), posts
    /// shortages as shrinkage at the sending site and closes the transfer, all or nothing.
    /// </summary>
    /// <exception cref="LocationRuleException">A location doesn't take an item (its game, lane or department).</exception>
    public StockTransferDto Receive(int id, StockTransferReceiveRequest request, SiteAccess access, InventoryActor who)
    {
        var newLots = new List<int>();
        var toSite = 0;
        var result = Change(id, request.Revision, access, (ctx, transfer) =>
        {
            if (!access.CanWrite(transfer.ToSiteId)) throw new InventoryActionException(403, "Only the receiving site can receive this transfer.");
            if (transfer.Status != StockTransferStatus.InTransit) throw new InventoryActionException(409, "This transfer isn't on its way.");
            toSite = transfer.ToSiteId;
            SaveCounts(ctx, transfer, request.Lines ?? []);
            if (request.Complete) newLots = Complete(ctx, transfer, who);
        });
        if (newLots.Count == 0) return result;

        // Like any copies coming in: tag rules, then customers waiting for them, then pre-orders.
        tagRules?.ApplyToNewLots(newLots);
        var holds = customerHolds?.MatchNewLots(newLots, access) ?? [];
        var allocated = new List<PreOrderAllocationDto>();
        if (preOrders is not null)
        {
            using var ctx = dbFactory.CreateDbContext();
            foreach (var lot in ctx.Lots.AsNoTracking().Where(l => newLots.Contains(l.Id) && l.Product.Category != ProductCategory.Single)
                         .Select(l => new { l.Id, l.ProductId }).ToList())
                allocated.AddRange(preOrders.AllocateReceived(lot.ProductId, toSite, lot.Id));
        }
        return result with { CustomerHolds = holds, PreOrders = allocated };
    }

    private static void SaveCounts(OmniCardDbContext ctx, StockTransfer transfer, IReadOnlyList<StockTransferReceiveLine> lines)
    {
        if (lines.Select(l => l.ItemId).Distinct().Count() != lines.Count) throw new InventoryActionException(400, "An item is listed twice.");
        var locations = InventoryActions.Locations(ctx, lines.Select(l => l.LocationId));
        foreach (var line in lines)
        {
            var item = transfer.Items.FirstOrDefault(i => i.Id == line.ItemId && i.QuantityDispatched > 0)
                       ?? throw new InventoryActionException(400, "An item isn't on this transfer. Reload and try again.");
            if (line.Quantity is < 0 or > InventoryActions.MaxQuantity) throw new InventoryActionException(400, "Enter a quantity of 0 or more.");
            if (item.SlabLabel is not null && line.Quantity > 1) throw new InventoryActionException(400, $"{item.ProductName}: a slab is one copy.");
            var reason = StockTransferDiscrepancy.None;
            if (!string.IsNullOrWhiteSpace(line.Reason) && (!Enum.TryParse(line.Reason, true, out reason) || !Enum.IsDefined(reason)))
                throw new InventoryActionException(400, $"Unknown reason '{line.Reason}'.");
            if (line.LocationId is int id)
            {
                if (!locations.TryGetValue(id, out var place)) throw new InventoryActionException(409, "That location no longer exists.");
                if (place.SiteId != transfer.ToSiteId) throw new InventoryActionException(400, $"{place.Name} isn't at the receiving site.");
                item.ToLocationName = Clip(place.Name, 256);
            }
            else item.ToLocationName = null;
            item.ToLocationId = line.LocationId;
            item.ToSection = line.LocationId is null ? null : InventoryActions.Text(line.Section, 100);
            item.QuantityReceived = line.Quantity;
            item.DiscrepancyNotes = InventoryActions.Text(line.Notes, StockTransferItem.MaxNotesLength);
            // The reason follows the count: none when it's right, always "found extra" when there are more.
            item.DiscrepancyReason = item.Difference switch
            {
                0 => StockTransferDiscrepancy.None,
                > 0 => StockTransferDiscrepancy.FoundExtra,
                _ => reason == StockTransferDiscrepancy.FoundExtra ? StockTransferDiscrepancy.None : reason,
            };
        }
    }

    private List<int> Complete(OmniCardDbContext ctx, StockTransfer transfer, InventoryActor who)
    {
        var items = transfer.Items.Where(i => i.QuantityDispatched > 0).OrderBy(i => i.Position).ToList();
        foreach (var item in items)
        {
            if (item.QuantityReceived > 0 && item.ToLocationId is null)
                throw new InventoryActionException(400, $"{item.ProductName}: pick where it goes.");
            if (item.Difference < 0 && item.DiscrepancyReason == StockTransferDiscrepancy.None)
                throw new InventoryActionException(400, $"{item.ProductName}: say why fewer copies arrived.");
            if (item.Difference != 0 && item.DiscrepancyNotes is null)
                throw new InventoryActionException(400, $"{item.ProductName}: add a note about the difference.");
        }

        var now = Now;
        var names = InventoryActions.SiteNames(ctx);
        var placer = new LanePlacer(ctx);
        var made = new List<(StockTransferItem Item, InventoryLot Lot, Product Product)>();
        // This service records the movement itself, from the place the copies left at dispatch.
        using (LocationMoveScope.Suppress())
        {
            foreach (var item in items)
            {
                var product = ctx.Products.FirstOrDefault(p => p.Id == item.ProductId)
                              ?? throw new InventoryActionException(409, $"{item.ProductName} has been deleted, so it can't be received.");
                if (item.QuantityReceived > 0)
                    made.Add((item, PutAway(ctx, transfer, item, product, placer, names, now), product));
                if (item.Difference < 0) PostShortage(ctx, transfer, item, product, who, now);
            }
            RecordMoves(ctx, transfer, made, who, now);
            ctx.SaveChanges();
        }

        var different = items.Where(i => i.Difference != 0).ToList();
        transfer.Status = different.Count > 0 ? StockTransferStatus.ReceivedWithDiscrepancy : StockTransferStatus.Received;
        transfer.ReceivedAt = now;
        transfer.ReceivedByUserId = who.UserId;
        transfer.ReceivedByName = who.Name;

        var copies = items.Sum(i => i.QuantityReceived);
        int missing = -different.Where(i => i.Difference < 0).Sum(i => i.Difference), extra = different.Where(i => i.Difference > 0).Sum(i => i.Difference);
        Audit(ctx, transfer, who, $"Received {transfer.TransferNumber}: {copies} of {Copies(items.Sum(i => i.QuantityDispatched))} at {NameOf(names, transfer.ToSiteId)}",
            transfer.ToSiteId, copies, now,
            different.Count == 0 ? null : string.Join("; ", different.Select(i => $"{i.ProductName} {i.Difference:+0;-0}: {i.DiscrepancyNotes}")));
        if (different.Count > 0)
            Notifier.Add(ctx, NotificationKinds.TransferDiscrepancy,
                new { number = transfer.TransferNumber, site = NameOf(names, transfer.ToSiteId), missing, extra },
                Link(transfer), Permissions.TransfersCancel, transfer.FromSiteId, warning: true, at: now);
        return made.Select(m => m.Lot.Id).ToList();
    }

    /// <summary>The received copies' lot: what they were, at the location picked. Copies beyond those dispatched come out
    /// of the lot they were packed from while it has free ones; any left over are simply more stock.</summary>
    private InventoryLot PutAway(OmniCardDbContext ctx, StockTransfer transfer, StockTransferItem item, Product product, LanePlacer placer,
        Dictionary<int, string> sites, DateTime now)
    {
        // Checked when it was picked, but the location may have gone or moved to another site since.
        var place = ctx.StorageContainers.AsNoTracking().Where(c => c.Id == item.ToLocationId).Select(c => new { c.Name, c.SiteId }).FirstOrDefault();
        if (place is null || place.SiteId != transfer.ToSiteId)
            throw new InventoryActionException(409, $"{item.ProductName}: its location is no longer at the receiving site. Pick another.");
        var section = placer.SectionFor(item.ToLocationId, product.Game, item.ToSection, department: LocationDepartments.Of(product));

        var snapshot = InTransitStock.Snapshot(item.LotSnapshot);
        var lot = new InventoryLot
        {
            ProductId = product.Id, Quantity = item.QuantityReceived, UnitCost = item.UnitCostSnapshot,
            AcquisitionDate = item.AcquiredDateSnapshot ?? now, Source = snapshot?.Source ?? transfer.TransferNumber,
            LocationId = item.ToLocationId, Section = section, Condition = snapshot?.Condition, Language = snapshot?.Language,
            Note = snapshot?.Note, Slab = snapshot?.Slab, ScanImagePath = item.ScanImagePath,
        };
        ctx.Lots.Add(lot);
        ctx.SaveChanges();
        InventoryWriteOffService.RestoreTags(ctx, lot.Id, snapshot);

        void Moved(int lotId, MovementType type, int quantity, string note) => ctx.Movements.Add(new InventoryMovement
        {
            ProductId = product.Id, LotId = lotId, Type = type, Quantity = quantity, UnitValue = item.UnitCostSnapshot,
            Timestamp = now, Note = $"{transfer.TransferNumber}: {note}",
        });

        var from = $"received from {NameOf(sites, transfer.FromSiteId)}";
        Moved(lot.Id, MovementType.Move, Math.Min(item.QuantityReceived, item.QuantityDispatched), from);
        if (item.Difference > 0)
        {
            var taken = TakeExtra(ctx, transfer, item);
            if (taken > 0)
            {
                Moved(item.SourceLotId, MovementType.Move, taken, $"{taken} more than recorded were sent to {NameOf(sites, transfer.ToSiteId)}");
                Moved(lot.Id, MovementType.Move, taken, $"{from}, more than recorded");
            }
            if (item.Difference > taken) Moved(lot.Id, MovementType.Adjust, item.Difference - taken, "found extra");
        }

        item.DestinationLotId = lot.Id;
        item.ToLocationName = Clip(place.Name, 256);
        item.ToSection = Clip(section, 100);
        item.ScanImagePath = null; // the lot has it now
        return lot;
    }

    /// <summary>Takes the extra copies off the sending lot, as many as are free there. Returns how many.</summary>
    private int TakeExtra(OmniCardDbContext ctx, StockTransfer transfer, StockTransferItem item)
    {
        var source = ctx.Lots.FirstOrDefault(l => l.Id == item.SourceLotId && l.ProductId == item.ProductId && !l.IsMissing && !l.IsTraded);
        if (source is null || source.IsSlab() || InventoryActions.SiteOf(ctx, source.LocationId) != transfer.FromSiteId) return 0;
        var free = InventoryActions.Free(source.Quantity, stock.ReservedCopies(ctx).GetValueOrDefault(source.Id),
            InventoryActions.ListedCopies(ctx, [source.Id]).GetValueOrDefault(source.Id));
        // Never the lot's last copy when an eBay listing still hangs on it.
        if (free == source.Quantity && ListingEnder.LiveOnEbay(ctx).Any(e => e.LotId == source.Id)) free--;
        var taken = Math.Min(free, item.Difference);
        if (taken <= 0) return 0;
        source.Quantity -= taken;
        if (source.Quantity == 0) RemoveLot(ctx, source);
        return taken;
    }

    /// <summary>An emptied lot goes with its tags, which nothing else would clear (the item's snapshot has them).</summary>
    private static void RemoveLot(OmniCardDbContext ctx, InventoryLot lot)
    {
        ctx.LotTags.RemoveRange(ctx.LotTags.Where(t => t.LotId == lot.Id));
        ctx.Lots.Remove(lot);
    }

    /// <summary>Copies that didn't arrive (or not in one piece) leave the books as shrinkage, at the site that sent them:
    /// voiding the write-off puts them back there.</summary>
    private void PostShortage(OmniCardDbContext ctx, StockTransfer transfer, StockTransferItem item, Product product, InventoryActor who, DateTime now)
    {
        var snapshot = InTransitStock.Snapshot(item.LotSnapshot);
        var writeOff = new InventoryWriteOff
        {
            ProductId = product.Id, ProductName = product.Name, Category = product.Category, Game = product.Game, LotId = item.SourceLotId,
            Quantity = -item.Difference,
            Reason = item.DiscrepancyReason == StockTransferDiscrepancy.DamagedInTransit ? WriteOffReason.Damaged : WriteOffReason.Lost,
            UnitCost = item.UnitCostSnapshot,
            UnitMarket = stock.MarketOf(new InventoryLot { Product = product, Condition = item.Condition, Language = item.Language, Slab = snapshot?.Slab }),
            Note = InventoryActions.Text($"{transfer.TransferNumber}: {item.DiscrepancyNotes}", InventoryWriteOff.MaxNoteLength),
            SiteId = transfer.FromSiteId, CreatedAt = now, OccurredAt = now, CreatedByUserId = who.UserId, CreatedByName = who.Name,
            SetCode = product.SetCode, LocationId = item.FromLocationId, LocationName = Clip(item.FromLocationName, 200), Section = item.FromSection,
            LotSnapshot = item.LotSnapshot,
        };
        ctx.InventoryWriteOffs.Add(writeOff);
        ctx.SaveChanges();
        InventoryWriteOffService.Log(ctx, writeOff, who, now);
        item.WriteOffId = writeOff.Id;
    }

    /// <summary>One entry in Locations ▸ Movements per pair of places.</summary>
    private static void RecordMoves(OmniCardDbContext ctx, StockTransfer transfer, List<(StockTransferItem Item, InventoryLot Lot, Product Product)> made,
        InventoryActor who, DateTime now)
    {
        foreach (var trip in made.GroupBy(m => (m.Item.FromLocationId, m.Item.FromLocationName, m.Item.ToLocationId, m.Item.ToLocationName)))
            ctx.LocationMovements.Add(new LocationMovement
            {
                FromLocationId = trip.Key.FromLocationId, FromLocationName = trip.Key.FromLocationName,
                ToLocationId = trip.Key.ToLocationId, ToLocationName = trip.Key.ToLocationName,
                MovedByUserId = who.UserId, MovedByUserName = Clip(who.Name, LocationMovement.MaxNameLength)!, MovedAt = now,
                SourceAction = LocationMoveSource.SiteTransfer, Notes = transfer.TransferNumber,
                Items = trip.Select(m => new LocationMovementItem
                {
                    Lot = m.Lot, ProductId = m.Product.Id, ItemNameSnapshot = Clip(m.Product.Name, LocationMovementItem.MaxNameLength)!,
                    DetailSnapshot = LocationMoveDetails.Of(m.Product, m.Lot), Department = LocationDepartments.Of(m.Product), Quantity = m.Item.QuantityReceived,
                }).ToList(),
            });
    }

    // ── Shared ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>One change to a transfer: loaded, checked against the revision the caller saw, saved whole.</summary>
    private StockTransferDto Change(int id, int revision, SiteAccess access, Action<OmniCardDbContext, StockTransfer> change)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var transfer = Load(ctx, id, access, tracked: true);
            CheckRevision(transfer, revision);
            change(ctx, transfer);
            transfer.Revision++;
            ctx.SaveChanges();
            tx.Commit();
            return ToDto(ctx, transfer, access);
        }
    }

    private static StockTransfer Load(OmniCardDbContext ctx, int id, SiteAccess access, bool tracked)
    {
        var query = ctx.StockTransfers.Include(t => t.Items).AsQueryable();
        var transfer = (tracked ? query : query.AsNoTracking()).FirstOrDefault(t => t.Id == id);
        return transfer is not null && (access.CanRead(transfer.FromSiteId) || access.CanRead(transfer.ToSiteId))
            ? transfer
            : throw new InventoryActionException(404, Gone);
    }

    private static void CheckRevision(StockTransfer transfer, int revision)
    {
        if (transfer.Revision != revision) throw new InventoryActionException(409, "Someone else has changed this transfer. Reload and try again.");
    }

    private static void CheckEditable(StockTransfer transfer, SiteAccess access)
    {
        if (transfer.Status is not (StockTransferStatus.Draft or StockTransferStatus.Requested))
            throw new InventoryActionException(409, "This transfer has already been dispatched or cancelled.");
        if (!CanEdit(transfer, access)) throw new InventoryActionException(403, "You can only look at this transfer.");
    }

    /// <summary>A draft belongs to the site that is writing it; a request that was sent, to both.</summary>
    private static bool CanEdit(StockTransfer t, SiteAccess access) => t.Status switch
    {
        StockTransferStatus.Draft => access.CanWrite(t.IsRequest ? t.ToSiteId : t.FromSiteId),
        StockTransferStatus.Requested => access.CanWrite(t.FromSiteId) || access.CanWrite(t.ToSiteId),
        _ => false,
    };

    private static void Audit(OmniCardDbContext ctx, StockTransfer transfer, InventoryActor who, string summary, int siteId, int copies, DateTime now,
        string? reason = null) =>
        AuditLog.Add(ctx, AuditKinds.StockTransfer, AuditActor.Of(who.UserId, who.Name), summary, siteId: siteId, reason: reason,
            details: new { transfer.TransferNumber, transfer.FromSiteId, transfer.ToSiteId, Copies = copies, transfer.CarrierOrCourier, transfer.TrackingNumber },
            at: now);

    private static string Link(StockTransfer transfer) => $"/inventory/transfers?transfer={transfer.Id}";
    private static string Copies(int n) => n == 1 ? "1 copy" : $"{n} copies";
    private static string NameOf(Dictionary<int, string> names, int siteId) => names.GetValueOrDefault(siteId) ?? $"#{siteId}";
    private static string? Clip(string? text, int max) => text is null || text.Length <= max ? text : text[..max];
    private static string? Place(string? location, string? section) =>
        location is null ? null : section is { Length: > 0 } ? $"{location} ▸ {section}" : location;

    private static T Fill<T>(T dto, StockTransfer t, Dictionary<int, string> names, int lines, int copies) where T : StockTransferSummaryDto =>
        (T)(dto with
        {
            Id = t.Id, TransferNumber = t.TransferNumber, FromSiteId = t.FromSiteId, FromSiteName = NameOf(names, t.FromSiteId),
            ToSiteId = t.ToSiteId, ToSiteName = NameOf(names, t.ToSiteId), Status = t.Status.ToString(), IsRequest = t.IsRequest,
            CarrierOrCourier = t.CarrierOrCourier, TrackingNumber = t.TrackingNumber, CreatedAt = Utc(t.CreatedAt)!.Value,
            CreatedByName = t.CreatedByName, DispatchedAt = Utc(t.DispatchedAt), DispatchedByName = t.DispatchedByName,
            ReceivedAt = Utc(t.ReceivedAt), ReceivedByName = t.ReceivedByName, CancelledAt = Utc(t.CancelledAt), CancelledByName = t.CancelledByName,
            Lines = lines, Copies = copies,
        });

    private static DateTime? Utc(DateTime? at) => at is DateTime d ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : null;

    private StockTransferDto ToDto(OmniCardDbContext ctx, StockTransfer t, SiteAccess access)
    {
        var waiting = t.Status is StockTransferStatus.Draft or StockTransferStatus.Requested;
        // Before dispatch, what each lot could give right now.
        var now = waiting ? Stock(t.Items.Select(i => i.SourceLotId).ToList(), SiteAccess.Unrestricted).ToDictionary(s => s.LotId) : [];
        var productIds = t.Items.Select(i => i.ProductId).Distinct().ToList();
        var departments = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).Select(p => new { p.Id, p.Category, p.RetailCategory }).ToList()
            .ToDictionary(p => p.Id, p => LocationDepartments.Of(p.Category, p.RetailCategory).ToString());
        var dto = new StockTransferDto
        {
            Notes = t.Notes, CancelReason = t.CancelReason, Revision = t.Revision,
            CanEdit = waiting && CanEdit(t, access),
            CanDispatch = access.CanWrite(t.FromSiteId) && (t.Status == StockTransferStatus.Requested || t is { Status: StockTransferStatus.Draft, IsRequest: false }),
            CanReceive = t.Status == StockTransferStatus.InTransit && access.CanWrite(t.ToSiteId),
            CanCancel = waiting ? CanEdit(t, access) : t.Status == StockTransferStatus.InTransit && access.CanWrite(t.FromSiteId),
            Items = t.Items.OrderBy(i => i.Position).ThenBy(i => i.Id).Select(i => new StockTransferItemDto
            {
                Id = i.Id, ItemType = i.ItemType.ToString(), ProductId = i.ProductId, ProductName = i.ProductName, Category = i.Category.ToString(),
                Game = DtoMapping.GameId(i.Game), SetCode = i.SetCode, CollectorNumber = i.CollectorNumber, Foil = i.Foil, Condition = i.Condition,
                Language = i.Language, SlabLabel = i.SlabLabel, Code = i.Code,
                Department = departments.GetValueOrDefault(i.ProductId) ?? LocationDepartments.Of(i.Category, RetailCategory.SealedTcg).ToString(),
                SourceLotId = i.SourceLotId, FromLocation = Place(i.FromLocationName, i.FromSection),
                QuantityRequested = i.QuantityRequested, QuantityDispatched = i.QuantityDispatched, QuantityReceived = i.QuantityReceived,
                Available = waiting ? now.GetValueOrDefault(i.SourceLotId)?.Available ?? 0 : null,
                Listed = waiting ? now.GetValueOrDefault(i.SourceLotId)?.Listed ?? 0 : null,
                UnitCost = i.UnitCostSnapshot, AcquiredDate = Utc(i.AcquiredDateSnapshot), ToLocationId = i.ToLocationId, ToLocationName = i.ToLocationName,
                ToSection = i.ToSection, DestinationLotId = i.DestinationLotId, DiscrepancyReason = i.DiscrepancyReason.ToString(),
                DiscrepancyNotes = i.DiscrepancyNotes, WriteOffId = i.WriteOffId,
            }).ToList(),
        };
        return Fill(dto, t, InventoryActions.SiteNames(ctx), t.Items.Count,
            t.DispatchedAt is null ? t.Items.Sum(i => i.QuantityRequested) : t.Items.Sum(i => i.QuantityDispatched));
    }
}
