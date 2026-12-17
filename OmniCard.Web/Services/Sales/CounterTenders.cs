using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Rewards;
using OmniCard.Collection.Sales;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Web.Services.Intake;
using OmniCard.Web.Services.Rewards;

namespace OmniCard.Web.Services.Sales;

/// <summary>One tender handed over at the counter.</summary>
public sealed record CounterTender(PaymentTender Tender, decimal Amount, string? Reference);

/// <summary>
/// Paying at the counter, shared by checkout and pre-order pickup: the tenders must cover what's due (only cash may
/// be more: the rest is change, taken out of the cash tenders, the last first), store credit needs a named customer
/// with the balance, reward points a named customer with the points, and each gift card must hold what's taken from
/// it. Call inside <see cref="StoreCreditService"/>'s, <see cref="GiftCardService"/>'s, <see cref="RewardService"/>'s
/// and <see cref="RegisterShiftService"/>'s locks.
/// </summary>
public static class CounterTenders
{
    public static IReadOnlyList<CounterTender> Parse(IReadOnlyList<CounterPaymentRequest>? requests)
    {
        var result = new List<CounterTender>();
        foreach (var p in requests ?? [])
        {
            if (!Enum.TryParse<PaymentTender>(p.Tender, ignoreCase: true, out var tender) || !Enum.IsDefined(tender))
                throw new CheckoutException(400, $"Unknown payment type '{p.Tender}'.");
            var amount = CheckoutMath.Round(p.Amount);
            if (amount <= 0)
                throw new CheckoutException(400, "Each payment must be more than zero.");
            var reference = string.IsNullOrWhiteSpace(p.Reference) ? null : p.Reference.Trim();
            if (reference is { Length: > OrderPayment.MaxReferenceLength })
                reference = reference[..OrderPayment.MaxReferenceLength];
            result.Add(new CounterTender(tender, amount, reference));
        }
        return result;
    }

