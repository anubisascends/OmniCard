using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Rewards;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Rewards;
using OmniCard.Web.Services.Staff;
using OmniCard.Shared.Security;

namespace OmniCard.Web.Services.Sales;

/// <summary>A counter request that can't be done; <see cref="StatusCode"/> is the HTTP answer.</summary>
public sealed class CheckoutException(int statusCode, string message, string? approval = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    /// <summary>On a 403: the permission a manager could approve for this (see <c>StaffApprovalService</c>).</summary>
    public string? Approval { get; } = approval;

    /// <summary>The JSON body of the refusal.</summary>
    public object Body => Approval is null ? new { error = Message } : new { error = Message, approval = Approval };
}

/// <summary>Who is at the register, and what they may change. <see cref="Approval"/> is the manager's approval the
/// request carried (its <c>Permission</c> is one of the rights above that the cashier has only thanks to it).</summary>
public sealed record Cashier(int? UserId, string Name, bool CanDiscount, bool CanOverridePrice, bool CanGiveLargeDiscount = true,
    StaffApproval? Approval = null)
{
    /// <summary>Who to write in the audit log, with the approver when <paramref name="permission"/> was approved.</summary>
    public AuditActor Actor(string? permission = null) =>
        AuditActor.Of(UserId, Name, permission is not null && Approval?.Permission == permission ? Approval : null);

    public bool Approved(string permission) => Approval?.Permission == permission;
}

