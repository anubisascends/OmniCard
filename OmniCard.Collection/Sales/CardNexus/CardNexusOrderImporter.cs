using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;

namespace OmniCard.Collection.Sales.CardNexus;

/// <summary>What one import did. <see cref="Failed"/> names the orders that couldn't be saved: they have to be read again.</summary>
public sealed record CardNexusImportResult(int Created, int Updated, int Cancelled, int UnlinkedCopies, IReadOnlyList<string> Failed)
{
    public static readonly CardNexusImportResult Empty = new(0, 0, 0, 0, []);

    public static CardNexusImportResult operator +(CardNexusImportResult a, CardNexusImportResult b) =>
        new(a.Created + b.Created, a.Updated + b.Updated, a.Cancelled + b.Cancelled, a.UnlinkedCopies + b.UnlinkedCopies, [.. a.Failed, .. b.Failed]);
}

/// <summary>
/// Brings CardNexus sales into OmniCard, idempotently: a <see cref="CardNexusOrder"/> row per order number keeps CardNexus's
/// details, and the first time a sale is seen (unless it was cancelled already) it becomes an OmniCard <see cref="Order"/>:
/// channel CardNexus, Created (paid, to ship), the buyer's customer, and a line for each copy it sold that OmniCard holds.
/// Open lines reserve their copies like any open order; the stock goes out when the order ships. Later reads refresh the
/// details, cancel an unshipped order CardNexus cancelled, and tell staff about requests, disputes and refunds.
/// </summary>
public sealed class CardNexusOrderImporter(IDbContextFactory<OmniCardDbContext> factory, ILogger<CardNexusOrderImporter> logger)
{
    public static string OrderLink(int orderId) => $"/sales/orders?order={orderId}";

