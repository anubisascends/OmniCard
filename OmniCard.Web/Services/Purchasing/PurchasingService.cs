using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardMatching.Sealed;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Purchasing;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Storage;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Services.Purchasing;

/// <summary>A purchasing request that can't be done: <see cref="StatusCode"/> is the HTTP status to answer with.</summary>
/// <see cref="Code"/> names the cases the SPA answers on its own (<c>overReceipt</c>: send again with AllowOver).</summary>
public sealed class PurchasingException(int statusCode, string message, string? code = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string? Code { get; } = code;
}

/// <summary>Who is acting (for the order's and receipt's records).</summary>
public sealed record Purchaser(int? UserId, string Name);

/// <summary>
/// Buying sealed stock (Inventory ▸ Purchasing): suppliers; purchase orders per site (Draft → Ordered → Partly
/// received → Received, or Cancelled); receiving, which puts copies into lots at their landed cost
/// (<see cref="PurchasingMath.LandedUnitCost"/>) through the location rules (<see cref="LanePlacer"/>), writes an
/// Acquire movement and runs tag rules; reorder points, the Low stock list and Reorder, which fills draft orders per
/// supplier. Every write runs under one lock. Site access is checked here against the caller's
/// <see cref="SiteAccess"/>: an order at a site the caller can't read is "not found".
/// </summary>
public sealed class PurchasingService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    TagRuleService? tagRules = null,
    TimeProvider? clock = null,
    OmniCard.Web.Services.Sales.PreOrderService? preOrders = null)
{
    public const int MaxQuantity = 100_000;
    public const decimal MaxMoney = 10_000_000m;

    private readonly object _lock = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>Statuses whose order still counts as "on order" for low stock and Reorder.</summary>
    private static readonly PurchaseOrderStatus[] OpenStatuses =
        [PurchaseOrderStatus.Draft, PurchaseOrderStatus.Ordered, PurchaseOrderStatus.PartlyReceived];

    // ── Suppliers ────────────────────────────────────────────────────────────────────────────────────

    public IReadOnlyList<SupplierDto> Suppliers()
    {
        using var ctx = dbFactory.CreateDbContext();
        var open = ctx.PurchaseOrders.AsNoTracking().Where(p => OpenStatuses.Contains(p.Status))
            .GroupBy(p => p.SupplierId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(g => g.Key, g => g.Count);
        return ctx.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToList()
            .Select(s => new SupplierDto(s.Id, s.Name, s.ContactName, s.Email, s.Phone, s.AccountNumber, s.Notes, open.GetValueOrDefault(s.Id)))
            .ToList();
    }

    public SupplierDto SaveSupplier(int? id, SupplierRequest request)
    {
        var name = Text(request.Name, Supplier.MaxNameLength) ?? throw new PurchasingException(400, "Give the supplier a name.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            if (ctx.Suppliers.AsNoTracking().Any(s => s.Name == name && s.Id != (id ?? 0)))
                throw new PurchasingException(409, $"There's already a supplier called {name}.");
            Supplier supplier;
            if (id is int existing)
                supplier = ctx.Suppliers.FirstOrDefault(s => s.Id == existing) ?? throw new PurchasingException(404, "Supplier not found.");
            else
                ctx.Suppliers.Add(supplier = new Supplier { CreatedAt = Now });
            supplier.Name = name;
            supplier.ContactName = Text(request.ContactName, 200);
            supplier.Email = Text(request.Email, 200);
            supplier.Phone = Text(request.Phone, 50);
            supplier.AccountNumber = Text(request.AccountNumber, 100);
            supplier.Notes = Text(request.Notes, Supplier.MaxNotesLength);
            ctx.SaveChanges();
            return Suppliers().First(s => s.Id == supplier.Id);
        }
    }

    /// <summary>Deletes a supplier no purchase order names; reorder points that named it fall back to the last supplier.</summary>
    public void DeleteSupplier(int id)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var supplier = ctx.Suppliers.FirstOrDefault(s => s.Id == id) ?? throw new PurchasingException(404, "Supplier not found.");
            if (ctx.PurchaseOrders.Any(p => p.SupplierId == id))
                throw new PurchasingException(409, "This supplier has purchase orders, so it can't be deleted.");
            foreach (var point in ctx.ReorderPoints.Where(r => r.SupplierId == id))
                point.SupplierId = null;
            ctx.Suppliers.Remove(supplier);
            ctx.SaveChanges();
        }
    }

    // ── Purchase orders: reading ─────────────────────────────────────────────────────────────────────

    public IReadOnlyList<PurchaseOrderSummaryDto> Orders(IReadOnlyCollection<int>? siteIds, string? status, int? supplierId)
    {
        PurchaseOrderStatus? wanted = null;
        if (!string.IsNullOrWhiteSpace(status) && status != "open")
            wanted = ParseStatus(status);
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.PurchaseOrders.AsNoTracking().Include(p => p.Lines).AsQueryable();
        if (siteIds is not null) query = query.Where(p => siteIds.Contains(p.SiteId));
        if (supplierId is int sid) query = query.Where(p => p.SupplierId == sid);
        if (status == "open") query = query.Where(p => OpenStatuses.Contains(p.Status));
        else if (wanted is { } w) query = query.Where(p => p.Status == w);
        var orders = query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(500).ToList();
        var (sites, suppliers) = Names(ctx);
        return orders.Select(o => Summary(o, sites, suppliers)).ToList();
    }

    public PurchaseOrderDto Order(int id, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ToDto(ctx, Load(ctx, id, access, write: false, tracking: false), access);
    }

    private static PurchaseOrderSummaryDto Summary(PurchaseOrder o, Dictionary<int, string> sites, Dictionary<int, string> suppliers)
    {
        var subtotal = PurchasingMath.Subtotal(o.Lines);
        return new PurchaseOrderSummaryDto(o.Id, o.SiteId, sites.GetValueOrDefault(o.SiteId) ?? $"#{o.SiteId}", o.SupplierId,
            suppliers.GetValueOrDefault(o.SupplierId) ?? $"#{o.SupplierId}", o.Status.ToString(), o.Reference, o.CreatedAt,
            o.OrderedAt, o.ExpectedAt, o.ReceivedAt, o.Lines.Count, o.Lines.Sum(l => l.QuantityOrdered),
            o.Lines.Sum(l => l.QuantityReceived), subtotal, subtotal + o.Shipping + o.Fees);
    }

    private static PurchaseOrderDto ToDto(OmniCardDbContext ctx, PurchaseOrder o, SiteAccess access)
    {
        var (sites, suppliers) = Names(ctx);
        var lines = o.Lines.OrderBy(l => l.Position).ThenBy(l => l.Id).ToList();
        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);
        var receipts = ctx.PurchaseReceipts.AsNoTracking().Where(r => r.PurchaseOrderId == o.Id).OrderBy(r => r.Id).ToList();
        var locationIds = receipts.Where(r => r.LocationId != null).Select(r => r.LocationId!.Value)
            .Concat(o.ReceivingLocationId is int rl ? [rl] : []).Distinct().ToList();
        var locations = ctx.StorageContainers.AsNoTracking().Where(c => locationIds.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
        var lineNames = lines.ToDictionary(l => l.Id, l => l.NameSnapshot);
        var subtotal = PurchasingMath.Subtotal(lines);

        return new PurchaseOrderDto(
            o.Id, o.SiteId, sites.GetValueOrDefault(o.SiteId) ?? $"#{o.SiteId}", o.SupplierId,
            suppliers.GetValueOrDefault(o.SupplierId) ?? $"#{o.SupplierId}", o.Status.ToString(), o.Reference,
            o.CreatedAt, o.CreatedByName, o.OrderedAt, o.ExpectedAt, o.ReceivedAt,
            o.ReceivingLocationId is int loc && locations.ContainsKey(loc) ? loc : null,
            o.ReceivingLocationId is int loc2 ? locations.GetValueOrDefault(loc2) : null,
            o.Shipping, o.Fees, o.Notes, subtotal, subtotal + o.Shipping + o.Fees,
            lines.Select(l =>
            {
                var p = products.GetValueOrDefault(l.ProductId);
                return new PurchaseOrderLineDto(l.Id, l.ProductId, p?.Name ?? l.NameSnapshot, p?.SetCode ?? l.SetCodeSnapshot,
                    p?.Upc ?? l.UpcSnapshot, p?.Game.ToString(), p?.Category.ToString(), p?.ImageUri,
                    l.QuantityOrdered, l.QuantityReceived, l.UnitCost, PurchasingMath.LandedUnitCost(l, lines, o.Shipping, o.Fees),
                    p is not null, p is null ? null : LocationDepartments.Of(p).ToString());
            }).ToList(),
            receipts.Select(r => new PurchaseReceiptDto(r.Id, r.PurchaseOrderLineId, lineNames.GetValueOrDefault(r.PurchaseOrderLineId) ?? "",
                r.Quantity, r.LandedUnitCost, r.LotId, r.LocationId, r.LocationId is int l ? locations.GetValueOrDefault(l) : null,
                r.ReceivedAt, r.ReceivedByName)).ToList(),
            access.CanWrite(o.SiteId));
    }

    private static (Dictionary<int, string> Sites, Dictionary<int, string> Suppliers) Names(OmniCardDbContext ctx) =>
        (ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name),
         ctx.Suppliers.AsNoTracking().ToDictionary(s => s.Id, s => s.Name));

    private static PurchaseOrder Load(OmniCardDbContext ctx, int id, SiteAccess access, bool write, bool tracking = true)
    {
        var query = tracking ? ctx.PurchaseOrders.Include(p => p.Lines) : ctx.PurchaseOrders.AsNoTracking().Include(p => p.Lines);
        var order = query.FirstOrDefault(p => p.Id == id);
        if (order is null || !access.CanRead(order.SiteId))
            throw new PurchasingException(404, "Purchase order not found.");
        if (write && !access.CanWrite(order.SiteId))
            throw new PurchasingException(403, "You can only look at this site's purchase orders.");
        return order;
    }

    // ── Purchase orders: writing ─────────────────────────────────────────────────────────────────────

    public PurchaseOrderDto Create(PurchaseOrderCreateRequest request, SiteAccess access, Purchaser who)
    {
        var siteId = request.SiteId ?? Site.DefaultSiteId;
        if (!access.CanRead(siteId)) throw new PurchasingException(404, "Site not found.");
        if (!access.CanWrite(siteId)) throw new PurchasingException(403, "You can't buy for this site.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            if (!ctx.Sites.Any(s => s.Id == siteId)) throw new PurchasingException(404, "Site not found.");
            var order = new PurchaseOrder
            {
                SiteId = siteId, CreatedAt = Now, CreatedByUserId = who.UserId, CreatedByName = who.Name,
            };
            Apply(ctx, order, request.SupplierId, request.ReceivingLocationId, request.Reference, request.ExpectedAt,
                request.Shipping, request.Fees, request.Notes);
            ctx.PurchaseOrders.Add(order);
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    public PurchaseOrderDto Update(int id, PurchaseOrderUpdateRequest request, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Status is PurchaseOrderStatus.Cancelled)
                throw new PurchasingException(409, "A cancelled order can't be changed.");
            if (order.Status is PurchaseOrderStatus.Received)
            {
                // Only the notes: what arrived was costed with the rest.
                order.Notes = Text(request.Notes, PurchaseOrder.MaxNotesLength);
            }
            else
            {
                if (request.SupplierId != order.SupplierId && order.Status != PurchaseOrderStatus.Draft)
                    throw new PurchasingException(409, "The supplier can only be changed while the order is a draft.");
                Apply(ctx, order, request.SupplierId, request.ReceivingLocationId, request.Reference, request.ExpectedAt,
                    request.Shipping, request.Fees, request.Notes);
            }
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    private void Apply(OmniCardDbContext ctx, PurchaseOrder order, int supplierId, int? locationId, string? reference,
        DateTime? expectedAt, decimal shipping, decimal fees, string? notes)
    {
        if (!ctx.Suppliers.Any(s => s.Id == supplierId))
            throw new PurchasingException(400, "Pick a supplier.");
        if (locationId is int loc)
            ReceivingLocation(ctx, order.SiteId, loc);
        order.SupplierId = supplierId;
        order.ReceivingLocationId = locationId;
        order.Reference = Text(reference, PurchaseOrder.MaxReferenceLength);
        order.ExpectedAt = expectedAt is DateTime e ? DateTime.SpecifyKind(e.Date, DateTimeKind.Utc) : null;
        order.Shipping = Money(shipping, "Shipping");
        order.Fees = Money(fees, "Fees");
        order.Notes = Text(notes, PurchaseOrder.MaxNotesLength);
    }

    private static StorageContainer ReceivingLocation(OmniCardDbContext ctx, int siteId, int locationId)
    {
        var location = ctx.StorageContainers.AsNoTracking().FirstOrDefault(c => c.Id == locationId)
                       ?? throw new PurchasingException(400, "That location no longer exists.");
        if (location.SiteId != siteId)
            throw new PurchasingException(400, $"{location.Name} is at another site: pick a location at the order's site.");
        return location;
    }

    public PurchaseOrderDto AddLine(int id, PurchaseOrderLineRequest request, SiteAccess access)
    {
        var quantity = Quantity(request.Quantity);
        var cost = Money(request.UnitCost, "The unit cost");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.Cancelled)
                throw new PurchasingException(409, "A received or cancelled order takes no more lines.");
            var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == request.ProductId)
                          ?? throw new PurchasingException(404, "Product not found.");
            if (product.Category == ProductCategory.Single)
                throw new PurchasingException(400, "Purchase orders are for sealed products.");
            // The same product again adds to its line.
            var line = order.Lines.FirstOrDefault(l => l.ProductId == product.Id);
            if (line is null)
            {
                order.Lines.Add(line = new PurchaseOrderLine
                {
                    ProductId = product.Id, NameSnapshot = product.Name, SetCodeSnapshot = product.SetCode, UpcSnapshot = product.Upc,
                    UnitCost = cost, Position = order.Lines.Count == 0 ? 0 : order.Lines.Max(l => l.Position) + 1,
                });
            }
            line.QuantityOrdered = Quantity(line.QuantityOrdered + quantity);
            if (order.Status == PurchaseOrderStatus.PartlyReceived)
                order.Status = PurchasingMath.StatusFromReceipts(order.Lines);
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    public PurchaseOrderDto UpdateLine(int id, int lineId, PurchaseOrderLineUpdateRequest request, SiteAccess access)
    {
        var quantity = Quantity(request.Quantity);
        var cost = Money(request.UnitCost, "The unit cost");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.Cancelled)
                throw new PurchasingException(409, "A received or cancelled order can't be changed.");
            var line = order.Lines.FirstOrDefault(l => l.Id == lineId) ?? throw new PurchasingException(404, "Line not found.");
            if (quantity < line.QuantityReceived)
                throw new PurchasingException(409, $"{line.QuantityReceived} have already arrived: order at least that many.");
            line.QuantityOrdered = quantity;
            line.UnitCost = cost;
            if (order.Status is PurchaseOrderStatus.Ordered or PurchaseOrderStatus.PartlyReceived)
                SetReceivedStatus(order);
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    public PurchaseOrderDto RemoveLine(int id, int lineId, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.Cancelled)
                throw new PurchasingException(409, "A received or cancelled order can't be changed.");
            var line = order.Lines.FirstOrDefault(l => l.Id == lineId) ?? throw new PurchasingException(404, "Line not found.");
            if (line.QuantityReceived > 0)
                throw new PurchasingException(409, "Some of this line has arrived, so it stays on the order.");
            order.Lines.Remove(line);
            ctx.PurchaseOrderLines.Remove(line);
            if (order.Status is PurchaseOrderStatus.Ordered or PurchaseOrderStatus.PartlyReceived && order.Lines.Count > 0)
                SetReceivedStatus(order);
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    /// <summary>Draft → Ordered (sent to the supplier).</summary>
    public PurchaseOrderDto MarkOrdered(int id, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Status != PurchaseOrderStatus.Draft)
                throw new PurchasingException(409, "Only a draft can be marked as ordered.");
            if (order.Lines.Count == 0)
                throw new PurchasingException(409, "Add what you're ordering first.");
            order.Status = PurchaseOrderStatus.Ordered;
            order.OrderedAt = Now;
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    /// <summary>Cancels an order nothing has arrived on.</summary>
    public PurchaseOrderDto Cancel(int id, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Lines.Any(l => l.QuantityReceived > 0))
                throw new PurchasingException(409, "Some of this order has arrived: close it instead.");
            if (order.Status is PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.Received)
                throw new PurchasingException(409, "This order is already finished.");
            order.Status = PurchaseOrderStatus.Cancelled;
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    /// <summary>Marks a partly received order Received: the rest isn't coming.</summary>
    public PurchaseOrderDto Close(int id, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Status != PurchaseOrderStatus.PartlyReceived)
                throw new PurchasingException(409, "Only a partly received order can be closed.");
            order.Status = PurchaseOrderStatus.Received;
            order.ReceivedAt = Now;
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    /// <summary>Deletes a draft or a cancelled order (nothing has arrived on either).</summary>
    public void Delete(int id, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = Load(ctx, id, access, write: true);
            if (order.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Cancelled) || order.Lines.Any(l => l.QuantityReceived > 0))
                throw new PurchasingException(409, "Only a draft or cancelled order can be deleted.");
            ctx.PurchaseOrders.Remove(order);
            ctx.SaveChanges();
        }
    }

    private void SetReceivedStatus(PurchaseOrder order)
    {
        order.Status = PurchasingMath.StatusFromReceipts(order.Lines);
        order.ReceivedAt = order.Status == PurchaseOrderStatus.Received ? order.ReceivedAt ?? Now : null;
    }

    // ── Receiving ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Copies of a line have arrived: they go into a lot at the receiving location (the request's, else the order's)
    /// at their landed cost, with an Acquire movement. A line received into the same location again tops up the lot
    /// its last receipt made there, while that lot is still there at the same cost. A draft becomes Ordered.
    /// </summary>
    /// <exception cref="PurchasingException">404 unknown order / line / UPC; 409 over the quantity ordered without
    /// AllowOver, a finished order, a location that can't take the product; 400 no location.</exception>
    public PurchaseReceiveResultDto Receive(int id, PurchaseReceiveRequest request, SiteAccess access, Purchaser who)
    {
        var quantity = Quantity(request.Quantity);
        int newLotId, lotId, productId, siteId;
        PurchaseReceiveResultDto result;
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var order = Load(ctx, id, access, write: true);
            if (order.Status is PurchaseOrderStatus.Received or PurchaseOrderStatus.Cancelled)
                throw new PurchasingException(409, "This order is finished: nothing more can be received on it.");

            var line = FindLine(ctx, order, request);
            var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == line.ProductId)
                          ?? throw new PurchasingException(409, $"{line.NameSnapshot} has been deleted from Inventory: add it again and order it on a new line.");
            var left = line.QuantityOrdered - line.QuantityReceived;
            if (quantity > left && !request.AllowOver)
                throw new PurchasingException(409, left <= 0
                    ? $"All {line.QuantityOrdered} of {line.NameSnapshot} have arrived already."
                    : $"Only {left} more of {line.NameSnapshot} {(left == 1 ? "is" : "are")} on this order.", "overReceipt");

            var locationId = request.LocationId ?? order.ReceivingLocationId
                             ?? throw new PurchasingException(400, "Pick where the delivery goes.");
            var location = ReceivingLocation(ctx, order.SiteId, locationId);
            if (!access.CanWrite(location.SiteId))
                throw new PurchasingException(403, $"You can't put stock into {location.Name}.");

            string? section;
            try
            {
                section = new LanePlacer(ctx).SectionFor(location.Id, product.Game, null, department: LocationDepartments.Of(product));
            }
            catch (LocationRuleException ex)
            {
                throw new PurchasingException(409, ex.Message);
            }

            var cost = PurchasingMath.LandedUnitCost(line, order.Lines, order.Shipping, order.Fees);
            var now = Now;
            var lot = TopUpLot(ctx, line.Id, location.Id, cost);
            var created = lot is null;
            if (lot is null)
            {
                var supplier = ctx.Suppliers.AsNoTracking().Where(s => s.Id == order.SupplierId).Select(s => s.Name).FirstOrDefault();
                lot = new InventoryLot
                {
                    ProductId = product.Id, Quantity = quantity, UnitCost = cost, LocationId = location.Id, Section = section,
                    AcquisitionDate = now, Source = $"PO #{order.Id}" + (supplier is null ? "" : $" ({supplier})"),
                };
                ctx.Lots.Add(lot);
            }
            else
            {
                lot.Quantity += quantity;
            }
            ctx.SaveChanges();
            ctx.Movements.Add(new InventoryMovement
            {
                ProductId = product.Id, LotId = lot.Id, Type = MovementType.Acquire, Quantity = quantity, UnitValue = cost,
                Timestamp = now, Note = $"Received on purchase order #{order.Id}",
            });
            var receipt = new PurchaseReceipt
            {
                PurchaseOrderId = order.Id, PurchaseOrderLineId = line.Id, LotId = lot.Id, LocationId = location.Id,
                Quantity = quantity, LandedUnitCost = cost, ReceivedAt = now, ReceivedByUserId = who.UserId, ReceivedByName = who.Name,
            };
            ctx.PurchaseReceipts.Add(receipt);

            line.QuantityReceived += quantity;
            if (order.Status == PurchaseOrderStatus.Draft) order.OrderedAt ??= now;
            SetReceivedStatus(order);
            ctx.SaveChanges();
            tx.Commit();

            newLotId = created ? lot.Id : 0;
            (lotId, productId, siteId) = (lot.Id, product.Id, order.SiteId);
            var dto = ToDto(ctx, order, access);
            result = new PurchaseReceiveResultDto(dto, dto.Receipts.First(r => r.Id == receipt.Id));
        }
        if (newLotId != 0) tagRules?.ApplyToNewLots([newLotId]);
        // Customers who pre-ordered this product here get their copies first, in booking order.
        if (preOrders is not null)
            result = result with { PreOrders = preOrders.AllocateReceived(productId, siteId, lotId) };
        return result;
    }

    /// <summary>The line a receipt is for: by id, else by the scanned UPC (the product's, or the one it had when
    /// ordered; first the line still waiting for copies).</summary>
    private static PurchaseOrderLine FindLine(OmniCardDbContext ctx, PurchaseOrder order, PurchaseReceiveRequest request)
    {
        if (request.LineId is int lineId)
            return order.Lines.FirstOrDefault(l => l.Id == lineId) ?? throw new PurchasingException(404, "Line not found.");
        if (string.IsNullOrWhiteSpace(request.Upc))
            throw new PurchasingException(400, "Pick a line or scan a barcode.");
        var key = SealedCatalogService.UpcKey(request.Upc);
        if (key.Length == 0) throw new PurchasingException(400, "That isn't a barcode.");
        var productIds = order.Lines.Select(l => l.ProductId).ToList();
        var upcs = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id) && p.Upc != null)
            .Select(p => new { p.Id, p.Upc }).ToList()
            .ToDictionary(p => p.Id, p => SealedCatalogService.UpcKey(p.Upc!));
        // Also a product's other barcodes and SKU (ProductCodes).
        var byCode = ProductCodes.FindIds(ctx, request.Upc).ToHashSet();
        bool Matches(PurchaseOrderLine l) =>
            upcs.GetValueOrDefault(l.ProductId) == key
            || byCode.Contains(l.ProductId)
            || (l.UpcSnapshot is not null && SealedCatalogService.UpcKey(l.UpcSnapshot) == key);
        var lines = order.Lines.Where(Matches).OrderBy(l => l.QuantityReceived >= l.QuantityOrdered).ThenBy(l => l.Position).ToList();
        return lines.FirstOrDefault()
               ?? throw new PurchasingException(404, $"Nothing on this order has the barcode {request.Upc.Trim()}.");
    }

    /// <summary>The lot this line's last receipt into <paramref name="locationId"/> made, if it's still there at the same cost.</summary>
    private static InventoryLot? TopUpLot(OmniCardDbContext ctx, int lineId, int locationId, decimal cost)
    {
        var lotId = ctx.PurchaseReceipts.AsNoTracking()
            .Where(r => r.PurchaseOrderLineId == lineId && r.LocationId == locationId && r.LotId != null)
            .OrderByDescending(r => r.Id).Select(r => r.LotId).FirstOrDefault();
        if (lotId is not int id) return null;
        var lot = ctx.Lots.FirstOrDefault(l => l.Id == id);
        return lot is { IsMissing: false, IsTraded: false } && lot.LocationId == locationId && lot.UnitCost == cost ? lot : null;
    }

    // ── Reorder points + low stock ───────────────────────────────────────────────────────────────────

    /// <summary>The product's reorder point and stock at each site the caller can read.</summary>
    public IReadOnlyList<ReorderPointDto> ReorderPoints(int productId, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        if (!ctx.Products.Any(p => p.Id == productId)) throw new PurchasingException(404, "Product not found.");
        var sites = ctx.Sites.AsNoTracking().OrderBy(s => s.Id == Site.DefaultSiteId ? 0 : 1).ThenBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToList().Where(s => access.CanRead(s.Id)).ToList();
        var points = ctx.ReorderPoints.AsNoTracking().Where(r => r.ProductId == productId).ToDictionary(r => r.SiteId);
        var suppliers = ctx.Suppliers.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var onHand = OnHand(ctx, [productId]);
        var onOrder = OnOrder(ctx, [productId]);
        return sites.Select(s =>
        {
            var point = points.GetValueOrDefault(s.Id);
            return new ReorderPointDto(s.Id, s.Name, point?.ReorderAt, point?.OrderUpTo, point?.SupplierId,
                point?.SupplierId is int sid ? suppliers.GetValueOrDefault(sid) : null,
                onHand.GetValueOrDefault((productId, s.Id)), onOrder.GetValueOrDefault((productId, s.Id)));
        }).ToList();
    }

    /// <summary>Sets (or with null, removes) a product's reorder point at a site.</summary>
    public IReadOnlyList<ReorderPointDto> SetReorderPoint(int productId, int siteId, ReorderPointRequest? request, SiteAccess access)
    {
        if (!access.CanRead(siteId)) throw new PurchasingException(404, "Site not found.");
        if (!access.CanWrite(siteId)) throw new PurchasingException(403, "You can't change this site's stock levels.");
        if (request is not null)
        {
            if (request.ReorderAt < 0 || request.ReorderAt > MaxQuantity || request.OrderUpTo > MaxQuantity)
                throw new PurchasingException(400, "Enter numbers of copies.");
            if (request.OrderUpTo <= request.ReorderAt)
                throw new PurchasingException(400, "Order up to more than the reorder level.");
        }
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == productId) ?? throw new PurchasingException(404, "Product not found.");
            if (product.Category == ProductCategory.Single)
                throw new PurchasingException(400, "Reorder points are for sealed products.");
            if (!ctx.Sites.Any(s => s.Id == siteId)) throw new PurchasingException(404, "Site not found.");
            if (request?.SupplierId is int sid && !ctx.Suppliers.Any(s => s.Id == sid))
                throw new PurchasingException(400, "Supplier not found.");
            var point = ctx.ReorderPoints.FirstOrDefault(r => r.ProductId == productId && r.SiteId == siteId);
            if (request is null)
            {
                if (point is not null) ctx.ReorderPoints.Remove(point);
            }
            else
            {
                if (point is null) ctx.ReorderPoints.Add(point = new ReorderPoint { ProductId = productId, SiteId = siteId });
                point.ReorderAt = request.ReorderAt;
                point.OrderUpTo = request.OrderUpTo;
                point.SupplierId = request.SupplierId;
            }
            ctx.SaveChanges();
        }
        return ReorderPoints(productId, access);
    }

    /// <summary>Products at or below their reorder level at the sites (null = all), fewest on hand first.</summary>
    public IReadOnlyList<LowStockRowDto> LowStock(IReadOnlyCollection<int>? siteIds, string? game = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        return LowStock(ctx, siteIds, game);
    }

    private static List<LowStockRowDto> LowStock(OmniCardDbContext ctx, IReadOnlyCollection<int>? siteIds, string? game)
    {
        var points = ctx.ReorderPoints.AsNoTracking().ToList()
            .Where(r => siteIds is null || siteIds.Contains(r.SiteId)).ToList();
        if (points.Count == 0) return [];
        var productIds = points.Select(p => p.ProductId).Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);
        var onHand = OnHand(ctx, productIds);
        var onOrder = OnOrder(ctx, productIds);
        var preOrdered = OmniCard.Web.Services.Sales.PreOrderService.PreOrdered(ctx, productIds);
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var suppliers = ctx.Suppliers.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var last = LastPurchases(ctx, productIds);

        return points
            .Where(p => products.TryGetValue(p.ProductId, out var product)
                        && (game is null || string.Equals(product.Game.ToString(), game, StringComparison.OrdinalIgnoreCase)))
            .Select(p =>
            {
                var product = products[p.ProductId];
                // Copies promised to pre-orders aren't there to sell: what's left is what counts.
                var promised = preOrdered.GetValueOrDefault((p.ProductId, p.SiteId));
                var have = onHand.GetValueOrDefault((p.ProductId, p.SiteId)) - promised;
                var coming = onOrder.GetValueOrDefault((p.ProductId, p.SiteId));
                var previous = last.GetValueOrDefault(p.ProductId);
                var supplierId = p.SupplierId ?? previous?.SupplierId;
                return (Have: have, Row: new LowStockRowDto(product.Id, product.Name, product.SetCode, product.Game?.ToString() ?? "",
                    product.Category.ToString(), product.ImageUri, p.SiteId, sites.GetValueOrDefault(p.SiteId) ?? $"#{p.SiteId}",
                    have + promised, coming, p.ReorderAt, p.OrderUpTo, PurchasingMath.Suggested(have, coming, p.OrderUpTo),
                    supplierId, supplierId is int sid ? suppliers.GetValueOrDefault(sid) : null, previous?.UnitCost)
                    { PreOrdered = promised });
            })
            .Where(x => x.Have <= x.Row.ReorderAt)
            .OrderBy(x => x.Have).ThenBy(x => x.Row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Row.SiteName)
            .Select(x => x.Row)
            .ToList();
    }

    /// <summary>
    /// Orders the low products back up: each suggested quantity goes on a draft order for its site and supplier (the
    /// reorder point's, else the one it was last bought from), added to an existing draft for the same site and
    /// supplier, at the last price paid. Products with no supplier are left out and named.
    /// </summary>
    public ReorderResultDto Reorder(ReorderRequest request, SiteAccess access, Purchaser who)
    {
        var siteIds = access.ScopeTo(request.SiteId);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var rows = LowStock(ctx, siteIds, null)
                .Where(r => r.Suggested > 0 && access.CanWrite(r.SiteId)
                            && (request.Picks is null || request.Picks.Any(p => p.ProductId == r.ProductId && p.SiteId == r.SiteId)))
                .ToList();
            var noSupplier = rows.Where(r => r.SupplierId is null).Select(r => r.Name).Distinct().ToList();
            var orderIds = new List<int>();
            var lines = 0;
            var last = LastPurchases(ctx, rows.Select(r => r.ProductId).Distinct().ToList());
            foreach (var group in rows.Where(r => r.SupplierId is not null).GroupBy(r => (r.SiteId, SupplierId: r.SupplierId!.Value)))
            {
                var order = ctx.PurchaseOrders.Include(p => p.Lines)
                                .Where(p => p.SiteId == group.Key.SiteId && p.SupplierId == group.Key.SupplierId && p.Status == PurchaseOrderStatus.Draft)
                                .OrderByDescending(p => p.Id).FirstOrDefault();
                if (order is null)
                {
                    // Deliveries go where this supplier's last order for the site went.
                    var location = ctx.PurchaseOrders.AsNoTracking()
                        .Where(p => p.SiteId == group.Key.SiteId && p.SupplierId == group.Key.SupplierId && p.ReceivingLocationId != null)
                        .OrderByDescending(p => p.Id).Select(p => p.ReceivingLocationId).FirstOrDefault();
                    if (location is int loc && !ctx.StorageContainers.Any(c => c.Id == loc && c.SiteId == group.Key.SiteId))
                        location = null;
                    order = new PurchaseOrder
                    {
                        SiteId = group.Key.SiteId, SupplierId = group.Key.SupplierId, ReceivingLocationId = location,
                        CreatedAt = Now, CreatedByUserId = who.UserId, CreatedByName = who.Name, Notes = "Made by Reorder.",
                    };
                    ctx.PurchaseOrders.Add(order);
                }
                foreach (var row in group)
                {
                    var line = order.Lines.FirstOrDefault(l => l.ProductId == row.ProductId);
                    if (line is null)
                    {
                        var product = ctx.Products.AsNoTracking().First(p => p.Id == row.ProductId);
                        order.Lines.Add(line = new PurchaseOrderLine
                        {
                            ProductId = product.Id, NameSnapshot = product.Name, SetCodeSnapshot = product.SetCode, UpcSnapshot = product.Upc,
                            UnitCost = last.GetValueOrDefault(product.Id)?.UnitCost ?? 0m,
                            Position = order.Lines.Count == 0 ? 0 : order.Lines.Max(l => l.Position) + 1,
                        });
                    }
                    // A draft line already counts as on order, so the suggestion is what's still missing.
                    line.QuantityOrdered += row.Suggested;
                    lines++;
                }
                ctx.SaveChanges();
                orderIds.Add(order.Id);
            }
            tx.Commit();
            return new ReorderResultDto(orderIds.Distinct().ToList(), lines, noSupplier);
        }
    }

    /// <summary>Sealed products for a purchase order line: name or set code containing <paramref name="query"/>, or
    /// a barcode equal to it (leading zeros ignored), by name.</summary>
    public IReadOnlyList<PurchasableProductDto> Products(string? query, string? game, int take = 30)
    {
        using var ctx = dbFactory.CreateDbContext();
        var q = ctx.Products.AsNoTracking().Where(p => p.Category != ProductCategory.Single);
        if (!string.IsNullOrWhiteSpace(game) && Enum.TryParse<OmniCard.Shared.Cards.CardGame>(game, true, out var g))
            q = q.Where(p => p.Game == g || p.Game == null);   // products of no game (supplies…) fit every game
        var text = query?.Trim() ?? "";
        var upc = text.Length >= 8 && text.All(c => char.IsDigit(c) || c is ' ' or '-') ? SealedCatalogService.UpcKey(text) : "";
        if (upc.Length > 0)
        {
            // Barcodes are stored as typed; compare them without leading zeros in memory.
            // A barcode, main or other (leading zeros ignored): ProductCodes.
            var withUpc = ProductCodes.FindIds(ctx, text);
            q = q.Where(p => withUpc.Contains(p.Id));
        }
        else if (text.Length > 0)
            q = q.Where(p => p.Name.Contains(text) || (p.SetCode != null && p.SetCode.Contains(text))
                || p.Sku == text || (p.Brand != null && p.Brand.Contains(text)));
        var products = q.OrderBy(p => p.Name).Take(Math.Clamp(take, 1, 100)).ToList();
        var last = LastPurchases(ctx, products.Select(p => p.Id).ToList());
        return products.Select(p => new PurchasableProductDto(p.Id, p.Name, p.SetCode, p.Game?.ToString() ?? "", p.Category.ToString(),
            p.Upc, p.ImageUri, last.GetValueOrDefault(p.Id)?.UnitCost)).ToList();
    }

    /// <summary>Copies held per (product, site): lots that aren't missing or traded; a lot with no location is at the default site.</summary>
    private static Dictionary<(int ProductId, int SiteId), int> OnHand(OmniCardDbContext ctx, IReadOnlyCollection<int> productIds)
    {
        var siteOf = ctx.StorageContainers.AsNoTracking().Select(c => new { c.Id, c.SiteId }).ToDictionary(c => c.Id, c => c.SiteId);
        return ctx.Lots.AsNoTracking()
            .Where(l => productIds.Contains(l.ProductId) && !l.IsMissing && !l.IsTraded && l.Quantity > 0)
            .Select(l => new { l.ProductId, l.LocationId, l.Quantity }).ToList()
            .GroupBy(l => (l.ProductId, l.LocationId is int loc ? siteOf.GetValueOrDefault(loc, Site.DefaultSiteId) : Site.DefaultSiteId))
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
    }

    /// <summary>Copies still to come per (product, site) on draft, ordered and partly received orders.</summary>
    private static Dictionary<(int ProductId, int SiteId), int> OnOrder(OmniCardDbContext ctx, IReadOnlyCollection<int> productIds) =>
        (from l in ctx.PurchaseOrderLines.AsNoTracking()
         join o in ctx.PurchaseOrders.AsNoTracking() on l.PurchaseOrderId equals o.Id
         where productIds.Contains(l.ProductId) && OpenStatuses.Contains(o.Status) && l.QuantityOrdered > l.QuantityReceived
         select new { l.ProductId, o.SiteId, Left = l.QuantityOrdered - l.QuantityReceived })
        .ToList()
        .GroupBy(x => (x.ProductId, x.SiteId))
        .ToDictionary(g => g.Key, g => g.Sum(x => x.Left));

    private sealed record LastPurchase(int SupplierId, decimal? UnitCost);

    /// <summary>Each product's most recent purchase (not cancelled): who from (drafts count), and the unit cost of the
    /// last order actually placed (a draft's price isn't what was paid; null = never ordered).</summary>
    private static Dictionary<int, LastPurchase> LastPurchases(OmniCardDbContext ctx, IReadOnlyCollection<int> productIds) =>
        (from l in ctx.PurchaseOrderLines.AsNoTracking()
         join o in ctx.PurchaseOrders.AsNoTracking() on l.PurchaseOrderId equals o.Id
         where productIds.Contains(l.ProductId) && o.Status != PurchaseOrderStatus.Cancelled
         select new { l.ProductId, o.SupplierId, l.UnitCost, o.Id, o.CreatedAt, o.Status })
        .ToList()
        .GroupBy(x => x.ProductId)
        .ToDictionary(g => g.Key, g =>
        {
            var newest = g.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToList();
            var placed = newest.FirstOrDefault(x => x.Status != PurchaseOrderStatus.Draft);
            return new LastPurchase(newest[0].SupplierId, placed?.UnitCost);
        });

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private static PurchaseOrderStatus ParseStatus(string status) =>
        Enum.TryParse<PurchaseOrderStatus>(status, ignoreCase: true, out var s) && Enum.IsDefined(s)
            ? s
            : throw new PurchasingException(400, $"Unknown status '{status}'.");

    private static int Quantity(int value) =>
        value is >= 1 and <= MaxQuantity ? value : throw new PurchasingException(400, "Enter a number of copies (1 or more).");

    private static decimal Money(decimal value, string what)
    {
        value = CheckoutMath.Round(value);
        return value is >= 0m and <= MaxMoney ? value : throw new PurchasingException(400, $"{what} is 0 or more.");
    }

    private static string? Text(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        return value.Length > max ? value[..max] : value;
    }
}
