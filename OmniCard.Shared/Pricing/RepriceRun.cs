namespace OmniCard.Shared.Pricing;

/// <summary>One applied reprice (Sales ▸ Listings / Inventory ▸ Reprice, or the automatic one after a scheduled
/// price update): who ran it, what changed, and what has to be typed in on TCGplayer by hand.</summary>
public class RepriceRun
{
    /// <summary>The most lines kept per run.</summary>
    public const int MaxLines = 5000;

    public long Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// <summary>Who applied it; null for the automatic reprice.</summary>
    public int? UserId { get; set; }
    public bool Automatic { get; set; }
    public int Changed { get; set; }
    public int Failed { get; set; }
    /// <summary>Changed TCGplayer listings: their new price must be typed in on TCGplayer.</summary>
    public int ManualUpdates { get; set; }
    /// <summary>JSON array of <see cref="RepriceRunLine"/>.</summary>
    public string Lines { get; set; } = "[]";
}

/// <summary>One line of a <see cref="RepriceRun"/>. <see cref="Kind"/> is <c>listing</c> or <c>product</c>;
/// <see cref="Outcome"/> is <c>changed</c>, <c>manual</c> (changed here, to be typed in on TCGplayer) or
/// <c>failed</c> (with <see cref="Error"/>).</summary>
public sealed record RepriceRunLine(
    string Kind,
    int Id,
    string Name,
    string? SetCode,
    string? Number,
    string? Condition,
    bool Foil,
    string? Channel,
    int Quantity,
    decimal OldPrice,
    decimal NewPrice,
    string Outcome,
    string? Error = null,
    string? RuleName = null);
