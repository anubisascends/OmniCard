namespace OmniCard.Shared.Sales;

/// <summary>
/// Copies of a shipped or completed order coming back: which lines and how many, whether they went back into stock,
/// and what was refunded. The refund itself is recorded as negative <see cref="OrderPayment"/>s pointing at the
/// return (<see cref="OrderPayment.ReturnId"/>). A void is a return of everything on a same-day counter sale.
/// </summary>
public class OrderReturn
{
    public const int MaxReasonLength = 300;

    public int Id { get; set; }
    public int OrderId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";
    public string? Reason { get; set; }
    /// <summary>The money given back (the sum of the return's refund payments).</summary>
    public decimal RefundTotal { get; set; }
    /// <summary>A void: the whole same-day counter sale was taken back.</summary>
    public bool IsVoid { get; set; }

    public List<OrderReturnLine> Lines { get; set; } = [];
}

/// <summary>Copies of one order line in a <see cref="OrderReturn"/>.</summary>
public class OrderReturnLine
{
    public int Id { get; set; }
    public int ReturnId { get; set; }
    public int OrderLineId { get; set; }
    public int Quantity { get; set; }
    /// <summary>What these copies' share of the refund was (tax included).</summary>
    public decimal Refund { get; set; }
    /// <summary>Whether the copies went back into stock (false: damaged, kept by the customer, never sent back).</summary>
    public bool Restocked { get; set; }
    /// <summary>The lot the copies went back into (no FK: the lot may since be sold or deleted).</summary>
    public int? RestockLotId { get; set; }
    /// <summary>Where they went, as it was named then (with the lane: <c>Red Box ▸ 2</c>).</summary>
    public string? LocationName { get; set; }
}
