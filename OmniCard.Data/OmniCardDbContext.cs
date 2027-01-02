using Microsoft.EntityFrameworkCore;
using OmniCard.Data.Locations;
using OmniCard.Shared.Accounting;
using OmniCard.Shared.Binder;
using OmniCard.Shared.BuyList;
using OmniCard.Shared.CardNexus;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Dashboard;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Events;
using OmniCard.Shared.Notifications;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Labels;
using OmniCard.Shared.Lists;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Pricing;
using OmniCard.Shared.Purchasing;
using OmniCard.Shared.Reports;
using OmniCard.Shared.Rewards;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Shared.Trades;
using OmniCard.Shared.Views;

namespace OmniCard.Data;

public class OmniCardDbContext : DbContext
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<InventoryLot> Lots => Set<InventoryLot>();
    public DbSet<InventoryMovement> Movements => Set<InventoryMovement>();
    public DbSet<Trade> Trades => Set<Trade>();
    public DbSet<TradeSession> TradeSessions => Set<TradeSession>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<LotTag> LotTags => Set<LotTag>();
    public DbSet<StorageContainer> StorageContainers => Set<StorageContainer>();
    public DbSet<DeckType> DeckTypes => Set<DeckType>();
    public DbSet<DeckBoxMissingCard> DeckBoxMissingCards => Set<DeckBoxMissingCard>();
    public DbSet<BinderDivider> BinderDividers => Set<BinderDivider>();
    public DbSet<StorageLane> StorageLanes => Set<StorageLane>();
    public DbSet<LocationTypeDefinition> LocationTypeDefinitions => Set<LocationTypeDefinition>();
    public DbSet<LocationTypeDepartmentRule> LocationTypeDepartmentRules => Set<LocationTypeDepartmentRule>();
    public DbSet<LocationMovement> LocationMovements => Set<LocationMovement>();
    public DbSet<LocationMovementItem> LocationMovementItems => Set<LocationMovementItem>();
    public DbSet<LocationMovementEdit> LocationMovementEdits => Set<LocationMovementEdit>();
    public DbSet<DeckReturnReport> DeckReturnReports => Set<DeckReturnReport>();
    public DbSet<EbayListing> EbayListings => Set<EbayListing>();
    public DbSet<EbayOrder> EbayOrders => Set<EbayOrder>();
    public DbSet<EbayOrderLine> EbayOrderLines => Set<EbayOrderLine>();
    public DbSet<EbayPayout> EbayPayouts => Set<EbayPayout>();
    public DbSet<EbayFinanceTransaction> EbayFinanceTransactions => Set<EbayFinanceTransaction>();
    public DbSet<EbaySyncLogEntry> EbaySyncLog => Set<EbaySyncLogEntry>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<OrderEdit> OrderEdits => Set<OrderEdit>();
    public DbSet<MismatchLog> MismatchLogs => Set<MismatchLog>();
    public DbSet<FlagResolution> FlagResolutions => Set<FlagResolution>();
    public DbSet<ScanDiagnosticEvent> ScanDiagnosticEvents => Set<ScanDiagnosticEvent>();
    public DbSet<ScanBatch> ScanBatches => Set<ScanBatch>();
    public DbSet<ScanBatchItem> ScanBatchItems => Set<ScanBatchItem>();
    public DbSet<MigrationState> MigrationState => Set<MigrationState>();
    public DbSet<CardList> CardLists => Set<CardList>();
    public DbSet<CardListItem> CardListItems => Set<CardListItem>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<SiteAccessGrant> SiteAccessGrants => Set<SiteAccessGrant>();
    public DbSet<SavedView> SavedViews => Set<SavedView>();
    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();
    public DbSet<CustomSqlReport> CustomSqlReports => Set<CustomSqlReport>();
    public DbSet<AccountingAccountMapping> AccountingAccountMappings => Set<AccountingAccountMapping>();
    public DbSet<AccountingDepartmentRule> AccountingDepartmentRules => Set<AccountingDepartmentRule>();
    public DbSet<AccountingExportBatch> AccountingExportBatches => Set<AccountingExportBatch>();
    public DbSet<SavedViewDefault> SavedViewDefaults => Set<SavedViewDefault>();
    public DbSet<TagRule> TagRules => Set<TagRule>();
    public DbSet<ScanValidationRule> ScanValidationRules => Set<ScanValidationRule>();
    public DbSet<LabelTemplate> LabelTemplates => Set<LabelTemplate>();
    public DbSet<KioskDevice> KioskDevices => Set<KioskDevice>();
    public DbSet<KioskSession> KioskSessions => Set<KioskSession>();
    public DbSet<KioskHold> KioskHolds => Set<KioskHold>();
    public DbSet<CustomerKioskPin> CustomerKioskPins => Set<CustomerKioskPin>();
    public DbSet<IntakeRecord> Intakes => Set<IntakeRecord>();
    public DbSet<IntakeLine> IntakeLines => Set<IntakeLine>();
    public DbSet<StoreCreditEntry> StoreCreditEntries => Set<StoreCreditEntry>();
    public DbSet<OrderPayment> OrderPayments => Set<OrderPayment>();
    public DbSet<RewardLevel> RewardLevels => Set<RewardLevel>();
    public DbSet<RewardDepartmentRule> RewardDepartmentRules => Set<RewardDepartmentRule>();
    public DbSet<RewardPointTransaction> RewardPointTransactions => Set<RewardPointTransaction>();
    public DbSet<GiftCard> GiftCards => Set<GiftCard>();
    public DbSet<GiftCardEntry> GiftCardEntries => Set<GiftCardEntry>();
    public DbSet<OrderReturn> OrderReturns => Set<OrderReturn>();
    public DbSet<OrderReturnLine> OrderReturnLines => Set<OrderReturnLine>();
    public DbSet<PriceSnapshot> PriceSnapshots => Set<PriceSnapshot>();
    public DbSet<PricingRule> PricingRules => Set<PricingRule>();
    public DbSet<RepriceRun> RepriceRuns => Set<RepriceRun>();
    public DbSet<RegisterShift> RegisterShifts => Set<RegisterShift>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<PurchaseReceipt> PurchaseReceipts => Set<PurchaseReceipt>();
    public DbSet<ReorderPoint> ReorderPoints => Set<ReorderPoint>();
    public DbSet<BuyListEntry> BuyListEntries => Set<BuyListEntry>();
    public DbSet<CustomerBuyListItem> CustomerBuyListItems => Set<CustomerBuyListItem>();
    public DbSet<CustomerBuyListMatch> CustomerBuyListMatches => Set<CustomerBuyListMatch>();
    public DbSet<DashboardLayout> DashboardLayouts => Set<DashboardLayout>();
    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();
    public DbSet<RegisterDevice> RegisterDevices => Set<RegisterDevice>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<ProductContentsItem> ProductContents => Set<ProductContentsItem>();
    public DbSet<ProductBarcode> ProductBarcodes => Set<ProductBarcode>();
    public DbSet<ProductOpening> ProductOpenings => Set<ProductOpening>();
    public DbSet<ProductOpeningOutput> ProductOpeningOutputs => Set<ProductOpeningOutput>();
    public DbSet<InventoryWriteOff> InventoryWriteOffs => Set<InventoryWriteOff>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferItem> StockTransferItems => Set<StockTransferItem>();
    public DbSet<PickReport> PickReports => Set<PickReport>();
    public DbSet<PickReportLine> PickReportLines => Set<PickReportLine>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<SlabCertCache> SlabCertCaches => Set<SlabCertCache>();
    public DbSet<CardNexusSettings> CardNexusSettings => Set<CardNexusSettings>();
    public DbSet<CardNexusOrder> CardNexusOrders => Set<CardNexusOrder>();
    public DbSet<CardNexusOrderLine> CardNexusOrderLines => Set<CardNexusOrderLine>();
    public DbSet<CardNexusWebhookEvent> CardNexusWebhookEvents => Set<CardNexusWebhookEvent>();
    public DbSet<CardNexusListing> CardNexusListings => Set<CardNexusListing>();
    public DbSet<CardNexusPush> CardNexusPushes => Set<CardNexusPush>();
    public DbSet<CardNexusBulkJob> CardNexusBulkJobs => Set<CardNexusBulkJob>();
    public DbSet<CardNexusBalance> CardNexusBalances => Set<CardNexusBalance>();
    public DbSet<CardNexusMonthlyReport> CardNexusMonthlyReports => Set<CardNexusMonthlyReport>();
    public DbSet<CardNexusRefundEntry> CardNexusRefundEntries => Set<CardNexusRefundEntry>();
    public DbSet<CardNexusOffer> CardNexusOffers => Set<CardNexusOffer>();
    public DbSet<CardNexusOfferLine> CardNexusOfferLines => Set<CardNexusOfferLine>();
    public DbSet<StoreEvent> StoreEvents => Set<StoreEvent>();
    public DbSet<EventRegistration> EventRegistrations => Set<EventRegistration>();

    public OmniCardDbContext(DbContextOptions<OmniCardDbContext> options) : base(options) { }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        SqliteParity.OnConfiguring(optionsBuilder);

    /// <summary>Whether saving lots checks location types' departments and records <see cref="LocationMovement"/>s
    /// (false on a context that copies a whole store).</summary>
    protected virtual bool TracksLocations => true;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var moves = TracksLocations ? LocationMoveTracker.BeforeSave(this) : null;
        if (moves is null) return base.SaveChanges(acceptAllChangesOnSuccess);
        int saved;
        try
        {
            saved = base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch
        {
            LocationMoveTracker.Failed(this, moves);
            throw;
        }
        LocationMoveTracker.Saved(this, moves);
        return saved;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var moves = TracksLocations ? LocationMoveTracker.BeforeSave(this) : null;
        if (moves is null) return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        int saved;
        try
        {
            saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch
        {
            LocationMoveTracker.Failed(this, moves);
            throw;
        }
        LocationMoveTracker.Saved(this, moves);
        return saved;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite (OmniCard Personal, and the test suite) is made to behave like SQL Server where the app
        // relies on it. See SqliteParity.
        if (Database.IsSqlite())
            SqliteParity.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedOnAdd();
            e.Property(p => p.Game).HasConversion<string>();
            e.Property(p => p.Category).HasConversion<string>();
            // Products made before general retail existed are TCG sealed (or singles, which never read it).
            e.Property(p => p.RetailCategory).HasConversion<string>().HasMaxLength(32)
                .HasDefaultValue(RetailCategory.SealedTcg);
            e.Property(p => p.Sku).HasMaxLength(Product.MaxSkuLength);
            e.Property(p => p.Brand).HasMaxLength(Product.MaxBrandLength);
            e.Property(p => p.IsTaxable).HasDefaultValue(true).HasSentinel(true);
            e.HasIndex(p => p.Sku);
            e.Ignore(p => p.MarketPrice);
            // Task 1 (Phase 3): persisted eBay-derived sealed price, mapped by convention but
            // named explicitly here for discoverability alongside the Ignore(MarketPrice) above.
            e.Property(p => p.LastMarketPrice);
            e.Property(p => p.PriceUpdatedAt);
            e.HasIndex(p => new { p.Game, p.Category });
            e.HasIndex(p => p.Upc);
            e.HasIndex(p => p.TcgplayerProductId);
            e.HasIndex(p => new { p.Game, p.GameCardId, p.Foil, p.FoilType });
            // A department in use can't be deleted (archive it instead).
            e.HasOne<Department>().WithMany().HasForeignKey(p => p.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        // Store departments (Settings ▸ Departments). The seeded ones are part of the schema contract: their system
        // keys are looked up by code, so they're model data like the default site.
        modelBuilder.Entity<Department>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.Property(d => d.SystemKey).HasMaxLength(32);
            e.Property(d => d.Name).IsRequired().HasMaxLength(Department.MaxNameLength);
            e.Property(d => d.Description).HasMaxLength(Department.MaxDescriptionLength);
            e.Property(d => d.TaxRatePercent).HasPrecision(7, 4);
            e.HasIndex(d => d.SystemKey).IsUnique();
            e.HasData(OmniCard.Shared.Inventory.Departments.Seeds.Select(d => new Department
            {
                Id = d.Id, SystemKey = d.SystemKey, Name = d.Name, Description = d.Description, IsActive = true,
                SortOrder = d.SortOrder, CreatedAt = d.CreatedAt, UpdatedAt = d.UpdatedAt,
            }));
        });

        modelBuilder.Entity<InventoryLot>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            // Force SQLite AUTOINCREMENT on the Lots table's rowid so a deleted lot's id is never
            // reused. Without this, INTEGER PRIMARY KEY defaults to plain rowid reuse semantics:
            // if the deleted lot happened to hold the current max id, the very next inserted lot
            // gets that same id back and can be mis-paired with the deleted lot's still-persisted
            // Sell movements in GetRealized/GetMovements (movements are keyed by LotId and are
            // intentionally kept after a lot is deleted).
            // NOTE (residual risk): this annotation only affects newly-created Lots tables (fresh
            // installs, or a fresh EnsureCreated/migration). An already-existing inventory.db has
            // its Lots table already created without AUTOINCREMENT, and SQLite cannot add
            // AUTOINCREMENT to an existing table without a full table rebuild (create new table,
            // copy rows, drop/rename) — which is risky and out of scope here. Pre-existing
            // databases remain narrowly exposed to id reuse until such a migration is written.
            e.HasAnnotation("Sqlite:Autoincrement", true);
            e.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(l => l.ProductId);

            // LocationId is nullable (no location assigned yet); losing the container
            // should not delete the lot, so unset the reference instead.
            e.HasOne<StorageContainer>().WithMany().HasForeignKey(l => l.LocationId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(l => l.LocationId);
            e.Property(l => l.FlagReason).HasConversion<string?>();
            e.Property(l => l.Language).HasMaxLength(16);
            // Four places: an opened box's cost shared among its packs rarely divides into whole cents.
            e.Property(l => l.UnitCost).HasPrecision(18, 4);
            // Grading details; most lots are raw cards, so the index leaves those out.
            e.Property(l => l.GradingCompany).HasConversion<string?>().HasMaxLength(16);
            e.Property(l => l.CertNumber).HasMaxLength(SlabInfo.MaxCertLength);
            e.Property(l => l.Grade).HasMaxLength(SlabInfo.MaxGradeLength);
            e.Property(l => l.GradeDescription).HasMaxLength(SlabInfo.MaxDescriptionLength);
            e.Property(l => l.AutographGrade).HasMaxLength(SlabInfo.MaxAutographLength);
            e.HasIndex(l => l.CertNumber).HasFilter("CertNumber IS NOT NULL");
        });

        // Grading companies' answers about certificates, one per certificate; fetched again when they get old.
        modelBuilder.Entity<SlabCertCache>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedOnAdd();
            e.Property(c => c.Company).HasConversion<string>().HasMaxLength(16);
            e.Property(c => c.CertNumber).IsRequired().HasMaxLength(SlabInfo.MaxCertLength);
            e.HasIndex(c => new { c.Company, c.CertNumber }).IsUnique();
        });

        // The CardNexus connection: the store's (no site) and those of sites with an account of their own.
        modelBuilder.Entity<CardNexusSettings>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedOnAdd();
            e.Property(s => s.SellerAccountId).HasMaxLength(100);
            e.Property(s => s.SellerUsername).HasMaxLength(200);
            e.Property(s => s.SellerCurrency).HasMaxLength(3);
            e.Property(s => s.GrantedScopes).HasMaxLength(2000);
            e.Property(s => s.LastTestStatus).HasConversion<string?>().HasMaxLength(20);
            e.Property(s => s.LastTestError).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
            e.Property(s => s.LastOrderSyncError).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
            e.Property(s => s.LastStockSyncError).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
            e.Property(s => s.LastFinanceSyncError).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
            e.Property(s => s.LastOfferSyncError).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
            e.Property(s => s.FinanceMissingScopes).HasMaxLength(200);
            e.Property(s => s.OfferMissingScopes).HasMaxLength(200);
            e.Property(s => s.NightlyReconcile).HasDefaultValue(false);
            // Unfiltered, so on SQL Server there is one row without a site too.
            e.HasIndex(s => s.SiteId).IsUnique().HasFilter(null);
            e.HasOne<Site>().WithMany().HasForeignKey(s => s.SiteId).OnDelete(DeleteBehavior.Restrict);
        });

        // CardNexus sales. The unique order numbers and event ids keep webhooks and polls that overlap from adding rows.
        modelBuilder.Entity<CardNexusOrder>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Id).ValueGeneratedOnAdd();
            e.Property(o => o.OrderNumber).IsRequired().HasMaxLength(64);
            e.HasIndex(o => o.OrderNumber).IsUnique();
            // No FK to Orders: deleting the OmniCard order keeps this row, so the order isn't made again.
            e.HasIndex(o => o.OrderId);
            e.HasIndex(o => o.BuyerUsername);
            e.Property(o => o.Status).IsRequired().HasMaxLength(40);
            e.Property(o => o.ShippingService).HasMaxLength(20);
            e.Property(o => o.BuyerUsername).IsRequired().HasMaxLength(200);
            e.Property(o => o.BuyerCountry).HasMaxLength(2);
            e.Property(o => o.BuyerContactEmail).HasMaxLength(320);
            e.Property(o => o.ShipToName).HasMaxLength(256);
            e.Property(o => o.ShipToAddress).HasMaxLength(1000);
            e.Property(o => o.ImportVatScheme).HasMaxLength(20);
            e.Property(o => o.ImportVatNumber).HasMaxLength(64);
            e.Property(o => o.Currency).IsRequired().HasMaxLength(3);
            e.Property(o => o.ExchangeRate).HasPrecision(18, 8);
            e.Property(o => o.WebUrl).HasMaxLength(500);
            e.Property(o => o.CancelReason).HasMaxLength(500);
            e.Property(o => o.StampError).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
            e.Property(o => o.TrackingNumber).HasMaxLength(100);
            e.Property(o => o.Carrier).HasMaxLength(100);
            e.Property(o => o.TrackingUrl).HasMaxLength(2048);
            e.Property(o => o.TrackingStatus).HasMaxLength(100);
            e.Property(o => o.LabelState).HasMaxLength(20);
            e.Property(o => o.LabelService).HasMaxLength(200);
            e.Property(o => o.LabelDocumentKind).HasMaxLength(20);
            e.Property(o => o.LabelRequestKey).HasMaxLength(64);
            e.Property(o => o.LabelRequestMethodId).HasMaxLength(200);
            e.Property(o => o.ShipBatchId).HasMaxLength(64);
            e.Property(o => o.ShipAttempts).HasDefaultValue(0);
            e.Property(o => o.ShipError).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
            foreach (var money in new[] { nameof(CardNexusOrder.Subtotal), nameof(CardNexusOrder.ShippingAmount), nameof(CardNexusOrder.SellerFee),
                         nameof(CardNexusOrder.PayoutAmount), nameof(CardNexusOrder.Refunded), nameof(CardNexusOrder.FeesApplied),
                         nameof(CardNexusOrder.RefundNotified) })
                e.Property(money).HasPrecision(18, 2);
            e.Property(o => o.SellerFeePercent).HasPrecision(9, 4);
            e.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.CardNexusOrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CardNexusOrderLine>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.ProductName).IsRequired().HasMaxLength(300);
            e.Property(l => l.Condition).HasMaxLength(20);
            e.Property(l => l.Language).HasMaxLength(20);
            e.Property(l => l.Finish).HasMaxLength(60);
            e.Property(l => l.InventoryId).HasMaxLength(100);
            e.Property(l => l.CustomId).HasMaxLength(200);
            e.Property(l => l.UnitPrice).HasPrecision(18, 2);
        });

        modelBuilder.Entity<CardNexusWebhookEvent>(e =>
        {
            e.HasKey(w => w.Id);
            e.Property(w => w.Id).ValueGeneratedOnAdd();
            e.Property(w => w.EventId).IsRequired().HasMaxLength(CardNexusWebhookEvent.MaxIdLength);
            e.HasIndex(w => w.EventId).IsUnique();
            e.HasIndex(w => w.ProcessedAt);
            e.Property(w => w.Type).IsRequired().HasMaxLength(64);
            e.Property(w => w.OrderNumber).IsRequired().HasMaxLength(64);
            e.Property(w => w.Error).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
        });

        // What the store sells on CardNexus. No FK to Lots: a deleted lot's line has to be taken off CardNexus first.
        modelBuilder.Entity<CardNexusListing>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.HasIndex(l => l.LotId).IsUnique();
            e.HasIndex(l => l.SettingsId);
            e.Property(l => l.CustomId).IsRequired().HasMaxLength(40);
            e.Property(l => l.InventoryLineId).HasMaxLength(100);
            e.Property(l => l.Identity).HasMaxLength(400);
            e.Property(l => l.Finish).HasMaxLength(60);
            e.Property(l => l.Language).HasMaxLength(20);
            e.Property(l => l.Price).HasPrecision(18, 2);
            e.Property(l => l.TargetPrice).HasPrecision(18, 2);
            e.Property(l => l.TargetCurrency).HasMaxLength(3);
            e.Property(l => l.ListedPrice).HasPrecision(18, 2);
            e.Property(l => l.ListedCurrency).HasMaxLength(3);
            e.Property(l => l.ErrorCode).HasMaxLength(64);
            e.Property(l => l.Error).HasMaxLength(CardNexusListing.MaxErrorLength);
        });

        modelBuilder.Entity<CardNexusPush>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedOnAdd();
            e.HasIndex(p => p.SettingsId);
            e.Property(p => p.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(p => p.IdempotencyKey).IsRequired().HasMaxLength(64);
            e.Property(p => p.Body).IsRequired();
        });

        modelBuilder.Entity<CardNexusBulkJob>(e =>
        {
            e.HasKey(j => j.Id);
            e.Property(j => j.Id).ValueGeneratedOnAdd();
            e.HasIndex(j => new { j.SettingsId, j.StartedAt });
            e.Property(j => j.JobId).HasMaxLength(100);
            e.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(j => j.StartedBy).HasMaxLength(256);
            e.Property(j => j.Error).HasMaxLength(OmniCard.Shared.CardNexus.CardNexusSettings.MaxErrorLength);
        });

        // CardNexus's money and offers. They belong to an account (no FK) and go with it, but the refunds belong to the orders.
        modelBuilder.Entity<CardNexusBalance>(e =>
        {
            e.HasKey(b => b.Id);
            e.Property(b => b.Id).ValueGeneratedOnAdd();
            e.HasIndex(b => b.SettingsId).IsUnique();
            e.Property(b => b.Currency).HasMaxLength(3);
            e.Property(b => b.StatsCurrency).HasMaxLength(3);
            foreach (var money in new[] { nameof(CardNexusBalance.Available), nameof(CardNexusBalance.Pending), nameof(CardNexusBalance.AwaitingShipmentValue),
                         nameof(CardNexusBalance.ShippedValue), nameof(CardNexusBalance.PendingFunds) })
                e.Property(money).HasPrecision(18, 2);
        });

        modelBuilder.Entity<CardNexusMonthlyReport>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.ReportId).IsRequired().HasMaxLength(200);
            e.HasIndex(r => new { r.SettingsId, r.ReportId }).IsUnique();
            e.Property(r => r.Status).IsRequired().HasMaxLength(20);
            e.Property(r => r.Currency).IsRequired().HasMaxLength(3);
            e.Property(r => r.SellerFees).HasPrecision(18, 2);
        });

        modelBuilder.Entity<CardNexusRefundEntry>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.HasIndex(r => r.OrderId);
            e.HasIndex(r => r.CreatedAt);
            e.Property(r => r.Goods).HasPrecision(18, 2);
            e.Property(r => r.Shipping).HasPrecision(18, 2);
            e.HasOne<CardNexusOrder>().WithMany().HasForeignKey(r => r.CardNexusOrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CardNexusOffer>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Id).ValueGeneratedOnAdd();
            e.Property(o => o.OfferId).IsRequired().HasMaxLength(CardNexusOffer.MaxIdLength);
            e.HasIndex(o => new { o.SettingsId, o.OfferId }).IsUnique();
            e.HasIndex(o => o.Status);
            e.Property(o => o.Status).IsRequired().HasMaxLength(20);
            e.Property(o => o.BuyerUsername).IsRequired().HasMaxLength(200);
            e.Property(o => o.ProposalId).HasMaxLength(CardNexusOffer.MaxIdLength);
            e.Property(o => o.LinesProposalId).HasMaxLength(CardNexusOffer.MaxIdLength);
            e.Property(o => o.Notified).HasMaxLength(CardNexusOffer.MaxIdLength + 20);
            e.Property(o => o.ProposalBy).HasMaxLength(10);
            e.Property(o => o.AwaitingResponseFrom).HasMaxLength(10);
            e.Property(o => o.VoidReason).HasMaxLength(40);
            e.Property(o => o.Currency).IsRequired().HasMaxLength(3);
            e.Property(o => o.Actions).IsRequired().HasMaxLength(200);
            e.Property(o => o.OfferedAmount).HasPrecision(18, 2);
            e.Property(o => o.OriginalAmount).HasPrecision(18, 2);
            e.Ignore(o => o.ActionList);
            e.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.CardNexusOfferId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CardNexusOfferLine>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.ListingId).IsRequired().HasMaxLength(200);
            e.Property(l => l.ProductName).IsRequired().HasMaxLength(300);
            e.Property(l => l.ImageUrl).HasMaxLength(1000);
            e.Property(l => l.OriginalUnitPrice).HasPrecision(18, 2);
            e.Property(l => l.OfferedUnitPrice).HasPrecision(18, 2);
        });

        modelBuilder.Entity<InventoryMovement>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedOnAdd();
            e.Property(m => m.Type).HasConversion<string>();
            // Four places: a discounted line's net price per copy doesn't always divide into whole cents.
            e.Property(m => m.UnitValue).HasPrecision(18, 4);
            e.HasIndex(m => new { m.ProductId, m.Timestamp });
            e.HasIndex(m => m.OrderLineId);
            e.HasIndex(m => m.OpeningId);
            e.HasIndex(m => m.WriteOffId);
        });

        modelBuilder.Entity<StorageContainer>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedOnAdd();
            e.Property(s => s.ContainerType).HasConversion<string>();
            // A name is unique per game + site (an MTG and a Pokémon "Sales Binder" may share a site). On SQL
            // Server a null Game counts as one value, so "no game" is its own slot — hence no "[Game] IS NOT NULL"
            // filter (EF's default for a nullable unique column). The case-insensitive rule (and SQLite, where
            // nulls never collide) is enforced by StorageContainerService.
            e.HasIndex(s => new { s.Name, s.Game, s.SiteId }).IsUnique().HasFilter(null);

            // The location's fixed game (any type but Bulk); nullable enum stored as string (like InventoryLot.FlagReason).
            // Bounded so the (Name, Game, SiteId) index key stays well under SQL Server's 1700-byte limit.
            e.Property(s => s.Game).HasConversion<string?>().HasMaxLength(32);
            e.Ignore(s => s.DefaultSetCodes);

            // Deck boxes may reference a DeckType (format). Deleting the type unsets the reference
            // rather than the box (SetNull), matching how a lot survives losing its container.
            e.HasOne<DeckType>().WithMany().HasForeignKey(s => s.DeckTypeId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(s => s.DeckTypeId);
            e.Property(s => s.SourceUrl).HasMaxLength(StorageContainer.MaxSourceUrlLength);
            e.Property(s => s.DefaultSets).HasMaxLength(StorageContainer.MaxDefaultSetsLength);

            // Every location belongs to a site (major physical location). The column defaults to the
            // seeded default site so the AddSites migration backfills pre-existing rows; Restrict so a
            // site can't be dropped out from under its locations (the API moves them first).
            e.Property(s => s.SiteId).HasDefaultValue(Site.DefaultSiteId);
            e.HasOne<Site>().WithMany().HasForeignKey(s => s.SiteId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(s => s.SiteId);

            // The user-named type. Restrict: the API moves locations off a type before it's deleted.
            e.HasOne<LocationTypeDefinition>().WithMany().HasForeignKey(s => s.LocationTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            // CollectionCard is not part of this context's model (it lives in the
            // Phase-1 CollectionDbContext shim); ignore the nav so EF doesn't try to
            // pull that unmapped type into this model.
            e.Ignore(s => s.Cards);

            // Derived from IsSystem/AlwaysAvailable — not a stored column.
            e.Ignore(s => s.IsAlwaysAvailable);
        });

        // Location types. The built-in ones are model data like the default site: a location saved without a type
        // gets one of them by id (LocationTypes.IdOf).
        modelBuilder.Entity<LocationTypeDefinition>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).ValueGeneratedOnAdd();
            e.Property(t => t.Name).IsRequired().HasMaxLength(LocationTypeDefinition.MaxNameLength);
            e.Property(t => t.Kind).HasConversion<string>().HasMaxLength(32);
            e.Property(t => t.SystemKey).HasMaxLength(32);
            e.HasIndex(t => t.Name).IsUnique();
            e.HasIndex(t => t.SystemKey).IsUnique();
            e.Ignore(t => t.SupportsBinderLayout);
            e.Ignore(t => t.IsBuiltIn);
            e.HasData(LocationTypes.Seeds);
        });

        modelBuilder.Entity<LocationTypeDepartmentRule>(e =>
        {
            e.HasKey(r => new { r.LocationTypeId, r.Department });
            e.Property(r => r.Department).HasConversion<string>().HasMaxLength(32);
            e.HasOne<LocationTypeDefinition>().WithMany().HasForeignKey(r => r.LocationTypeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LocationMovement>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedOnAdd();
            e.Property(m => m.FromLocationName).HasMaxLength(LocationMovement.MaxNameLength);
            e.Property(m => m.ToLocationName).HasMaxLength(LocationMovement.MaxNameLength);
            e.Property(m => m.MovedByUserName).IsRequired().HasMaxLength(LocationMovement.MaxNameLength);
            e.Property(m => m.SourceAction).HasConversion<string>().HasMaxLength(32);
            e.Property(m => m.Notes).HasMaxLength(LocationMovement.MaxReasonLength);
            e.Property(m => m.LastEditedByUserName).HasMaxLength(LocationMovement.MaxNameLength);
            e.Property(m => m.LastEditReason).HasMaxLength(LocationMovement.MaxReasonLength);
            e.HasIndex(m => m.MovedAt);
            e.HasIndex(m => m.MovedByUserId);
            e.HasIndex(m => m.FromLocationId);
            e.HasIndex(m => m.ToLocationId);
        });

        modelBuilder.Entity<LocationMovementItem>(e =>
        {
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedOnAdd();
            e.Property(i => i.ItemNameSnapshot).IsRequired().HasMaxLength(LocationMovementItem.MaxNameLength);
            e.Property(i => i.DetailSnapshot).HasMaxLength(LocationMovementItem.MaxDetailLength);
            e.Property(i => i.Department).HasConversion<string>().HasMaxLength(32);
            e.Ignore(i => i.IsCard);
            e.HasOne<LocationMovement>().WithMany(m => m.Items).HasForeignKey(i => i.LocationMovementId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.Lot).WithMany().HasForeignKey(i => i.LotId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<LocationMovementEdit>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.EditedByUserName).IsRequired().HasMaxLength(LocationMovement.MaxNameLength);
            e.Property(x => x.Reason).IsRequired().HasMaxLength(LocationMovement.MaxReasonLength);
            e.Property(x => x.ChangesJson).IsRequired();
            e.HasOne<LocationMovement>().WithMany(m => m.Edits).HasForeignKey(x => x.LocationMovementId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Site>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedOnAdd();
            e.Property(s => s.Name).IsRequired().HasMaxLength(200);
            e.Property(s => s.Description).HasMaxLength(1000);
            e.HasIndex(s => s.Name).IsUnique();
            // The default site is part of the schema contract (StorageContainer.SiteId defaults to it),
            // so it's seeded as model data: the migration inserts it, EnsureCreated (tests) does too.
            e.HasData(new Site
            {
                Id = Site.DefaultSiteId,
                Name = Site.DefaultSiteName,
                IsDefault = true,
                SortOrder = 0,
            });
        });

        modelBuilder.Entity<SiteAccessGrant>(e =>
        {
            e.HasKey(g => g.Id);
            e.Property(g => g.Id).ValueGeneratedOnAdd();
            e.Property(g => g.PrincipalType).HasConversion<string>().HasMaxLength(16);
            e.Property(g => g.Level).HasConversion<string>().HasMaxLength(16);
            // One grant per (site, principal); deleting a site drops its grants.
            e.HasIndex(g => new { g.SiteId, g.PrincipalType, g.PrincipalId }).IsUnique();
            e.HasIndex(g => new { g.PrincipalType, g.PrincipalId });
            e.HasOne<Site>().WithMany().HasForeignKey(g => g.SiteId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeckType>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.Property(d => d.Game).HasConversion<string>();
            e.Property(d => d.Name).IsRequired();
            // One deck-type name per game; the seed key is globally unique (only set on built-ins).
            e.HasIndex(d => new { d.Game, d.Name }).IsUnique();
            e.HasIndex(d => d.BuiltInKey).IsUnique();
        });

        // Cards a deck box's linked decklist wants that the user marked "not in collection" at sync time.
        modelBuilder.Entity<DeckBoxMissingCard>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedOnAdd();
            e.Property(m => m.CardName).IsRequired().HasMaxLength(DeckBoxMissingCard.MaxCardNameLength);
            e.Property(m => m.SetCode).HasMaxLength(32);
            e.Property(m => m.CollectorNumber).HasMaxLength(32);
            e.HasIndex(m => new { m.ContainerId, m.CardName }).IsUnique();
            e.HasOne<StorageContainer>().WithMany().HasForeignKey(m => m.ContainerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Named section dividers (bookmarks) in a binder; they go with the binder.
        modelBuilder.Entity<BinderDivider>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.Property(d => d.Name).IsRequired().HasMaxLength(BinderDivider.MaxNameLength);
            e.Property(d => d.Color).HasMaxLength(20);
            e.HasIndex(d => new { d.ContainerId, d.Page });
            e.HasOne<StorageContainer>().WithMany().HasForeignKey(d => d.ContainerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Named lanes of a multi-lane box / display case; they go with the location. A copy's lane is its
        // InventoryLot.Section (the lane name), so there's no FK from lots.
        modelBuilder.Entity<StorageLane>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Name).IsRequired().HasMaxLength(StorageLane.MaxNameLength);
            e.Property(l => l.Game).HasConversion<string?>().HasMaxLength(32);
            e.Property(l => l.DefaultSets).HasMaxLength(StorageContainer.MaxDefaultSetsLength);
            e.Property(l => l.RuleQuery).HasMaxLength(StorageLane.MaxRuleQueryLength);
            e.Ignore(l => l.DefaultSetCodes);
            e.HasIndex(l => new { l.ContainerId, l.Position });
            e.HasOne<StorageContainer>().WithMany().HasForeignKey(l => l.ContainerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Saved put-back reports of deck deconstructions; the lines are a JSON snapshot.
        modelBuilder.Entity<DeckReturnReport>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.DeckBoxName).IsRequired().HasMaxLength(DeckReturnReport.MaxNameLength);
            e.Property(r => r.CreatedBy).HasMaxLength(DeckReturnReport.MaxNameLength);
            e.Property(r => r.LinesJson).IsRequired();
            e.HasIndex(r => new { r.DeckBoxId, r.CreatedUtc });
            e.HasOne<StorageContainer>().WithMany().HasForeignKey(r => r.DeckBoxId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MismatchLog>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedOnAdd();
        });

        modelBuilder.Entity<FlagResolution>(e =>
        {
            e.HasKey(f => f.Id);
            e.Property(f => f.Id).ValueGeneratedOnAdd();
            e.HasIndex(f => f.LotId);

            // A lot can accumulate more than one flag-resolution record over time, so this is a
            // regular (non-unique) FK; deleting the lot removes its flag-resolution history too.
            e.HasOne(f => f.Lot).WithMany()
                .HasForeignKey(f => f.LotId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ScanDiagnosticEvent>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.HasIndex(d => d.ScanHash);
            e.HasIndex(d => d.SessionId);
            e.HasIndex(d => d.EventType);
        });

        // Watched-folder scan batches. The ingest lookup is (Game, FolderKey) among open batches; the
        // nav badge counts unclaimed open batches. Items go with their batch (retention purge).
        modelBuilder.Entity<ScanBatch>(e =>
        {
            e.HasKey(b => b.Id);
            e.Property(b => b.Id).ValueGeneratedOnAdd();
            e.Property(b => b.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(b => b.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(b => b.Name).IsRequired().HasMaxLength(200);
            e.Property(b => b.FolderKey).IsRequired().HasMaxLength(260);
            e.Property(b => b.Condition).HasMaxLength(16);
            e.Property(b => b.Language).HasMaxLength(16);
            e.Property(b => b.ScannerProfileId).HasMaxLength(64);
            e.Property(b => b.ClaimedByName).HasMaxLength(200);
            e.Ignore(b => b.IsOpen);
            e.Ignore(b => b.SetCodeList);
            e.HasIndex(b => new { b.Game, b.FolderKey, b.Status });
            e.HasIndex(b => new { b.Status, b.ClaimedByUserId });
            e.HasMany(b => b.Items).WithOne()
                .HasForeignKey(i => i.ScanBatchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ScanBatchItem>(e =>
        {
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedOnAdd();
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(i => i.State).HasConversion<string>().HasMaxLength(16);
            e.Property(i => i.OriginalFileName).IsRequired().HasMaxLength(260);
            e.Property(i => i.StoredFileName).IsRequired().HasMaxLength(260);
            e.Property(i => i.PreviewFileName).HasMaxLength(260);
            e.Property(i => i.ScannerProfileId).HasMaxLength(64);
            e.Property(i => i.ProcessedPath).HasMaxLength(1024);
            e.Property(i => i.Condition).HasMaxLength(16);
            e.Property(i => i.Language).HasMaxLength(16);
            e.Property(i => i.FoilType).HasMaxLength(64);
            e.Property(i => i.PurchasePrice).HasPrecision(18, 2);
            e.Property(i => i.ContentHash).HasMaxLength(64);
            e.HasIndex(i => new { i.ScanBatchId, i.State, i.Status });
            e.HasIndex(i => i.ContentHash);
        });

        modelBuilder.Entity<EbayListing>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Status).HasConversion<string>();
            e.Property(l => l.ListingType).HasConversion<string>();
            e.HasIndex(l => l.LotId).IsUnique();
            e.HasIndex(l => l.Status);
            e.HasIndex(l => l.EbayItemId);
            e.Property(l => l.ConversionRate).HasPrecision(9, 6);
            e.Property(l => l.ViewSourcesJson).HasMaxLength(500);
            e.Property(l => l.OfferEligible).HasDefaultValue(false);

            // A lot can have at most one eBay listing at a time (unique index above);
            // deleting the lot removes its listing too.
            e.HasOne(l => l.Lot).WithMany()
                .HasForeignKey(l => l.LotId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // eBay order sync (issue #308). Unique eBay ids keep webhook retries and overlapping polls from adding rows.
        modelBuilder.Entity<EbayOrder>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Id).ValueGeneratedOnAdd();
            e.Property(o => o.EbayOrderId).IsRequired().HasMaxLength(EbayOrder.MaxIdLength);
            e.HasIndex(o => o.EbayOrderId).IsUnique();
            // No FK to Orders: deleting the OmniCard order keeps this row, so the order isn't made again.
            e.HasIndex(o => o.OrderId);
            e.HasIndex(o => o.PayoutId);
            e.Property(o => o.BuyerUsername).HasMaxLength(256);
            e.Property(o => o.FulfillmentStatus).HasMaxLength(32);
            e.Property(o => o.PaymentStatus).HasMaxLength(32);
            e.Property(o => o.CancelState).HasMaxLength(32);
            e.Property(o => o.Currency).HasMaxLength(8);
            e.Property(o => o.FulfillmentInstructionsType).HasMaxLength(64);
            e.Property(o => o.ShipToName).HasMaxLength(256);
            e.Property(o => o.ShipToAddress).HasMaxLength(1000);
            e.Property(o => o.PayoutId).HasMaxLength(EbayOrder.MaxIdLength);
            e.Property(o => o.TrackingPushedNumber).HasMaxLength(128);
            e.Property(o => o.TrackingPushError).HasMaxLength(1000);
            foreach (var money in new[] { nameof(EbayOrder.PriceSubtotal), nameof(EbayOrder.DeliveryCost), nameof(EbayOrder.PriceDiscount),
                         nameof(EbayOrder.Tax), nameof(EbayOrder.Total), nameof(EbayOrder.CollectAndRemitTax), nameof(EbayOrder.TotalFeeBasisAmount),
                         nameof(EbayOrder.TotalMarketplaceFee), nameof(EbayOrder.TotalDueSeller), nameof(EbayOrder.RefundTotal),
                         nameof(EbayOrder.NetProceeds), nameof(EbayOrder.FinanceFees), nameof(EbayOrder.ShippingLabelCost),
                         nameof(EbayOrder.FeesApplied), nameof(EbayOrder.ShippingCostApplied), nameof(EbayOrder.RefundNotified) })
                e.Property(money).HasPrecision(18, 2);
            e.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.EbayOrderRowId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EbayOrderLine>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.LineItemId).IsRequired().HasMaxLength(EbayOrder.MaxIdLength);
            e.HasIndex(l => l.LineItemId).IsUnique();
            e.Property(l => l.LegacyItemId).HasMaxLength(EbayOrder.MaxIdLength);
            e.Property(l => l.Sku).HasMaxLength(128);
            e.Property(l => l.Title).HasMaxLength(256);
            e.Property(l => l.LineItemCost).HasPrecision(18, 2);
            e.Property(l => l.Total).HasPrecision(18, 2);
            e.Property(l => l.Tax).HasPrecision(18, 2);
            e.Property(l => l.CollectAndRemitTax).HasPrecision(18, 2);
            e.HasIndex(l => l.LotId);
        });

        modelBuilder.Entity<EbayPayout>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedOnAdd();
            e.Property(p => p.PayoutId).IsRequired().HasMaxLength(EbayOrder.MaxIdLength);
            e.HasIndex(p => p.PayoutId).IsUnique();
            e.Property(p => p.Status).IsRequired().HasMaxLength(32);
            e.Property(p => p.NotifiedStatus).HasMaxLength(32);
            e.Property(p => p.Currency).HasMaxLength(8);
            e.Property(p => p.BankReference).HasMaxLength(128);
            e.Property(p => p.Instrument).HasMaxLength(256);
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.HasIndex(p => p.PayoutDate);
        });

        modelBuilder.Entity<EbayFinanceTransaction>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).ValueGeneratedOnAdd();
            e.Property(t => t.TransactionId).IsRequired().HasMaxLength(EbayOrder.MaxIdLength);
            e.Property(t => t.TransactionType).IsRequired().HasMaxLength(32);
            e.HasIndex(t => new { t.TransactionId, t.TransactionType }).IsUnique();
            e.Property(t => t.TransactionStatus).HasMaxLength(32);
            e.Property(t => t.Currency).HasMaxLength(8);
            e.Property(t => t.EbayOrderId).HasMaxLength(EbayOrder.MaxIdLength);
            e.Property(t => t.PayoutId).HasMaxLength(EbayOrder.MaxIdLength);
            e.Property(t => t.Memo).HasMaxLength(256);
            e.Property(t => t.Amount).HasPrecision(18, 2);
            e.Property(t => t.FeeAmount).HasPrecision(18, 2);
            e.HasIndex(t => t.EbayOrderId);
            e.HasIndex(t => t.PayoutId);
        });

        modelBuilder.Entity<EbaySyncLogEntry>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Kind).IsRequired().HasMaxLength(32);
            e.Property(l => l.Topic).HasMaxLength(64);
            e.Property(l => l.NotificationId).HasMaxLength(128);
            e.Property(l => l.Message).HasMaxLength(EbaySyncLogEntry.MaxMessageLength);
            e.HasIndex(l => l.At);
            e.HasIndex(l => l.NotificationId);
        });

        modelBuilder.Entity<AppNotification>(e =>
        {
            e.HasKey(n => n.Id);
            e.Property(n => n.Id).ValueGeneratedOnAdd();
            e.Property(n => n.Kind).IsRequired().HasMaxLength(AppNotification.MaxKindLength);
            e.Property(n => n.ArgsJson).IsRequired().HasMaxLength(AppNotification.MaxArgsLength);
            e.Property(n => n.Link).HasMaxLength(AppNotification.MaxLinkLength);
            e.Property(n => n.Permission).HasMaxLength(64);
            // No FK to Sites: site delete moves them (SiteService.Delete).
            e.HasIndex(n => n.CreatedAt);
        });

        modelBuilder.Entity<Listing>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Channel).HasConversion<string>();
            e.Property(l => l.Status).HasConversion<string>();
            e.HasIndex(l => l.LotId);
            e.HasIndex(l => l.Status);
        });

        modelBuilder.Entity<Customer>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedOnAdd();
            e.HasIndex(c => c.Name);
            e.Property(c => c.EbayUsername).HasMaxLength(256);
            e.HasIndex(c => c.EbayUsername);
            e.Property(c => c.CardNexusBuyerUsername).HasMaxLength(200);
            e.HasIndex(c => c.CardNexusBuyerUsername);
            e.Property(c => c.TaxExempt).HasDefaultValue(false);
            e.Property(c => c.RewardLevelLocked).HasDefaultValue(false);
            e.Property(c => c.PointsBalance).HasDefaultValue(0);
            // On SQL Server the row version guards it too; this holds on every provider.
            e.Property(c => c.StoreCreditBalance).HasPrecision(18, 2).HasDefaultValue(0m).IsConcurrencyToken();
            e.Property(c => c.LifetimePointsEarned).HasDefaultValue(0);
            e.HasOne<RewardLevel>().WithMany().HasForeignKey(c => c.RewardLevelId).OnDelete(DeleteBehavior.SetNull);
        });

        // Reward program (Settings ▸ Reward program): levels, what each department earns, and the points ledger.
        modelBuilder.Entity<RewardLevel>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Name).IsRequired().HasMaxLength(RewardLevel.MaxNameLength);
            e.Property(l => l.BadgeColor).HasMaxLength(7);
            e.Property(l => l.QualificationType).HasConversion<string>().HasMaxLength(16);
            e.Property(l => l.QualificationThreshold).HasPrecision(18, 2);
            e.Property(l => l.PointMultiplier).HasPrecision(9, 4);
            e.Ignore(l => l.IsRolling);
            e.Ignore(l => l.IsSpend);
        });
        modelBuilder.Entity<RewardDepartmentRule>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.DollarsPerPoint).HasPrecision(18, 4);
            e.HasIndex(r => r.DepartmentId).IsUnique();
            e.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<RewardPointTransaction>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).ValueGeneratedOnAdd();
            e.Property(t => t.Type).HasConversion<string>().HasMaxLength(24);
            e.Property(t => t.QualifyingSpend).HasPrecision(18, 2);
            e.Property(t => t.Description).IsRequired().HasMaxLength(RewardPointTransaction.MaxDescriptionLength);
            e.Property(t => t.CreatedByName).HasMaxLength(256);
            e.HasIndex(t => t.CustomerId);
            e.HasIndex(t => t.OrderId);
            e.HasOne<Customer>().WithMany().HasForeignKey(t => t.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Id).ValueGeneratedOnAdd();
            e.Property(o => o.Channel).HasConversion<string>();
            e.Property(o => o.Status).HasConversion<string>();
            e.HasIndex(o => o.CustomerId);
            e.HasIndex(o => o.Status);
            e.Property(o => o.SiteId).HasDefaultValue(Site.DefaultSiteId);
            e.HasOne<Site>().WithMany().HasForeignKey(o => o.SiteId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(o => o.SiteId);
            // Counter-sale columns. Store defaults (0 / false) so rows from before them read as "none", the same
            // way on a migrated database and a new one.
            e.Property(o => o.CartDiscountPercent).HasPrecision(9, 4);
            e.Property(o => o.CartDiscountAmount).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(o => o.DiscountTotal).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(o => o.TaxTotal).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(o => o.TaxRate).HasPrecision(9, 4).HasDefaultValue(0m);
            e.Property(o => o.PricesIncludeTax).HasDefaultValue(false);
            e.Property(o => o.TaxExempt).HasDefaultValue(false);
            e.Property(o => o.TaxLabel).HasMaxLength(64);
            e.Property(o => o.PointsRedeemed).HasDefaultValue(0);
            e.Property(o => o.PointsWanted).HasDefaultValue(0);
            e.Property(o => o.CartRevision).HasDefaultValue(0);
            e.Property(o => o.StoreCreditApplied).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(o => o.CashierName).HasMaxLength(256);
            e.Property(o => o.IsPreOrder).HasDefaultValue(false);
            e.HasIndex(o => new { o.IsPreOrder, o.Status });
        });

        modelBuilder.Entity<OrderLine>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.HasIndex(l => l.OrderId);
            e.Property(l => l.LanguageSnapshot).HasMaxLength(16);
            e.Property(l => l.FoilTypeSnapshot).HasMaxLength(64);
            e.Property(l => l.UnitCostSnapshot).HasPrecision(18, 4);
            e.Property(l => l.ShelfPrice).HasPrecision(18, 2);
            e.Property(l => l.DiscountAmount).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(l => l.CartDiscountShare).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(l => l.IsAdHoc).HasDefaultValue(false);
            // Lines from before taxes count as taxable. The sentinel is true (the property's own default), so EF
            // leaves an untouched line to the store default and always writes a false.
            e.Property(l => l.Taxable).HasDefaultValue(true).HasSentinel(true);
            e.Property(l => l.SectionSnapshot).HasMaxLength(100);
            e.Property(l => l.DepartmentNameSnapshot).HasMaxLength(Department.MaxNameLength);
            e.Property(l => l.TaxRatePercent).HasPrecision(7, 4);
            e.Property(l => l.TaxAmount).HasPrecision(18, 2);
            e.HasIndex(l => l.EventRegistrationId);
        });

        // Store events (Events page): one row per date, with the customers signed up for it.
        modelBuilder.Entity<StoreEvent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Title).IsRequired().HasMaxLength(StoreEvent.MaxTitleLength);
            e.Property(x => x.EventType).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Game).HasConversion<string?>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.TimeZoneId).IsRequired().HasMaxLength(64);
            e.Property(x => x.EntryFee).HasPrecision(18, 2);
            e.Property(x => x.Description).HasMaxLength(StoreEvent.MaxDescriptionLength);
            e.Property(x => x.PrizeSupportNotes).HasMaxLength(StoreEvent.MaxPrizeNotesLength);
            e.Property(x => x.SeriesId).HasMaxLength(32);
            e.Property(x => x.CreatedByName).HasMaxLength(256);
            e.Property(x => x.GoogleCalendarEventId).HasMaxLength(128);
            e.Property(x => x.GoogleCalendarId).HasMaxLength(256);
            e.Property(x => x.SyncError).HasMaxLength(StoreEvent.MaxSyncErrorLength);
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.Ignore(x => x.CheckInClosesAt);
            e.HasIndex(x => x.StartsAt);
            e.HasIndex(x => x.SeriesId);
            e.HasIndex(x => x.SyncPending);
            e.HasOne<Site>().WithMany().HasForeignKey(x => x.SiteId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.LinkedInventoryProductId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EventRegistration>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.PaymentStatus).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.Source).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.PlayerId).HasMaxLength(EventRegistration.MaxPlayerIdLength);
            e.Property(r => r.CreatedByName).HasMaxLength(256);
            e.Property(r => r.PrizeCredit).HasPrecision(18, 2);
            e.Ignore(r => r.HoldsSeat);
            e.Ignore(r => r.IsActive);
            // One active registration per customer and event, whatever two requests at once try.
            e.HasIndex(r => new { r.EventId, r.CustomerId }).IsUnique().HasFilter(EventRegistration.ActiveFilter);
            e.HasIndex(r => new { r.EventId, r.Status });
            e.HasIndex(r => new { r.Status, r.ReservationExpiresAt });
            e.HasIndex(r => r.CustomerId);
            e.HasOne<StoreEvent>().WithMany().HasForeignKey(r => r.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });

        // Tenders on an order (counter sales): append-only, a refund is a negative payment.
        modelBuilder.Entity<OrderPayment>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedOnAdd();
            e.Property(p => p.Tender).HasConversion<string>().HasMaxLength(16);
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.Property(p => p.Tendered).HasPrecision(18, 2);
            e.Property(p => p.Reference).HasMaxLength(OrderPayment.MaxReferenceLength);
            e.Property(p => p.CreatedByName).HasMaxLength(256);
            e.HasIndex(p => p.OrderId);
            e.HasOne<Order>().WithMany().HasForeignKey(p => p.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => p.ReturnId);
            e.HasIndex(p => p.ShiftId);
        });

        // Register shifts (Sales ▸ Counter): one open per site (kept by RegisterShiftService), cash in/out of the drawer.
        // Purchasing (receiving sealed stock): suppliers, purchase orders and what arrived; reorder points.
        modelBuilder.Entity<Supplier>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Name).HasMaxLength(Supplier.MaxNameLength).IsRequired();
            e.Property(x => x.ContactName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(50);
            e.Property(x => x.AccountNumber).HasMaxLength(100);
            e.Property(x => x.Notes).HasMaxLength(Supplier.MaxNotesLength);
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<PurchaseOrder>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reference).HasMaxLength(PurchaseOrder.MaxReferenceLength);
            e.Property(x => x.Notes).HasMaxLength(PurchaseOrder.MaxNotesLength);
            e.Property(x => x.CreatedByName).HasMaxLength(256);
            e.Property(x => x.Shipping).HasPrecision(18, 2);
            e.Property(x => x.Fees).HasPrecision(18, 2);
            e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.SiteId, x.Status });
            e.HasIndex(x => x.SupplierId);
        });

        modelBuilder.Entity<PurchaseOrderLine>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.NameSnapshot).HasMaxLength(500);
            e.Property(x => x.SetCodeSnapshot).HasMaxLength(50);
            e.Property(x => x.UpcSnapshot).HasMaxLength(50);
            e.Property(x => x.UnitCost).HasPrecision(18, 2);
            e.HasIndex(x => x.ProductId);
        });

        modelBuilder.Entity<PurchaseReceipt>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.LandedUnitCost).HasPrecision(18, 2);
            e.Property(x => x.ReceivedByName).HasMaxLength(256);
            e.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.PurchaseOrderLineId);
        });

        modelBuilder.Entity<ReorderPoint>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ProductId, x.SiteId }).IsUnique();
            e.HasIndex(x => x.SiteId);
        });

        // What a sealed product holds (Inventory ▸ Open product fills an opening from it).
        // A product's other barcodes (Inventory ▸ product ▸ Other barcodes). One barcode, one product.
        modelBuilder.Entity<ProductBarcode>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Code).IsRequired().HasMaxLength(ProductBarcode.MaxCodeLength);
            e.Property(x => x.Key).IsRequired().HasMaxLength(ProductBarcode.MaxCodeLength);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ProductId);
            e.HasIndex(x => x.Key).IsUnique();
        });

        modelBuilder.Entity<ProductContentsItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ProductId);
        });

        // Opened sealed product and what came out of it (no foreign keys: the lots and products may go).
        modelBuilder.Entity<ProductOpening>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.ProductName).HasMaxLength(500);
            e.Property(x => x.SourceSection).HasMaxLength(100);
            e.Property(x => x.UnitCost).HasPrecision(18, 4);
            e.Property(x => x.TotalCost).HasPrecision(18, 4);
            e.Property(x => x.Split).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.OpenedByName).HasMaxLength(256);
            e.Property(x => x.UndoneByName).HasMaxLength(256);
            e.Property(x => x.Note).HasMaxLength(ProductOpening.MaxNoteLength);
            e.HasMany(x => x.Outputs).WithOne().HasForeignKey(o => o.OpeningId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.OpenedAt);
            e.HasIndex(x => x.SiteId);
            e.HasIndex(x => x.ProductId);
        });

        modelBuilder.Entity<ProductOpeningOutput>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Name).HasMaxLength(500);
            e.Property(x => x.UnitCost).HasPrecision(18, 4);
            e.HasIndex(x => x.LotId);
        });

        // Copies taken out of inventory without a sale: gifts, giveaways, damage, losses (no foreign keys).
        modelBuilder.Entity<InventoryWriteOff>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.ProductName).HasMaxLength(500);
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Reason).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.UnitCost).HasPrecision(18, 4);
            e.Property(x => x.UnitMarket).HasPrecision(18, 2);
            e.Property(x => x.RecipientName).HasMaxLength(InventoryWriteOff.MaxRecipientLength);
            e.Property(x => x.Note).HasMaxLength(InventoryWriteOff.MaxNoteLength);
            e.Property(x => x.CreatedByName).HasMaxLength(256);
            e.Property(x => x.SetCode).HasMaxLength(64);
            e.Property(x => x.LocationName).HasMaxLength(200);
            e.Property(x => x.Section).HasMaxLength(100);
            e.Property(x => x.VoidedByName).HasMaxLength(256);
            e.Property(x => x.VoidReason).HasMaxLength(InventoryWriteOff.MaxVoidReasonLength);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.OccurredAt);
            e.HasIndex(x => x.SiteId);
            e.HasIndex(x => x.CustomerId);
        });

        // Stock sent from one site to another. Items hold the copies while they're in transit (no foreign keys to sites,
        // lots, locations or products: any may be gone later).
        modelBuilder.Entity<StockTransfer>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.TransferNumber).IsRequired().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.CarrierOrCourier).HasMaxLength(StockTransfer.MaxCarrierLength);
            e.Property(x => x.TrackingNumber).HasMaxLength(StockTransfer.MaxTrackingLength);
            e.Property(x => x.Notes).HasMaxLength(StockTransfer.MaxNotesLength);
            e.Property(x => x.CreatedByName).HasMaxLength(256);
            e.Property(x => x.DispatchedByName).HasMaxLength(256);
            e.Property(x => x.ReceivedByName).HasMaxLength(256);
            e.Property(x => x.CancelledByName).HasMaxLength(256);
            e.Property(x => x.CancelReason).HasMaxLength(StockTransfer.MaxReasonLength);
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.StockTransferId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TransferNumber).IsUnique();
            e.HasIndex(x => new { x.ToSiteId, x.Status });
            e.HasIndex(x => new { x.FromSiteId, x.Status });
        });

        modelBuilder.Entity<StockTransferItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.ItemType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ProductName).HasMaxLength(500);
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.SetCode).HasMaxLength(64);
            e.Property(x => x.CollectorNumber).HasMaxLength(50);
            e.Property(x => x.Condition).HasMaxLength(50);
            e.Property(x => x.Language).HasMaxLength(16);
            e.Property(x => x.SlabLabel).HasMaxLength(100);
            e.Property(x => x.Code).HasMaxLength(64);
            e.Property(x => x.FromLocationName).HasMaxLength(256);
            e.Property(x => x.FromSection).HasMaxLength(100);
            e.Property(x => x.ToLocationName).HasMaxLength(256);
            e.Property(x => x.ToSection).HasMaxLength(100);
            e.Property(x => x.UnitCostSnapshot).HasPrecision(18, 4);
            e.Property(x => x.DiscrepancyReason).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.DiscrepancyNotes).HasMaxLength(StockTransferItem.MaxNotesLength);
            e.Ignore(x => x.Difference);
            e.HasIndex(x => x.StockTransferId);
            e.HasIndex(x => x.ProductId);
        });

        // Pick reports (Reports ▸ Stock aging ▸ Generate pick report): copies to move, printed and checked off later.
        // Lines keep snapshots and have no foreign keys to lots or locations (they may be gone).
        modelBuilder.Entity<PickReport>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Code).IsRequired().HasMaxLength(16);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(PickReport.MaxNoteLength);
            e.Property(x => x.CreatedByName).HasMaxLength(256);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.PickReportId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<PickReportLine>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.ProductName).HasMaxLength(500);
            e.Property(x => x.SetCode).HasMaxLength(50);
            e.Property(x => x.CollectorNumber).HasMaxLength(50);
            e.Property(x => x.Condition).HasMaxLength(50);
            e.Property(x => x.SourceLocationName).HasMaxLength(256);
            e.Property(x => x.SourceSection).HasMaxLength(100);
            e.Property(x => x.DestinationLocationName).HasMaxLength(256);
            e.Property(x => x.DestinationSection).HasMaxLength(100);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.VerifiedByName).HasMaxLength(256);
            e.Ignore(x => x.IsVerified);
            e.HasIndex(x => x.PickReportId);
            e.HasIndex(x => x.SourceSiteId);
        });

        modelBuilder.Entity<RegisterShift>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.OpenedByName).HasMaxLength(256);
            e.Property(r => r.ClosedByName).HasMaxLength(256);
            e.Property(r => r.OpeningFloat).HasPrecision(18, 2);
            e.Property(r => r.CountedCash).HasPrecision(18, 2);
            e.Property(r => r.ExpectedCash).HasPrecision(18, 2);
            e.Property(r => r.Notes).HasMaxLength(RegisterShift.MaxNotesLength);
            e.HasIndex(r => new { r.SiteId, r.ClosedAt });
            e.HasIndex(r => r.OpenedAt);
            e.HasMany(r => r.Movements).WithOne().HasForeignKey(m => m.ShiftId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CashMovement>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedOnAdd();
            e.Property(m => m.Type).HasConversion<string>().HasMaxLength(16);
            e.Property(m => m.Amount).HasPrecision(18, 2);
            e.Property(m => m.Reason).HasMaxLength(CashMovement.MaxReasonLength);
            e.Property(m => m.CreatedByName).HasMaxLength(256);
            e.Ignore(m => m.SignedAmount);
        });

        // Price history of held items (written by PriceHistoryService when a price moves): one row per item per day.
        modelBuilder.Entity<PriceSnapshot>(e =>
        {
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedOnAdd();
            e.Property(p => p.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(p => p.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(p => p.ItemId).IsRequired().HasMaxLength(PriceSnapshot.MaxItemIdLength);
            e.Property(p => p.Market).HasPrecision(18, 2);
            e.Property(p => p.Low).HasPrecision(18, 2);
            e.HasIndex(p => new { p.Kind, p.Game, p.ItemId, p.Foil, p.Date }).IsUnique();
        });

        // Hand-set prices that a reprice leaves alone (added after the tables had rows: default false).
        modelBuilder.Entity<Listing>().Property(l => l.PriceLocked).HasDefaultValue(false);
        modelBuilder.Entity<Product>().Property(p => p.SellPriceLocked).HasDefaultValue(false);

        // Pricing rules (Settings ▸ Pricing rules): first matching enabled rule per game wins.
        modelBuilder.Entity<PricingRule>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(r => r.Name).IsRequired().HasMaxLength(PricingRule.MaxNameLength);
            e.Property(r => r.Query).IsRequired().HasMaxLength(PricingRule.MaxQueryLength);
            e.Property(r => r.Applies).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.Base).HasConversion<string>().HasMaxLength(32);
            e.Property(r => r.Rounding).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.Percent).HasPrecision(9, 2);
            e.Property(r => r.FoilPercent).HasPrecision(9, 2);
            e.Property(r => r.Floor).HasPrecision(18, 2);
            e.Property(r => r.Ceiling).HasPrecision(18, 2);
            e.HasIndex(r => new { r.Game, r.Position });
        });

        // Applied reprices (who, what changed, what to type in on TCGplayer).
        modelBuilder.Entity<RepriceRun>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Lines).IsRequired();
            e.HasIndex(r => r.At);
        });

        // Returns of shipped/completed orders: the lines that came back and the refund (as negative payments).
        modelBuilder.Entity<OrderReturn>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.CreatedByName).HasMaxLength(256);
            e.Property(r => r.Reason).HasMaxLength(OrderReturn.MaxReasonLength);
            e.Property(r => r.RefundTotal).HasPrecision(18, 2);
            e.Property(r => r.IsVoid).HasDefaultValue(false);
            e.HasIndex(r => r.OrderId);
            e.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.ReturnId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderReturnLine>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Refund).HasPrecision(18, 2);
            e.Property(l => l.LocationName).HasMaxLength(400);
            e.HasIndex(l => l.OrderLineId);
        });

        // Gift cards: a number + an append-only ledger (the balance is the sum), like store credit.
        modelBuilder.Entity<GiftCard>(e =>
        {
            e.HasKey(g => g.Id);
            e.Property(g => g.Id).ValueGeneratedOnAdd();
            e.Property(g => g.Code).IsRequired().HasMaxLength(GiftCard.MaxCodeLength);
            e.HasIndex(g => g.Code).IsUnique();
            e.Property(g => g.CreatedByName).HasMaxLength(256);
            e.Property(g => g.Disabled).HasDefaultValue(false);
        });

        modelBuilder.Entity<GiftCardEntry>(e =>
        {
            e.HasKey(g => g.Id);
            e.Property(g => g.Id).ValueGeneratedOnAdd();
            e.Property(g => g.Amount).HasPrecision(18, 2);
            e.Property(g => g.CreatedByName).HasMaxLength(256);
            e.Property(g => g.Reason).IsRequired().HasMaxLength(GiftCardEntry.MaxReasonLength);
            e.HasIndex(g => g.GiftCardId);
            e.HasIndex(g => g.OrderId);
            e.HasOne<GiftCard>().WithMany().HasForeignKey(g => g.GiftCardId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderEdit>(e =>
        {
            e.HasKey(oe => oe.Id);
            e.Property(oe => oe.Id).ValueGeneratedOnAdd();
            e.HasIndex(oe => oe.OrderId);
        });

        modelBuilder.Entity<CardList>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Game).HasConversion<string>();
        });

        modelBuilder.Entity<CardListItem>(e =>
        {
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedOnAdd();
            e.Property(i => i.Source).HasConversion<string>();
            e.HasIndex(i => i.CardListId);
        });

        modelBuilder.Entity<MigrationState>(e =>
        {
            e.HasKey(m => m.Key);
        });

        // JSON <-> object converters for the permission model. Permissions/overrides are small,
        // read whole, and never queried relationally, so a JSON string column is the simplest fit
        // (matches how the app stores other serialized settings). Value comparers let EF change-track
        // these mutable reference-type properties correctly.
        var stringListConverter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<string>, string>(
            v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
            v => System.Text.Json.JsonSerializer.Deserialize<List<string>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<string>());
        var stringListComparer = new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<string>>(
            (a, b) => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>()),
            v => v == null ? 0 : v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
            v => v == null ? new List<string>() : v.ToList());
        var overridesConverter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<PermissionOverrides, string>(
            v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
            v => System.Text.Json.JsonSerializer.Deserialize<PermissionOverrides>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new PermissionOverrides());
        var overridesComparer = new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<PermissionOverrides>(
            (a, b) => System.Text.Json.JsonSerializer.Serialize(a, (System.Text.Json.JsonSerializerOptions?)null)
                   == System.Text.Json.JsonSerializer.Serialize(b, (System.Text.Json.JsonSerializerOptions?)null),
            v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null).GetHashCode(),
            v => System.Text.Json.JsonSerializer.Deserialize<PermissionOverrides>(
                     System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                     (System.Text.Json.JsonSerializerOptions?)null) ?? new PermissionOverrides());

        modelBuilder.Entity<Role>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Name).IsRequired();
            e.HasIndex(r => r.Name).IsUnique();
            e.Property(r => r.Permissions)
                .HasConversion(stringListConverter)
                .Metadata.SetValueComparer(stringListComparer);
        });

        modelBuilder.Entity<User>(e =>
        {
            e.HasKey(u => u.Id);
            e.Property(u => u.Id).ValueGeneratedOnAdd();
            e.Property(u => u.Username).IsRequired();
            e.Property(u => u.PasswordHash).IsRequired();
            // Usernames are unique (case-insensitive matching is handled in the service; the DB index
            // enforces the hard uniqueness constraint under SQL Server's default case-insensitive collation).
            e.HasIndex(u => u.Username).IsUnique();
            // Emails are optional but unique when set (SQL Server filters NULLs out of the unique index;
            // the service stores them lower-cased so SQLite's case-sensitive compare agrees).
            e.Property(u => u.Email).HasMaxLength(256);
            e.Property(u => u.PinHash).HasMaxLength(256);
            // Added to existing accounts by a migration: the database default keeps SQLite's schema equal to the model's.
            e.Property(u => u.PinFailedAttempts).HasDefaultValue(0);
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Overrides)
                .HasConversion(overridesConverter)
                .Metadata.SetValueComparer(overridesComparer);
            // No hard FK to Role: a deleted role simply leaves RoleId dangling (resolver treats an
            // unresolved role as "no baseline"), which keeps role deletion cheap and safe.
            e.HasIndex(u => u.RoleId);
        });

        // Saved views of the Collection / Location pages. Personal views go with their user and
        // location views with their location (cascade); defaults go with their view.
        modelBuilder.Entity<SavedView>(e =>
        {
            e.HasKey(v => v.Id);
            e.Property(v => v.Id).ValueGeneratedOnAdd();
            e.Property(v => v.Page).HasConversion<string>().HasMaxLength(16);
            e.Property(v => v.GameKey).IsRequired().HasMaxLength(32);
            e.Property(v => v.Name).IsRequired().HasMaxLength(SavedView.MaxNameLength);
            e.Property(v => v.StateJson).IsRequired();
            e.Ignore(v => v.IsShared);
            e.HasIndex(v => new { v.Page, v.ContainerId, v.GameKey });
            e.HasIndex(v => v.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(v => v.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne<StorageContainer>().WithMany().HasForeignKey(v => v.ContainerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // No FK to Users/StorageContainers here: SQL Server rejects a second cascade path to this table
        // (it already cascades through SavedViews), so the web layer removes a deleted user's or
        // location's default rows itself. One default per (user-or-everyone, page, game key) — the
        // unfiltered index lets SQL Server treat the null "everyone" user as a single value.
        modelBuilder.Entity<SavedViewDefault>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.Property(d => d.Page).HasConversion<string>().HasMaxLength(16);
            e.Property(d => d.GameKey).IsRequired().HasMaxLength(32);
            e.HasIndex(d => new { d.UserId, d.Page, d.ContainerId, d.GameKey }).IsUnique().HasFilter(null);
            e.HasIndex(d => d.SavedViewId);
            e.HasOne<SavedView>().WithMany().HasForeignKey(d => d.SavedViewId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Query-builder searches: named (personal or shared) and each user's recent ones. Personal rows go
        // with their user.
        modelBuilder.Entity<SavedSearch>(e =>
        {
            e.HasKey(q => q.Id);
            e.Property(q => q.Id).ValueGeneratedOnAdd();
            e.Property(q => q.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(q => q.Context).IsRequired().HasMaxLength(SavedSearch.MaxContextLength);
            e.Property(q => q.GameKey).IsRequired().HasMaxLength(32);
            e.Property(q => q.Name).IsRequired().HasMaxLength(SavedSearch.MaxNameLength);
            e.Property(q => q.Query).IsRequired().HasMaxLength(SavedSearch.MaxQueryLength);
            e.Ignore(q => q.IsShared);
            e.HasIndex(q => new { q.UserId, q.Context, q.GameKey, q.Kind });
            e.HasIndex(q => q.GameKey);
            e.HasOne<User>().WithMany().HasForeignKey(q => q.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Custom SQL reports (Reports ▸ Custom SQL reports): shared, read-only queries. The author is kept by
        // id + name without a foreign key, so a report outlives its author.
        modelBuilder.Entity<CustomSqlReport>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Name).IsRequired().HasMaxLength(CustomSqlReport.MaxNameLength);
            e.Property(r => r.Description).HasMaxLength(CustomSqlReport.MaxDescriptionLength);
            e.Property(r => r.Database).IsRequired().HasMaxLength(CustomSqlReport.MaxDatabaseLength);
            e.Property(r => r.SqlQuery).IsRequired().HasMaxLength(CustomSqlReport.MaxSqlLength);
            e.Property(r => r.Orientation).HasConversion<string>().HasMaxLength(16);
            e.Property(r => r.CreatedByName).IsRequired().HasMaxLength(200);
            e.Property(r => r.UpdatedByName).IsRequired().HasMaxLength(200);
            e.HasIndex(r => r.Name).IsUnique();
        });

        // Accounting export: the store's chart of accounts and the journals already exported (no foreign keys to users
        // or sites: a batch is a record of what was handed over).
        modelBuilder.Entity<AccountingAccountMapping>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedOnAdd();
            e.Property(m => m.Account).HasConversion<string>().HasMaxLength(40);
            e.Property(m => m.Name).IsRequired().HasMaxLength(AccountingAccountMapping.MaxNameLength);
            e.Property(m => m.Code).HasMaxLength(AccountingAccountMapping.MaxCodeLength);
            e.Property(m => m.Note).HasMaxLength(AccountingAccountMapping.MaxNoteLength);
            e.Property(m => m.UpdatedByName).IsRequired().HasMaxLength(200);
            e.HasIndex(m => m.Account).IsUnique();
        });
        modelBuilder.Entity<AccountingDepartmentRule>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Account).HasConversion<string>().HasMaxLength(40);
            e.HasIndex(r => r.DepartmentId).IsUnique();
            e.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AccountingExportBatch>(e =>
        {
            e.HasKey(b => b.Id);
            e.Property(b => b.Id).ValueGeneratedOnAdd();
            e.Property(b => b.SiteIds).HasMaxLength(AccountingExportBatch.MaxSiteIdsLength);
            e.Property(b => b.Format).HasConversion<string>().HasMaxLength(16);
            e.Property(b => b.Granularity).HasConversion<string>().HasMaxLength(16);
            e.Property(b => b.TotalDebits).HasPrecision(18, 2);
            e.Property(b => b.TotalCredits).HasPrecision(18, 2);
            e.Property(b => b.ExportedByName).IsRequired().HasMaxLength(200);
            e.HasIndex(b => new { b.StartDate, b.EndDate });
        });

        // Admin-defined auto-tagging rules (search query → tags), one game each.
        modelBuilder.Entity<TagRule>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Name).IsRequired().HasMaxLength(TagRule.MaxNameLength);
            e.Property(r => r.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(r => r.Query).IsRequired().HasMaxLength(TagRule.MaxQueryLength);
            e.Property(r => r.TagsJson).IsRequired();
            e.HasIndex(r => r.Game);
        });

        // Saved scan validation rules (search query a scan list is checked against), unique by name per game.
        modelBuilder.Entity<ScanValidationRule>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedOnAdd();
            e.Property(r => r.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(r => r.Name).IsRequired().HasMaxLength(ScanValidationRule.MaxNameLength);
            e.Property(r => r.Query).IsRequired().HasMaxLength(ScanValidationRule.MaxQueryLength);
            e.HasIndex(r => new { r.Game, r.Name }).IsUnique();
        });

        // User-designed label templates (sheet layout + one label's pdfme design JSON), unique by name.
        modelBuilder.Entity<LabelTemplate>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).ValueGeneratedOnAdd();
            e.Property(t => t.Name).IsRequired().HasMaxLength(LabelTemplate.MaxNameLength);
            e.Property(t => t.Design).IsRequired();
            e.Ignore(t => t.LabelWidthMm);
            e.Ignore(t => t.LabelHeightMm);
            e.HasIndex(t => t.Name).IsUnique();
        });

        // Customer kiosk: enrolled devices, customer sessions and the lots they hold. All writes go
        // through KioskService under one lock, so no concurrency tokens are needed here.
        modelBuilder.Entity<KioskDevice>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.Property(d => d.Name).IsRequired().HasMaxLength(KioskDevice.MaxNameLength);
            e.Property(d => d.CreatedBy).HasMaxLength(256);
            e.Property(d => d.SiteId).HasDefaultValue(Site.DefaultSiteId);
            e.HasOne<Site>().WithMany().HasForeignKey(d => d.SiteId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RegisterDevice>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.Property(d => d.Name).IsRequired().HasMaxLength(RegisterDevice.MaxNameLength);
            e.Property(d => d.CreatedBy).HasMaxLength(256);
            e.Property(d => d.SiteId).HasDefaultValue(Site.DefaultSiteId);
            e.HasOne<Site>().WithMany().HasForeignKey(d => d.SiteId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditEvent>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).ValueGeneratedOnAdd();
            e.Property(a => a.Kind).IsRequired().HasMaxLength(40);
            e.Property(a => a.UserName).HasMaxLength(256);
            e.Property(a => a.ApprovedByName).HasMaxLength(256);
            e.Property(a => a.Amount).HasPrecision(18, 2);
            e.Property(a => a.Summary).HasMaxLength(AuditEvent.MaxSummaryLength);
            e.Property(a => a.Reason).HasMaxLength(AuditEvent.MaxReasonLength);
            // No foreign keys: the log outlives the users, orders and customers it names.
            e.HasIndex(a => a.At);
            e.HasIndex(a => new { a.Kind, a.At });
            e.HasIndex(a => a.UserId);
            e.HasIndex(a => a.OrderId);
        });

        modelBuilder.Entity<KioskSession>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedOnAdd();
            e.Property(s => s.CustomerName).IsRequired().HasMaxLength(KioskSession.MaxNameLength);
            e.Property(s => s.ActiveNameKey).HasMaxLength(KioskSession.MaxNameLength);
            e.Property(s => s.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(s => s.ClaimedByName).HasMaxLength(256);
            e.Ignore(s => s.IsOpen);
            // Unique among open sessions only: closed sessions null the key (SQL Server filters NULLs
            // out of a unique index on a nullable column; SQLite allows many NULLs anyway).
            e.HasIndex(s => s.ActiveNameKey).IsUnique();
            e.HasIndex(s => s.Status);
            e.HasIndex(s => s.DeviceId);
        });

        modelBuilder.Entity<KioskHold>(e =>
        {
            e.HasKey(h => h.Id);
            e.Property(h => h.Id).ValueGeneratedOnAdd();
            e.Property(h => h.UnitPrice).HasPrecision(18, 2);
            e.HasIndex(h => h.SessionId);
            e.HasIndex(h => h.LotId);
            e.HasOne<KioskSession>().WithMany().HasForeignKey(h => h.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
            // A sold or deleted lot takes its holds with it.
            e.HasOne<InventoryLot>().WithMany().HasForeignKey(h => h.LotId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CustomerKioskPin>(e =>
        {
            e.HasKey(p => p.CustomerId);
            e.Property(p => p.CustomerId).ValueGeneratedNever();
            e.Property(p => p.PinHash).IsRequired().HasMaxLength(256);
            e.HasOne<Customer>().WithOne().HasForeignKey<CustomerKioskPin>(p => p.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });

        // Intake (buying singles): append-only audit rows, written once when a quote is accepted.
        modelBuilder.Entity<IntakeRecord>(e =>
        {
            e.ToTable("Intakes");
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedOnAdd();
            e.Property(i => i.CreatedByName).HasMaxLength(256);
            e.Property(i => i.CustomerName).HasMaxLength(256);
            e.Property(i => i.LocationName).HasMaxLength(256);
            e.Property(i => i.PriceBasis).HasConversion<string>().HasMaxLength(16);
            e.Property(i => i.CashPercent).HasPrecision(9, 2);
            e.Property(i => i.TradePercent).HasPrecision(9, 2);
            e.Property(i => i.MarketTotal).HasPrecision(18, 2);
            e.Property(i => i.CashPaid).HasPrecision(18, 2);
            e.Property(i => i.TradePaid).HasPrecision(18, 2);
            e.Property(i => i.Note).HasMaxLength(IntakeRecord.MaxNoteLength);
            e.HasIndex(i => i.CreatedAt);
            e.HasIndex(i => i.CustomerId);
            e.HasIndex(i => i.CreatedByUserId);
            e.Property(i => i.SiteId).HasDefaultValue(Site.DefaultSiteId);
            e.HasIndex(i => i.SiteId);
            e.HasOne<Site>().WithMany().HasForeignKey(i => i.SiteId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IntakeLine>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedOnAdd();
            e.Property(l => l.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(l => l.Payout).HasConversion<string>().HasMaxLength(16);
            e.Property(l => l.MarketPrice).HasPrecision(18, 2);
            e.Property(l => l.LowPrice).HasPrecision(18, 2);
            e.Property(l => l.BasePrice).HasPrecision(18, 2);
            e.Property(l => l.ConditionPercent).HasPrecision(9, 2);
            e.Property(l => l.UnitPaid).HasPrecision(18, 4);
            e.HasIndex(l => l.IntakeId);
            e.HasIndex(l => l.LotId);
            e.Property(l => l.SetAsideLocationName).HasMaxLength(256);
            e.HasOne<IntakeRecord>().WithMany().HasForeignKey(l => l.IntakeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Cards the collection's owner wants to buy, one list per game.
        modelBuilder.Entity<BuyListEntry>(e =>
        {
            e.HasKey(b => b.Id);
            e.Property(b => b.Id).ValueGeneratedOnAdd();
            e.Property(b => b.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(b => b.Name).IsRequired().HasMaxLength(BuyListEntry.MaxNameLength);
            e.Property(b => b.MatchName).IsRequired().HasMaxLength(BuyListEntry.MaxNameLength);
            e.Property(b => b.GameCardId).IsRequired().HasMaxLength(128);
            e.Property(b => b.SetCode).HasMaxLength(32);
            e.Property(b => b.SetName).HasMaxLength(256);
            e.Property(b => b.CollectorNumber).HasMaxLength(64);
            e.Property(b => b.Priority).HasConversion<string>().HasMaxLength(16);
            e.Property(b => b.Note).HasMaxLength(BuyListEntry.MaxNoteLength);
            e.Property(b => b.IncludeSlabs).HasDefaultValue(false);
            e.Property(b => b.CreatedByName).HasMaxLength(256);
            e.HasIndex(b => new { b.Game, b.WantedQuantity });
            // A site's own want list; deleting the site moves its entries first (SiteService.Delete).
            e.HasOne<Site>().WithMany().HasForeignKey(b => b.SiteId).OnDelete(DeleteBehavior.Restrict);
        });

        // Cards customers are looking for, and the copies held for them. Deleting a customer deletes both.
        modelBuilder.Entity<CustomerBuyListItem>(e =>
        {
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedOnAdd();
            e.Property(i => i.Game).HasConversion<string>().HasMaxLength(32);
            e.Property(i => i.Name).IsRequired().HasMaxLength(CustomerBuyListItem.MaxNameLength);
            e.Property(i => i.MatchName).IsRequired().HasMaxLength(CustomerBuyListItem.MaxNameLength);
            e.Property(i => i.GameCardId).IsRequired().HasMaxLength(128);
            e.Property(i => i.SetCode).HasMaxLength(32);
            e.Property(i => i.SetName).HasMaxLength(256);
            e.Property(i => i.CollectorNumber).HasMaxLength(64);
            e.Property(i => i.MatchSpecificity).HasConversion<string>().HasMaxLength(16);
            e.Property(i => i.Finish).HasConversion<string>().HasMaxLength(16);
            e.Property(i => i.MinCondition).HasMaxLength(8);
            e.Property(i => i.MaxPrice).HasPrecision(18, 2);
            e.Property(i => i.Priority).HasConversion<string>().HasMaxLength(16);
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(i => i.Notes).HasMaxLength(CustomerBuyListItem.MaxNoteLength);
            e.Property(i => i.IncludeSlabs).HasDefaultValue(false);
            e.Property(i => i.CustomerNote).HasMaxLength(CustomerBuyListItem.MaxNoteLength);
            e.Property(i => i.AddedAtKiosk).HasDefaultValue(false);
            e.Property(i => i.CreatedByName).HasMaxLength(256);
            e.HasIndex(i => i.CustomerId);
            e.HasIndex(i => new { i.Game, i.Status });
            e.HasOne<Customer>().WithMany().HasForeignKey(i => i.CustomerId).OnDelete(DeleteBehavior.Cascade);
            // Deleting the site moves its requests first (SiteService.Delete).
            e.HasOne<Site>().WithMany().HasForeignKey(i => i.SiteId).OnDelete(DeleteBehavior.Restrict);
        });

        // A lot may sell or go while held: no foreign key to it (CustomerHoldService.Reconcile cancels the hold).
        modelBuilder.Entity<CustomerBuyListMatch>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedOnAdd();
            e.Property(m => m.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(m => m.NameSnapshot).IsRequired().HasMaxLength(CustomerBuyListItem.MaxNameLength);
            e.Property(m => m.SetCodeSnapshot).HasMaxLength(32);
            e.Property(m => m.CollectorNumberSnapshot).HasMaxLength(64);
            e.Property(m => m.ConditionSnapshot).HasMaxLength(32);
            e.Property(m => m.ContactNote).HasMaxLength(CustomerBuyListMatch.MaxNoteLength);
            e.Property(m => m.ResolvedNote).HasMaxLength(CustomerBuyListMatch.MaxNoteLength);
            e.Property(m => m.ResolvedByName).HasMaxLength(256);
            e.Ignore(m => m.IsActive);
            e.HasIndex(m => new { m.Status, m.LotId });
            e.HasIndex(m => m.ItemId);
            e.HasIndex(m => m.CustomerId);
            // CustomerId copies the item's (no foreign key of its own: the item's cascade already takes it).
            e.HasOne<CustomerBuyListItem>().WithMany().HasForeignKey(m => m.ItemId).OnDelete(DeleteBehavior.Cascade);
        });

        // Dashboard widget layouts: one per user, plus everyone's default (null user). The unfiltered
        // unique index lets SQL Server treat the null "everyone" user as a single value.
        modelBuilder.Entity<DashboardLayout>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.Id).ValueGeneratedOnAdd();
            e.Property(d => d.LayoutJson).IsRequired();
            e.Ignore(d => d.IsDefault);
            e.HasIndex(d => d.UserId).IsUnique().HasFilter(null);
            e.HasOne<User>().WithMany().HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Per-user remembered UI settings (one row per user + key; they go with their user).
        modelBuilder.Entity<UserPreference>(e =>
        {
            e.HasKey(p => new { p.UserId, p.Key });
            e.Property(p => p.Key).HasMaxLength(UserPreference.MaxKeyLength);
            e.Property(p => p.Value).IsRequired().HasMaxLength(UserPreference.MaxValueLength);
            e.HasOne<User>().WithMany().HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StoreCreditEntry>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedOnAdd();
            e.Property(c => c.Type).HasConversion<string>().HasMaxLength(24).HasDefaultValue(StoreCreditType.ManualAdjustment);
            e.Property(c => c.Amount).HasPrecision(18, 2);
            e.Property(c => c.BalanceAfter).HasPrecision(18, 2).HasDefaultValue(0m);
            e.Property(c => c.CreatedByName).HasMaxLength(256);
            e.Property(c => c.Reason).IsRequired().HasMaxLength(StoreCreditEntry.MaxReasonLength);
            e.HasIndex(c => c.CustomerId);
            e.HasIndex(c => c.OrderId);
            e.HasOne<Customer>().WithMany().HasForeignKey(c => c.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Optimistic-concurrency tokens for the networked (multi-user) web deployment, which runs on
        // SQL Server. Added as a SQL Server `rowversion` shadow column so it's invisible to the
        // desktop app, which keeps running on SQLite (single-writer, no token needed) with an
        // unchanged schema. A concurrent web write to a stale row throws DbUpdateConcurrencyException,
        // which the API surfaces as HTTP 409. Applied only to the mutable, contention-prone entities.
        if (Database.IsSqlServer())
        {
            foreach (var clrType in ConcurrencyTrackedEntities)
                modelBuilder.Entity(clrType).Property<byte[]>("RowVersion").IsRowVersion();
        }
    }

    /// <summary>Entity types that get a SQL Server concurrency token (see <see cref="OnModelCreating"/>).</summary>
    internal static readonly Type[] ConcurrencyTrackedEntities =
    [
        typeof(Product),
        typeof(InventoryLot),
        typeof(Listing),
        typeof(StorageContainer),
        typeof(Order),
        typeof(OrderLine),
        typeof(Customer),
        // Batch rows are written by both the background matcher and the claiming reviewer.
        typeof(ScanBatch),
        typeof(ScanBatchItem),
        typeof(LocationTypeDefinition),
        typeof(LocationMovement),
    ];
}
