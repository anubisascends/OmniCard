using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Sales;

namespace OmniCard.Collection.Sales.Ebay;

/// <summary>One eBay order whose tracking should go to eBay.</summary>
public sealed record EbayTrackingCandidate(
    int EbayOrderRowId, string EbayOrderId, int OrderId, string TrackingNumber, string CarrierCode, DateTime ShippedAt,
    IReadOnlyList<(string LineItemId, int Quantity)> Lines);

/// <summary>Pushing an eBay order's carrier + tracking number to eBay once it ships here.</summary>
public static partial class EbayTracking
{
    public const int MaxAttempts = 5;

    [GeneratedRegex(@"[^A-Za-z0-9]")]
    private static partial Regex NonAlnum();

    /// <summary>eBay's carrier code for what staff typed (USPS, UPS, FedEx…); null when nothing was typed. Unknown names
    /// go as typed, upper-cased without spaces (eBay accepts many more carriers than these).</summary>
    public static string? CarrierCode(string? carrier, string? trackingNumber = null)
    {
        var key = NonAlnum().Replace(carrier ?? "", "").ToUpperInvariant();
        if (key.Length == 0)
        {
            // No carrier typed: the common US shapes.
            var t = TrackingNumbers.Normalize(trackingNumber);
            if (t.StartsWith("1Z", StringComparison.Ordinal)) return "UPS";
            if (t.Length is 20 or 22 && t.All(char.IsAsciiDigit) && (t.StartsWith('9') || t.StartsWith('4'))) return "USPS";
            if (t.Length is 12 or 15 && t.All(char.IsAsciiDigit)) return "FEDEX";
            return null;
        }
        return key switch
        {
            "USPS" or "USPOSTALSERVICE" or "UNITEDSTATESPOSTALSERVICE" or "POSTOFFICE" => "USPS",
            "UPS" or "UNITEDPARCELSERVICE" => "UPS",
            "FEDEX" or "FEDERALEXPRESS" or "FEDEXGROUND" => "FEDEX",
            "DHL" or "DHLEXPRESS" or "DHLECOMMERCE" => "DHL",
            "CANADAPOST" => "CANADA_POST",
            "ROYALMAIL" => "ROYAL_MAIL",
            "AUSTRALIAPOST" => "AUSTRALIA_POST",
            "ONTRAC" => "ONTRAC",
            _ => key,
        };
    }

    /// <summary>eBay orders shipped here (Shipped/Completed with a tracking number) that eBay hasn't been told about,
    /// or were told an older number. Ones already fulfilled on eBay and ones that failed too often are left.</summary>
    public static List<EbayTrackingCandidate> Candidates(OmniCardDbContext ctx, int? onlyOrderId = null, bool ignoreAttempts = false)
    {
        var rows =
            (from row in ctx.EbayOrders.AsNoTracking()
             join order in ctx.Orders.AsNoTracking() on row.OrderId equals order.Id
             where (order.Status == OrderStatus.Shipped || order.Status == OrderStatus.Completed)
                   && order.Channel == SalesChannel.Ebay
                   && order.TrackingNumber != null && order.TrackingNumber != ""
                   && (onlyOrderId == null || order.Id == onlyOrderId)
             select new { row, order })
            .ToList();
        var rowIds = rows.Select(x => x.row.Id).ToList();
        var linesByRow = ctx.EbayOrderLines.AsNoTracking().Where(l => rowIds.Contains(l.EbayOrderRowId)).ToList()
            .GroupBy(l => l.EbayOrderRowId).ToDictionary(g => g.Key, g => g.ToList());
        var result = new List<EbayTrackingCandidate>();
        foreach (var x in rows)
        {
            var tracking = x.order.TrackingNumber!.Trim();
            if (string.Equals(x.row.TrackingPushedNumber, tracking, StringComparison.OrdinalIgnoreCase)) continue;
            if (!ignoreAttempts && x.row.TrackingPushAttempts >= MaxAttempts) continue;
            // eBay already has it shipped (by hand on eBay, or a label bought there): nothing to add, unless the number changed.
            if (x.row.TrackingPushedNumber is null && string.Equals(x.row.FulfillmentStatus, "FULFILLED", StringComparison.OrdinalIgnoreCase)
                && onlyOrderId is null)
                continue;
            if (CarrierCode(x.order.Carrier, tracking) is not { } carrier) continue;
            var lines = linesByRow.GetValueOrDefault(x.row.Id, []).Where(l => l.LineItemId != "").Select(l => (l.LineItemId, Math.Max(1, l.Quantity))).ToList();
            if (lines.Count == 0) continue;
            result.Add(new EbayTrackingCandidate(x.row.Id, x.row.EbayOrderId, x.order.Id, tracking, carrier,
                x.order.ShippedAt ?? DateTime.UtcNow, lines));
        }
        return result;
    }

    /// <summary>Records how a push went.</summary>
    public static void Record(OmniCardDbContext ctx, EbayTrackingCandidate candidate, string? error, DateTime now)
    {
        var row = ctx.EbayOrders.First(r => r.Id == candidate.EbayOrderRowId);
        if (error is null)
        {
            row.TrackingPushedAt = now;
            row.TrackingPushedNumber = candidate.TrackingNumber;
            row.TrackingPushError = null;
            row.TrackingPushAttempts = 0;
            row.FulfillmentStatus = "FULFILLED";
        }
        else
        {
            row.TrackingPushError = error.Length > 1000 ? error[..1000] : error;
            row.TrackingPushAttempts++;
        }
        ctx.SaveChanges();
    }
}
