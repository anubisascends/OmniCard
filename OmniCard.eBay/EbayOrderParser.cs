using System.Text.Json;
using OmniCard.Shared.Ebay;

namespace OmniCard.eBay;

/// <summary>Turns a Fulfillment API order (<c>getOrder</c>, or one entry of <c>getOrders</c>, read with
/// <c>fieldGroups=TAX_BREAKDOWN</c>) into an <see cref="EbayOrderSnapshot"/>. Pure: every field may be missing.</summary>
public static class EbayOrderParser
{
    /// <summary>The orders of a <c>getOrders</c> page.</summary>
    public static List<EbayOrderSnapshot> ParsePage(string json, out string? next, out int total)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        next = root.Str("next");
        total = root.Int("total");
        return root.Array("orders").Select(Parse).Where(o => o.OrderId != "").ToList();
    }

    public static EbayOrderSnapshot Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Parse(doc.RootElement);
    }

    public static EbayOrderSnapshot Parse(JsonElement o)
    {
        var instructions = o.Array("fulfillmentStartInstructions").FirstOrDefault();
        var shipTo = instructions.ValueKind == JsonValueKind.Object ? instructions.Path("shippingStep", "shipTo") : null;
        var finalAddress = instructions.ValueKind == JsonValueKind.Object ? instructions.Prop("finalDestinationAddress") : null;
        var shipToAddress = shipTo?.Prop("contactAddress") ?? finalAddress;

        var lines = o.Array("lineItems").Select(ParseLine).ToList();
        var registration = o.Path("buyer", "buyerRegistrationAddress");

        return new EbayOrderSnapshot
        {
            OrderId = o.Str("orderId") ?? "",
            CreationDate = o.Date("creationDate") ?? DateTime.UtcNow,
            LastModifiedDate = o.Date("lastModifiedDate") ?? o.Date("creationDate") ?? DateTime.UtcNow,
            FulfillmentStatus = o.Str("orderFulfillmentStatus"),
            PaymentStatus = o.Str("orderPaymentStatus"),
            CancelState = o.Str("cancelStatus", "cancelState"),
            Currency = o.Currency("pricingSummary", "total") ?? o.Currency("pricingSummary", "priceSubtotal") ?? "USD",
            PriceSubtotal = o.Money("pricingSummary", "priceSubtotal"),
            // What the buyer paid for delivery: the cost less any delivery discount (a negative amount).
            DeliveryCost = o.Money("pricingSummary", "deliveryCost") + o.Money("pricingSummary", "deliveryDiscount"),
            PriceDiscount = o.Money("pricingSummary", "priceDiscount"),
            Tax = o.Money("pricingSummary", "tax"),
            Total = o.Money("pricingSummary", "total"),
            CollectAndRemitTax = lines.Sum(l => l.CollectAndRemitTax),
            TotalFeeBasisAmount = o.Money("totalFeeBasisAmount"),
            TotalMarketplaceFee = o.Money("totalMarketplaceFee"),
            TotalDueSeller = o.Money("paymentSummary", "totalDueSeller"),
            RefundTotal = o.Array("paymentSummary", "refunds")
                .Where(r => !string.Equals(r.Str("refundStatus"), "FAILED", StringComparison.OrdinalIgnoreCase))
                .Sum(r => r.Money("amount")),
            Payments = o.Array("paymentSummary", "payments")
                .Select(p => new EbayPaymentSnapshot(p.Str("paymentMethod"), p.Str("paymentReferenceId"), p.Date("paymentDate"),
                    p.Money("amount"), p.Str("paymentStatus")))
                .ToList(),
            FulfillmentInstructionsType = instructions.ValueKind == JsonValueKind.Object ? instructions.Str("fulfillmentInstructionsType") : null,
            ShipByDate = lines.Select(l => l.ShipByDate).Where(d => d is not null).Min(),
            MaxEstimatedDeliveryDate = instructions.ValueKind == JsonValueKind.Object ? instructions.Date("maxEstimatedDeliveryDate") : null,
            ShipToName = shipTo?.Str("fullName") ?? registration?.Str("fullName"),
            ShipToAddress = shipToAddress is { } a ? AddressText(a) : null,
            Buyer = new EbayBuyerSnapshot
            {
                Username = o.Str("buyer", "username"),
                FullName = shipTo?.Str("fullName") ?? registration?.Str("fullName"),
                Email = shipTo?.Str("email") ?? registration?.Str("email"),
                Phone = shipTo?.Str("primaryPhone", "phoneNumber") ?? registration?.Str("primaryPhone", "phoneNumber"),
                AddressLine1 = (shipToAddress ?? registration?.Prop("contactAddress"))?.Str("addressLine1"),
                AddressLine2 = (shipToAddress ?? registration?.Prop("contactAddress"))?.Str("addressLine2"),
                City = (shipToAddress ?? registration?.Prop("contactAddress"))?.Str("city"),
                State = (shipToAddress ?? registration?.Prop("contactAddress"))?.Str("stateOrProvince"),
                PostalCode = (shipToAddress ?? registration?.Prop("contactAddress"))?.Str("postalCode"),
                Country = (shipToAddress ?? registration?.Prop("contactAddress"))?.Str("countryCode"),
            },
            Lines = lines,
        };
    }

    private static EbayLineSnapshot ParseLine(JsonElement l)
    {
        var quantity = Math.Max(1, l.Int("quantity"));
        // discountedLineItemCost is there only when a discount applied.
        var cost = l.Path("discountedLineItemCost") is not null ? l.Money("discountedLineItemCost") : l.Money("lineItemCost");
        return new EbayLineSnapshot
        {
            LineItemId = l.Str("lineItemId") ?? "",
            LegacyItemId = l.Str("legacyItemId"),
            Sku = l.Str("sku"),
            Title = l.Str("title") ?? "",
            Quantity = quantity,
            LineItemCost = cost,
            Total = l.Money("total"),
            Tax = l.Array("taxes").Sum(t => t.Money("amount")),
            CollectAndRemitTax = l.Array("ebayCollectAndRemitTaxes").Sum(t => t.Money("amount")),
            ShipByDate = l.Date("lineItemFulfillmentInstructions", "shipByDate"),
            FromBestOffer = l.Bool("properties", "fromBestOffer"),
            SoldViaAdCampaign = l.Bool("properties", "soldViaAdCampaign"),
        };
    }

    private static string AddressText(JsonElement a)
    {
        var cityLine = string.Join(" ", new[]
        {
            Join(", ", a.Str("city"), a.Str("stateOrProvince")),
            a.Str("postalCode"),
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return string.Join("\n", new[] { a.Str("addressLine1"), a.Str("addressLine2"), cityLine, a.Str("countryCode") }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    private static string Join(string sep, params string?[] parts) =>
        string.Join(sep, parts.Where(p => !string.IsNullOrWhiteSpace(p)));
}
