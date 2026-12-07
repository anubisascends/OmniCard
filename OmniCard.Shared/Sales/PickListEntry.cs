namespace OmniCard.Shared.Sales;

public record PickListEntry(
    int LotId,
    string Name,
    string SetName,
    string SetCode,
    string? Condition,
    bool IsFoil,
    string LocationName,
    string? Section,
    int? Page,
    int? Slot,
    decimal ListedPrice,
    int Quantity,
    string? SiteName = null);
