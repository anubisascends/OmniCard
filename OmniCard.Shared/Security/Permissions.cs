namespace OmniCard.Shared.Security;

/// <summary>
/// The fixed, code-defined catalog of granular per-section permissions. This is the single source of
/// truth referenced by server-side enforcement (<c>RequirePermissionAttribute</c>), role seeding, and
/// the Administration UI (exposed to the SPA via <c>GET /api/meta/permissions</c>).
///
/// <para>Keys follow <c>area.action</c> (or <c>area.sub.action</c>). Admin accounts
/// (<see cref="Settings.User.IsAdmin"/>/<see cref="Settings.User.IsSystem"/>) bypass this catalog and
/// hold ALL permissions. User/role management is gated on admin, not on any key here.</para>
///
/// <para>The Components tab (open-source attribution) is intentionally NOT represented here — it is
/// always viewable for every signed-in user.</para>
/// </summary>
public static class Permissions
{
    // Dashboard
    public const string DashboardView = "dashboard.view";
    /// <summary>Write SQL widgets: read-only SELECTs over the whole database (except user accounts).
    /// Without it a user can still show the SQL widgets on everyone's default dashboard.</summary>
    public const string DashboardSql = "dashboard.sql";

    // Scan
    public const string ScanView = "scan.view";
    public const string ScanCommit = "scan.commit";
    /// <summary>Upload a zip of scan images to become background scan batches (Scan ▸ Upload zip).</summary>
    public const string ScanUpload = "scan.upload";

    // Collection
    public const string CollectionView = "collection.view";
    public const string CollectionEdit = "collection.edit";
    public const string CollectionDelete = "collection.delete";
    public const string CollectionExport = "collection.export";

    // Locations
    public const string LocationsView = "locations.view";
    public const string LocationsCreate = "locations.create";
    public const string LocationsEdit = "locations.edit";
    public const string LocationsDelete = "locations.delete";

    // Binder
    public const string BinderView = "binder.view";
    public const string BinderEdit = "binder.edit";

    // Sets
    public const string SetsView = "sets.view";
    public const string SetsExport = "sets.export";

    // Inventory
    public const string InventoryView = "inventory.view";
    public const string InventoryCreate = "inventory.create";
    public const string InventoryEdit = "inventory.edit";
    public const string InventoryDelete = "inventory.delete";
    /// <summary>Open sealed product into what was inside (Inventory ▸ Open product): the cost moves to the new lots.</summary>
    public const string InventoryOpen = "inventory.open";
    /// <summary>Take copies out of inventory without a sale: gifts, giveaways, damage, losses. Gives value away, so it
    /// is its own right.</summary>
    public const string InventoryWriteOff = "inventory.writeoff";

    // Purchasing (buying sealed stock from suppliers). View shows purchase orders with their costs, like the
    // Inventory page shows lot costs.
    public const string PurchasingView = "purchasing.view";
    /// <summary>Suppliers, purchase orders, reorder points and Reorder.</summary>
    public const string PurchasingManage = "purchasing.manage";
    /// <summary>Receive deliveries into stock.</summary>
    public const string PurchasingReceive = "purchasing.receive";

    // Stock transfers between sites.
    /// <summary>See the transfers of the sites one can read.</summary>
    public const string TransfersView = "transfers.view";
    /// <summary>Create, change, request and dispatch transfers, and cancel ones not dispatched yet.</summary>
    public const string TransfersManage = "transfers.manage";
    /// <summary>Receive transfers. A shortage found while receiving is written off as shrinkage.</summary>
    public const string TransfersReceive = "transfers.receive";
    /// <summary>Cancel a transfer that is already on its way: its copies go back to the sending site.</summary>
    public const string TransfersCancel = "transfers.cancel";

    // Lists
    public const string ListsView = "lists.view";
    public const string ListsCreate = "lists.create";
    public const string ListsEdit = "lists.edit";
    public const string ListsDelete = "lists.delete";
    public const string ListsCommit = "lists.commit";

    // Trades
    public const string TradesView = "trades.view";
    public const string TradesCreate = "trades.create";
    public const string TradesFinalize = "trades.finalize";
    public const string TradesCancel = "trades.cancel";

    // Labels
    /// <summary>Print card labels from a saved label template.</summary>
    public const string LabelsPrint = "labels.print";
    /// <summary>Create, design and delete label templates.</summary>
    public const string LabelsEdit = "labels.edit";

    // Import / Export
    public const string ImportRun = "import.run";
    public const string ExportRun = "export.run";

