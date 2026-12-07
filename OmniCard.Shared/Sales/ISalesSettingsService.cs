namespace OmniCard.Shared.Sales;

public interface ISalesSettingsService
{
    int? ForSaleLocationId { get; }
    void SetForSaleLocationId(int? id);

    /// <summary>The for-sale location of each site (site id → location id).</summary>
    IReadOnlyDictionary<int, int> SiteForSaleLocationIds { get; }

    /// <summary>Sets (or, with null, clears) one site's for-sale location.</summary>
    void SetSiteForSaleLocation(int siteId, int? locationId);

    /// <summary>Points every for-sale setting that names <paramref name="fromId"/> at <paramref name="toId"/>
    /// (a merged location). True when something changed.</summary>
    bool RepointForSaleLocation(int fromId, int toId);

    /// <summary>Moves a deleted site's for-sale location to <paramref name="toSiteId"/>, unless that site
    /// already has one.</summary>
    void MoveSiteForSaleLocation(int fromSiteId, int toSiteId);

    /// <summary>Whether marking a listing as picked physically moves the card to the for-sale location
    /// (true, the default) or leaves it where it is (false).</summary>
    bool MovePickedToForSaleLocation { get; }
    void SetMovePickedToForSaleLocation(bool move);

    /// <summary>Whether the order editor's add-card search ignores the game selector and offers listed
    /// cards of every game (false, the default, follows the selector).</summary>
    bool OrderSearchAllGames { get; }
    void SetOrderSearchAllGames(bool allGames);

    CompanyProfile GetCompany();
    void SaveCompany(CompanyProfile company);
    ReceiptSettings GetReceipt();
    void SaveReceipt(ReceiptSettings receipt);

    /// <summary>Copies the chosen image into the data directory and returns the stored
    /// path relative to the data directory (does not persist it — the caller assigns it
    /// to <see cref="CompanyProfile.LogoPath"/> and saves).</summary>
    string SetLogo(string sourcePath);

    /// <summary>Persisted width (px) of the Orders view editor panel (null = use default).</summary>
    double? OrdersEditorWidth { get; }
    void SetOrdersEditorWidth(double width);

    /// <summary>Whether the Orders view editor panel is collapsed.</summary>
    bool OrdersEditorCollapsed { get; }
    void SetOrdersEditorCollapsed(bool collapsed);

    /// <summary>The customizable Sales/Orders kanban lanes, in board order. Returns the built-in
    /// defaults (<see cref="WorkflowLane.Defaults"/>) when nothing has been saved yet — never
    /// empty.</summary>
    IReadOnlyList<WorkflowLane> GetWorkflowLanes();

    /// <summary>Persists the kanban lane configuration (board order preserved).</summary>
    void SaveWorkflowLanes(IEnumerable<WorkflowLane> lanes);
}
