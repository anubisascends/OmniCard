using System.ComponentModel.DataAnnotations.Schema;

namespace OmniCard.Shared.Sales;

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    /// <summary>The lot this line sold (nullable — the lot may be removed once shipped).</summary>
    public int? LotId { get; set; }
    public int? ProductId { get; set; }
    public string NameSnapshot { get; set; } = "";
    public string? SetSnapshot { get; set; }
    public string? ConditionSnapshot { get; set; }
    public bool IsFoilSnapshot { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal UnitSalePrice { get; set; }

    /// <summary>When this line's copies left inventory (its Sell movement was written), else null. Set once:
    /// moving a shipped order back and shipping it again never takes the copies out twice, and a line whose
    /// stock is out no longer reserves copies, can't be removed and keeps its order from being deleted.</summary>
    public DateTime? StockRecordedAt { get; set; }

    /// <summary>Identifies lines that represent the same distinct item (for grouping identical
    /// lines in the UI/receipt) — not persisted.</summary>
    [NotMapped]
    public string GroupKey => $"{NameSnapshot}|{SetSnapshot}|{ConditionSnapshot}|{IsFoilSnapshot}|{UnitSalePrice}";
}