    // Sales · Orders
    public const string SalesOrdersView = "sales.orders.view";
    public const string SalesOrdersCreate = "sales.orders.create";
    public const string SalesOrdersEdit = "sales.orders.edit";
    public const string SalesOrdersDelete = "sales.orders.delete";
    public const string SalesOrdersImport = "sales.orders.import";
    /// <summary>Mark orders shipped by scanning their label (the Ship page) — narrower than Edit, for a
    /// shipping desk. Edit also grants it.</summary>
    public const string SalesOrdersShip = "sales.orders.ship";

    // Sales · Customers
    public const string SalesCustomersView = "sales.customers.view";
    public const string SalesCustomersCreate = "sales.customers.create";
    public const string SalesCustomersEdit = "sales.customers.edit";
    public const string SalesCustomersDelete = "sales.customers.delete";
    /// <summary>Manually credit or debit a customer's store credit (intake trade credit is issued by Buy).</summary>
    public const string SalesCustomersCredit = "sales.customers.credit";

    // Sales · Customer holds
    /// <summary>See customers' buy lists and the copies held for them.</summary>
    public const string SalesHoldsView = "sales.holds.view";
    /// <summary>Edit customers' buy lists and act on holds (confirm, contact, extend, fulfil, release).</summary>
    public const string SalesHoldsManage = "sales.holds.manage";

    // Sales · Listings
    public const string SalesListingsView = "sales.listings.view";
    public const string SalesListingsCreate = "sales.listings.create";
    public const string SalesListingsEdit = "sales.listings.edit";
    public const string SalesListingsDelete = "sales.listings.delete";
    public const string SalesListingsPick = "sales.listings.pick";
    /// <summary>Accept, decline, counter or cancel buyers' offers on CardNexus: it commits the store to a price.</summary>
    public const string SalesListingsOffers = "sales.listings.offers";

    // Sales · Pricing
    /// <summary>Edit pricing rules and the automatic reprice, and run a reprice (apply rule prices to listings and
    /// sealed shelf prices).</summary>
    public const string SalesPricing = "sales.pricing.manage";

    // Sales · Kiosk
    /// <summary>See the customer kiosk's pick-list queue.</summary>
    public const string SalesKioskView = "sales.kiosk.view";
    /// <summary>Claim, edit, cancel kiosk pick lists and turn them into orders.</summary>
    public const string SalesKioskFulfill = "sales.kiosk.fulfill";

    // Sales · Counter (the register). No "view": the Viewer baseline must not ring up sales.
    /// <summary>Ring up and take payment for counter sales (at the shelf price).</summary>
    public const string SalesCounterSell = "sales.counter.sell";
    /// <summary>Give line and cart discounts at the counter.</summary>
    public const string SalesCounterDiscount = "sales.counter.discount";
    /// <summary>Change a price away from the shelf price at the counter.</summary>
    public const string SalesCounterPrice = "sales.counter.price";
    /// <summary>Void a same-day counter sale, and refund money on any return of a counter sale.</summary>
    public const string SalesCounterRefund = "sales.counter.refund";
    /// <summary>Open and close a site's register shift, and record cash paid in or out of the drawer.</summary>
    public const string SalesCounterShift = "sales.counter.shift";
    /// <summary>Take payment for a sale whose discounts are over the counter's discount limit.</summary>
    public const string SalesCounterLargeDiscount = "sales.counter.largediscount";

    // Sales · Pre-orders (customers reserving sealed product before it arrives; picked up at the counter).
    /// <summary>See the pre-order list and what's waiting per product.</summary>
    public const string SalesPreOrdersView = "sales.preorders.view";
    /// <summary>Book, change and cancel pre-orders, take deposits, allocate stock, mark customers told.</summary>
    public const string SalesPreOrdersManage = "sales.preorders.manage";

    // Events (tournaments, prereleases, open play).
    /// <summary>See the events and who signed up.</summary>
    public const string EventsView = "events.view";
    /// <summary>Sign customers up, check them in, and give up or release seats.</summary>
    public const string EventsCheckIn = "events.checkin";
    /// <summary>Create, change, publish and cancel events, and sync them with Google Calendar.</summary>
    public const string EventsManage = "events.manage";

    // Intake (buying singles over the counter). Deliberately no "view" action: the Viewer baseline
    // (every *.view) must not be able to quote or see what was paid.
    /// <summary>Scan a seller's cards and see the cash / trade quote.</summary>
    public const string IntakeQuote = "intake.quote";
    /// <summary>Buy the quoted cards: add them to the intake location and pay cash or store credit.</summary>
    public const string IntakeBuy = "intake.buy";
    /// <summary>Review the intake history (who bought what, from whom, at what price).</summary>
    public const string IntakeHistory = "intake.history";

