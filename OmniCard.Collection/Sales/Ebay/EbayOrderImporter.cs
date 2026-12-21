using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Sites;

namespace OmniCard.Collection.Sales.Ebay;

/// <summary>What one import run did.</summary>
public sealed record EbayImportResult(int Created, int Updated, int Cancelled, IReadOnlyList<int> NewOrderIds, int Failed = 0)
{
    public static readonly EbayImportResult Empty = new(0, 0, 0, []);
}

/// <summary>
/// Brings eBay orders (<see cref="EbayOrderSnapshot"/>s from the Fulfillment API) into OmniCard, idempotently: an
/// <see cref="EbayOrder"/> row per eBay order id keeps eBay's details, and the first time an order is seen (not already
/// cancelled) it becomes an OmniCard <see cref="Order"/>: channel eBay, Created (paid, to ship), number = eBay's order
/// id, the buyer's customer (<see cref="EbayCustomerMatcher"/>), a line for each copy it sold that OmniCard holds. Open
/// lines reserve their copies like any open order; the stock goes out when the order ships. Later syncs refresh the
/// financials, cancel an unshipped order eBay cancelled and tell staff about refunds.
/// </summary>
public sealed partial class EbayOrderImporter(IDbContextFactory<OmniCardDbContext> factory, ILogger<EbayOrderImporter> logger)
{
    /// <summary>The SKU OmniCard gives its eBay listings (<c>omnicard-{lotId}</c>).</summary>
    [GeneratedRegex(@"^omnicard-(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SkuPattern();

    public static int? LotIdFromSku(string? sku) =>
        sku is not null && SkuPattern().Match(sku.Trim()) is { Success: true } m
        && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;

    public static string OrderLink(int orderId) => $"/sales/orders?order={orderId}";

    public EbayImportResult Apply(IEnumerable<EbayOrderSnapshot> snapshots, DateTime now)
    {
        int created = 0, updated = 0, cancelled = 0, failed = 0;
        var newIds = new List<int>();
        foreach (var snapshot in snapshots.Where(s => !string.IsNullOrWhiteSpace(s.OrderId)))
        {
            try
            {
                var outcome = ApplyOne(snapshot, now);
                if (outcome.CreatedOrderId is int id) { created++; newIds.Add(id); }
                else if (outcome.Changed) updated++;
                if (outcome.Cancelled) cancelled++;
            }
            catch (DbUpdateException ex)
            {
                // Another run (a webhook racing a poll) got there first: the unique index kept one row. The next sync
                // picks up whatever this one would have changed.
                failed++;
                logger.LogWarning(ex, "eBay order {OrderId} wasn't saved (probably saved by a parallel sync)", snapshot.OrderId);
            }
        }
        return new EbayImportResult(created, updated, cancelled, newIds, failed);
    }

    private sealed record Outcome(int? CreatedOrderId, bool Changed, bool Cancelled);

    private Outcome ApplyOne(EbayOrderSnapshot s, DateTime now)
    {
        using var ctx = factory.CreateDbContext();
        using var tx = ctx.Database.BeginTransaction();

        var row = ctx.EbayOrders.Include(o => o.Lines).FirstOrDefault(o => o.EbayOrderId == s.OrderId);
        var isNew = row is null;
        if (row is null)
        {
            row = new EbayOrder { EbayOrderId = s.OrderId, FirstSeenAt = now };
            ctx.EbayOrders.Add(row);
        }
        else if (s.LastModifiedDate < row.LastModifiedDate)
        {
            // An older copy of the order (a webhook's stale fetch): what we have is newer.
            return new Outcome(null, false, false);
        }

        var previousDelivery = row.DeliveryCost;
        var previousFee = row.TotalMarketplaceFee;
        CopyFields(row, s, now);
        SyncLines(row, s);

        var customer = string.IsNullOrWhiteSpace(s.Buyer.Username) && string.IsNullOrWhiteSpace(s.Buyer.FullName)
            ? null
            : EbayCustomerMatcher.FindOrCreate(ctx, s);
        ctx.SaveChanges();

        int? createdId = null;
        var cancelledNow = false;
        if (row.OrderCreatedAt is null)
        {
            if (s.IsCancelled)
                row.CancelHandled = true; // cancelled before we saw it: nothing to make or undo
            else
                createdId = CreateOrder(ctx, row, s, customer, now);
        }
        else if (row.OrderId is int orderId && ctx.Orders.FirstOrDefault(o => o.Id == orderId) is { } order)
        {
            cancelledNow = UpdateOrder(ctx, row, s, order, previousDelivery, previousFee, now);
        }

        ctx.SaveChanges();
        tx.Commit();
        return new Outcome(createdId, !isNew, cancelledNow);
    }

    private static void CopyFields(EbayOrder row, EbayOrderSnapshot s, DateTime now)
    {
        row.BuyerUsername = Cut(s.Buyer.Username, 256);
        row.CreationDate = s.CreationDate;
        row.LastModifiedDate = s.LastModifiedDate;
        row.FulfillmentStatus = Cut(s.FulfillmentStatus, 32);
        row.PaymentStatus = Cut(s.PaymentStatus, 32);
        row.CancelState = Cut(s.CancelState, 32);
        row.Currency = Cut(s.Currency, 8) ?? "USD";
        row.PriceSubtotal = s.PriceSubtotal;
        row.DeliveryCost = s.DeliveryCost;
        row.PriceDiscount = s.PriceDiscount;
        row.Tax = s.Tax;
        row.Total = s.Total;
        row.CollectAndRemitTax = s.CollectAndRemitTax;
        row.TotalFeeBasisAmount = s.TotalFeeBasisAmount;
        row.TotalMarketplaceFee = s.TotalMarketplaceFee;
        row.TotalDueSeller = s.TotalDueSeller;
        row.RefundTotal = s.RefundTotal;
        row.PaymentsJson = s.Payments.Count == 0 ? null : JsonSerializer.Serialize(s.Payments, JsonOptions);
        row.FulfillmentInstructionsType = Cut(s.FulfillmentInstructionsType, 64);
        row.ShipByDate = s.ShipByDate;
        row.MaxEstimatedDeliveryDate = s.MaxEstimatedDeliveryDate;
        // Keep the ship-to we had once eBay masks it.
        if (EbayPii.Usable(s.ShipToName) is { } name) row.ShipToName = Cut(name, 256);
        if (EbayPii.Usable(s.ShipToAddress) is { } address) row.ShipToAddress = Cut(address, 1000);
        row.FromBestOffer = s.FromBestOffer;
        row.SoldViaAdCampaign = s.SoldViaAdCampaign;
        row.LastSyncedAt = now;
    }

    private static void SyncLines(EbayOrder row, EbayOrderSnapshot s)
    {
        foreach (var l in s.Lines.Where(l => l.LineItemId != ""))
        {
            var line = row.Lines.FirstOrDefault(x => x.LineItemId == l.LineItemId);
            if (line is null)
            {
                line = new EbayOrderLine { LineItemId = l.LineItemId };
                row.Lines.Add(line);
            }
            line.LegacyItemId = Cut(l.LegacyItemId, EbayOrder.MaxIdLength);
            line.Sku = Cut(l.Sku, 128);
            line.Title = Cut(l.Title, 256) ?? "";
            line.Quantity = l.Quantity;
            line.LineItemCost = l.LineItemCost;
            line.Total = l.Total;
            line.Tax = l.Tax;
            line.CollectAndRemitTax = l.CollectAndRemitTax;
            line.ShipByDate = l.ShipByDate;
            line.FromBestOffer = l.FromBestOffer;
            line.SoldViaAdCampaign = l.SoldViaAdCampaign;
        }
    }

    /// <summary>Makes the OmniCard order for a newly seen eBay order and returns its id.</summary>
    private static int CreateOrder(OmniCardDbContext ctx, EbayOrder row, EbayOrderSnapshot s, Shared.Sales.Customer? customer, DateTime now)
    {
        customer ??= WalkUpCustomer(ctx, s);
        ctx.SaveChanges();

        // Which copies each line sold: the SKU OmniCard listed it under, else the listing's item id.
        var itemIds = row.Lines.Select(l => l.LegacyItemId).Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
        var lotByItem = itemIds.Count == 0
            ? []
            : ctx.EbayListings.AsNoTracking().Where(e => itemIds.Contains(e.EbayItemId))
                .Select(e => new { e.EbayItemId, e.LotId }).ToList()
                .GroupBy(e => e.EbayItemId).ToDictionary(g => g.Key, g => g.First().LotId);
        var wantedLots = row.Lines
            .Select(l => LotIdFromSku(l.Sku) ?? (l.LegacyItemId is { } item && lotByItem.TryGetValue(item, out var id) ? id : (int?)null))
            .ToList();
        var lotIds = wantedLots.OfType<int>().Distinct().ToList();
        var lots = ctx.Lots.Include(l => l.Product)
            .Where(l => lotIds.Contains(l.Id) && !l.IsMissing && !l.IsTraded)
            .ToDictionary(l => l.Id);
        var committed = StockAvailability.CommittedCopies(ctx, lots.Keys.ToList());

        var firstLot = lots.Values.FirstOrDefault(l => wantedLots.Contains(l.Id));
        var siteId = firstLot?.LocationId is int locationId
            ? ctx.StorageContainers.Where(c => c.Id == locationId).Select(c => (int?)c.SiteId).FirstOrDefault() ?? Site.DefaultSiteId
            : Site.DefaultSiteId;

        var order = new Order
        {
            CustomerId = customer.Id,
            Channel = SalesChannel.Ebay,
            OrderNumber = s.OrderId,
            OrderDate = s.CreationDate,
            Status = OrderStatus.Created,
            SiteId = siteId,
            ShippingChargedToBuyer = s.DeliveryCost,
            MarketplaceFees = row.FinanceFees ?? s.TotalMarketplaceFee,
            Notes = s.ShipByDate is DateTime shipBy
                ? $"eBay: ship by {shipBy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
                : null,
            CreatedAt = now,
        };
        ctx.Orders.Add(order);
        ctx.SaveChanges();

        var unmatched = 0;
        var linesMade = 0;
        for (var i = 0; i < row.Lines.Count; i++)
        {
            var ebayLine = row.Lines[i];
            ebayLine.LotId = null;
            ebayLine.OrderLineId = null;
            ebayLine.UnmatchedQuantity = ebayLine.Quantity;
            if (wantedLots[i] is not int lotId || !lots.TryGetValue(lotId, out var lot)) { unmatched += ebayLine.Quantity; continue; }

            var free = lot.Quantity - committed.GetValueOrDefault(lot.Id);
            var take = Math.Min(ebayLine.Quantity, Math.Max(0, free));
            ebayLine.LotId = lot.Id;
            if (take <= 0) { unmatched += ebayLine.Quantity; continue; }

            var unit = Math.Round(ebayLine.LineItemCost / ebayLine.Quantity, 2, MidpointRounding.AwayFromZero);
            var line = OrderLineFactory.For(order.Id, lot, lot.Product, take, unit);
            line.Taxable = false; // eBay collects and pays the tax itself
            ctx.OrderLines.Add(line);
            ctx.SaveChanges();
            committed[lot.Id] = committed.GetValueOrDefault(lot.Id) + take;
            ebayLine.OrderLineId = line.Id;
            ebayLine.UnmatchedQuantity = ebayLine.Quantity - take;
            unmatched += ebayLine.UnmatchedQuantity;
            linesMade++;
        }

        // Nothing OmniCard holds: a line-less order whose value reports count, like an imported TCGplayer one.
        if (linesMade == 0)
        {
            order.ImportedItemCount = row.Lines.Sum(l => l.Quantity);
            order.ImportedProductValue = row.Lines.Sum(l => l.LineItemCost);
        }

        MarkSoldOutListings(ctx, lots.Keys, s, now);

        row.OrderId = order.Id;
        row.OrderCreatedAt = now;
        row.FeesApplied = order.MarketplaceFees;
        row.CancelHandled = false;

        Notifier.Add(ctx, NotificationKinds.EbayOrderReceived, new
        {
            orderNumber = s.OrderId,
            buyer = customer.Name,
            total = s.Total,
            currency = s.Currency,
            items = row.Lines.Sum(l => l.Quantity),
            shipBy = s.ShipByDate,
        }, OrderLink(order.Id), Permissions.SalesOrdersView, siteId, at: now);
        if (unmatched > 0)
            Notifier.Add(ctx, NotificationKinds.EbayUnmatched, new { orderNumber = s.OrderId, count = unmatched },
                OrderLink(order.Id), Permissions.SalesOrdersView, siteId, warning: true, at: now);
        return order.Id;
    }

    /// <summary>A buyer eBay named nobody for (shouldn't happen): one shared "eBay buyer" customer.</summary>
    private static Shared.Sales.Customer WalkUpCustomer(OmniCardDbContext ctx, EbayOrderSnapshot s)
    {
        const string name = "eBay buyer";
        var existing = ctx.Customers.FirstOrDefault(c => c.Name == name && c.EbayUsername == null);
        if (existing is not null) return existing;
        var customer = new Shared.Sales.Customer { Name = name, CreatedAt = DateTime.UtcNow };
        ctx.Customers.Add(customer);
        return customer;
    }

    /// <summary>An eBay listing whose listed copies are all on open eBay orders now is Sold (eBay ended it). A listing
    /// with copies left stays live: eBay already lowered its quantity.</summary>
    private static void MarkSoldOutListings(OmniCardDbContext ctx, IEnumerable<int> lotIds, EbayOrderSnapshot s, DateTime now)
    {
        var ids = lotIds.ToList();
        if (ids.Count == 0) return;
        var live = ctx.EbayListings.Where(e => ids.Contains(e.LotId) && e.Status == EbayListingStatus.Active).ToList();
        if (live.Count == 0) return;

        var listedCopies = ctx.Listings.AsNoTracking()
            .Where(l => ids.Contains(l.LotId) && l.Channel == SalesChannel.Ebay
                        && (l.Status == ListingStatus.Listed || l.Status == ListingStatus.Picked))
            .GroupBy(l => l.LotId).Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.Key, x => x.Quantity);
        var onEbayOrders =
            (from line in StockAvailability.OpenLines(ctx)
             join order in ctx.Orders on line.OrderId equals order.Id
             where order.Channel == SalesChannel.Ebay && ids.Contains(line.LotId!.Value)
             group line by line.LotId into g
             select new { LotId = g.Key!.Value, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionary(x => x.LotId, x => x.Quantity);
        var lotQuantity = ctx.Lots.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionary(l => l.Id, l => l.Quantity);

        foreach (var listing in live)
        {
            var listed = listedCopies.TryGetValue(listing.LotId, out var q) ? q : lotQuantity.GetValueOrDefault(listing.LotId);
            if (onEbayOrders.GetValueOrDefault(listing.LotId) < listed) continue;
            var line = s.Lines.FirstOrDefault(l => LotIdFromSku(l.Sku) == listing.LotId || l.LegacyItemId == listing.EbayItemId);
            listing.Status = EbayListingStatus.Sold;
            listing.SoldPrice = line is { Quantity: > 0 } ? Math.Round(line.LineItemCost / line.Quantity, 2) : listing.SoldPrice;
            listing.BuyerUsername = s.Buyer.Username;
            listing.EndTime = now;
            listing.LastSyncedAt = now;
        }
    }

    /// <summary>A later look at an order already made: cancellation, refunds, money eBay changed. Returns whether this
    /// call cancelled the OmniCard order.</summary>
    private static bool UpdateOrder(OmniCardDbContext ctx, EbayOrder row, EbayOrderSnapshot s, Order order,
        decimal previousDelivery, decimal previousFee, DateTime now)
    {
        var cancelledNow = false;
        if (s.IsCancelled && !row.CancelHandled)
        {
            row.CancelHandled = true;
            var stockOut = ctx.OrderLines.Any(l => l.OrderId == order.Id && l.StockRecordedAt != null);
            if (order.Status is OrderStatus.Created or OrderStatus.Packed && !stockOut)
            {
                order.Status = OrderStatus.Cancelled;
                order.StageKey = null;
                cancelledNow = true;
                Notifier.Add(ctx, NotificationKinds.EbayOrderCancelled, new { orderNumber = s.OrderId },
                    OrderLink(order.Id), Permissions.SalesOrdersView, order.SiteId, at: now);
            }
            else if (order.Status != OrderStatus.Cancelled)
            {
                Notifier.Add(ctx, NotificationKinds.EbayOrderCancelledAfterShip, new { orderNumber = s.OrderId },
                    OrderLink(order.Id), Permissions.SalesOrdersView, order.SiteId, warning: true, at: now);
            }
            row.RefundNotified = s.RefundTotal; // a cancellation's refund needs no notice of its own
        }
        else if (s.RefundTotal > row.RefundNotified + 0.004m)
        {
            Notifier.Add(ctx, NotificationKinds.EbayRefund,
                new { orderNumber = s.OrderId, amount = s.RefundTotal, currency = s.Currency },
                OrderLink(order.Id), Permissions.SalesOrdersView, order.SiteId, warning: true, at: now);
            row.RefundNotified = s.RefundTotal;
        }

        // eBay's money follows eBay, unless someone typed their own value in.
        if (order.ShippingChargedToBuyer == previousDelivery)
            order.ShippingChargedToBuyer = s.DeliveryCost;
        ApplyMoney(order, row, previousFee);
        return cancelledNow;
    }

    /// <summary>Writes the order's fees (the finance transactions' when known, else the order's marketplace fee) and
    /// eBay label cost onto the OmniCard <paramref name="order"/>, leaving a value someone changed by hand alone.</summary>
    public static void ApplyMoney(Order order, EbayOrder row, decimal? previousFee = null)
    {
        var fees = row.FinanceFees ?? row.TotalMarketplaceFee;
        var applied = row.FeesApplied ?? previousFee;
        if (applied is null || order.MarketplaceFees == applied.Value)
        {
            order.MarketplaceFees = fees;
            row.FeesApplied = fees;
        }

        if (row.ShippingLabelCost is decimal label)
        {
            var appliedCost = row.ShippingCostApplied ?? 0m;
            if (order.ShippingCost == appliedCost)
            {
                order.ShippingCost = label;
                row.ShippingCostApplied = label;
            }
        }
    }

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}
