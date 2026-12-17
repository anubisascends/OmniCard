using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Rewards;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Rewards;

namespace OmniCard.Web.Services.Sales;

/// <summary>
/// Payments on a manual order (the order panel): cash, card, store credit, gift card, reward points or other,
/// recorded as they come in. Store credit, gift card and points payments spend from their ledgers (under their locks,
/// in the same order as counter checkout: credit, gift cards, points), and removing such a payment gives it back.
/// Points pay only until the order ships, since what it earns depends on them. Counter
/// sales take their payments at checkout; marketplace orders are paid on the marketplace.
/// </summary>
public sealed class OrderPaymentService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    StoreCreditService storeCredit,
    GiftCardService giftCards,
    CounterSettingsService counterSettings,
    RewardService? rewards = null)
{
    public const int MaxReferenceLength = 100;

    /// <summary>Whether <paramref name="order"/> takes payments on its panel: a manual order, or a pre-order's deposit.</summary>
    public static bool TakesPayments(Order order) =>
        (order.Channel == SalesChannel.Manual && order.Status != OrderStatus.Cancelled) || order.IsOpenPreOrder;

    /// <summary>What the order comes to and what's been paid so far, both net of returns: a refund takes its amount
    /// off the total and (as a negative payment) off what was paid, so what's due doesn't move.</summary>
    public static (decimal Total, decimal Paid) Totals(OmniCardDbContext ctx, Order order)
    {
        var lines = ctx.OrderLines.AsNoTracking().Where(l => l.OrderId == order.Id).ToList();
        var paid = ctx.OrderPayments.AsNoTracking().Where(p => p.OrderId == order.Id).Select(p => p.Amount).AsEnumerable().Sum();
        var refunded = ctx.OrderReturns.AsNoTracking().Where(r => r.OrderId == order.Id).Select(r => r.RefundTotal).AsEnumerable().Sum();
        return (order.GrandTotal(lines) - refunded, paid);
    }

    /// <summary>Records a payment; it can't be more than what's still due.</summary>
    /// <exception cref="CheckoutException">404 unknown order or gift card; 409 when the order doesn't take
    /// payments, the amount is more than is due, or credit / a gift card doesn't cover it; 400 bad input.</exception>
    public OrderPayment Add(int orderId, string tenderName, decimal amount, string? reference, int? userId, string userName)
    {
        if (!Enum.TryParse<PaymentTender>(tenderName, ignoreCase: true, out var tender) || !Enum.IsDefined(tender))
            throw new CheckoutException(400, $"Unknown payment type '{tenderName}'.");
        amount = CheckoutMath.Round(amount);
        if (amount <= 0)
            throw new CheckoutException(400, "A payment is more than 0.");
        reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (reference is { Length: > MaxReferenceLength })
            reference = reference[..MaxReferenceLength];

        return storeCredit.Locked(() => giftCards.Locked(() => RewardService.Locked(() => RegisterShiftService.Locked(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var order = ctx.Orders.FirstOrDefault(o => o.Id == orderId)
                        ?? throw new CheckoutException(404, "Order not found.");
            if (!TakesPayments(order))
                throw new CheckoutException(409, order.Channel == SalesChannel.Manual || order.IsPreOrder
                    ? "A cancelled or finished order takes no payments."
                    : "Only manual orders take payments here.");
            var (total, paid) = Totals(ctx, order);
            var due = total - paid;
            if (amount > due)
                throw new CheckoutException(409, due <= 0
                    ? "This order is paid in full."
                    : order.IsPreOrder
                        ? $"A deposit can be at most {due:0.00} (the pre-order's price before tax, less what's paid)."
                        : $"Only {due:0.00} is still due on this order.");

            var payment = new OrderPayment
            {
                OrderId = order.Id,
                Tender = tender,
                Amount = amount,
                Reference = reference,
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = userId,
                CreatedByName = userName,
            };

            switch (tender)
            {
                case PaymentTender.StoreCredit:
                {
                    if (order.CustomerId == counterSettings.WalkInCustomerId(ctx))
                        throw new CheckoutException(409, "Pick a customer to pay with store credit.");
                    var balance = StoreCreditService.Balance(ctx, order.CustomerId);
                    if (balance < amount)
                        throw new CheckoutException(409, $"The customer only has {balance:0.00} in store credit.");
                    var entry = StoreCreditService.NewEntry(order.CustomerId, -amount, $"Order #{order.Id}", userId, userName, intakeId: null);
                    entry.OrderId = order.Id;
                    ctx.StoreCreditEntries.Add(entry);
                    break;
                }
                case PaymentTender.GiftCard:
                {
                    var code = GiftCards.Normalize(reference)
                               ?? throw new CheckoutException(400, "Type or scan the gift card's number.");
                    var card = ctx.GiftCards.AsNoTracking().FirstOrDefault(g => g.Code == code)
                               ?? throw new CheckoutException(404, $"No gift card {GiftCards.Masked(code)}.");
                    if (card.Disabled)
                        throw new CheckoutException(409, $"Gift card {GiftCards.Masked(code)} is disabled.");
                    var onCard = GiftCardService.Balance(ctx, card.Id);
                    if (onCard < amount)
                        throw new CheckoutException(409, $"Gift card {GiftCards.Masked(code)} only has {onCard:0.00} on it.");
                    ctx.GiftCardEntries.Add(GiftCardService.NewEntry(card.Id, -amount, $"Order #{order.Id}", userId, userName, order.Id));
                    payment.GiftCardId = card.Id;
                    payment.Reference = GiftCards.Masked(card.Code);
                    break;
                }
                case PaymentTender.RewardPoints:
                {
                    if (rewards is null)
                        throw new CheckoutException(409, "Reward points can't be used right now.");
                    if (order.IsPreOrder)
                        throw new CheckoutException(409, "Points can't be a deposit: they're used when the pre-order is picked up.");
                    if (order.Status is not (OrderStatus.Created or OrderStatus.Packed))
                        throw new CheckoutException(409, "Points can only be used before the order ships.");
                    payment.PointsRedeemed =
                        rewards.Redeem(ctx, order, amount, RewardMath.Payable(total, order.TaxTotal, paid, order.StoreCreditApplied), new RewardActor(userId, userName), $"Order {order.OrderNumber ?? $"#{order.Id}"}", payment.CreatedAt);
                    payment.Reference = RewardService.Reference(payment.PointsRedeemed.Value);
                    break;
                }
            }

            // Taken while the site's register is open: it's in that shift's drawer (cash) and on its report.
            payment.ShiftId = RegisterShiftService.Stamp(ctx, order.SiteId);
            ctx.OrderPayments.Add(payment);
            ctx.SaveChanges();
            tx.Commit();
            return payment;
        }))));
    }

    /// <summary>The customer's reward points on an order that still takes them, for its payment section; null when the
    /// program is off, the order has shipped or isn't the store's own, or nobody is named.</summary>
    public OmniCard.Api.Contracts.RewardPreviewDto? Rewards(int orderId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var order = ctx.Orders.AsNoTracking().FirstOrDefault(o => o.Id == orderId)
                    ?? throw new CheckoutException(404, "Order not found.");
        if (rewards is null || order.Channel != SalesChannel.Manual || order.Status is not (OrderStatus.Created or OrderStatus.Packed))
            return null;
        var (total, paid) = Totals(ctx, order);
        return rewards.Preview(ctx, order, ctx.OrderLines.AsNoTracking().Where(l => l.OrderId == orderId).ToList(),
            RewardMath.Payable(total, order.TaxTotal, paid, order.StoreCreditApplied), wanted: 0);
    }

    /// <summary>Takes a payment off an order that hasn't shipped, giving back store credit or gift card money.
    /// Money for a shipped or completed order goes back through a refund.</summary>
    public void Remove(int orderId, int paymentId, int? userId, string userName)
    {
        storeCredit.Locked(() => giftCards.Locked(() => RewardService.Locked(() =>
        {
            using var ctx = dbFactory.CreateDbContext();
            using var tx = ctx.Database.BeginTransaction();
            var order = ctx.Orders.FirstOrDefault(o => o.Id == orderId)
                        ?? throw new CheckoutException(404, "Order not found.");
            var payment = ctx.OrderPayments.FirstOrDefault(p => p.Id == paymentId && p.OrderId == orderId)
                          ?? throw new CheckoutException(404, "Payment not found.");
            if (payment.ReturnId is not null)
                throw new CheckoutException(409, "A refund can't be taken off.");
            if (!order.IsOpenPreOrder && (order.Channel != SalesChannel.Manual || order.Status is not (OrderStatus.Created or OrderStatus.Packed)))
                throw new CheckoutException(409, "Only a manual order that hasn't shipped can have a payment taken off.");

            switch (payment.Tender)
            {
                case PaymentTender.StoreCredit:
                {
                    var entry = StoreCreditService.NewEntry(order.CustomerId, payment.Amount, $"Payment taken off order #{order.Id}", userId, userName, intakeId: null);
                    entry.OrderId = order.Id;
                    ctx.StoreCreditEntries.Add(entry);
                    break;
                }
                case PaymentTender.GiftCard when payment.GiftCardId is int cardId:
                    ctx.GiftCardEntries.Add(GiftCardService.NewEntry(cardId, payment.Amount, $"Payment taken off order #{order.Id}", userId, userName, order.Id));
                    break;
                case PaymentTender.RewardPoints:
                    // Moved back from Cancelled, say: its points went back already when nothing is left on the order.
                    if (payment.Amount <= 0m || order.StoreCreditApplied < payment.Amount)
                        throw new CheckoutException(409, "Those points were already given back.");
                    (rewards ?? throw new CheckoutException(409, "Reward points can't be given back right now."))
                        .GiveBack(ctx, order, payment.Amount, new RewardActor(userId, userName), $"Payment taken off order {order.OrderNumber ?? $"#{order.Id}"}", DateTime.UtcNow);
                    break;
            }
            ctx.OrderPayments.Remove(payment);
            ctx.SaveChanges();
            tx.Commit();
            return 0;
        })));
    }
}
