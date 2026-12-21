using Microsoft.EntityFrameworkCore;
using OmniCard.Collection.Notifications;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Security;

namespace OmniCard.Collection.Sales.Ebay;

/// <summary>What a finance sync changed.</summary>
public sealed record EbayFinanceResult(int NewPayouts, int ChangedPayouts, int NewTransactions, int OrdersReconciled);

/// <summary>
/// Keeps eBay's payouts (<see cref="EbayPayout"/>) and money movements (<see cref="EbayFinanceTransaction"/>) and
/// reconciles them with orders: each eBay order's net proceeds, real fees (sale fees, ad fees and other charges naming
/// the order, less credits), eBay label cost and the payout it went out in. The fees replace the order's marketplace fees
/// (so realized P&amp;L counts what eBay really took) unless someone typed their own. Idempotent by eBay's ids.
/// </summary>
public static class EbayFinanceLedger
{
    /// <summary>A payout this old when first seen is history: recorded without a notification.</summary>
    public static readonly TimeSpan NotifyWindow = TimeSpan.FromDays(7);

    public static EbayFinanceResult Apply(OmniCardDbContext ctx, IReadOnlyList<EbayPayoutSnapshot> payouts,
        IReadOnlyList<EbayTransactionSnapshot> transactions, DateTime now)
    {
        int newPayouts = 0, changedPayouts = 0, newTransactions = 0;

        var payoutIds = payouts.Select(p => p.PayoutId).Distinct().ToList();
        var known = ctx.EbayPayouts.Where(p => payoutIds.Contains(p.PayoutId)).ToDictionary(p => p.PayoutId);
        foreach (var p in payouts.GroupBy(p => p.PayoutId).Select(g => g.Last()))
        {
            if (!known.TryGetValue(p.PayoutId, out var row))
            {
                row = new EbayPayout { PayoutId = p.PayoutId, FirstSeenAt = now };
                ctx.EbayPayouts.Add(row);
                known[p.PayoutId] = row;
                newPayouts++;
                // History isn't news: payouts from before the sync began are recorded quietly.
                if (p.PayoutDate is DateTime date && now - date > NotifyWindow)
                    row.NotifiedStatus = p.Status;
            }
            else if (!string.Equals(row.Status, p.Status, StringComparison.OrdinalIgnoreCase) || row.Amount != p.Amount)
            {
                changedPayouts++;
            }
            row.Status = p.Status;
            row.PayoutDate = p.PayoutDate;
            row.Amount = p.Amount;
            row.Currency = p.Currency;
            row.TransactionCount = p.TransactionCount;
            row.BankReference = p.BankReference ?? row.BankReference;
            row.Instrument = p.Instrument ?? row.Instrument;
            row.UpdatedAt = now;
            NotifyPayout(ctx, row, now);
        }

        var txIds = transactions.Select(t => t.TransactionId).Distinct().ToList();
        var knownTx = ctx.EbayFinanceTransactions.Where(t => txIds.Contains(t.TransactionId)).ToList()
            .ToDictionary(t => (t.TransactionId, t.TransactionType.ToUpperInvariant()));
        var touchedOrders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in transactions.GroupBy(t => (t.TransactionId, t.TransactionType.ToUpperInvariant())).Select(g => g.Last()))
        {
            var key = (t.TransactionId, t.TransactionType.ToUpperInvariant());
            if (!knownTx.TryGetValue(key, out var row))
            {
                row = new EbayFinanceTransaction { TransactionId = t.TransactionId, TransactionType = t.TransactionType };
                ctx.EbayFinanceTransactions.Add(row);
                knownTx[key] = row;
                newTransactions++;
            }
            if (row.EbayOrderId is { } before) touchedOrders.Add(before);
            row.TransactionStatus = t.TransactionStatus;
            row.TransactionDate = t.TransactionDate;
            row.Amount = t.Amount;
            row.FeeAmount = t.FeeAmount;
            row.Currency = t.Currency;
            row.EbayOrderId = t.OrderId ?? row.EbayOrderId;
            row.PayoutId = t.PayoutId ?? row.PayoutId;
            row.Memo = t.Memo is { Length: > 256 } m ? m[..256] : t.Memo;
            if (row.EbayOrderId is { } orderId) touchedOrders.Add(orderId);
        }
        ctx.SaveChanges();

