using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Pricing;

/// <summary>The identity a price belongs to (see <see cref="PriceSnapshot"/>).</summary>
public sealed record PriceItemKey(PriceItemKind Kind, CardGame Game, string ItemId, bool Foil);

/// <summary>One step of a price series.</summary>
public sealed record PricePoint(DateOnly Date, decimal? Market, decimal? Low);

public enum PriceMoveDirection
{
    Both,
    Up,
    Down,
}

/// <summary>How movers treat bulk cards (<see cref="BulkRules"/>).</summary>
public enum PriceMoversBulk
{
    /// <summary>Every mover.</summary>
    All,
    /// <summary>Leave out items that were bulk and still are.</summary>
    Hide,
    /// <summary>Only items that were bulk at the window's start and aren't now (bulk breakouts); the
    /// <see cref="PriceMoversQuery.MinPercent"/> and <see cref="PriceMoversQuery.MinPrice"/> limits don't apply.</summary>
    Left,
}

/// <summary>Which held items count as movers: market moved at least <see cref="MinPercent"/> since the price on or
/// before <see cref="Days"/> days ago, and either price is at least <see cref="MinPrice"/>.</summary>
public sealed record PriceMoversQuery
{
    public CardGame? Game { get; init; }
    public int Days { get; init; } = 7;
    public decimal MinPercent { get; init; } = 10m;
    public decimal MinPrice { get; init; } = 1m;
    public PriceMoveDirection Direction { get; init; } = PriceMoveDirection.Both;
    public PriceMoversBulk Bulk { get; init; } = PriceMoversBulk.All;
    public int Limit { get; init; } = 100;
}

/// <summary>A held item whose market price moved: where it was, where it is, and how much of it the store has and
/// lists (a listing far under the new market stands out).</summary>
public sealed record PriceMover
{
    public required PriceItemKey Key { get; init; }
    /// <summary>One store product of this item (for links and pictures).</summary>
    public int ProductId { get; init; }
    public string Name { get; init; } = "";
    public string? SetCode { get; init; }
    public string? SetName { get; init; }
    public string? CollectorNumber { get; init; }
    public string? ImageUri { get; init; }
    public decimal OldPrice { get; init; }
    public DateOnly OldDate { get; init; }
    public decimal NewPrice { get; init; }
    public DateOnly NewDate { get; init; }
    public decimal ChangePercent { get; init; }
    public int Copies { get; init; }
    public int ListedCopies { get; init; }
    /// <summary>The lowest price it is listed at (any channel), or null when not listed.</summary>
    public decimal? ListedPrice { get; init; }
}
