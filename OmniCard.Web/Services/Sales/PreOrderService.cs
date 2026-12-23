using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.CardMatching.Sealed;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Rewards;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Rewards;

using OmniCard.Web.Services.Staff;
using OmniCard.Shared.Security;

namespace OmniCard.Web.Services.Sales;

/// <summary>Who is working on pre-orders, and what they may do beyond booking them.</summary>
public sealed record PreOrderClerk(int? UserId, string Name, bool CanOverridePrice, bool CanRefund, StaffApproval? Approval = null);

/// <summary>
/// Sales ▸ Pre-orders: customers reserving sealed product before it arrives. A pre-order is an <see cref="Order"/> with
/// <see cref="Order.IsPreOrder"/> (a counter order for a named customer at one site). Its lines are the products at
/// the price agreed when it was booked; a line without a lot waits for stock. <see cref="Allocate"/> gives waiting
/// lines copies from the site's free stock in booking order (<see cref="Order.OrderDate"/>, then id), splitting a
/// line when a lot covers only part of it, so set-aside copies are reserved like any open order's. It runs when a
/// pre-order is booked or changed, after every purchase order receipt, and on request. Deposits are order payments
/// (<see cref="OrderPaymentService"/>); <see cref="PickUp"/> sells what's set aside at the counter like checkout
/// does. Every write runs under one lock, taken before the store credit, gift card and register locks.
/// </summary>
public sealed class PreOrderService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SellableStockService stock,
    CounterSettingsService settings,
    StoreCreditService storeCredit,
    GiftCardService giftCards,
    IListingService listingService,
    IEbayListingService ebayListingService,
    ILogger<PreOrderService> logger,
    TimeProvider? clock = null,
    RewardService? rewards = null)
{
    public const int MaxQuantity = 10_000;
    public const int MaxNotesLength = 1000;
    public const decimal MaxMoney = 10_000_000m;

    private static readonly PurchaseOrderStatus[] OpenPurchaseStatuses =
        [PurchaseOrderStatus.Draft, PurchaseOrderStatus.Ordered, PurchaseOrderStatus.PartlyReceived];

    private readonly object _lock = new();
    private readonly SaleRecorder _recorder = new(listingService, ebayListingService, logger);
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Pre-orders at <paramref name="siteIds"/> (null = every site). <paramref name="status"/>: <c>open</c> (default:
    /// not picked up or cancelled), <c>ready</c> (open with copies set aside), <c>waiting</c> (open with nothing set
    /// aside), <c>closed</c> (picked up or cancelled, newest first, at most 500) or <c>all</c>.
    /// </summary>
    public IReadOnlyList<PreOrderSummaryDto> List(IReadOnlyCollection<int>? siteIds, string? status, int? customerId = null)
    {
        status = string.IsNullOrWhiteSpace(status) ? "open" : status.Trim().ToLowerInvariant();
        if (status is not ("open" or "ready" or "waiting" or "closed" or "all"))
            throw new CheckoutException(400, $"Unknown status '{status}'.");
        using var ctx = dbFactory.CreateDbContext();
        var query = ctx.Orders.AsNoTracking().Where(o => o.IsPreOrder);
        if (siteIds is not null) query = query.Where(o => siteIds.Contains(o.SiteId));
        if (customerId is int cid) query = query.Where(o => o.CustomerId == cid);
        if (status is "open" or "ready" or "waiting") query = query.Where(o => o.Status == OrderStatus.Created);
        else if (status == "closed") query = query.Where(o => o.Status != OrderStatus.Created);
        var orders = (status is "closed" or "all"
                ? query.OrderByDescending(o => o.CompletedAt ?? o.OrderDate).ThenByDescending(o => o.Id).Take(500)
                : query.OrderBy(o => o.OrderDate).ThenBy(o => o.Id))
            .ToList();

        var ids = orders.Select(o => o.Id).ToList();
        var lines = ctx.OrderLines.AsNoTracking().Where(l => ids.Contains(l.OrderId)).ToList().ToLookup(l => l.OrderId);
        var paid = ctx.OrderPayments.AsNoTracking().Where(p => ids.Contains(p.OrderId))
            .Select(p => new { p.OrderId, p.Amount }).ToList()
            .GroupBy(p => p.OrderId).ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var customerIds = orders.Select(o => o.CustomerId).Distinct().ToList();
        var customers = ctx.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionary(c => c.Id);
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);

        var rows = new List<PreOrderSummaryDto>();
        foreach (var o in orders)
        {
            var own = lines[o.Id].ToList();
            var quantity = own.Sum(l => l.Quantity);
            var setAside = SetAside(o, own);
            if (status == "ready" && setAside == 0) continue;
            if (status == "waiting" && setAside > 0) continue;
            var items = string.Join(", ", own.GroupBy(l => l.ProductId).Select(g => $"{g.First().NameSnapshot} ×{g.Sum(l => l.Quantity)}"));
            var customer = customers.GetValueOrDefault(o.CustomerId);
            rows.Add(new PreOrderSummaryDto(o.Id, o.SiteId, sites.GetValueOrDefault(o.SiteId) ?? $"#{o.SiteId}", o.CustomerId,
                customer?.Name ?? "", customer?.Phone, customer?.Email, o.OrderDate, StatusOf(o, quantity, setAside), items,
                quantity, setAside, CheckoutMath.Round(own.Sum(l => l.NetTotal)), paid.GetValueOrDefault(o.Id),
                o.CustomerToldAt, o.CompletedAt, o.Notes));
        }
        return rows;
    }

    public PreOrderDto Get(int id, SiteAccess access)
    {
        using var ctx = dbFactory.CreateDbContext();
        return ToDto(ctx, Load(ctx, id, access, write: false, tracking: false), access);
    }

    /// <summary>
    /// Demand per product and site from open pre-orders: copies pre-ordered, set aside and waiting, free copies on hand
    /// (nobody's), copies on open purchase orders (and the first expected date), and how many are short.
    /// </summary>
    public IReadOnlyList<PreOrderProductDto> Products(IReadOnlyCollection<int>? siteIds)
    {
        using var ctx = dbFactory.CreateDbContext();
        var open = (from l in ctx.OrderLines.AsNoTracking()
                    join o in ctx.Orders.AsNoTracking() on l.OrderId equals o.Id
                    where o.IsPreOrder && o.Status == OrderStatus.Created && l.ProductId != null && l.StockRecordedAt == null
                    select new { o.Id, o.SiteId, ProductId = l.ProductId!.Value, l.Quantity, l.LotId }).ToList()
            .Where(x => siteIds is null || siteIds.Contains(x.SiteId)).ToList();
        if (open.Count == 0) return [];
        var productIds = open.Select(x => x.ProductId).Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);
        var sites = ctx.Sites.AsNoTracking().ToDictionary(s => s.Id, s => s.Name);
        var free = FreeCopies(ctx, productIds);
        var onOrder = OnOrder(ctx, productIds);

        return open.GroupBy(x => (x.ProductId, x.SiteId))
            .Select(g =>
            {
                var product = products.GetValueOrDefault(g.Key.ProductId);
                var preOrdered = g.Sum(x => x.Quantity);
                var setAside = g.Where(x => x.LotId != null).Sum(x => x.Quantity);
                var waiting = preOrdered - setAside;
                var freeHere = free.Where(f => f.ProductId == g.Key.ProductId && f.SiteId == g.Key.SiteId).Sum(f => f.Free);
                var coming = onOrder.GetValueOrDefault(g.Key);
                return new PreOrderProductDto(g.Key.ProductId, product?.Name ?? $"#{g.Key.ProductId}", product?.SetCode,
                    product?.Game.ToString() ?? "", product?.ImageUri, g.Key.SiteId, sites.GetValueOrDefault(g.Key.SiteId) ?? $"#{g.Key.SiteId}",
                    g.Select(x => x.Id).Distinct().Count(), preOrdered, setAside, waiting, freeHere, coming.Quantity, coming.ExpectedAt,
                    Math.Max(0, waiting - freeHere - coming.Quantity));
            })
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.SiteName)
            .ToList();
    }

    /// <summary>Sealed products to pre-order: name or set code containing <paramref name="query"/>, or a barcode equal
    /// to it (leading zeros ignored), with their shelf price.</summary>
    public IReadOnlyList<PreOrderableProductDto> SearchProducts(string? query, string? game, int take = 30)
    {
        using var ctx = dbFactory.CreateDbContext();
        var q = ctx.Products.AsNoTracking().Where(p => p.Category != ProductCategory.Single);
        if (!string.IsNullOrWhiteSpace(game) && Enum.TryParse<CardGame>(game, true, out var g))
            q = q.Where(p => p.Game == g || p.Game == null);   // products of no game (supplies…) fit every game
        var text = query?.Trim() ?? "";
        var upc = text.Length >= 8 && text.All(c => char.IsDigit(c) || c is ' ' or '-') ? SealedCatalogService.UpcKey(text) : "";
        if (upc.Length > 0)
        {
            // A barcode, main or other (leading zeros ignored): ProductCodes.
            var withUpc = ProductCodes.FindIds(ctx, text);
            q = q.Where(p => withUpc.Contains(p.Id));
        }
        else if (text.Length > 0)
            q = q.Where(p => p.Name.Contains(text) || (p.SetCode != null && p.SetCode.Contains(text))
                || p.Sku == text || (p.Brand != null && p.Brand.Contains(text)));
        return q.OrderBy(p => p.Name).Take(Math.Clamp(take, 1, 100)).ToList()
            .Select(p => new PreOrderableProductDto(p.Id, p.Name, p.SetCode, p.Game?.ToString() ?? "", p.Category.ToString(), p.Upc,
                p.ImageUri, ShelfPrice(p)))
            .ToList();
    }

    // ── Booking and changing ─────────────────────────────────────────────────────────────────────────

    public PreOrderDto Create(PreOrderCreateRequest request, SiteAccess access, PreOrderClerk clerk)
    {
        var siteId = request.SiteId ?? Site.DefaultSiteId;
        if (!access.CanRead(siteId)) throw new CheckoutException(404, "Site not found.");
        if (!access.CanWrite(siteId)) throw new CheckoutException(403, "You can't take pre-orders for this site.");
        var items = (request.Items ?? [])
            .GroupBy(i => i.ProductId)
            .Select(g => new PreOrderItemRequest(g.Key, g.Sum(i => i.Quantity), g.Select(i => i.UnitPrice).FirstOrDefault(p => p is not null)))
            .ToList();
        if (items.Count == 0) throw new CheckoutException(400, "Add what the customer is pre-ordering.");

        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            if (!ctx.Sites.Any(s => s.Id == siteId)) throw new CheckoutException(404, "Site not found.");
            var customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == request.CustomerId)
                           ?? throw new CheckoutException(400, "Pick the customer the pre-order is for.");
            if (customer.Id == settings.WalkInCustomerId(ctx))
                throw new CheckoutException(400, "A pre-order needs a named customer, to call when it's in.");

            var now = Now;
            var order = new Order
            {
                CustomerId = customer.Id, SiteId = siteId, Channel = SalesChannel.Counter, Status = OrderStatus.Created,
                StageKey = OrderStatus.Created.ToString().ToLowerInvariant(), OrderDate = now, CreatedAt = now, IsPreOrder = true,
                TaxExempt = customer.TaxExempt, CashierUserId = clerk.UserId, CashierName = clerk.Name,
                Notes = Text(request.Notes, MaxNotesLength),
            };
            ctx.Orders.Add(order);
            ctx.SaveChanges();
            foreach (var item in items)
                AddProduct(ctx, order, item.ProductId, item.Quantity, item.UnitPrice, clerk);
            ctx.SaveChanges();
            AllocateLocked(ctx, siteId, items.Select(i => i.ProductId).ToList(), preferLotId: null);
            tx.Commit();
            return ToDto(ctx, order, access);
        }
    }

    /// <summary>Sets how many of a product the pre-order is for (0 takes it off; a product not on it yet is added) and,
    /// when given, its price. Fewer copies release waiting ones first, then set-aside ones.</summary>
    public PreOrderDto SetItem(int id, int productId, PreOrderItemUpdateRequest request, SiteAccess access, PreOrderClerk clerk)
    {
        if (request.Quantity is < 0 or > MaxQuantity)
            throw new CheckoutException(400, "Enter a number of copies.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var order = LoadOpen(ctx, id, access);
            var lines = ctx.OrderLines.Where(l => l.OrderId == id).OrderBy(l => l.Id).ToList();
            var mine = lines.Where(l => l.ProductId == productId).ToList();
            if (mine.Count == 0)
            {
                if (request.Quantity == 0) return ToDto(ctx, order, access);
                AddProduct(ctx, order, productId, request.Quantity, request.UnitPrice, clerk);
            }
            else
            {
                if (request.Quantity == 0)
                {
                    if (lines.All(l => l.ProductId == productId))
                        throw new CheckoutException(409, "That's all this pre-order is for: cancel it instead.");
                    ctx.OrderLines.RemoveRange(mine);
                }
                else
                {
                    if (request.UnitPrice is decimal price && price != mine[0].UnitSalePrice)
                    {
                        CheckPrice(price, mine[0].ShelfPrice ?? 0m, clerk);
                        foreach (var line in mine)
                        {
                            line.UnitSalePrice = CheckoutMath.Round(price);
                            line.PriceOverriddenByUserId = clerk.UserId;
                        }
                    }
                    Resize(ctx, mine, request.Quantity);
                }
            }
            ctx.SaveChanges();
            AllocateLocked(ctx, order.SiteId, [productId], preferLotId: null);
            tx.Commit();
            return ToDto(ctx, order, access);
        }
    }

    /// <summary>Notes, and whether the customer was told it's in.</summary>
    public PreOrderDto Update(int id, PreOrderUpdateRequest request, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = LoadOpen(ctx, id, access);
            if (request.Notes is not null) order.Notes = Text(request.Notes, MaxNotesLength);
            if (request.Told is bool told) order.CustomerToldAt = told ? order.CustomerToldAt ?? Now : null;
            ctx.SaveChanges();
            return ToDto(ctx, order, access);
        }
    }

    private void AddProduct(OmniCardDbContext ctx, Order order, int productId, int quantity, decimal? price, PreOrderClerk clerk)
    {
        if (quantity is < 1 or > MaxQuantity) throw new CheckoutException(400, "Enter a number of copies (1 or more).");
        var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == productId)
                      ?? throw new CheckoutException(404, "Product not found.");
        if (product.Category == ProductCategory.Single)
            throw new CheckoutException(400, "Pre-orders are for sealed products.");
        var shelf = ShelfPrice(product) ?? 0m;
        var unit = price ?? shelf;
        if (unit != shelf) CheckPrice(unit, shelf, clerk);
        ctx.OrderLines.Add(new OrderLine
        {
            OrderId = order.Id, ProductId = product.Id, NameSnapshot = product.Name, SetSnapshot = product.SetName,
            IsFoilSnapshot = product.Foil, FoilTypeSnapshot = product.FoilType, Quantity = quantity,
            UnitSalePrice = CheckoutMath.Round(unit), ShelfPrice = shelf,
            PriceOverriddenByUserId = unit != shelf ? clerk.UserId : null,
            Taxable = CheckoutService.TaxableByDefault(settings.Get().TaxFor(order.SiteId), product),
        });
    }

    private static void CheckPrice(decimal price, decimal shelf, PreOrderClerk clerk)
    {
        if (price < 0) throw new CheckoutException(400, "A price can't be negative.");
        if (price > MaxMoney) throw new CheckoutException(400, "That price is too high.");
        // A product with no price yet can be priced by anyone who takes pre-orders.
        if (shelf != 0m && !clerk.CanOverridePrice)
            throw new CheckoutException(403, "You can't change prices: the pre-order takes the shelf price.", Permissions.SalesCounterPrice);
    }

    /// <summary>Grows or shrinks a product's lines to <paramref name="quantity"/>: more copies wait; fewer come off the
    /// waiting line first, then off set-aside lines (the newest first).</summary>
    private static void Resize(OmniCardDbContext ctx, List<OrderLine> lines, int quantity)
    {
        var current = lines.Sum(l => l.Quantity);
        if (quantity > current)
        {
            var waiting = lines.FirstOrDefault(l => l.LotId == null);
            if (waiting is not null) waiting.Quantity += quantity - current;
            else
            {
                var copy = CopyOf(lines[0], quantity - current);
                Release(copy);
                ctx.OrderLines.Add(copy);
            }
            return;
        }
        var less = current - quantity;
        foreach (var line in lines.OrderBy(l => l.LotId == null ? 0 : 1).ThenByDescending(l => l.Id))
        {
            if (less == 0) break;
            var take = Math.Min(less, line.Quantity);
            line.Quantity -= take;
            less -= take;
            if (line.Quantity == 0) ctx.OrderLines.Remove(line);
        }
    }

    // ── Allocation ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Sets aside free stock for waiting pre-orders at the sites the caller can change (or just
    /// <paramref name="siteId"/>), in booking order. Returns what went to whom.</summary>
    public IReadOnlyList<PreOrderAllocationDto> Allocate(int? siteId, SiteAccess access)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var sites = ctx.Orders.AsNoTracking().Where(o => o.IsPreOrder && o.Status == OrderStatus.Created)
                .Select(o => o.SiteId).Distinct().ToList()
                .Where(s => (siteId is null || s == siteId) && access.CanWrite(s)).ToList();
            var result = new List<PreOrderAllocationDto>();
            foreach (var site in sites)
            {
                using var tx = ctx.Database.BeginTransaction();
                result.AddRange(AllocateLocked(ctx, site, null, preferLotId: null));
                tx.Commit();
            }
            return result;
        }
    }

    /// <summary>After copies of <paramref name="productId"/> arrived at <paramref name="siteId"/> (into
    /// <paramref name="lotId"/>, which goes first): sets them aside for waiting pre-orders.</summary>
    public IReadOnlyList<PreOrderAllocationDto> AllocateReceived(int productId, int siteId, int lotId)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var result = AllocateLocked(ctx, siteId, [productId], lotId);
            tx.Commit();
            return result;
        }
    }

    /// <summary>
    /// Releases set-aside copies that are no longer there for the site's open pre-orders (lot gone, missing, traded,
    /// moved to another site, or now short), then gives waiting lines free copies in booking order. Saves; the caller
    /// owns the transaction.
    /// </summary>
    private List<PreOrderAllocationDto> AllocateLocked(OmniCardDbContext ctx, int siteId, IReadOnlyCollection<int>? productIds, int? preferLotId)
    {
        var orders = ctx.Orders.Where(o => o.IsPreOrder && o.Status == OrderStatus.Created && o.SiteId == siteId)
            .OrderBy(o => o.OrderDate).ThenBy(o => o.Id).ToList();
        if (orders.Count == 0) return [];
        var orderIds = orders.Select(o => o.Id).ToList();
        var lines = ctx.OrderLines.Where(l => orderIds.Contains(l.OrderId) && l.ProductId != null && l.StockRecordedAt == null).ToList();
        if (productIds is not null) lines = lines.Where(l => productIds.Contains(l.ProductId!.Value)).ToList();
        if (lines.Count == 0) return [];
        var rank = orders.Select((o, i) => (o.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var wanted = lines.Select(l => l.ProductId!.Value).Distinct().ToList();

        // The site's lots of these products, and what's free on each once pre-orders are left out.
        var siteOf = ctx.StorageContainers.AsNoTracking().Select(c => new { c.Id, c.SiteId }).ToDictionary(c => c.Id, c => c.SiteId);
        var lots = ctx.Lots.AsNoTracking()
            .Where(l => wanted.Contains(l.ProductId) && !l.IsMissing && !l.IsTraded && l.Quantity > 0)
            .ToList()
            .Where(l => (l.LocationId is int loc ? siteOf.GetValueOrDefault(loc, Site.DefaultSiteId) : Site.DefaultSiteId) == siteId)
            .ToDictionary(l => l.Id);
        var reserved = stock.ReservedCopies(ctx);
        var listed = StockAvailability.ExternallyListedCopies(ctx);
        // Copies of each lot pre-orders here hold now (they're part of "reserved").
        var held = lines.Where(l => l.LotId != null).GroupBy(l => l.LotId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var room = new Dictionary<int, int>();
        foreach (var (lotId, lot) in lots)
            room[lotId] = Math.Max(0, lot.Quantity - (reserved.GetValueOrDefault(lotId) - held.GetValueOrDefault(lotId)) - listed.GetValueOrDefault(lotId));

        // 1. Release what can't be kept: the latest bookings give way first.
        foreach (var line in lines.Where(l => l.LotId != null)
                     .OrderByDescending(l => rank[l.OrderId]).ThenByDescending(l => l.Id).ToList())
        {
            var lotId = line.LotId!.Value;
            if (!lots.TryGetValue(lotId, out var lot) || lot.ProductId != line.ProductId)
            {
                Release(line);
                continue;
            }
            var over = held[lotId] - room[lotId];
            if (over <= 0) continue;
            if (over >= line.Quantity)
            {
                held[lotId] -= line.Quantity;
                Release(line);
            }
            else
            {
                // Part of the line stays set aside; the rest waits again.
                line.Quantity -= over;
                held[lotId] -= over;
                var rest = CopyOf(line, over);
                Release(rest);
                ctx.OrderLines.Add(rest);
                lines.Add(rest);
            }
        }

        // 2. Give waiting lines what's free, in booking order, from the preferred lot first, then the oldest.
        var free = lots.Values.ToDictionary(l => l.Id, l => Math.Max(0, room[l.Id] - held.GetValueOrDefault(l.Id)));
        var allocations = new List<(Order Order, OrderLine Line, int Quantity)>();
        var queue = new Queue<OrderLine>(lines.Where(l => l.LotId == null)
            .OrderBy(l => rank[l.OrderId]).ThenBy(l => l.Id));
        while (queue.TryDequeue(out var line))
        {
            var lot = lots.Values
                .Where(l => l.ProductId == line.ProductId && free[l.Id] > 0)
                .OrderBy(l => l.Id == preferLotId ? 0 : 1).ThenBy(l => l.AcquisitionDate).ThenBy(l => l.Id)
                .FirstOrDefault();
            if (lot is null) continue;
            var take = Math.Min(free[lot.Id], line.Quantity);
            if (take < line.Quantity)
            {
                var rest = CopyOf(line, line.Quantity - take);
                ctx.OrderLines.Add(rest);
                line.Quantity = take;
                queue = new Queue<OrderLine>(new[] { rest }.Concat(queue));
            }
            Assign(line, lot);
            free[lot.Id] -= take;
            allocations.Add((orders.First(o => o.Id == line.OrderId), line, take));
        }

        Tidy(ctx, lines);
        ctx.SaveChanges();

        if (allocations.Count == 0) return [];
        var customerIds = allocations.Select(a => a.Order.CustomerId).Distinct().ToList();
        var names = ctx.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
        return allocations
            .GroupBy(a => (a.Order.Id, a.Line.ProductId!.Value))
            .Select(g => new PreOrderAllocationDto(g.Key.Id, names.GetValueOrDefault(g.First().Order.CustomerId) ?? "",
                g.Key.Value, g.First().Line.NameSnapshot, g.Sum(a => a.Quantity)))
            .ToList();
    }

    /// <summary>Joins a product's waiting lines on one order into one, and its lines on the same lot into one.</summary>
    private static void Tidy(OmniCardDbContext ctx, List<OrderLine> lines)
    {
        foreach (var group in lines.Where(l => ctx.Entry(l).State != EntityState.Deleted && l.Quantity > 0)
                     .GroupBy(l => (l.OrderId, l.ProductId, l.LotId)))
        {
            var keep = group.OrderBy(l => l.Id == 0 ? int.MaxValue : l.Id).First();
            foreach (var other in group.Where(l => !ReferenceEquals(l, keep)))
            {
                keep.Quantity += other.Quantity;
                other.Quantity = 0;
                if (ctx.Entry(other).State == EntityState.Added) ctx.Entry(other).State = EntityState.Detached;
                else ctx.OrderLines.Remove(other);
            }
        }
    }

    private static void Assign(OrderLine line, InventoryLot lot)
    {
        line.LotId = lot.Id;
        line.ConditionSnapshot = lot.Condition;
        line.LanguageSnapshot = lot.Language;
        line.UnitCostSnapshot = lot.UnitCost;
        line.LocationIdSnapshot = lot.LocationId;
        line.SectionSnapshot = lot.Section;
        line.PageSnapshot = lot.Page;
        line.SlotSnapshot = lot.Page is null ? null : lot.Slot;
    }

    private static void Release(OrderLine line)
    {
        line.LotId = null;
        line.ConditionSnapshot = null;
        line.LanguageSnapshot = null;
        line.UnitCostSnapshot = null;
        line.LocationIdSnapshot = null;
        line.SectionSnapshot = null;
        line.PageSnapshot = null;
        line.SlotSnapshot = null;
    }

    private static OrderLine CopyOf(OrderLine line, int quantity) => new()
    {
        OrderId = line.OrderId, LotId = line.LotId, ProductId = line.ProductId, NameSnapshot = line.NameSnapshot,
        SetSnapshot = line.SetSnapshot, ConditionSnapshot = line.ConditionSnapshot, IsFoilSnapshot = line.IsFoilSnapshot,
        Quantity = quantity, UnitSalePrice = line.UnitSalePrice, LanguageSnapshot = line.LanguageSnapshot,
        FoilTypeSnapshot = line.FoilTypeSnapshot, UnitCostSnapshot = line.UnitCostSnapshot,
        LocationIdSnapshot = line.LocationIdSnapshot, SectionSnapshot = line.SectionSnapshot,
        PageSnapshot = line.PageSnapshot, SlotSnapshot = line.SlotSnapshot, Taxable = line.Taxable,
        ShelfPrice = line.ShelfPrice, PriceOverriddenByUserId = line.PriceOverriddenByUserId,
    };

    // ── Picking up ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sells what's set aside, like checkout: tax at the site's rate now, the money already paid counts first, the rest
    /// in <see cref="PreOrderPickUpRequest.Payments"/> (cash may be more: change). Copies still waiting move to a new
    /// pre-order with the same booking date, taking any money paid beyond this pickup with them; with nothing waiting,
    /// money paid beyond it is given back. Stock goes out through <see cref="SaleRecorder"/>; the order is Completed.
    /// </summary>
    /// <exception cref="CheckoutException">404 unknown; 409 nothing set aside, the total moved, the register is closed
    /// where it's required, finished; 403 giving money back without the right; 400 payments short.</exception>
    public async Task<PreOrderPickUpResultDto> PickUp(int id, PreOrderPickUpRequest request, SiteAccess access, PreOrderClerk clerk)
    {
        var payments = CounterTenders.Parse(request.Payments);
        if (!Enum.TryParse<PaymentTender>(request.GiveBackTender, ignoreCase: true, out var giveBackTender) || !Enum.IsDefined(giveBackTender))
            throw new CheckoutException(400, $"Unknown payment type '{request.GiveBackTender}'.");
        RecordedSale sale;
        PreOrderPickUpResultDto result;
        lock (_lock)
        {
            (sale, result) = storeCredit.Locked(() => giftCards.Locked(() => RewardService.Locked(() => RegisterShiftService.Locked(() =>
                PickUpLocked(id, request.ExpectedTotal, payments, giveBackTender, access, clerk)))));
        }
        await _recorder.FinishAsync(sale);
        return result;
    }

    private (RecordedSale, PreOrderPickUpResultDto) PickUpLocked(int id, decimal expectedTotal, IReadOnlyList<CounterTender> payments,
        PaymentTender giveBackTender, SiteAccess access, PreOrderClerk clerk)
    {
        using var ctx = dbFactory.CreateDbContext();
        using var tx = ctx.Database.BeginTransaction();
        var order = LoadOpen(ctx, id, access);
        // Copies that went away since they were set aside are released (and others found) first.
        AllocateLocked(ctx, order.SiteId, null, preferLotId: null);

        var lines = ctx.OrderLines.Where(l => l.OrderId == id).OrderBy(l => l.Id).ToList();
        var ready = lines.Where(l => l.LotId != null).ToList();
        var waiting = lines.Where(l => l.LotId == null).ToList();
        if (ready.Count == 0)
            throw new CheckoutException(409, "Nothing is set aside for this pre-order yet.");

        var shiftId = RegisterShiftService.Stamp(ctx, order.SiteId);
        var counter = settings.Get();
        if (shiftId is null && counter.RequiresShift(order.SiteId))
            throw new CheckoutException(409, "Open the register before taking payment.");

        var tax = counter.TaxFor(order.SiteId);
        var untaxed = CheckoutService.UntaxedProducts(ctx, ready);
        foreach (var line in ready) line.Taxable = tax.TaxSealed && !(line.ProductId is int pid && untaxed.Contains(pid));
        var taxRule = new TaxRule(tax.RatePercent, tax.PricesIncludeTax, order.TaxExempt);
        var departments = CheckoutService.DepartmentsOf(ctx, ready);
        var totals = Totals(ready, taxRule, departments);
        if (totals.Total != CheckoutMath.Round(expectedTotal))
            throw new CheckoutException(409, $"The pickup total is now {totals.Total:0.00}. Check it and take payment again.");

        var now = Now;
        var walkIn = settings.WalkInCustomerId(ctx);
        var paid = ctx.OrderPayments.Where(p => p.OrderId == id).Select(p => p.Amount).AsEnumerable().Sum();
        int? restId = null;
        decimal givenBack = 0m;
        var beyond = Math.Max(0m, paid - totals.Total);
        if (waiting.Count > 0)
        {
            // The rest keeps its place in the queue on a pre-order of its own.
            var rest = new Order
            {
                CustomerId = order.CustomerId, SiteId = order.SiteId, Channel = SalesChannel.Counter, Status = OrderStatus.Created,
                StageKey = order.StageKey, OrderDate = order.OrderDate, CreatedAt = now, IsPreOrder = true,
                TaxExempt = order.TaxExempt, CashierUserId = clerk.UserId, CashierName = clerk.Name,
                Notes = Text($"The rest of pre-order #{order.Id}." + (order.Notes is null ? "" : " " + order.Notes), MaxNotesLength),
                CustomerToldAt = null,
            };
            ctx.Orders.Add(rest);
            ctx.SaveChanges();
            restId = rest.Id;
            foreach (var line in waiting) line.OrderId = rest.Id;
            if (beyond > 0)
            {
                ctx.OrderPayments.Add(new OrderPayment
                {
                    OrderId = order.Id, Tender = PaymentTender.Other, Amount = -beyond, Reference = $"Moved to pre-order #{rest.Id}",
                    CreatedAt = now, CreatedByUserId = clerk.UserId, CreatedByName = clerk.Name,
                });
                ctx.OrderPayments.Add(new OrderPayment
                {
                    OrderId = rest.Id, Tender = PaymentTender.Other, Amount = beyond, Reference = $"Moved from pre-order #{order.Id}",
                    CreatedAt = now, CreatedByUserId = clerk.UserId, CreatedByName = clerk.Name,
                });
                paid -= beyond;
            }
        }
        else if (beyond > 0)
        {
            if (!clerk.CanRefund)
                throw new CheckoutException(403, $"{beyond:0.00} more than this costs was paid: someone who can give refunds has to hand it back.",
                    Permissions.SalesCounterRefund);
            CounterTenders.GiveBack(ctx, order, beyond, giveBackTender, null, walkIn, clerk.UserId, clerk.Name, shiftId,
                $"Pre-order #{order.Id}: paid more than it cost", now);
            givenBack = beyond;
            paid -= beyond;
        }

        var due = Math.Max(0m, totals.Total - paid);
        decimal change = 0m;
        decimal? balance = null;
        if (due > 0)
            (change, balance) = CounterTenders.Record(ctx, order, due, payments, walkIn, clerk.UserId, clerk.Name, shiftId,
                $"Pre-order #{order.Id} picked up", now, rewards, RewardMath.Payable(totals.Total, totals.Tax, paid));
        else if (payments.Count > 0)
            throw new CheckoutException(400, "Nothing more is due: it's paid for already.");
        else if (order.CustomerId != walkIn)
            balance = StoreCreditService.Balance(ctx, order.CustomerId);

        order.Status = OrderStatus.Completed;
        order.StageKey = OrderStatus.Completed.ToString().ToLowerInvariant();
        order.CompletedAt = now;
        order.CashierUserId = clerk.UserId;
        order.CashierName = clerk.Name;
        order.TaxRate = taxRule.Exempt ? 0m : taxRule.RatePercent;
        order.TaxLabel = tax.Label;
        order.PricesIncludeTax = taxRule.PricesIncludeTax;
        order.TaxTotal = totals.Tax;
        order.DiscountTotal = 0m;
        CheckoutService.RecordTax(ready, totals, departments);

        var sale = _recorder.TakeOut(ctx, order, ready, now);
        if (sale.Lines.Count != ready.Count)
            throw new CheckoutException(409, "Some set-aside copies are no longer in stock: allocate again and retry.");
        var earned = rewards?.Earn(ctx, order, ready, new RewardActor(clerk.UserId, clerk.Name), now);
        ctx.SaveChanges();
        tx.Commit();
        return (sale, new PreOrderPickUpResultDto(order.Id, totals.Total, payments.Sum(p => p.Amount), change, givenBack, balance, restId)
        {
            PointsEarned = earned?.Earned, PointsBalance = earned?.Balance, NewLevel = earned?.NewLevel,
        });
    }

    // ── Cancelling ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Cancels an open pre-order: its copies go back on sale, <see cref="PreOrderCancelRequest.Refund"/> of what
    /// was paid goes back to the customer, the rest is kept.</summary>
    public PreOrderDto Cancel(int id, PreOrderCancelRequest request, SiteAccess access, PreOrderClerk clerk)
    {
        if (!Enum.TryParse<PaymentTender>(request.Tender, ignoreCase: true, out var tender) || !Enum.IsDefined(tender))
            throw new CheckoutException(400, $"Unknown payment type '{request.Tender}'.");
        var refund = CheckoutMath.Round(request.Refund);
        if (refund < 0) throw new CheckoutException(400, "A refund can't be negative.");
        if (refund > 0 && !clerk.CanRefund)
            throw new CheckoutException(403, "You don't have the right to give money back.", Permissions.SalesCounterRefund);
        lock (_lock)
        {
            return storeCredit.Locked(() => giftCards.Locked(() => RegisterShiftService.Locked(() =>
            {
                using var ctx = dbFactory.CreateDbContext();
                using var tx = ctx.Database.BeginTransaction();
                var order = LoadOpen(ctx, id, access);
                var paid = ctx.OrderPayments.Where(p => p.OrderId == id).Select(p => p.Amount).AsEnumerable().Sum();
                if (refund > paid)
                    throw new CheckoutException(409, $"Only {paid:0.00} was paid on this pre-order.");
                var now = Now;
                if (refund > 0)
                {
                    var shiftId = RegisterShiftService.Stamp(ctx, order.SiteId);
                    if (shiftId is null && tender == PaymentTender.Cash && settings.Get().RequiresShift(order.SiteId))
                        throw new CheckoutException(409, "Open the register before giving cash back.");
                    var reference = string.IsNullOrWhiteSpace(request.Reference) ? null : Text(request.Reference, OrderPayment.MaxReferenceLength);
                    CounterTenders.GiveBack(ctx, order, refund, tender, reference, settings.WalkInCustomerId(ctx), clerk.UserId, clerk.Name,
                        shiftId, $"Pre-order #{order.Id} cancelled", now);
                    AuditLog.Add(ctx, AuditKinds.Refund,
                        AuditActor.Of(clerk.UserId, clerk.Name, clerk.Approval?.Permission == Permissions.SalesCounterRefund ? clerk.Approval : null),
                        $"Pre-order #{order.Id} cancelled: {refund:0.00} back ({tender}) of {paid:0.00} paid.",
                        siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId, amount: refund, reason: request.Reason,
                        details: new { tender = tender.ToString(), refund, paid }, at: now);
                }
                foreach (var line in ctx.OrderLines.Where(l => l.OrderId == id))
                    Release(line);
                order.Status = OrderStatus.Cancelled;
                order.StageKey = OrderStatus.Cancelled.ToString().ToLowerInvariant();
                order.CompletedAt = now;
                var reason = Text(request.Reason, 200);
                var kept = paid - refund;
                var note = "Cancelled" + (reason is null ? "" : $": {reason}") + (kept > 0 ? $" (kept {kept:0.00} of what was paid)" : "") + ".";
                order.Notes = Text(order.Notes is null ? note : order.Notes + "\n" + note, MaxNotesLength);
                ctx.SaveChanges();
                tx.Commit();
                return ToDto(ctx, order, access);
            })));
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    private static Order Load(OmniCardDbContext ctx, int id, SiteAccess access, bool write, bool tracking = true)
    {
        var query = tracking ? ctx.Orders : ctx.Orders.AsNoTracking();
        var order = query.FirstOrDefault(o => o.Id == id && o.IsPreOrder);
        if (order is null || !access.CanRead(order.SiteId))
            throw new CheckoutException(404, "Pre-order not found.");
        if (write && !access.CanWrite(order.SiteId))
            throw new CheckoutException(403, "You can only look at this site's pre-orders.");
        return order;
    }

    private static Order LoadOpen(OmniCardDbContext ctx, int id, SiteAccess access)
    {
        var order = Load(ctx, id, access, write: true);
        if (!order.IsOpenPreOrder)
            throw new CheckoutException(409, order.Status == OrderStatus.Cancelled
                ? "This pre-order was cancelled."
                : "This pre-order has been picked up.");
        return order;
    }

    /// <summary>Copies set aside: lines with a lot while it's open, every copy once picked up, none when cancelled.</summary>
    private static int SetAside(Order order, IEnumerable<OrderLine> lines) => order.Status switch
    {
        OrderStatus.Created => lines.Where(l => l.LotId != null).Sum(l => l.Quantity),
        OrderStatus.Cancelled => 0,
        _ => lines.Sum(l => l.Quantity),
    };

    private static string StatusOf(Order order, int quantity, int setAside) => order.Status switch
    {
        OrderStatus.Cancelled => "Cancelled",
        OrderStatus.Created => setAside == 0 ? "Waiting" : setAside < quantity ? "PartlyReady" : "Ready",
        _ => "PickedUp",
    };

    /// <summary>A sealed product's shelf price: its sell price, else market (null: no price).</summary>
    private static decimal? ShelfPrice(Product product) =>
        product.SellPrice ?? (product.LastMarketPrice is decimal m && m > 0 ? CheckoutMath.Round(m) : null);

    private static CheckoutTotals Totals(IReadOnlyList<OrderLine> lines, TaxRule tax, LineDepartments departments) =>
        CheckoutMath.Compute(lines.Select(l => new CheckoutLineInput(l.Quantity, l.UnitSalePrice, 0m, l.Taxable,
                RatePercent: CheckoutService.RateOf(l, departments))).ToList(),
            CartDiscount.None, tax);

    /// <summary>Free copies per lot of the products (nobody's: not on orders, held or listed elsewhere), with the lot's site.</summary>
    private List<(int ProductId, int SiteId, int Free)> FreeCopies(OmniCardDbContext ctx, IReadOnlyCollection<int> productIds)
    {
        var siteOf = ctx.StorageContainers.AsNoTracking().Select(c => new { c.Id, c.SiteId }).ToDictionary(c => c.Id, c => c.SiteId);
        var reserved = stock.ReservedCopies(ctx);
        var listed = StockAvailability.ExternallyListedCopies(ctx);
        return ctx.Lots.AsNoTracking()
            .Where(l => productIds.Contains(l.ProductId) && !l.IsMissing && !l.IsTraded && l.Quantity > 0)
            .Select(l => new { l.Id, l.ProductId, l.LocationId, l.Quantity }).ToList()
            .Select(l => (l.ProductId,
                l.LocationId is int loc ? siteOf.GetValueOrDefault(loc, Site.DefaultSiteId) : Site.DefaultSiteId,
                Math.Max(0, l.Quantity - reserved.GetValueOrDefault(l.Id) - listed.GetValueOrDefault(l.Id))))
            .ToList();
    }

    /// <summary>Copies still to come per (product, site) on open purchase orders, and the first expected date.</summary>
    private static Dictionary<(int ProductId, int SiteId), (int Quantity, DateTime? ExpectedAt)> OnOrder(OmniCardDbContext ctx, IReadOnlyCollection<int> productIds) =>
        (from l in ctx.PurchaseOrderLines.AsNoTracking()
         join o in ctx.PurchaseOrders.AsNoTracking() on l.PurchaseOrderId equals o.Id
         where productIds.Contains(l.ProductId) && OpenPurchaseStatuses.Contains(o.Status) && l.QuantityOrdered > l.QuantityReceived
         select new { l.ProductId, o.SiteId, Left = l.QuantityOrdered - l.QuantityReceived, o.ExpectedAt })
        .ToList()
        .GroupBy(x => (x.ProductId, x.SiteId))
        .ToDictionary(g => g.Key, g => (g.Sum(x => x.Left), g.Min(x => x.ExpectedAt)));

    /// <summary>Copies on open pre-orders per (product, site), set aside or waiting: promised to customers, so low stock
    /// and Reorder take them off what's on hand.</summary>
    public static Dictionary<(int ProductId, int SiteId), int> PreOrdered(OmniCardDbContext ctx, IReadOnlyCollection<int> productIds) =>
        (from l in ctx.OrderLines.AsNoTracking()
         join o in ctx.Orders.AsNoTracking() on l.OrderId equals o.Id
         where o.IsPreOrder && o.Status == OrderStatus.Created && l.ProductId != null && productIds.Contains(l.ProductId!.Value)
               && l.StockRecordedAt == null
         select new { ProductId = l.ProductId!.Value, o.SiteId, l.Quantity })
        .ToList()
        .GroupBy(x => (x.ProductId, x.SiteId))
        .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

    private PreOrderDto ToDto(OmniCardDbContext ctx, Order order, SiteAccess access)
    {
        var lines = ctx.OrderLines.AsNoTracking().Where(l => l.OrderId == order.Id).OrderBy(l => l.Id).ToList();
        var open = order.IsOpenPreOrder;
        var customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == order.CustomerId);
        var site = ctx.Sites.AsNoTracking().Where(s => s.Id == order.SiteId).Select(s => s.Name).FirstOrDefault() ?? $"#{order.SiteId}";
        var productIds = lines.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var products = ctx.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionary(p => p.Id);
        var onOrder = open ? OnOrder(ctx, productIds) : [];
        var lotIds = lines.Where(l => l.LotId != null).Select(l => l.LotId!.Value).Distinct().ToList();
        var places = (from lot in ctx.Lots.AsNoTracking()
                      where lotIds.Contains(lot.Id)
                      join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                      from c in cj.DefaultIfEmpty()
                      select new { lot.Id, Location = c == null ? null : c.Name, lot.Section })
                     .ToDictionary(x => x.Id);

        var items = lines.GroupBy(l => l.ProductId ?? 0)
            .Select(g =>
            {
                var p = products.GetValueOrDefault(g.Key);
                var quantity = g.Sum(l => l.Quantity);
                var setAside = SetAside(order, g);
                var coming = onOrder.GetValueOrDefault((g.Key, order.SiteId));
                var where = open
                    ? g.Where(l => l.LotId != null).GroupBy(l => l.LotId!.Value)
                        .Select(lg => new PreOrderPlaceDto(lg.Key, lg.Sum(l => l.Quantity),
                            places.GetValueOrDefault(lg.Key)?.Location, places.GetValueOrDefault(lg.Key)?.Section)).ToList()
                    : [];
                return new PreOrderItemDto(g.Key, p?.Name ?? g.First().NameSnapshot, p?.SetCode, p?.Game.ToString(), p?.Category.ToString(),
                    p?.ImageUri, quantity, g.First().UnitSalePrice, setAside, open ? quantity - setAside : 0, where,
                    coming.Quantity, coming.ExpectedAt);
            }).ToList();

        var tax = settings.Get().TaxFor(order.SiteId);
        // An open pre-order is estimated at today's settings: sealed product is taxed by the site, except products
        // marked not taxable.
        var untaxedProducts = open ? CheckoutService.UntaxedProducts(ctx, lines) : [];
        bool TaxedSealed(OrderLine l) => tax.TaxSealed && !(l.ProductId is int pid && untaxedProducts.Contains(pid));
        var taxRule = open ? new TaxRule(tax.RatePercent, tax.PricesIncludeTax, order.TaxExempt)
            : new TaxRule(order.TaxRate, order.PricesIncludeTax, order.TaxExempt);
        var subtotal = CheckoutMath.Round(lines.Sum(l => l.NetTotal));
        var departments = open ? CheckoutService.DepartmentsOf(ctx, lines) : LineDepartments.None;
        decimal taxTotal, total;
        if (open)
        {
            var estimate = Totals(lines.Select(l => { var copy = CopyOf(l, l.Quantity); copy.Taxable = TaxedSealed(l); return copy; }).ToList(), taxRule, departments);
            (taxTotal, total) = (estimate.Tax, estimate.Total);
        }
        else
            (taxTotal, total) = (order.TaxTotal, order.GrandTotal(lines));

        var payments = ctx.OrderPayments.AsNoTracking().Where(p => p.OrderId == order.Id).OrderBy(p => p.Id).ToList();
        var paid = payments.Sum(p => p.Amount);

        PreOrderPickUpDto? pickUp = null;
        var ready = lines.Where(l => l.LotId != null).ToList();
        if (open && ready.Count > 0)
        {
            var readyTotals = Totals(ready.Select(l => { var copy = CopyOf(l, l.Quantity); copy.Taxable = TaxedSealed(l); return copy; }).ToList(), taxRule, departments);
            var partial = ready.Count < lines.Count;
            var beyond = Math.Max(0m, paid - readyTotals.Total);
            pickUp = new PreOrderPickUpDto(ready.Sum(l => l.Quantity), readyTotals.Subtotal, readyTotals.Tax, readyTotals.Total,
                Math.Max(0m, readyTotals.Total - paid), partial ? beyond : 0m, partial ? 0m : beyond, partial);
        }

        var points = pickUp is null ? null : rewards?.Preview(ctx, order, ready, RewardMath.Payable(pickUp.Total, pickUp.Tax, paid), wanted: 0);
        decimal? credit = customer is null ? null : StoreCreditService.Balance(ctx, customer.Id);
        var quantityAll = lines.Sum(l => l.Quantity);
        return new PreOrderDto(order.Id, order.SiteId, site, order.CustomerId, customer?.Name ?? "", customer?.Phone, customer?.Email,
            credit, order.OrderDate, StatusOf(order, quantityAll, SetAside(order, lines)), items, subtotal, taxTotal, total,
            tax.Label, taxRule.PricesIncludeTax, order.TaxExempt, paid, open ? Math.Max(0m, subtotal - paid) : 0m,
            PaymentDtos.From(payments),
            pickUp, order.CustomerToldAt, order.CreatedAt, order.CompletedAt, order.Notes, access.CanWrite(order.SiteId))
        {
            Rewards = points,
        };
    }

    private static string? Text(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        return value.Length > max ? value[..max] : value;
    }
}