/// <summary>
/// Sales ▸ Counter. A cart is a draft <see cref="Order"/> (<see cref="SalesChannel.Counter"/>, status Created, no
/// <see cref="Order.CompletedAt"/>) at the counter's site, so the copies in it are reserved like any open order's
/// and a cart can be parked and picked up again. Lines are priced at the shelf price (a listed copy's listing
/// price, a sealed product's shelf price, else market × the condition percentage); discounts and price changes
/// need their own permission. <see cref="Complete"/> re-checks stock and the total, records the payments (store
/// credit through <see cref="StoreCreditService"/>'s lock) and takes the stock out through
/// <see cref="SaleRecorder"/>, all in one transaction. Totals come from <see cref="CheckoutMath"/>.
/// </summary>
public sealed class CheckoutService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    SellableStockService stock,
    CounterSettingsService settings,
    StoreCreditService storeCredit,
    GiftCardService giftCards,
    IListingService listingService,
    IEbayListingService ebayListingService,
    ILogger<CheckoutService> logger,
    TimeProvider? clock = null,
    RewardService? rewards = null)
{
    /// <summary>Carts left this long are dropped (their copies go back on sale).</summary>
    public static readonly TimeSpan AbandonedAfter = TimeSpan.FromDays(1);
    public const int MaxNoteLength = 200;
    /// <summary>The most an ad-hoc item may be rung up at, per copy (a typo guard, not a business rule).</summary>
    public const decimal MaxAdHocPrice = 100_000m;
    public const int MaxAdHocQuantity = 999;
    public const int MaxAdHocNoteLength = 80;

    private readonly object _lock = new();
    private readonly SaleRecorder _recorder = new(listingService, ebayListingService, logger);
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ── Stock ────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Copies the counter at <paramref name="siteId"/> can sell: in stock there, free to sell, at shelf price.</summary>
    public IReadOnlyList<CounterStockDto> Search(string? query, int siteId, int take = 20)
    {
        var counter = settings.Get();
        return stock.Search(new SellableStockQuery(query, Game: null, SiteIds: [siteId], PreferredSiteId: siteId,
                ListedOnly: false, Take: take, ConditionPercent: counter.ConditionPercent))
            .Select(ToStockDto)
            .ToList();
    }

    /// <summary>
    /// A scanned barcode at the register, matched exactly (never as a name search): a card label link names its lot,
    /// a UPC every lot of the products carrying it at the site. <see cref="CounterBarcodeResultDto.LotId"/> is the lot
    /// to ring up: the first (oldest) with a free copy; null when nothing matched or every copy is taken.
    /// </summary>
    public CounterBarcodeResultDto Barcode(string? code, int siteId)
    {
        var text = (code ?? "").Trim();
        if (text.Length == 0) return new CounterBarcodeResultDto(text, null, []);
        var matches = stock.ByCode(text, siteId, settings.Get().ConditionPercent);
        var pick = matches.Where(s => s.Available > 0).OrderBy(s => s.LotId).FirstOrDefault();
        return new CounterBarcodeResultDto(text, pick?.LotId, matches.Select(ToStockDto).ToList());
    }

    /// <summary>The departments the register can ring ad-hoc items under (active ones, in their order).</summary>
    public IReadOnlyList<CounterDepartmentDto> Departments()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.Departments.AsNoTracking().Where(d => d.IsActive)
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Name).ThenBy(d => d.Id)
            .AsEnumerable()
            .Select(d => new CounterDepartmentDto(d.Id, d.SystemKey, d.Name, d.TaxRatePercent))
            .ToList();
    }

    // ── Carts ────────────────────────────────────────────────────────────────────────────────────────

    public IReadOnlyList<CounterDraftDto> Drafts(int siteId)
    {
        PurgeAbandoned();
        using var ctx = dbFactory.CreateDbContext();
        var counter = settings.Get();
        var walkIn = settings.WalkInCustomerId(ctx);
        var carts = OpenCarts(ctx).Where(o => o.SiteId == siteId).OrderByDescending(o => o.CreatedAt).ToList();
        var ids = carts.Select(o => o.Id).ToList();
        var allLines = ctx.OrderLines.AsNoTracking().Where(l => ids.Contains(l.OrderId)).ToList();
        var lines = allLines.ToLookup(l => l.OrderId);
        var departments = DepartmentsOf(ctx, allLines);
        var customerIds = carts.Select(o => o.CustomerId).Distinct().ToList();
        var names = ctx.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
        return carts.Select(o =>
        {
            var totals = Totals(o, lines[o.Id].ToList(), TaxRuleFor(ctx, o, counter), departments);
            return new CounterDraftDto(o.Id, o.CreatedAt, names.GetValueOrDefault(o.CustomerId, ""), o.CustomerId == walkIn,
                lines[o.Id].Sum(l => l.Quantity), totals.Total, o.Notes, o.CashierName);
        }).ToList();
    }

    public CounterCartDto Create(int siteId, Cashier cashier)
    {
        PurgeAbandoned();
        using var ctx = dbFactory.CreateDbContext();
        if (!ctx.Sites.Any(s => s.Id == siteId))
            throw new CheckoutException(404, "Site not found.");
        var now = Now;
        var order = new Order
        {
            CustomerId = WalkInCustomerId(ctx),
            SiteId = siteId,
            Channel = SalesChannel.Counter,
            Status = OrderStatus.Created,
            StageKey = OrderStatus.Created.ToString().ToLowerInvariant(),
            OrderDate = now,
            CreatedAt = now,
            CashierUserId = cashier.UserId,
            CashierName = cashier.Name,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        return Get(order.Id);
    }

    public CounterCartDto Get(int orderId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var order = ctx.Orders.AsNoTracking().FirstOrDefault(o => o.Id == orderId && o.Channel == SalesChannel.Counter)
                    ?? throw new CheckoutException(404, "Sale not found.");
        return ToDto(ctx, order);
    }

    /// <summary>Puts copies of a lot in the cart (more of a lot already there joins its line) at the shelf price.</summary>
    public CounterCartDto Add(int orderId, int lotId, int quantity, Cashier cashier)
    {
        if (quantity < 1)
            throw new CheckoutException(400, "Quantity must be at least 1.");
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            var item = stock.Find(lotId, settings.Get().ConditionPercent)
                       ?? throw new CheckoutException(404, "That item is no longer in stock.");
            if (item.SiteId != order.SiteId)
                throw new CheckoutException(409, "That copy is kept at another site.");
            if (item.Available < quantity)
                throw new CheckoutException(409, item.Available == 0
                    ? $"Every copy of {item.Name} is already on an order, in a cart or held at the kiosk."
                    : $"Only {item.Available} more of {item.Name} can be sold.");

            var line = ctx.OrderLines.FirstOrDefault(l => l.OrderId == orderId && l.LotId == lotId);
            if (line is not null)
            {
                line.Quantity += quantity;
            }
            else
            {
                var lot = ctx.Lots.AsNoTracking().First(l => l.Id == lotId);
                var product = ctx.Products.AsNoTracking().FirstOrDefault(p => p.Id == lot.ProductId);
                line = OrderLineFactory.For(orderId, lot, product, quantity, item.Price);
                line.ShelfPrice = item.Price;
                line.Taxable = TaxableByDefault(settings.Get().TaxFor(order.SiteId), product?.Category ?? ProductCategory.Single);
                ctx.OrderLines.Add(line);
            }
            ctx.SaveChanges();
            return ToDto(ctx, order);
        }
    }

    /// <summary>Sells a gift card (or tops one up): a line that loads <paramref name="amount"/> onto the card when
    /// the sale completes. <paramref name="code"/> is the scanned or typed number of a card (new or already
    /// sold); null makes a new number. Never taxed or discounted.</summary>
    public CounterCartDto AddGiftCard(int orderId, string? code, decimal amount, Cashier cashier)
    {
        amount = CheckoutMath.Round(amount);
        if (amount <= 0 || amount > GiftCardService.MaxLoad)
            throw new CheckoutException(400, $"A gift card is loaded with more than 0 and at most {GiftCardService.MaxLoad:0}.");
        string normalized;
        if (string.IsNullOrWhiteSpace(code))
            normalized = GiftCards.NewCode();
        else
            normalized = GiftCards.Normalize(code)
                         ?? throw new CheckoutException(400, $"A gift card number is {GiftCard.MinCodeLength}–{GiftCard.MaxCodeLength} letters and digits.");

        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            var card = ctx.GiftCards.FirstOrDefault(g => g.Code == normalized);
            if (card is null)
            {
                card = new GiftCard { Code = normalized, CreatedAt = Now, CreatedByUserId = cashier.UserId, CreatedByName = cashier.Name };
                ctx.GiftCards.Add(card);
                ctx.SaveChanges();
            }
            else if (card.Disabled)
                throw new CheckoutException(409, "That gift card is disabled.");
            if (ctx.OrderLines.Any(l => l.OrderId == orderId && l.GiftCardId == card.Id))
                throw new CheckoutException(409, "That gift card is already in the cart. Change its amount instead.");

            ctx.OrderLines.Add(new OrderLine
            {
                OrderId = orderId,
                GiftCardId = card.Id,
                NameSnapshot = $"Gift card {GiftCards.Masked(card.Code)}",
                Quantity = 1,
                UnitSalePrice = amount,
                ShelfPrice = amount,
                Taxable = false,
            });
            ctx.SaveChanges();
            return ToDto(ctx, order);
        }
    }

    /// <summary>
    /// Rings up an ad-hoc item: <paramref name="quantity"/> × <paramref name="unitPrice"/> under an active department,
    /// with no lot behind it (nothing is reserved or taken out of stock). The price is the cashier's own, so it can
    /// be changed later without the price permission. Taxed at the department's rate; whether it is taxed at all
    /// follows the site's rule for singles (TCG Singles) or for everything else.
    /// </summary>
    public CounterCartDto AddAdHoc(int orderId, CounterAdHocRequest request, Cashier cashier)
    {
        var price = CheckoutMath.Round(request.UnitPrice);
        if (price <= 0m || price > MaxAdHocPrice)
            throw new CheckoutException(400, $"An item's price is more than 0 and at most {MaxAdHocPrice:0}.");
        if (request.Quantity < 1 || request.Quantity > MaxAdHocQuantity)
            throw new CheckoutException(400, $"Ring up 1 to {MaxAdHocQuantity} of an item.");
        var note = request.Note?.Trim();
        if (string.IsNullOrEmpty(note)) note = null;
        else if (note.Length > MaxAdHocNoteLength) note = note[..MaxAdHocNoteLength];

        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            var department = ctx.Departments.AsNoTracking().FirstOrDefault(d => d.Id == request.DepartmentId)
                             ?? throw new CheckoutException(404, "That department no longer exists.");
            if (!department.IsActive)
                throw new CheckoutException(409, $"{department.Name} is archived: pick another department.");
            var tax = settings.Get().TaxFor(order.SiteId);
            ctx.OrderLines.Add(new OrderLine
            {
                OrderId = orderId,
                IsAdHoc = true,
                DepartmentId = department.Id,
                DepartmentNameSnapshot = department.Name,
                NameSnapshot = note is null ? department.Name : $"{department.Name}: {note}",
                Quantity = request.Quantity,
                UnitSalePrice = price,
                ShelfPrice = price,
                Taxable = TaxableByDefault(tax,
                    department.Id == OmniCard.Shared.Inventory.Departments.TcgSinglesId ? ProductCategory.Single : ProductCategory.Other),
            });
            ctx.SaveChanges();
            return ToDto(ctx, order);
        }
    }

    public CounterCartDto UpdateLine(int orderId, int lineId, CounterLineUpdateRequest change, Cashier cashier)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            var line = ctx.OrderLines.FirstOrDefault(l => l.Id == lineId && l.OrderId == orderId)
                       ?? throw new CheckoutException(404, "That line is no longer in the cart.");
            if (line.GiftCardId is not null)
            {
                // A gift card line is the amount being loaded: only that changes.
                if (change.Quantity is > 1 || change.Discount is > 0 || change.Taxable is true)
                    throw new CheckoutException(400, "A gift card line is one card, never taxed or discounted. Change its amount instead.");
                if (change.UnitPrice is decimal load)
                {
                    load = CheckoutMath.Round(load);
                    if (load <= 0 || load > GiftCardService.MaxLoad)
                        throw new CheckoutException(400, $"A gift card is loaded with more than 0 and at most {GiftCardService.MaxLoad:0}.");
                    line.UnitSalePrice = load;
                    line.ShelfPrice = load;
                }
                ctx.SaveChanges();
                return ToDto(ctx, order);
            }

            if (change.Quantity is int quantity && quantity != line.Quantity)
            {
                if (quantity < 1)
                    throw new CheckoutException(400, "Quantity must be at least 1. Remove the line instead.");
                if (line.IsAdHoc && quantity > MaxAdHocQuantity)
                    throw new CheckoutException(400, $"Ring up 1 to {MaxAdHocQuantity} of an item.");
                if (quantity > line.Quantity && line.LotId is int lotId)
                {
                    var free = stock.Available(lotId);
                    if (quantity - line.Quantity > free)
                        throw new CheckoutException(409, free == 0
                            ? $"No more copies of {line.NameSnapshot} are free to sell."
                            : $"Only {free} more of {line.NameSnapshot} can be sold.");
                }
                line.Quantity = quantity;
            }
            if (line.IsAdHoc && change.UnitPrice is decimal typed && typed != line.UnitSalePrice)
            {
                // The cashier typed this price in the first place: changing it is no override.
                typed = CheckoutMath.Round(typed);
                if (typed <= 0m || typed > MaxAdHocPrice)
                    throw new CheckoutException(400, $"An item's price is more than 0 and at most {MaxAdHocPrice:0}.");
                line.UnitSalePrice = typed;
                line.ShelfPrice = typed;
            }
            else if (change.UnitPrice is decimal price && price != line.UnitSalePrice)
            {
                if (price < 0)
                    throw new CheckoutException(400, "A price can't be negative.");
                // A copy with no price yet (no listing, no market price) can be priced by anyone who sells.
                if ((line.ShelfPrice ?? 0m) != 0m && !cashier.CanOverridePrice)
                    throw new CheckoutException(403, "You can't change prices at the counter.", Permissions.SalesCounterPrice);
                var before = line.UnitSalePrice;
                line.UnitSalePrice = CheckoutMath.Round(price);
                line.PriceOverriddenByUserId = cashier.UserId;
                if ((line.ShelfPrice ?? 0m) != 0m)
                    AuditLog.Add(ctx, AuditKinds.PriceOverride, cashier.Actor(Permissions.SalesCounterPrice),
                        $"{line.NameSnapshot}: {before:0.00} → {line.UnitSalePrice:0.00} (shelf {line.ShelfPrice:0.00}) on sale #{order.Id}.",
                        siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId, amount: line.UnitSalePrice,
                        details: new { lineId = line.Id, line.LotId, name = line.NameSnapshot, shelf = line.ShelfPrice, before, after = line.UnitSalePrice },
                        at: Now);
            }
            if (change.Discount is decimal discount && discount != line.DiscountAmount)
            {
                if (discount < 0)
                    throw new CheckoutException(400, "A discount can't be negative.");
                if (!cashier.CanDiscount)
                    throw new CheckoutException(403, "You can't give discounts at the counter.", Permissions.SalesCounterDiscount);
                var before = line.DiscountAmount;
                line.DiscountAmount = Math.Min(CheckoutMath.Round(discount), CheckoutMath.Round(line.Quantity * line.UnitSalePrice));
                if (cashier.Approved(Permissions.SalesCounterDiscount))
                    AuditLog.Add(ctx, AuditKinds.Discount, cashier.Actor(Permissions.SalesCounterDiscount),
                        $"{line.NameSnapshot}: discount {before:0.00} → {line.DiscountAmount:0.00} on sale #{order.Id}.",
                        siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId, amount: line.DiscountAmount,
                        details: new { lineId = line.Id, name = line.NameSnapshot, before, after = line.DiscountAmount }, at: Now);
            }
            if (change.Taxable is bool taxable && taxable != line.Taxable)
            {
                // Taking the tax off a line is a discount by another name.
                if (!taxable && !cashier.CanDiscount)
                    throw new CheckoutException(403, "You can't change the tax at the counter.", Permissions.SalesCounterDiscount);
                line.Taxable = taxable;
                if (!taxable && cashier.Approved(Permissions.SalesCounterDiscount))
                    AuditLog.Add(ctx, AuditKinds.Discount, cashier.Actor(Permissions.SalesCounterDiscount),
                        $"{line.NameSnapshot}: tax taken off on sale #{order.Id}.",
                        siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId,
                        details: new { lineId = line.Id, name = line.NameSnapshot, taxable }, at: Now);
            }
            // A line's discount never exceeds the line.
            line.DiscountAmount = Math.Min(line.DiscountAmount, CheckoutMath.Round(line.Quantity * line.UnitSalePrice));
            ctx.SaveChanges();
            return ToDto(ctx, order);
        }
    }

    public CounterCartDto RemoveLine(int orderId, int lineId)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            var line = ctx.OrderLines.FirstOrDefault(l => l.Id == lineId && l.OrderId == orderId);
            if (line is not null)
            {
                ctx.OrderLines.Remove(line);
                ctx.SaveChanges();
            }
            return ToDto(ctx, order);
        }
    }

    /// <summary>Sells to <paramref name="customerId"/> (null = the walk-in customer). A tax-exempt customer makes
    /// the sale tax-exempt; any other customer clears it.</summary>
    public CounterCartDto SetCustomer(int orderId, int? customerId)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            Customer? customer = null;
            if (customerId is int id)
                customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == id)
                           ?? throw new CheckoutException(404, "Customer not found.");
            order.CustomerId = customer?.Id ?? WalkInCustomerId(ctx);
            order.TaxExempt = customer?.TaxExempt ?? false;
            order.PointsRedeemed = 0; // points on the cart were the other customer's
            ctx.SaveChanges();
            return ToDto(ctx, order);
        }
    }

    public CounterCartDto UpdateCart(int orderId, CounterCartUpdateRequest change, Cashier cashier)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            var discountChanged = change.DiscountPercent != order.CartDiscountPercent
                || (change.DiscountAmount is decimal a && a != order.CartDiscountAmount);
            if ((change.DiscountPercent is not null || change.DiscountAmount is not null) && discountChanged)
            {
                if (!cashier.CanDiscount)
                    throw new CheckoutException(403, "You can't give discounts at the counter.", Permissions.SalesCounterDiscount);
                if (change.DiscountPercent is < 0 or > 100)
                    throw new CheckoutException(400, "A discount percentage is between 0 and 100.");
                if (change.DiscountAmount is < 0)
                    throw new CheckoutException(400, "A discount can't be negative.");
                order.CartDiscountPercent = change.DiscountPercent is decimal pct ? Math.Round(pct, 4) : null;
                order.CartDiscountAmount = change.DiscountPercent is null ? CheckoutMath.Round(change.DiscountAmount ?? 0m) : 0m;
                if (cashier.Approved(Permissions.SalesCounterDiscount))
                    AuditLog.Add(ctx, AuditKinds.Discount, cashier.Actor(Permissions.SalesCounterDiscount),
                        order.CartDiscountPercent is decimal p
                            ? $"Sale #{order.Id}: {p:0.##}% off the cart."
                            : $"Sale #{order.Id}: {order.CartDiscountAmount:0.00} off the cart.",
                        siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId,
                        amount: order.CartDiscountPercent is null ? order.CartDiscountAmount : null,
                        details: new { percent = order.CartDiscountPercent, amount = order.CartDiscountAmount }, at: Now);
            }
            if (change.TaxExempt is bool exempt && exempt != order.TaxExempt)
            {
                // Taking the tax off is a discount by another name (picking a tax-exempt customer isn't);
                // putting it back isn't.
                if (exempt && !cashier.CanDiscount)
                    throw new CheckoutException(403, "You can't change the tax at the counter.", Permissions.SalesCounterDiscount);
                order.TaxExempt = exempt;
                if (exempt && cashier.Approved(Permissions.SalesCounterDiscount))
                    AuditLog.Add(ctx, AuditKinds.Discount, cashier.Actor(Permissions.SalesCounterDiscount),
                        $"Sale #{order.Id}: tax taken off the whole sale.",
                        siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId, details: new { taxExempt = true }, at: Now);
            }
            if (change.Note is string note)
            {
                note = note.Trim();
                order.Notes = note.Length == 0 ? null : note[..Math.Min(note.Length, MaxNoteLength)];
            }
            ctx.SaveChanges();
            return ToDto(ctx, order);
        }
    }

    /// <summary>Puts the customer's reward points on the cart (0 takes them off). Nothing is spent yet: the sale uses as
    /// many of them as its total before tax needs, checked again when it completes.</summary>
    public CounterCartDto SetPoints(int orderId, CounterPointsRequest request)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            if (rewards is null)
                throw new CheckoutException(409, "Reward points can't be used right now.");
            if (request.Credit is < 0)
                throw new CheckoutException(400, "Credit can't be negative.");
            var points = request.Credit is decimal credit ? rewards.PointsFor(credit) : request.Points ?? 0;
            rewards.CheckWanted(ctx, order, points);
            order.PointsRedeemed = points;
            ctx.SaveChanges();
            return ToDto(ctx, order);
        }
    }

    /// <summary>Throws the cart away; its copies go back on sale.</summary>
    public void Discard(int orderId)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var order = OpenCart(ctx, orderId);
            ctx.OrderLines.RemoveRange(ctx.OrderLines.Where(l => l.OrderId == order.Id));
            ctx.Orders.Remove(order);
            ctx.SaveChanges();
        }
    }

    // ── Paying ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Pays for the cart and sells it, in one transaction: the copies must still be free, the total must still be
    /// <see cref="CounterCompleteRequest.ExpectedTotal"/> (409 otherwise, like intake), the payments must cover
    /// it (only cash may be more: the rest is change) and store credit needs a named customer with the balance. Points
    /// on the cart pay first, worth <see cref="CounterCompleteRequest.PointsCredit"/> (409 when that moved), and the
    /// customer earns points on the rest.
    /// The order becomes Completed; its stock goes out through <see cref="SaleRecorder"/>, which also marks
    /// listings sold and ends live eBay listings.
    /// </summary>
    public async Task<CounterCompleteResultDto> Complete(int orderId, CounterCompleteRequest request, Cashier cashier)
    {
        var payments = CounterTenders.Parse(request.Payments);
        if (payments.Any(p => p.Tender == PaymentTender.RewardPoints))
            throw new CheckoutException(400, "Put the reward points on the cart instead of paying with them.");
        RecordedSale sale;
        CounterCompleteResultDto result;
        lock (_lock)
        {
            (sale, result) = storeCredit.Locked(() => giftCards.Locked(() => RewardService.Locked(() => RegisterShiftService.Locked(() =>
                CompleteLocked(orderId, request, payments, cashier)))));
        }
        await _recorder.FinishAsync(sale);
        return result;
    }

    private (RecordedSale, CounterCompleteResultDto) CompleteLocked(int orderId, CounterCompleteRequest request,
        IReadOnlyList<CounterTender> payments, Cashier cashier)
    {
        using var ctx = dbFactory.CreateDbContext();
        using var tx = ctx.Database.BeginTransaction();
        var order = OpenCart(ctx, orderId);
        var lines = ctx.OrderLines.Where(l => l.OrderId == orderId).OrderBy(l => l.Id).ToList();
        if (lines.Count == 0)
            throw new CheckoutException(400, "The cart is empty.");

        // Every copy must still be free: other orders, carts and kiosk holds may have taken some since.
        var reserved = stock.ReservedCopies(ctx);
        var mine = lines.Where(l => l.LotId is not null).GroupBy(l => l.LotId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var lotIds = mine.Keys.ToList();
        var lots = ctx.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionary(l => l.Id);
        var gone = lines.Where(l => l.LotId is int id && (!lots.TryGetValue(id, out var lot) || lot.IsMissing || lot.IsTraded
                                       || lot.Quantity - (reserved.GetValueOrDefault(id) - mine[id]) < mine[id]))
            .Select(l => l.NameSnapshot).Distinct().ToList();
        if (gone.Count > 0)
            throw new CheckoutException(409, $"No longer in stock: {string.Join(", ", gone)}. Remove them from the cart first.");

        // The payments go into the site's open register shift; a site may sell only while it's open.
        var shiftId = RegisterShiftService.Stamp(ctx, order.SiteId);
        if (shiftId is null && settings.Get().RequiresShift(order.SiteId))
            throw new CheckoutException(409, "Open the register before taking payment.");

        var counter = settings.Get();
        var taxRule = TaxRuleFor(ctx, order, counter);
        var departments = DepartmentsOf(ctx, lines);
        var totals = Totals(order, lines, taxRule, departments);
        if (totals.Total != CheckoutMath.Round(request.ExpectedTotal))
            throw new CheckoutException(409, $"The total is now {totals.Total:0.00}. Check the cart and take payment again.");

        // Discounts over the limit need the right (or a manager), and are written down.
        var discountable = lines.Where(l => l.GiftCardId is null).Sum(l => CheckoutMath.Round(l.Quantity * l.UnitSalePrice));
        if (OverLimit(totals.DiscountTotal, discountable, counter.DiscountLimitPercent) is decimal percent)
        {
            if (!cashier.CanGiveLargeDiscount)
                throw new CheckoutException(403,
                    $"The discounts are {percent:0.#}% of this sale, over the {counter.DiscountLimitPercent:0.#}% limit.",
                    Permissions.SalesCounterLargeDiscount);
            AuditLog.Add(ctx, AuditKinds.Discount, cashier.Actor(Permissions.SalesCounterLargeDiscount),
                $"Sale #{order.Id}: {totals.DiscountTotal:0.00} off {discountable:0.00} ({percent:0.#}%, limit {counter.DiscountLimitPercent:0.#}%).",
                siteId: order.SiteId, orderId: order.Id, customerId: order.CustomerId, amount: totals.DiscountTotal,
                details: new { discountable, lineDiscounts = totals.LineDiscounts, cartDiscount = totals.CartDiscount, percent, limit = counter.DiscountLimitPercent },
                at: Now);
        }

        var walkIn = settings.WalkInCustomerId(ctx);
        var now = Now;
        order.Status = OrderStatus.Completed;
        order.StageKey = OrderStatus.Completed.ToString().ToLowerInvariant();
        order.OrderDate = now;
        order.CompletedAt = now;
        order.CashierUserId = cashier.UserId;
        order.CashierName = cashier.Name;
        order.TaxRate = taxRule.Exempt ? 0m : taxRule.RatePercent;
        order.TaxLabel = counter.TaxFor(order.SiteId).Label;
        order.PricesIncludeTax = taxRule.PricesIncludeTax;
        order.TaxTotal = totals.Tax;
        order.DiscountTotal = totals.DiscountTotal;
        for (var i = 0; i < lines.Count; i++)
        {
            lines[i].DiscountAmount = totals.Lines[i].Discount;
            lines[i].CartDiscountShare = totals.Lines[i].CartShare;
        }
        RecordTax(lines, totals, departments);

        // The points on the cart pay first: as many as the total before tax needs, at today's rate.
        var payable = RewardMath.Payable(totals.Total, totals.Tax);
        var wanted = order.PointsRedeemed;
        order.PointsRedeemed = 0;
        var points = wanted > 0 ? rewards?.Preview(ctx, order, lines, payable, wanted) : null;
        var pointsCredit = points?.RedeemCredit ?? 0m;
        if (pointsCredit != CheckoutMath.Round(request.PointsCredit))
            throw new CheckoutException(409, points is not null && points.Balance < wanted
                ? $"The customer only has {Math.Max(0, points.Balance)} points. Check the cart and take payment again."
                : $"The points now pay {pointsCredit:0.00}. Check the cart and take payment again.");
        if (pointsCredit > 0)
            payments = [new CounterTender(PaymentTender.RewardPoints, pointsCredit, null), .. payments];

        var (change, balance) = CounterTenders.Record(ctx, order, totals.Total, payments, walkIn, cashier.UserId, cashier.Name,
            shiftId, $"Counter sale #{order.Id}", now, rewards, payable);
        var paid = payments.Sum(p => p.Amount);

        // Ad-hoc items have no stock to take out: they are sold the moment they're paid for.
        foreach (var line in lines.Where(l => l.IsAdHoc))
            line.StockRecordedAt = now;

        // Gift cards sold in this sale are loaded now that they're paid for.
        foreach (var line in lines.Where(l => l.GiftCardId is not null))
        {
            ctx.GiftCardEntries.Add(GiftCardService.NewEntry(line.GiftCardId!.Value, line.UnitSalePrice,
                $"Sold at the counter (sale #{order.Id})", cashier.UserId, cashier.Name, order.Id));
            line.StockRecordedAt = now;
        }

        var earned = rewards?.Earn(ctx, order, lines, new RewardActor(cashier.UserId, cashier.Name), now);

        var sale = _recorder.TakeOut(ctx, order, lines, now);
        ctx.SaveChanges();
        tx.Commit();
        return (sale, new CounterCompleteResultDto(order.Id, totals.Total, paid, change, balance)
        {
            PointsEarned = earned?.Earned, PointsBalance = earned?.Balance, NewLevel = earned?.NewLevel,
        });
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The discounts as a percentage of what could be discounted, when that is over <paramref name="limit"/>;
    /// null when there is no limit or it isn't passed.</summary>
    public static decimal? OverLimit(decimal discounts, decimal discountable, decimal? limit)
    {
        if (limit is not decimal max || discounts <= 0m || discountable <= 0m) return null;
        var percent = Math.Round(discounts * 100m / discountable, 2);
        return percent > max ? percent : null;
    }

    /// <summary>Drops carts nobody finished within <see cref="AbandonedAfter"/>.</summary>
    public int PurgeAbandoned()
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var cutoff = Now - AbandonedAfter;
            var stale = OpenCarts(ctx, tracked: true).Where(o => o.CreatedAt < cutoff).ToList();
            if (stale.Count == 0) return 0;
            var ids = stale.Select(o => o.Id).ToList();
            ctx.OrderLines.RemoveRange(ctx.OrderLines.Where(l => ids.Contains(l.OrderId) && l.StockRecordedAt == null));
            ctx.Orders.RemoveRange(stale);
            ctx.SaveChanges();
            return stale.Count;
        }
    }

    private static IQueryable<Order> OpenCarts(OmniCardDbContext ctx, bool tracked = false) =>
        (tracked ? ctx.Orders : ctx.Orders.AsNoTracking())
            .Where(o => o.Channel == SalesChannel.Counter && o.Status == OrderStatus.Created && o.CompletedAt == null && !o.IsPreOrder);

    /// <summary>Whether an order is a counter cart that hasn't been paid for (the Orders board leaves these out). A
    /// pre-order waiting to be picked up is a counter order too, but not a cart.</summary>
    public static bool IsOpenCart(Order order) =>
        order.Channel == SalesChannel.Counter && order.Status == OrderStatus.Created && order.CompletedAt is null && !order.IsPreOrder;

    private static Order OpenCart(OmniCardDbContext ctx, int orderId)
    {
        var order = ctx.Orders.FirstOrDefault(o => o.Id == orderId && o.Channel == SalesChannel.Counter && !o.IsPreOrder)
                    ?? throw new CheckoutException(404, "That cart no longer exists.");
        if (!IsOpenCart(order))
            throw new CheckoutException(409, "That sale is already complete.");
        return order;
    }

    /// <summary>The shared walk-in customer (made the first time it's needed).</summary>
    private int WalkInCustomerId(OmniCardDbContext ctx)
    {
        if (settings.WalkInCustomerId(ctx) is int existing)
            return existing;
        var walkIn = new Customer { Name = CounterSettingsService.WalkInName, Notes = "Counter sales to customers who weren't named.", CreatedAt = Now };
        ctx.Customers.Add(walkIn);
        ctx.SaveChanges();
        settings.SetWalkIn(walkIn);
        return walkIn.Id;
    }

    private static bool TaxableByDefault(SiteTaxSettings tax, ProductCategory category) =>
        category == ProductCategory.Single ? tax.TaxSingles : tax.TaxSealed;

    /// <summary>The department each line sells under (an ad-hoc line's own, else its product's).</summary>
    internal static LineDepartments DepartmentsOf(OmniCardDbContext ctx, IEnumerable<OrderLine> lines) =>
        DepartmentLookup.ForLines(ctx, lines);

    /// <summary>A line's own tax rate: its department's, else null (the site's rate). Gift cards are never taxed.</summary>
    internal static decimal? RateOf(OrderLine line, LineDepartments departments) => departments.Of(line)?.TaxRatePercent;

    /// <summary>Writes what each line sold under and the tax it was charged, as the sale completes: a later rename or
    /// rate change never alters it.</summary>
    internal static void RecordTax(IReadOnlyList<OrderLine> lines, CheckoutTotals totals, LineDepartments departments)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            line.TaxRatePercent = totals.Lines[i].RatePercent;
            line.TaxAmount = totals.Lines[i].Tax;
            if (departments.Of(line) is { } d)
            {
                line.DepartmentId = d.Id;
                line.DepartmentNameSnapshot = d.Name;
            }
        }
    }

    private static TaxRule TaxRuleFor(OmniCardDbContext ctx, Order order, CounterSettings counter)
    {
        var tax = counter.TaxFor(order.SiteId);
        return new TaxRule(tax.RatePercent, tax.PricesIncludeTax, order.TaxExempt);
    }

    private static CheckoutTotals Totals(Order order, IReadOnlyList<OrderLine> lines, TaxRule tax,
        LineDepartments departments) =>
        CheckoutMath.Compute(
            lines.Select(l => new CheckoutLineInput(l.Quantity, l.UnitSalePrice, l.DiscountAmount, l.Taxable,
                Discountable: l.GiftCardId is null, RatePercent: RateOf(l, departments))).ToList(),
            new CartDiscount(order.CartDiscountPercent, order.CartDiscountAmount),
            tax);

    /// <summary>A completed sale's totals as they were recorded.</summary>
    private static CheckoutTotals Stored(Order order, IReadOnlyList<OrderLine> lines)
    {
        var shares = OrderTax.LineShares(order, lines);
        var lineTotals = lines.Select(l => new CheckoutLineTotal(
            CheckoutMath.Round(l.Quantity * l.UnitSalePrice), l.DiscountAmount, l.CartDiscountShare, l.NetTotal,
            l.TaxRatePercent ?? (l.Taxable && !order.TaxExempt && l.GiftCardId is null ? order.TaxRate : 0m),
            shares.GetValueOrDefault(l.Id))).ToList();
        return new CheckoutTotals(lineTotals, lineTotals.Sum(t => t.Gross), lineTotals.Sum(t => t.Discount),
            lines.Sum(l => l.CartDiscountShare), lines.Where(l => l.Taxable).Sum(l => l.NetTotal), order.TaxTotal,
            order.GrandTotal(lines) - order.ShippingChargedToBuyer) { TaxGroups = OrderTax.Groups(order, lines) };
    }

    private CounterCartDto ToDto(OmniCardDbContext ctx, Order order)
    {
        var lines = ctx.OrderLines.AsNoTracking().Where(l => l.OrderId == order.Id).OrderBy(l => l.Id).ToList();
        var counter = settings.Get();
        var open = IsOpenCart(order);
        var customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == order.CustomerId);
        var walkIn = order.CustomerId == settings.WalkInCustomerId(ctx);

        // An open cart is priced with today's tax settings; a completed sale shows what it was sold at.
        var taxRule = open
            ? TaxRuleFor(ctx, order, counter)
            : new TaxRule(order.TaxRate, order.PricesIncludeTax, order.TaxExempt);
        var departments = DepartmentsOf(ctx, lines);
        var totals = open ? Totals(order, lines, taxRule, departments) : Stored(order, lines);

        var lotIds = lines.Where(l => l.LotId is not null).Select(l => l.LotId!.Value).Distinct().ToList();
        var places = (from lot in ctx.Lots.AsNoTracking()
                      where lotIds.Contains(lot.Id)
                      join c in ctx.StorageContainers.AsNoTracking() on lot.LocationId equals (int?)c.Id into cj
                      from c in cj.DefaultIfEmpty()
                      select new { lot.Id, lot.Quantity, Location = c == null ? null : c.Name, lot.Section, lot.Page, lot.Slot })
                     .ToDictionary(x => x.Id);
        var productIds = lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var categories = ctx.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionary(p => p.Id, p => p.Category);
        var reserved = open ? stock.ReservedCopies(ctx) : [];
        var cardIds = lines.Where(l => l.GiftCardId is not null).Select(l => l.GiftCardId!.Value).ToList();
        var cardCodes = ctx.GiftCards.AsNoTracking().Where(g => cardIds.Contains(g.Id)).ToDictionary(g => g.Id, g => g.Code);

        var lineDtos = lines.Select((l, i) =>
        {
            var place = l.LotId is int id ? places.GetValueOrDefault(id) : null;
            var category = l.ProductId is int pid && categories.TryGetValue(pid, out var cat) ? cat.ToString()
                : l.GiftCardId is not null ? "GiftCard" : l.IsAdHoc ? "AdHoc" : nameof(ProductCategory.Single);
            // More copies this line could still take: the lot's copies not reserved by anyone (this line's own
            // copies are counted in the reservation, so they're free for it).
            var available = open && place is not null ? Math.Max(0, place.Quantity - reserved.GetValueOrDefault(place.Id)) + l.Quantity : l.Quantity;
            return new CounterLineDto(l.Id, l.LotId, category, l.NameSnapshot, l.SetSnapshot,
                l.ConditionSnapshot, l.LanguageSnapshot, l.IsFoilSnapshot, l.FoilTypeSnapshot, l.Quantity, l.UnitSalePrice,
                l.ShelfPrice is decimal shelf && shelf != 0m && shelf != l.UnitSalePrice, totals.Lines[i].Discount, totals.Lines[i].CartShare,
                totals.Lines[i].Net, l.Taxable, available, place?.Location, place?.Section, place?.Page, place?.Slot)
            {
                GiftCardCode = l.GiftCardId is int card && cardCodes.TryGetValue(card, out var code) ? GiftCards.Format(code) : null,
                Unpriced = (l.ShelfPrice ?? 0m) == 0m,
                Department = open || l.DepartmentNameSnapshot is null
                    ? departments.Of(l)?.Name ?? l.DepartmentNameSnapshot
                    : l.DepartmentNameSnapshot,
                AdHoc = l.IsAdHoc,
                TaxRatePercent = totals.Lines[i].RatePercent,
                Tax = totals.Lines[i].Tax,
            };
        }).ToList();

        decimal? credit = walkIn ? null : StoreCreditService.Balance(ctx, order.CustomerId);
        RewardPreviewDto? points = null;
        if (open && !walkIn && rewards is not null)
        {
            // An open cart's lines don't carry their share of the cart discount yet.
            for (var i = 0; i < lines.Count; i++)
                (lines[i].DiscountAmount, lines[i].CartDiscountShare) = (totals.Lines[i].Discount, totals.Lines[i].CartShare);
            points = rewards.Preview(ctx, order, lines, RewardMath.Payable(totals.Total, totals.Tax), order.PointsRedeemed);
        }
        return new CounterCartDto(order.Id, order.SiteId, open ? "Cart" : order.Status.ToString(), order.CustomerId,
            customer?.Name ?? "", walkIn, credit, customer?.TaxExempt ?? false, order.TaxExempt,
            order.CartDiscountPercent, order.CartDiscountAmount, lineDtos, totals.Subtotal, totals.LineDiscounts,
            totals.CartDiscount, totals.TaxableAmount, totals.Tax, taxRule.Exempt ? 0m : taxRule.RatePercent,
            open ? counter.TaxFor(order.SiteId).Label : order.TaxLabel ?? "", taxRule.PricesIncludeTax, totals.Total,
            order.Notes, order.CashierName, order.CreatedAt, order.CompletedAt)
        {
            TaxGroups = totals.TaxGroups.Select(g => new CounterTaxGroupDto(g.RatePercent, g.Taxable, g.Tax)).ToList(),
            Rewards = points,
        };
    }

    private static CounterStockDto ToStockDto(SellableStock s) => new(
        s.LotId, s.Category.ToString(), s.Name, s.SetName, s.SetCode, s.CollectorNumber, s.Condition, s.Language,
        s.IsFoil, s.FoilType, s.Available, s.Price, s.MarketPrice, s.Listing?.Channel.ToString(), s.LocationName,
        s.Section, s.Page, s.Slot);
}