    /// <param name="accountSiteId">The site whose own account the sales are on; null = the store's account.</param>
    public CardNexusImportResult Apply(IEnumerable<CardNexusSale> sales, int? accountSiteId, DateTime now)
    {
        var result = CardNexusImportResult.Empty;
        foreach (var sale in sales.OrderBy(s => s.PlacedAt))
        {
            try
            {
                result += ApplyOne(sale, accountSiteId, now);
            }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "CardNexus order {OrderNumber} couldn't be saved; the next sync reads it again", sale.OrderNumber);
                result += CardNexusImportResult.Empty with { Failed = [sale.OrderNumber] };
            }
        }
        return result;
    }

    private CardNexusImportResult ApplyOne(CardNexusSale s, int? accountSiteId, DateTime now)
    {
        using var ctx = factory.CreateDbContext();
        using var tx = ctx.Database.BeginTransaction();

        var row = ctx.CardNexusOrders.Include(o => o.Lines).FirstOrDefault(o => o.OrderNumber == s.OrderNumber);
        // An older copy (a slow answer overtaken by another): what we have is newer.
        if (row is not null && s.UpdatedAt < row.UpdatedAt) return CardNexusImportResult.Empty;
        // Before the row takes this sale's contact address: the customer is matched against earlier ones.
        var customer = CardNexusCustomerMatcher.FindOrCreate(ctx, s);

        var isNew = row is null;
        if (row is null)
        {
            row = new CardNexusOrder { OrderNumber = s.OrderNumber, FirstSeenAt = now };
            row.Lines.AddRange(s.Items.Select(LineOf)); // what was sold never changes
            ctx.CardNexusOrders.Add(row);
        }
        var before = (row.Status, Shipping: ShippingIncome(row), Note: ShipByNote(row), row.TrackingNumber, row.Carrier);
        CopyFields(row, s, now);
        row.AccountSiteId = accountSiteId;
        ctx.SaveChanges();

        var result = CardNexusImportResult.Empty;
        if (row.OrderCreatedAt is null)
        {
            if (CardNexusSaleStatus.IsCancelled(s.Status))
                row.CancelHandled = true; // cancelled before we saw it: nothing to make or undo
            else
            {
                var (order, unlinked) = CreateOrder(ctx, row, customer, accountSiteId, now);
                NotifyStatus(ctx, row, order, null, now);
                result = result with { Created = 1, UnlinkedCopies = unlinked };
            }
        }
        else if (row.OrderId is int orderId && ctx.Orders.FirstOrDefault(o => o.Id == orderId) is { } order)
        {
            if (UpdateOrder(ctx, row, order, before.Shipping, before.Note, now)) result = result with { Cancelled = 1 };
            FollowTracking(row, order, before.TrackingNumber, before.Carrier);
            NotifyStatus(ctx, row, order, before.Status, now);
        }
        if (!isNew && result.Created == 0) result = result with { Updated = 1 };

        ctx.SaveChanges();
        tx.Commit();
        return result;
    }

    private static CardNexusOrderLine LineOf(CardNexusSaleItem i) => new()
    {
        ProductName = Cut(i.ProductName, 300) ?? "",
        Condition = Cut(i.Condition, 20),
        Language = Cut(i.Language, 20),
        Finish = Cut(i.Finish, 60),
        Quantity = i.Quantity,
        UnitPrice = i.UnitPrice.Amount,
        InventoryId = Cut(i.InventoryId, 100),
        CustomId = Cut(i.CustomId, 200),
        UnlinkedQuantity = i.Quantity,
    };

    private static void CopyFields(CardNexusOrder row, CardNexusSale s, DateTime now)
    {
        row.Status = Cut(s.Status, 40)!;
        row.PlacedAt = s.PlacedAt;
        row.UpdatedAt = s.UpdatedAt;
        row.ShippedAt = s.ShippedAt;
        row.DeliveredAt = s.DeliveredAt;
        row.CompletedAt = s.CompletedAt;
        row.ShipBy = s.ShipBy;
        row.ShipsOn = s.ShipsOn;
        row.ShippingManagedByCardNexus = s.ShippingManagedByCardNexus;
        row.ShippingService = Cut(s.ShippingService, 20);
        row.UntrackedCloseAt = s.UntrackedCloseAt;
        row.BuyerUsername = Cut(s.Buyer.Username.Trim(), 200)!;
        row.BuyerCountry = Cut(s.Buyer.Country, 2);
        row.BuyerContactEmail = Cut(s.BuyerContactEmail, 320);
        if (s.ShippingAddress is { } a)
        {
            row.ShipToName = Cut(a.RecipientName, 256);
            row.ShipToAddress = Cut(AddressText(a), 1000);
        }
        row.ImportVatScheme = Cut(s.ImportVat?.Scheme, 20);
        row.ImportVatNumber = Cut(s.ImportVat?.Number, 64);
        row.Currency = Cut(s.Currency, 3)!;
        row.Subtotal = s.Subtotal.Amount;
        row.ShippingAmount = s.ShippingAmount.Amount;
        row.SellerFeePercent = s.SellerFee?.Percentage ?? 0m;
        row.SellerFee = s.SellerFee?.Amount.Amount ?? 0m;
        row.PayoutAmount = s.Payout?.Amount?.Amount;
        row.PayoutEligibleAt = s.Payout?.EligibleAt;
        row.PaidOutAt = s.Payout?.PaidOutAt;
        row.Refunded = s.Refunded?.Amount ?? 0m;
        row.WebUrl = Link(s.WebUrl, 500);
        row.LabelState = Cut(s.LabelState, 20);
        // Left out of the list, like the cancellation.
        if (s.Shipping is { } p)
        {
            row.TrackingNumber = Cut(Blank(p.TrackingNumber), 100);
            row.Carrier = Cut(Blank(p.Carrier), 100);
            row.TrackingUrl = Link(p.TrackingUrl, 2048);
            row.TrackingStatus = Cut(Blank(p.Status), 100);
        }
        // The list leaves the cancellation out: that doesn't mean there is none.
        if (s.Cancellation is { } c)
        {
            row.CancelReason = Cut(string.IsNullOrWhiteSpace(c.ReasonText) ? c.Reason : c.ReasonText, 500);
            row.CancelAutoAcceptAt = c.AutoAcceptAt;
        }
        if (s.Status != CardNexusSaleStatus.CancellationRequested) row.CancelAutoAcceptAt = null;
        row.MissingSince = null;
        row.LastSyncedAt = now;
    }

    /// <summary>It becomes a link: nothing but a web page.</summary>
    private static string? Link(string? url, int max) =>
        url?.Length <= max && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : null;

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>The order's tracking number and carrier follow CardNexus's, unless someone typed their own.</summary>
    public static void FollowTracking(CardNexusOrder row, Order order, string? previousNumber, string? previousCarrier)
    {
        if (row.TrackingNumber is not null && (string.IsNullOrWhiteSpace(order.TrackingNumber) || order.TrackingNumber == previousNumber))
            order.TrackingNumber = row.TrackingNumber;
        if (row.Carrier is not null && (string.IsNullOrWhiteSpace(order.Carrier) || order.Carrier == previousCarrier))
            order.Carrier = row.Carrier;
    }

    /// <summary>A pre-order's new dates, as CardNexus answered them; the deadline in the order's notes follows.</summary>
    public static void MoveShipDate(CardNexusOrder row, Order? order, DateOnly? shipsOn, DateTime? shipBy)
    {
        var note = ShipByNote(row);
        row.ShipsOn = shipsOn ?? row.ShipsOn;
        row.ShipBy = shipBy ?? row.ShipBy;
        if (order is not null && note is not null && order.Notes == note) order.Notes = ShipByNote(row);
    }

    private static string AddressText(CardNexusAddress a)
    {
        var city = string.Join(" ", new[] { a.City, a.State, a.PostalCode }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.Join("\n", new[] { a.Line1, a.Line2, city, a.CountryCode }.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>What the seller gets for shipping, as the order counts it: nothing when the buyer paid CardNexus for it.</summary>
    private static decimal ShippingIncome(CardNexusOrder row) => row.ShippingManagedByCardNexus ? 0m : row.ToStore(row.ShippingAmount);

    /// <summary>Gives a sale its exchange rate and turns the amounts of its order into the store's currency. Ones somebody
    /// typed stay: those are in it already.</summary>
    public static void Convert(CardNexusOrder row, Order? order, IReadOnlyCollection<OrderLine> lines, decimal rate)
    {
        var shipping = ShippingIncome(row);
        row.ExchangeRate = rate;
        if (order is null) return;
        if (order.ShippingChargedToBuyer == shipping) order.ShippingChargedToBuyer = ShippingIncome(row);
        if (order.MarketplaceFees == row.FeesApplied) order.MarketplaceFees = row.FeesApplied = row.ToStore(row.SellerFee);
        if (order.ImportedProductValue == row.Subtotal) order.ImportedProductValue = row.ToStore(row.Subtotal);
        foreach (var sold in row.Lines)
            if (lines.FirstOrDefault(l => l.Id == sold.OrderLineId) is { } line && line.UnitSalePrice == sold.UnitPrice)
                line.UnitSalePrice = row.ToStore(sold.UnitPrice);
    }

    private static string? ShipByNote(CardNexusOrder row) => row.ShipBy is DateTime shipBy
        ? $"CardNexus: ship by {shipBy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
        : null;

    /// <summary>Makes the OmniCard order for a newly seen sale. Returns it and the copies no lot was found for.</summary>
    private static (Order Order, int Unlinked) CreateOrder(OmniCardDbContext ctx, CardNexusOrder row, Customer customer, int? accountSiteId, DateTime now)
    {
        var wanted = row.Lines.Select(l => CardNexusCustomId.LotId(l.CustomId)).ToList();
        var lotIds = wanted.OfType<int>().Distinct().ToList();
        var lots = ctx.Lots.Include(l => l.Product)
            .Where(l => lotIds.Contains(l.Id) && !l.IsMissing && !l.IsTraded)
            .ToDictionary(l => l.Id);
        var committed = StockAvailability.CommittedCopies(ctx, lots.Keys.ToList());

        var locationId = wanted.OfType<int>().Where(lots.ContainsKey).Select(id => lots[id].LocationId).FirstOrDefault(l => l is not null);
        var siteId = accountSiteId
            ?? (locationId is int location ? ctx.StorageContainers.Where(c => c.Id == location).Select(c => (int?)c.SiteId).FirstOrDefault() : null)
            ?? Site.DefaultSiteId;

        var order = new Order
        {
            CustomerId = customer.Id,
            Channel = SalesChannel.CardNexus,
            OrderNumber = row.OrderNumber,
            OrderDate = row.PlacedAt,
            Status = OrderStatus.Created,
            SiteId = siteId,
            ShippingChargedToBuyer = ShippingIncome(row),
            MarketplaceFees = row.ToStore(row.SellerFee),
            Notes = ShipByNote(row),
            TrackingNumber = row.TrackingNumber,
            Carrier = row.Carrier,
            CreatedAt = now,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();
        CountCopies(ctx, row, sold: true);

        var linked = new List<(CardNexusOrderLine Sold, OrderLine Line)>();
        for (var i = 0; i < row.Lines.Count; i++)
        {
            var sold = row.Lines[i];
            if (wanted[i] is not int lotId || !lots.TryGetValue(lotId, out var lot)) continue;
            sold.LotId = lot.Id;
            var take = Math.Min(sold.Quantity, Math.Max(0, lot.Quantity - committed.GetValueOrDefault(lot.Id)));
            if (take == 0) continue;
            committed[lot.Id] = committed.GetValueOrDefault(lot.Id) + take;
            sold.UnlinkedQuantity = sold.Quantity - take;
            var line = OrderLineFactory.For(order.Id, lot, lot.Product, take, sold.UnitPrice);
            line.Taxable = false; // tax is between CardNexus and the buyer
            ctx.OrderLines.Add(line);
            linked.Add((sold, line));
        }
        // Nothing OmniCard holds: a line-less order whose value reports count, like an imported TCGplayer one.
        if (linked.Count == 0)
        {
            order.ImportedItemCount = row.Lines.Sum(l => l.Quantity);
            order.ImportedProductValue = row.Subtotal;
        }
        row.OrderId = order.Id;
        row.OrderCreatedAt = now;
        row.FeesApplied = order.MarketplaceFees;
        ctx.SaveChanges();
        foreach (var (sold, line) in linked) sold.OrderLineId = line.Id;

        Notify(ctx, NotificationKinds.CardNexusOrderReceived, order, now, new
        {
            orderNumber = row.OrderNumber,
            buyer = customer.Name,
            total = row.Subtotal + row.ShippingAmount,
            currency = row.Currency,
            items = row.Lines.Sum(l => l.Quantity),
            shipBy = row.ShipBy,
        });
        var unlinked = row.Lines.Sum(l => l.UnlinkedQuantity);
        if (unlinked > 0)
            Notify(ctx, NotificationKinds.CardNexusUnlinked, order, now, new { orderNumber = row.OrderNumber, count = unlinked }, warning: true);
        return (order, unlinked);
    }

    /// <summary>CardNexus took the copies it sold off its own lines, or put them back: the listings' last synced quantity
    /// follows in the same transaction as the order that reserves them, so the stock sync sees no difference to send.</summary>
    private static void CountCopies(OmniCardDbContext ctx, CardNexusOrder row, bool sold)
    {
        foreach (var line in row.Lines)
        {
            if (CardNexusCustomId.LotId(line.CustomId) is not int lotId) continue;
            var quantity = line.Quantity;
            var listing = ctx.CardNexusListings.Where(l => l.LotId == lotId);
            if (sold)
            {
                // Its copies were already missing when the line was last read: reading it again is the only way to be sure.
                listing.Where(l => l.SettleUntil != null).ExecuteUpdate(s => s
                    .SetProperty(l => l.SettleUntil, (DateTime?)null).SetProperty(l => l.NeedsCheck, true));
                listing.ExecuteUpdate(s => s.SetProperty(l => l.LastSyncedQuantity, l => l.LastSyncedQuantity - quantity));
                listing.Where(l => l.LastSyncedQuantity < 0).ExecuteUpdate(s => s.SetProperty(l => l.NeedsCheck, true));
            }
            else
                // Without a line there is nothing it could have been put back on.
                listing.Where(l => l.InventoryLineId != null)
                    .ExecuteUpdate(s => s.SetProperty(l => l.LastSyncedQuantity, l => l.LastSyncedQuantity + quantity));
        }
    }

    /// <summary>A later look at an order already made: a cancellation, refunds, money or a deadline that changed. Returns
    /// whether this cancelled the OmniCard order.</summary>
    private static bool UpdateOrder(OmniCardDbContext ctx, CardNexusOrder row, Order order, decimal previousShipping, string? previousNote, DateTime now)
    {
        var cancelled = false;
        if (CardNexusSaleStatus.IsCancelled(row.Status) && !row.CancelHandled)
        {
            row.CancelHandled = true;
            row.RefundNotified = row.Refunded; // a cancellation's refund needs no notice of its own
            CountCopies(ctx, row, sold: false);
            var stockOut = ctx.OrderLines.Any(l => l.OrderId == order.Id && l.StockRecordedAt != null);
            if (order.Status is OrderStatus.Created or OrderStatus.Packed && !stockOut)
            {
                order.Status = OrderStatus.Cancelled;
                order.StageKey = null;
                cancelled = true;
                Notify(ctx, NotificationKinds.CardNexusOrderCancelled, order, now, new { orderNumber = row.OrderNumber });
            }
            else if (order.Status != OrderStatus.Cancelled)
            {
                Notify(ctx, NotificationKinds.CardNexusOrderCancelledAfterShip, order, now, new { orderNumber = row.OrderNumber }, warning: true);
            }
        }
        else if (row.Refunded > row.RefundNotified)
        {
            row.RefundNotified = row.Refunded;
            Notify(ctx, NotificationKinds.CardNexusRefund, order, now,
                new { orderNumber = row.OrderNumber, amount = row.Refunded, currency = row.Currency }, warning: true);
        }

        // These follow CardNexus, unless someone typed their own.
        if (order.ShippingChargedToBuyer == previousShipping) order.ShippingChargedToBuyer = ShippingIncome(row);
        if (order.MarketplaceFees == row.FeesApplied) order.MarketplaceFees = row.FeesApplied = row.ToStore(row.SellerFee);
        // The deadline goes once the order ships; the note then stays as it was.
        if (previousNote is not null && order.Notes == previousNote && ShipByNote(row) is { } note) order.Notes = note;
        return cancelled;
    }

    /// <summary>Tells staff when the sale has just become one that needs an answer.</summary>
    private static void NotifyStatus(OmniCardDbContext ctx, CardNexusOrder row, Order order, string? previousStatus, DateTime now)
    {
        if (row.Status == previousStatus) return;
        var kind = row.Status switch
        {
            CardNexusSaleStatus.CancellationRequested => NotificationKinds.CardNexusCancellationRequested,
            CardNexusSaleStatus.DisputeOpen => NotificationKinds.CardNexusDisputeOpened,
            _ => null,
        };
        if (kind is not null) Notify(ctx, kind, order, now, new { orderNumber = row.OrderNumber }, warning: true);
    }

    private static void Notify(OmniCardDbContext ctx, string kind, Order order, DateTime now, object args, bool warning = false) =>
        Notifier.Add(ctx, kind, args, OrderLink(order.Id), Permissions.SalesOrdersView, order.SiteId, warning, now);

    private static string? Cut(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