    /// <summary>
    /// Checks <paramref name="payments"/> against <paramref name="due"/> and adds the payment rows, the store credit
    /// entry, the gift card entries and the points entry to <paramref name="ctx"/> (nothing is saved). Returns the change given and the
    /// customer's store credit after the sale (null for the walk-in customer when no credit was used).
    /// </summary>
    /// <param name="pointsPayable">The most reward points can pay (<see cref="RewardMath.Payable"/>: never the tax).</param>
    /// <exception cref="CheckoutException">400 short, only-cash-over, no gift card number, credit without a customer;
    /// 404 unknown gift card; 409 not enough credit or on a gift card, a disabled card.</exception>
    public static (decimal Change, decimal? CreditBalance) Record(OmniCardDbContext ctx, Order order, decimal due,
        IReadOnlyList<CounterTender> payments, int? walkInId, int? userId, string userName, int? shiftId, string note, DateTime now,
        RewardService? rewards = null, decimal pointsPayable = 0m)
    {
        var paid = payments.Sum(p => p.Amount);
        if (paid < due)
            throw new CheckoutException(400, $"The payments are {due - paid:0.00} short of the total.");
        var change = paid - due;
        var cash = payments.Where(p => p.Tender == PaymentTender.Cash).Sum(p => p.Amount);
        if (change > cash)
            throw new CheckoutException(400, "Only cash can be more than the total (the rest is given back as change).");

        var credit = payments.Where(p => p.Tender == PaymentTender.StoreCredit).Sum(p => p.Amount);
        decimal? balance = null;
        if (credit > 0 || order.CustomerId != walkInId)
            balance = StoreCreditService.Balance(ctx, order.CustomerId);
        if (credit > 0)
        {
            if (order.CustomerId == walkInId)
                throw new CheckoutException(400, "Choose the customer whose store credit pays for this.");
            if (credit > balance)
                throw new CheckoutException(409, $"The customer only has {balance:0.00} in store credit.");
        }

        // Gift cards paying: each must exist, be enabled and hold what's taken from it.
        var cardSpends = new Dictionary<int, (GiftCard Card, decimal Amount)>();
        foreach (var p in payments.Where(p => p.Tender == PaymentTender.GiftCard))
        {
            var code = GiftCards.Normalize(p.Reference)
                       ?? throw new CheckoutException(400, "Scan or type the gift card's number.");
            var card = ctx.GiftCards.AsNoTracking().FirstOrDefault(g => g.Code == code)
                       ?? throw new CheckoutException(404, $"No gift card {GiftCards.Masked(code)}.");
            if (card.Disabled)
                throw new CheckoutException(409, $"Gift card {GiftCards.Masked(code)} is disabled.");
            cardSpends[card.Id] = (card, cardSpends.GetValueOrDefault(card.Id).Amount + p.Amount);
        }
        foreach (var (cardId, (card, amount)) in cardSpends)
        {
            var onCard = GiftCardService.Balance(ctx, cardId);
            if (amount > onCard)
                throw new CheckoutException(409, $"Gift card {GiftCards.Masked(card.Code)} only has {onCard:0.00} on it.");
        }

        // Reward points: each payment takes its points off the customer (refused when they aren't there).
        var points = new Dictionary<CounterTender, int>(ReferenceEqualityComparer.Instance);
        foreach (var p in payments.Where(p => p.Tender == PaymentTender.RewardPoints))
        {
            points[p] = (rewards ?? throw new CheckoutException(409, "Reward points can't be used here."))
                .Redeem(ctx, order, p.Amount, pointsPayable, new RewardActor(userId, userName), note, now);
            pointsPayable -= p.Amount;
        }

        // Change comes out of the cash tenders (the last one first).
        var changeLeft = change;
        var rows = new List<OrderPayment>();
        foreach (var p in payments.Reverse())
        {
            var applied = p.Amount;
            decimal? tendered = null;
            if (p.Tender == PaymentTender.Cash && changeLeft > 0)
            {
                var given = Math.Min(changeLeft, p.Amount);
                applied -= given;
                changeLeft -= given;
                tendered = p.Amount;
            }
            // A gift card's number is what spends it: only its last four go on record.
            var giftCard = p.Tender == PaymentTender.GiftCard
                ? cardSpends.Values.First(c => c.Card.Code == GiftCards.Normalize(p.Reference)).Card
                : null;
            rows.Add(new OrderPayment
            {
                OrderId = order.Id, Tender = p.Tender, Amount = applied, Tendered = tendered,
                Reference = giftCard is not null ? GiftCards.Masked(giftCard.Code)
                    : points.TryGetValue(p, out var used) ? RewardService.Reference(used) : p.Reference,
                GiftCardId = giftCard?.Id,
                PointsRedeemed = points.TryGetValue(p, out var spent) ? spent : null,
                CreatedAt = now, CreatedByUserId = userId, CreatedByName = userName, ShiftId = shiftId,
            });
        }
        rows.Reverse();
        ctx.OrderPayments.AddRange(rows.Where(r => r.Amount != 0m || r.Tendered is not null));

        if (credit > 0)
        {
            var entry = StoreCreditService.NewEntry(order.CustomerId, -credit, note, userId, userName, intakeId: null);
            entry.OrderId = order.Id;
            ctx.StoreCreditEntries.Add(entry);
            balance -= credit;
        }
        foreach (var (cardId, (_, amount)) in cardSpends)
            ctx.GiftCardEntries.Add(GiftCardService.NewEntry(cardId, -amount, note, userId, userName, order.Id));
        return (change, balance);
    }

    /// <summary>
    /// Gives <paramref name="amount"/> back to the customer as a negative payment in <paramref name="tender"/> (cash,
    /// card, other or store credit, which goes back on the customer's balance). Nothing is saved.
    /// </summary>
    public static void GiveBack(OmniCardDbContext ctx, Order order, decimal amount, PaymentTender tender, string? reference,
        int? walkInId, int? userId, string userName, int? shiftId, string note, DateTime now)
    {
        if (amount <= 0) return;
        if (tender is PaymentTender.GiftCard or PaymentTender.RewardPoints)
            throw new CheckoutException(400, "Money goes back as cash, card, store credit or other.");
        if (tender == PaymentTender.StoreCredit)
        {
            if (order.CustomerId == walkInId)
                throw new CheckoutException(409, "Pick a customer to give store credit to.");
            var entry = StoreCreditService.NewEntry(order.CustomerId, amount, note, userId, userName, intakeId: null);
            entry.OrderId = order.Id;
            ctx.StoreCreditEntries.Add(entry);
        }
        ctx.OrderPayments.Add(new OrderPayment
        {
            OrderId = order.Id, Tender = tender, Amount = -amount, Reference = reference,
            CreatedAt = now, CreatedByUserId = userId, CreatedByName = userName, ShiftId = shiftId,
        });
    }
}