    // Reports. Deliberately no "view" action: the Viewer baseline (every *.view) must not see costs and margins.
    /// <summary>Sales, payments, stock aging and sealed stock reports, and the daily journal.</summary>
    public const string ReportsRead = "reports.read";
    /// <summary>Write and run your own read-only SQL in Reports ▸ Custom SQL reports, and save, change or delete
    /// the saved ones (running a saved report needs only <see cref="ReportsRead"/>).</summary>
    public const string ReportsSql = "reports.sql";
    /// <summary>The store's books: accounting journal exports and the sales tax report.</summary>
    public const string ReportsFinancials = "reports.financials";

    // Audit log. Deliberately no "view" action: the Viewer baseline (every *.view) must not read who overrode what.
    /// <summary>Read the audit log (price overrides, discounts, voids, refunds, adjustments, register counts).</summary>
    public const string AuditRead = "audit.read";

    // Settings
    public const string SettingsView = "settings.view";
    public const string SettingsEdit = "settings.edit";

    // Deck Types
    public const string DeckTypesView = "decktypes.view";
    public const string DeckTypesEdit = "decktypes.edit";

    // Catalog Data
    public const string CatalogView = "catalog.view";
    public const string CatalogRefresh = "catalog.refresh";

    // eBay
    public const string EbayView = "ebay.view";
    public const string EbayManage = "ebay.manage";

