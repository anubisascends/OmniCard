using System.Text.Json;
using OmniCard.Shared.CardNexus;

namespace OmniCard.CardNexus;

/// <summary>A catalogue product. <see cref="Finishes"/> are the ones it exists in.</summary>
public sealed record CardNexusProduct
{
    public required long Id { get; init; }
    public string Name { get; init; } = "";
    public IReadOnlyList<string> Finishes { get; init; } = [];
    public IReadOnlyList<string> Languages { get; init; } = [];
    public CardNexusExternalIds? ExternalIds { get; init; }
}

public sealed record CardNexusExternalIds(IReadOnlyList<CardNexusExternalId>? Tcgplayer = null);

public sealed record CardNexusExternalId(long Id, string? Finish = null);

/// <summary>An inventory line, reduced to what OmniCard keeps.</summary>
public sealed record CardNexusLine
{
    public required string Id { get; init; }
    public string? CustomId { get; init; }
    public long? ProductId { get; init; }
    public string? Finish { get; init; }
    public string? Language { get; init; }
    public required int Quantity { get; init; }
    public bool ForSale { get; init; }
    public CardNexusLineListing? Listing { get; init; }
}

public sealed record CardNexusLineListing(CardNexusMoney Price);

public sealed record CardNexusCreateResult(IReadOnlyList<CardNexusLine> Created, IReadOnlyList<CardNexusItemResult> Errors);

public sealed record CardNexusItemResults(IReadOnlyList<CardNexusItemResult> Results);

/// <summary>What became of the item at <see cref="Index"/> of a call.</summary>
public sealed record CardNexusItemResult(int Index, string? Status = null, string? InventoryId = null, string? Code = null, JsonElement? Data = null);

public sealed record CardNexusJob
{
    public required string Id { get; init; }
    /// <summary>pending, processing, completed or failed.</summary>
    public required string Status { get; init; }
    public CardNexusJobCounts? Counts { get; init; }
    public string? ErrorMessage { get; init; }
    public string? ErrorReportUrl { get; init; }
}

public sealed record CardNexusJobCounts(int Total, int Succeeded, int Failed);

/// <summary>A row of an import that was refused; <see cref="Row"/> counts from 0.</summary>
public sealed record CardNexusRowError(int Row, string Code, string? Message = null);
