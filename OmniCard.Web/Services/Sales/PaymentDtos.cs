using OmniCard.Api.Contracts;
using OmniCard.Shared.Sales;

namespace OmniCard.Web.Services.Sales;

/// <summary>Times come out of the store without saying they're UTC; a browser then takes them for its own local time.</summary>
public static class UtcTimes
{
    public static DateTime AsUtc(this DateTime stored) => DateTime.SpecifyKind(stored, DateTimeKind.Utc);
    public static DateTime? AsUtc(this DateTime? stored) => stored?.AsUtc();
}

/// <summary>An order's payments as the SPA sees them (order panel, returns, pre-orders, an open ticket).</summary>
public static class PaymentDtos
{
    /// <summary>Every payment, a voided one marked with who voided it and when. The voids themselves are in the list too,
    /// naming the payment they took back.</summary>
    public static IReadOnlyList<OrderPaymentDto> From(IEnumerable<OrderPayment> payments)
    {
        var list = payments.ToList();
        var voids = list.Where(p => p.ReversesPaymentId is not null).GroupBy(p => p.ReversesPaymentId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Id).Last());
        return list.Select(p => From(p) with
        {
            VoidedAt = voids.GetValueOrDefault(p.Id)?.CreatedAt.AsUtc(),
            VoidedByName = voids.GetValueOrDefault(p.Id)?.CreatedByName,
        }).ToList();
    }

    public static OrderPaymentDto From(OrderPayment p) =>
        new(p.Id, p.Tender.ToString(), p.Amount, p.Tendered, p.Reference, p.CreatedAt.AsUtc(), p.CreatedByName)
        {
            ReturnId = p.ReturnId,
            ReversesPaymentId = p.ReversesPaymentId,
            PointsRedeemed = p.PointsRedeemed,
        };
}
