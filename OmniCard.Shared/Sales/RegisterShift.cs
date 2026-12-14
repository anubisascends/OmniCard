namespace OmniCard.Shared.Sales;

/// <summary>
/// One shift of a site's register (Sales ▸ Counter): opened with a cash float, closed with a count of the drawer.
/// A site has at most one open shift. Every payment taken on an order of the site while it is open is stamped with
/// it (<see cref="OrderPayment.ShiftId"/>), so the drawer's expected cash = <see cref="OpeningFloat"/> + the
/// shift's cash payments (net of change and refunds) + its <see cref="CashMovement"/>s.
/// </summary>
public class RegisterShift
{
    public const int MaxNotesLength = 500;

    public int Id { get; set; }
    public int SiteId { get; set; }
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public int? OpenedByUserId { get; set; }
    public string OpenedByName { get; set; } = "";
    public decimal OpeningFloat { get; set; }

    public DateTime? ClosedAt { get; set; }
    public int? ClosedByUserId { get; set; }
    public string? ClosedByName { get; set; }
    /// <summary>The cash counted in the drawer at close.</summary>
    public decimal? CountedCash { get; set; }
    /// <summary>The cash the drawer should have held at close, kept so the Z report never changes afterwards.</summary>
    public decimal? ExpectedCash { get; set; }
    public string? Notes { get; set; }

    public List<CashMovement> Movements { get; set; } = [];
}

/// <summary>Cash into or out of the drawer that isn't a sale: a payout (paying for something from the till), a drop
/// (cash taken to the safe or bank) or cash added to the float.</summary>
public enum CashMovementType { Payout, Drop, PaidIn }

public class CashMovement
{
    public const int MaxReasonLength = 200;

    public int Id { get; set; }
    public int ShiftId { get; set; }
    public CashMovementType Type { get; set; }
    /// <summary>Always positive: the type says which way it went.</summary>
    public decimal Amount { get; set; }
    public string? Reason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = "";

    /// <summary>What it did to the drawer: in for <see cref="CashMovementType.PaidIn"/>, out otherwise.</summary>
    public decimal SignedAmount => Type == CashMovementType.PaidIn ? Amount : -Amount;
}
