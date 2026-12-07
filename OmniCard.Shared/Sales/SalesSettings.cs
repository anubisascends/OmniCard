namespace OmniCard.Shared.Sales;

public class SalesSettings
{
    /// <summary>The for-sale location from before sites; it only counts for its own location's site.</summary>
    public int? ForSaleLocationId { get; set; }

    /// <summary>The for-sale location of each site (site id → location id). Picked cards move to the one of
    /// their own site, never to another building.</summary>
    public Dictionary<int, int> SiteForSaleLocationIds { get; set; } = [];

    /// <summary>Every for-sale location named anywhere (the per-site ones and the one from before sites).</summary>
    public IEnumerable<int> AllForSaleLocations() =>
        SiteForSaleLocationIds.Values.Concat(ForSaleLocationId is int id ? [id] : []).Distinct();

    /// <summary>Whether marking a listing as picked physically moves the card to
    /// <see cref="ForSaleLocationId"/>. When false, picking only flips the listing's status and
    /// leaves the card in its current location. Defaults to true (the historical behavior).</summary>
    public bool MovePickedToForSaleLocation { get; set; } = true;

    /// <summary>Whether the order editor's add-card search covers listings of every game instead of
    /// following the app's game selector. Store-wide (applies to everyone who edits orders).</summary>
    public bool OrderSearchAllGames { get; set; }
    public CompanyProfile Company { get; set; } = new();
    public ReceiptSettings Receipt { get; set; } = new();

    /// <summary>Persisted width (px) of the Orders view's editor panel.</summary>
    public double? OrdersEditorWidth { get; set; }
    /// <summary>Whether the Orders view's editor panel is collapsed.</summary>
    public bool OrdersEditorCollapsed { get; set; }

    /// <summary>User-customized kanban lanes for the Sales/Orders board. Null or empty means the
    /// built-in defaults are used (see <see cref="WorkflowLane.Defaults"/>).</summary>
    public List<WorkflowLane>? WorkflowLanes { get; set; }
}
