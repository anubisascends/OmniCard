namespace OmniCard.CardNexus;

/// <summary><c>GET /sales/{n}/shipping-options</c>.</summary>
public sealed record CardNexusShippingOptions(IReadOnlyList<CardNexusShippingOption> Data, int ComputedWeightGrams = 0, bool CustomsRequired = false);

/// <param name="DeliveryType">"home_delivery", "service_point" or "locker".</param>
/// <param name="Labelless">A QR code is shown at the drop-off point instead of a printed label.</param>
public sealed record CardNexusShippingOption(string MethodId, CardNexusCarrier Carrier, string Service, string? DeliveryType = null,
    bool Labelless = false, bool DropOff = false, bool SignatureOnDelivery = false);

public sealed record CardNexusCarrier(string Name, string? Code = null);

/// <param name="DocumentKind">"label", "qr" or "external" (the carrier sends instructions).</param>
public sealed record CardNexusLabel(string? TrackingNumber = null, string? Carrier = null, string? Service = null, string? DocumentKind = null,
    bool CustomsDocument = false);

/// <param name="SignatureConfirmed">Ships with signature on delivery; CardNexus says when it wants that confirmed.</param>
public sealed record CardNexusShipment(string? TrackingNumber, string? TrackingUrl = null, bool? SignatureConfirmed = null);

public sealed record CardNexusBatchShipment(string OrderNumber, string? TrackingNumber, string? TrackingUrl = null, bool? SignatureConfirmed = null);

/// <param name="Status">"pending", "processing", "completed" or "failed".</param>
public sealed record CardNexusShipBatch(string Id, string Status, CardNexusShipBatchCounts Counts)
{
    public bool IsFinished => Status is "completed" or "failed";
}

public sealed record CardNexusShipBatchCounts(int Total = 0);

/// <param name="Outcome">"pending", "shipped", "already_shipped", "failed", "waiting" or "not_attempted".</param>
public sealed record CardNexusShipOutcome(string OrderNumber, string Outcome, string? TrackingNumber = null, string? Carrier = null,
    string? Code = null, string? Message = null);

/// <param name="Outcome">"postponed", "not_found", "not_preorder", "invalid_status", "date_not_after_current" or "conflict".</param>
public sealed record CardNexusPostponed(string OrderNumber, string Outcome, DateOnly? ShipsOn = null, DateTime? ShipBy = null);