    /// <summary>The catalog grouped by feature section, in display order, for the admin checklist UI.</summary>
    public static readonly IReadOnlyList<PermissionGroup> Catalog =
    [
        new("dashboard", "Dashboard",
        [
            new(DashboardView, "view", "View"),
            new(DashboardSql, "sql", "Write SQL widgets"),
        ]),
        new("scan", "Scan",
        [
            new(ScanView, "view", "View"),
            new(ScanCommit, "commit", "Commit scans"),
            new(ScanUpload, "upload", "Upload zip batches"),
        ]),
        new("collection", "Collection",
        [
            new(CollectionView, "view", "View"),
            new(CollectionEdit, "edit", "Edit"),
            new(CollectionDelete, "delete", "Delete"),
            new(CollectionExport, "export", "Export"),
        ]),
        new("locations", "Locations",
        [
            new(LocationsView, "view", "View"),
            new(LocationsCreate, "create", "Create"),
            new(LocationsEdit, "edit", "Edit"),
            new(LocationsDelete, "delete", "Delete"),
        ]),
        new("binder", "Binder",
        [
            new(BinderView, "view", "View"),
            new(BinderEdit, "edit", "Edit"),
        ]),
        new("sets", "Sets",
        [
            new(SetsView, "view", "View"),
            new(SetsExport, "export", "Export want list"),
        ]),
        new("inventory", "Inventory",
        [
            new(InventoryView, "view", "View"),
            new(InventoryCreate, "create", "Create"),
            new(InventoryEdit, "edit", "Edit"),
            new(InventoryDelete, "delete", "Delete"),
            new(InventoryOpen, "open", "Open sealed product"),
            new(InventoryWriteOff, "writeoff", "Remove from inventory (gifts, damage, losses)"),
        ]),
        new("purchasing", "Purchasing",
        [
            new(PurchasingView, "view", "View purchase orders and low stock"),
            new(PurchasingManage, "manage", "Manage suppliers, purchase orders and reorder points"),
            new(PurchasingReceive, "receive", "Receive deliveries"),
        ]),
        new("transfers", "Stock transfers",
        [
            new(TransfersView, "view", "View transfers"),
            new(TransfersManage, "manage", "Create, request and dispatch transfers"),
            new(TransfersReceive, "receive", "Receive transfers"),
            new(TransfersCancel, "cancel", "Cancel transfers in transit"),
        ]),
        new("lists", "Lists",
        [
            new(ListsView, "view", "View"),
            new(ListsCreate, "create", "Create"),
            new(ListsEdit, "edit", "Edit"),
            new(ListsDelete, "delete", "Delete"),
            new(ListsCommit, "commit", "Commit to collection"),
        ]),
        new("trades", "Trades",
        [
            new(TradesView, "view", "View"),
            new(TradesCreate, "create", "Create"),
            new(TradesFinalize, "finalize", "Finalize"),
            new(TradesCancel, "cancel", "Cancel"),
        ]),
        new("labels", "Labels",
        [
            new(LabelsPrint, "print", "Print labels"),
            new(LabelsEdit, "edit", "Manage label templates"),
        ]),
        new("import", "Import",
        [
            new(ImportRun, "run", "Run import"),
        ]),
        new("export", "Export",
        [
            new(ExportRun, "run", "Run export"),
        ]),
        new("sales.orders", "Sales · Orders",
        [
            new(SalesOrdersView, "view", "View"),
            new(SalesOrdersCreate, "create", "Create"),
            new(SalesOrdersEdit, "edit", "Edit"),
            new(SalesOrdersDelete, "delete", "Delete"),
            new(SalesOrdersImport, "import", "Import orders"),
            new(SalesOrdersShip, "ship", "Ship (scan labels)"),
        ]),
        new("sales.customers", "Sales · Customers",
        [
            new(SalesCustomersView, "view", "View"),
            new(SalesCustomersCreate, "create", "Create"),
            new(SalesCustomersEdit, "edit", "Edit"),
            new(SalesCustomersDelete, "delete", "Delete"),
            new(SalesCustomersCredit, "credit", "Adjust store credit and reward points"),
        ]),
        new("sales.holds", "Sales · Customer holds",
        [
            new(SalesHoldsView, "view", "View customer buy lists and holds"),
            new(SalesHoldsManage, "manage", "Edit customer buy lists and manage holds"),
        ]),
        new("sales.listings", "Sales · Listings",
        [
            new(SalesListingsView, "view", "View"),
            new(SalesListingsCreate, "create", "Create"),
            new(SalesListingsEdit, "edit", "Edit"),
            new(SalesListingsDelete, "delete", "Delete"),
            new(SalesListingsPick, "pick", "Pick / mark picked"),
            new(SalesListingsOffers, "offers", "Answer CardNexus offers"),
        ]),
        new("sales.pricing", "Sales · Pricing",
        [
            new(SalesPricing, "manage", "Pricing rules, bulk pricing and reprice"),
        ]),
        new("sales.kiosk", "Sales · Kiosk",
        [
            new(SalesKioskView, "view", "View pick-list queue"),
            new(SalesKioskFulfill, "fulfill", "Fulfill pick lists"),
        ]),
        new("sales.counter", "Sales · Counter",
        [
            new(SalesCounterSell, "sell", "Ring up sales"),
            new(SalesCounterDiscount, "discount", "Give discounts"),
            new(SalesCounterPrice, "price", "Change prices"),
            new(SalesCounterRefund, "refund", "Void sales and refund counter returns"),
            new(SalesCounterShift, "shift", "Open and close the register"),
            new(SalesCounterLargeDiscount, "largediscount", "Give discounts over the limit"),
        ]),
        new("sales.preorders", "Sales · Pre-orders",
        [
            new(SalesPreOrdersView, "view", "View pre-orders"),
            new(SalesPreOrdersManage, "manage", "Book and manage pre-orders"),
        ]),
        new("events", "Events",
        [
            new(EventsView, "view", "View events and rosters"),
            new(EventsCheckIn, "checkin", "Sign up and check in players"),
            new(EventsManage, "manage", "Create and manage events"),
        ]),
        new("intake", "Intake",
        [
            new(IntakeQuote, "quote", "Scan and quote"),
            new(IntakeBuy, "buy", "Buy cards"),
            new(IntakeHistory, "history", "View history"),
        ]),
        new("reports", "Reports",
        [
            new(ReportsRead, "read", "Sales and stock reports"),
            new(ReportsSql, "sql", "Write custom SQL reports"),
            new(ReportsFinancials, "financials", "Accounting export and sales tax"),
        ]),
        new("audit", "Audit log",
        [
            new(AuditRead, "read", "Read the audit log"),
        ]),
        new("settings", "Settings",
        [
            new(SettingsView, "view", "View"),
            new(SettingsEdit, "edit", "Edit"),
        ]),
        new("decktypes", "Deck Types",
        [
            new(DeckTypesView, "view", "View"),
            new(DeckTypesEdit, "edit", "Edit"),
        ]),
        new("catalog", "Catalog Data",
        [
            new(CatalogView, "view", "View"),
            new(CatalogRefresh, "refresh", "Refresh"),
        ]),
        new("ebay", "eBay",
        [
            new(EbayView, "view", "View"),
            new(EbayManage, "manage", "Manage / connect"),
        ]),
    ];

    /// <summary>Every valid permission key (order-independent set).</summary>
    public static readonly IReadOnlySet<string> All =
        Catalog.SelectMany(g => g.Permissions).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>All <c>*.view</c> keys — the view-only baseline granted to the seeded "Viewer" role.</summary>
    public static readonly IReadOnlySet<string> ViewOnly =
        Catalog.SelectMany(g => g.Permissions)
               .Where(p => p.Action == "view")
               .Select(p => p.Key)
               .ToHashSet(StringComparer.Ordinal);

    /// <summary>True when <paramref name="key"/> is a known permission in the catalog.</summary>
    public static bool IsValid(string? key) => key is not null && All.Contains(key);
}

/// <summary>A feature-section grouping of permissions for the admin checklist UI.</summary>
public sealed record PermissionGroup(string Key, string Label, IReadOnlyList<PermissionDef> Permissions);

/// <summary>A single permission: its full key, the short action name, and a default English label.</summary>
public sealed record PermissionDef(string Key, string Action, string Label);