        var reconciled = Reconcile(ctx, touchedOrders);
        ctx.SaveChanges();
        return new EbayFinanceResult(newPayouts, changedPayouts, newTransactions, reconciled);
    }

    /// <summary>Recomputes the money of <paramref name="ebayOrderIds"/> from their transactions and writes it onto their
    /// OmniCard orders. Returns how many eBay orders it updated.</summary>
    public static int Reconcile(OmniCardDbContext ctx, IReadOnlyCollection<string> ebayOrderIds)
    {
        if (ebayOrderIds.Count == 0) return 0;
        var ids = ebayOrderIds.ToList();
        var rows = ctx.EbayOrders.Where(o => ids.Contains(o.EbayOrderId)).ToList();
        if (rows.Count == 0) return 0;
        var txByOrder = ctx.EbayFinanceTransactions.AsNoTracking()
            .Where(t => t.EbayOrderId != null && ids.Contains(t.EbayOrderId))
            .ToList()
            .GroupBy(t => t.EbayOrderId!)
            .ToDictionary(g => g.Key, g => g.ToList());
        var orderIds = rows.Select(r => r.OrderId).OfType<int>().ToList();
        var orders = ctx.Orders.Where(o => orderIds.Contains(o.Id)).ToDictionary(o => o.Id);

        foreach (var row in rows)
        {
            if (!txByOrder.TryGetValue(row.EbayOrderId, out var txs)) continue;
            var money = Money(txs);
            row.NetProceeds = money.Net;
            row.FinanceFees = money.Fees;
            row.ShippingLabelCost = money.Labels > 0 ? money.Labels : null;
            row.PayoutId = money.PayoutId ?? row.PayoutId;
            if (row.OrderId is int id && orders.TryGetValue(id, out var order))
                EbayOrderImporter.ApplyMoney(order, row);
        }
        return rows.Count;
    }

    public sealed record OrderMoney(decimal Net, decimal Fees, decimal Labels, string? PayoutId);

    /// <summary>One order's money from its transactions. Net = every amount (credits in, debits out). Fees = the sales'
    /// fees, plus charges naming the order (ad fees…), less fees a refund gave back. Labels = eBay shipping labels.</summary>
    public static OrderMoney Money(IEnumerable<EbayFinanceTransaction> txs)
    {
        decimal net = 0, fees = 0, labels = 0;
        string? payout = null;
        foreach (var t in txs)
        {
            if (string.Equals(t.TransactionStatus, "FAILED", StringComparison.OrdinalIgnoreCase)) continue;
            net += t.Amount;
            switch (t.TransactionType.ToUpperInvariant())
            {
                case "SALE":
                    fees += t.FeeAmount;
                    payout ??= t.PayoutId;
                    break;
                case "REFUND":
                    fees -= t.FeeAmount;
                    break;
                case "NON_SALE_CHARGE":
                    fees -= t.Amount; // a debit (negative) is a charge, a credit gives one back
                    break;
                case "SHIPPING_LABEL":
                    labels -= t.Amount;
                    break;
            }
        }
        return new OrderMoney(Math.Round(net, 2), Math.Round(fees, 2), Math.Round(labels, 2), payout);
    }

    private static void NotifyPayout(OmniCardDbContext ctx, EbayPayout row, DateTime now)
    {
        if (string.Equals(row.NotifiedStatus, row.Status, StringComparison.OrdinalIgnoreCase)) return;
        var kind = row.Status.ToUpperInvariant() switch
        {
            "INITIATED" => NotificationKinds.EbayPayoutInitiated,
            "SUCCEEDED" => NotificationKinds.EbayPayoutSucceeded,
            "TERMINAL_FAILED" or "REVERSED" or "RETRYABLE_FAILED" => NotificationKinds.EbayPayoutFailed,
            _ => null,
        };
        if (kind is null) return;
        Notifier.Add(ctx, kind, new
        {
            amount = row.Amount,
            currency = row.Currency,
            status = row.Status,
            bankReference = row.BankReference,
            date = row.PayoutDate,
        }, "/sales/ebay", Permissions.ReportsRead, warning: kind == NotificationKinds.EbayPayoutFailed, at: now);
        row.NotifiedStatus = row.Status;
    }
}
