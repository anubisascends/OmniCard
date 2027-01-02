using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using OmniCard.CardMatching;
using OmniCard.Collection;
using OmniCard.Data;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Dashboard;
using OmniCard.Web.Services.Kiosk;
using OmniCard.Web.Services.PublicBrowse;
using OmniCard.Web.Services.Intake;
using OmniCard.Shared.Intake;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Audit;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Collection;
using OmniCard.CardNexus;
using OmniCard.Shared.Ebay;
using OmniCard.Shared.Games;
using OmniCard.Shared.ImportExport;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Lists;
using OmniCard.Shared.Matching;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Scanning;
using OmniCard.Shared.Sets;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Storage;
using OmniCard.Shared.Tags;
using OmniCard.Shared.Trades;
using OmniCard.Collection.ImportExport;
using OmniCard.Collection.Inventory;
using OmniCard.Collection.Lists;
using OmniCard.Collection.Sales;
using OmniCard.Collection.Settings;
using OmniCard.Collection.Trades;
using OmniCard.CardMatching.Games;
using OmniCard.Data.Catalogs;
using OmniCard.Audit.Exporters;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Mcp;
using ModelContextProtocol.AspNetCore.Authentication;
using Serilog;
using Microsoft.Extensions.Hosting.WindowsServices;

// Run as a Windows service when installed as one (install-service.ps1): the app then hosts itself on
// Kestrel instead of IIS, which on a Windows client OS caps a site at 10 concurrent requests. The SCM
// starts services in System32, so root the app at its own folder; IIS / dotnet run are unaffected.
var runningAsService = WindowsServiceHelpers.IsWindowsService();

// A deploy is replacing the app's files (app_offline.htm): exit with a failure code before loading
// anything else or touching the database. The service's recovery actions (install-service.ps1) start it
// again a few seconds later, until the deploy removes the file. See AppOfflineWatcher.
if (runningAsService && AppOfflineWatcher.IsOffline(AppContext.BaseDirectory))
    return AppOfflineWatcher.RestartExitCode;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = runningAsService ? AppContext.BaseDirectory : null,
});
builder.Host.UseWindowsService();
if (runningAsService)
    builder.Services.AddHostedService<AppOfflineWatcher>();

// The service install points Kestrel's HTTPS endpoint at a machine-store certificate by thumbprint
// (Kestrel's own config can only pick store certificates by subject, which is ambiguous for the
// self-signed certs IIS leaves behind). Endpoints themselves come from the Kestrel config section.
var httpsThumbprint = builder.Configuration["HttpsCertificateThumbprint"];
if (!string.IsNullOrWhiteSpace(httpsThumbprint))
{
    var httpsCertificate = WindowsServiceHosting.LoadMachineCertificate(httpsThumbprint);
    builder.WebHost.ConfigureKestrel(kestrel =>
        kestrel.ConfigureHttpsDefaults(https => https.ServerCertificate = httpsCertificate));
}

// Compress API JSON and the SPA bundle (~1.6 MB of JS → ~0.4 MB). Brotli first, gzip fallback, at
// Optimal: ~20 ms for the bundle, which browsers then cache (see the static-file headers below).
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(
    options => options.Level = System.IO.Compression.CompressionLevel.Optimal);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(
    options => options.Level = System.IO.Compression.CompressionLevel.Optimal);

// Server (SQL Server, many users) or Personal (one user, SQLite files): --edition / "Edition" setting.
// Read before the shared settings below, which belong to one edition each.
var edition = OmniCard.Web.Data.AppEdition.From(builder.Configuration);
builder.Services.AddSingleton(edition);

// Load shared settings from %localappdata%/OmniCard (same as desktop app). Personal has its own folder,
// %localappdata%/OmniCard Personal, so a PC running a Server never hands Personal its SQL Server settings.
// --SettingsDirectory points it elsewhere: the Playwright suite's throwaway servers use an empty folder,
// since this file is added last and would otherwise override their connection string with the real one.
var sharedSettingsDir = builder.Configuration.GetValue<string>("SettingsDirectory") is { Length: > 0 } settingsOverride
    ? Path.GetFullPath(settingsOverride)
    : edition.LocalAppDataFolder;
var sharedAppsettings = Path.Combine(sharedSettingsDir, "appsettings.json");
if (File.Exists(sharedAppsettings))
    builder.Configuration.AddJsonFile(sharedAppsettings, optional: true, reloadOnChange: true);

// --db command-line argument overrides config; fall back to DataPathService's resolved directory
// (Personal: its own folder, which holds the databases too).
var dataDir = builder.Configuration.GetValue<string>("db")
    ?? builder.Configuration.GetValue<string>("DataDirectory")
    ?? (edition.IsPersonal ? sharedSettingsDir : new DataPathService(sharedSettingsDir).DataDirectory);

if (string.IsNullOrWhiteSpace(dataDir))
{
    Console.Error.WriteLine("Error: DataDirectory not configured. Use --db <path> or set DataDirectory in appsettings.json.");
    return 1;
}

// The store (collection / inventory / sales) and the per-game catalogs: SQL Server for Server (from
// ConnectionStrings:OmniCard, falling back to the local dev default), SQLite files under {dataDir}/db
// for Personal. StoreDb is the one place that knows which.
var storeDb = new OmniCard.Web.Data.StoreDb(edition, builder.Configuration, dataDir);
builder.Services.AddSingleton(storeDb);
var storeOptions = storeDb.StoreOptions();

var scansDir = Path.Combine(dataDir, "scans");

// Optional rolling log files under {dataDir}/logs, in addition to the console. Off by default (IIS and
// console hosts keep their own logging); the Docker image enables it so logs live on the data volume.
// Levels are still filtered by the "Logging" configuration section, as for the console.
if (builder.Configuration.GetValue<bool>("Logging:File:Enabled"))
{
    var fileLogger = new Serilog.LoggerConfiguration()
        .MinimumLevel.Verbose()
        .WriteTo.File(
            Path.Combine(dataDir, "logs", "omnicard-.log"),
            rollingInterval: Serilog.RollingInterval.Day,
            retainedFileCountLimit: builder.Configuration.GetValue("Logging:File:RetainedFileCount", 14),
            outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
        .CreateLogger();
    builder.Logging.AddSerilog(fileLogger, dispose: true);
}

// The scan diagnostics trace: hands the log lines of one re-match (debug included) to its capture and
// writes nothing anywhere else. Debug only for OmniCard's own code; it's disabled outside a capture.
OmniCard.Web.Services.ScanBatches.MatchTraceLoggingExtensions.AddMatchTrace(builder.Logging);

builder.Services.AddSignalR();
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ConcurrencyExceptionFilter>();
    // Who is acting, for the location movements the store records.
    options.Filters.Add<OmniCard.Web.Api.Infrastructure.LocationMoveFilter>();
    // A PIN sign-in (at a register) reaches only the counter's surface.
    options.Filters.Add<OmniCard.Web.Api.Infrastructure.PinSessionFilter>();
});
builder.Services.AddHttpClient();
// CatalogSources:TcgCsv (browser tests only): every client sends tcgcsv.com requests to a local stub.
// (HttpClient's own log still names tcgcsv.com: it logs the request before this handler moves it.)
var catalogRedirects = CatalogSourceRedirect.Read(builder.Configuration);
if (catalogRedirects.Count > 0)
    builder.Services.ConfigureHttpClientDefaults(http =>
        http.AddHttpMessageHandler(() => new CatalogSourceRedirect(catalogRedirects)));
builder.Services.AddOpenApi();

// The store and one catalog DB per game (SQL Server: OmniCard + OmniCard_<Game>; Personal:
// {dataDir}/db/omnicard.db + catalog-<game>.db). Catalog schemas are EnsureCreated at startup (they're
// disposable reference caches — refresh wipes + reloads — so no migrations). One-time data copy from the
// old desktop SQLite files: OmniCard.DbMigrator.
// OmniCard Server: tells the CardNexus stock sync when stock is saved.
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusStockSignal>();
builder.Services.AddDbContextFactory<OmniCardDbContext>((sp, options) =>
{
    storeDb.ConfigureStore(options);
    if (!edition.IsPersonal) options.AddInterceptors(sp.GetRequiredService<OmniCard.Web.Services.CardNexus.CardNexusStockSignal>());
});
builder.Services.AddDbContextFactory<ScryfallDbContext>(storeDb.ConfigureCatalog<ScryfallDbContext>);
builder.Services.AddDbContextFactory<OptcgDbContext>(storeDb.ConfigureCatalog<OptcgDbContext>);
builder.Services.AddDbContextFactory<RiftboundDbContext>(storeDb.ConfigureCatalog<RiftboundDbContext>);
builder.Services.AddDbContextFactory<PokemonDbContext>(storeDb.ConfigureCatalog<PokemonDbContext>);
builder.Services.AddDbContextFactory<YugiohDbContext>(storeDb.ConfigureCatalog<YugiohDbContext>);
builder.Services.AddDbContextFactory<FinalFantasyDbContext>(storeDb.ConfigureCatalog<FinalFantasyDbContext>);
builder.Services.AddDbContextFactory<CyberpunkDbContext>(storeDb.ConfigureCatalog<CyberpunkDbContext>);
builder.Services.AddDbContextFactory<LorcanaDbContext>(storeDb.ConfigureCatalog<LorcanaDbContext>);
builder.Services.AddDbContextFactory<StarWarsUnlimitedDbContext>(storeDb.ConfigureCatalog<StarWarsUnlimitedDbContext>);
builder.Services.AddDbContextFactory<UnionArenaDbContext>(storeDb.ConfigureCatalog<UnionArenaDbContext>);
builder.Services.AddDbContextFactory<FleshAndBloodDbContext>(storeDb.ConfigureCatalog<FleshAndBloodDbContext>);
builder.Services.AddDbContextFactory<GundamDbContext>(storeDb.ConfigureCatalog<GundamDbContext>);
builder.Services.AddDbContextFactory<SorceryDbContext>(storeDb.ConfigureCatalog<SorceryDbContext>);
builder.Services.AddDbContextFactory<DigimonDbContext>(storeDb.ConfigureCatalog<DigimonDbContext>);
builder.Services.AddDbContextFactory<DragonBallSuperDbContext>(storeDb.ConfigureCatalog<DragonBallSuperDbContext>);
// The sealed-product catalog (every game's TCGplayer sealed products, OmniCard_Sealed / catalog-sealed.db).
builder.Services.AddDbContextFactory<SealedCatalogDbContext>(o => storeDb.ConfigureCatalog(o, SealedCatalogDbContext.Suffix));

// Infrastructure services needed by game services
builder.Services.AddSingleton<IDataPathService>(new WebDataPathService(dataDir));
// One instance under both keys: WebScanMatchingService takes the concrete type for its Bitmap overloads.
builder.Services.AddSingleton<OmniCard.Imaging.PerceptualHashService>();
builder.Services.AddSingleton<IPerceptualHashService>(sp => sp.GetRequiredService<OmniCard.Imaging.PerceptualHashService>());
builder.Services.AddSingleton<IOcrMatchingService, OmniCard.Imaging.OcrMatchingService>();
builder.Services.AddSingleton<SetSymbolCache>();
builder.Services.Configure<ScryfallSettings>(builder.Configuration.GetSection("Scryfall"));

// Game services
builder.Services.AddSingleton<ScryfallService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<ScryfallService>());
builder.Services.AddSingleton<IScryfallService>(sp => sp.GetRequiredService<ScryfallService>());
builder.Services.AddSingleton<OptcgService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<OptcgService>());
builder.Services.AddSingleton<RiftboundService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<RiftboundService>());
builder.Services.AddSingleton<PokemonService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<PokemonService>());
builder.Services.AddSingleton<YugiohService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<YugiohService>());
builder.Services.AddSingleton<FinalFantasyService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<FinalFantasyService>());
builder.Services.AddSingleton<CyberpunkService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<CyberpunkService>());
builder.Services.AddSingleton<LorcanaService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<LorcanaService>());
builder.Services.AddSingleton<StarWarsUnlimitedService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<StarWarsUnlimitedService>());
builder.Services.AddSingleton<UnionArenaService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<UnionArenaService>());
builder.Services.AddSingleton<FleshAndBloodService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<FleshAndBloodService>());
builder.Services.AddSingleton<GundamService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<GundamService>());
builder.Services.AddSingleton<SorceryService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<SorceryService>());
builder.Services.AddSingleton<DigimonService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<DigimonService>());
builder.Services.AddSingleton<DragonBallSuperService>();
builder.Services.AddSingleton<ICardGameService>(sp => sp.GetRequiredService<DragonBallSuperService>());

// Card & decklist services
builder.Services.AddSingleton<ICardService, WebCardService>();
builder.Services.AddSingleton<CollectionRepairService>();
builder.Services.AddSingleton<WebScanMatchingService>();
builder.Services.AddSingleton<IScanMatcher>(sp => sp.GetRequiredService<WebScanMatchingService>());
builder.Services.AddSingleton<CardImageCacheService>();
builder.Services.AddSingleton<ISealedCatalogService, OmniCard.CardMatching.Sealed.SealedCatalogService>();
builder.Services.AddSingleton<SealedCatalogLinkService>();
builder.Services.AddSingleton<OmniCard.Collection.Pricing.PriceHistoryService>();
builder.Services.AddSingleton<IUpcLookupService, UpcLookupService>();
builder.Services.AddSingleton<CatalogRefreshService>();
builder.Services.AddSingleton<IDecklistService, DecklistService>();
builder.Services.AddSingleton<ITradeService, TradeService>();
// Applies finalized trade drafts (single-card + multi-card sessions) written by the SPA's trade
// builder to the collection. On the desktop this ran once at launch; with the desktop retired the web
// app now owns application — TradeSessionController calls it on finalize (and it runs once at startup
// below to catch any drafts finalized while the app was down). Writes go through the DI OmniCardDbContext
// factory, which is read-write on SQL Server.
builder.Services.AddSingleton<ITradeImportService, TradeImportService>();
builder.Services.AddSingleton<IListService, ListService>();
builder.Services.AddSingleton<ListFulfillmentPlanner>();

// Read-only reporting/query services backing the SPA API (they read via the Mode=ReadOnly
// OmniCardDbContext factory registered above).
builder.Services.AddSingleton<IAnalyticsService>(sp => new AnalyticsService(
    sp.GetRequiredService<IDbContextFactory<OmniCardDbContext>>(), sp.GetServices<ICardGameService>(),
    sp.GetRequiredService<OmniCard.Shared.Pricing.IBulkPricingSettingsService>(), countShrinkage: !edition.IsPersonal));
builder.Services.AddSingleton<ICollectionQueryService, CollectionQueryService>();
builder.Services.AddSingleton<ISetChecklistService, SetChecklistService>();

// Sales & inventory services. On SQL Server the DI-registered OmniCardDbContext factory is
// read-write, so these write straight through it.
//
// eBay (Phase 5b): the entire desktop eBay stack is reused server-side — the only desktop-specific
// piece was token storage (Windows Credential Manager), replaced here by WebCredentialStore (a
// DataProtection-encrypted file). All services degrade gracefully when unconfigured/unconnected
// (GetAccessTokenAsync returns null → listing/end operations return false), so OrderService's
// best-effort ship-time listing-end keeps working without a live eBay connection. Connect via the
// OAuth flow in EbayController (callback redirect, or the pasted-code fallback). Requires the "eBay"
// config section (AppId/RuName/Environment, plus CertId or BrokerUrl — the shipped appsettings use the
// tools/ebay-broker Worker so installs need no secret) — until it's filled in,
// GetMissingConfiguration() reports what's missing.
builder.Services.Configure<EbaySettings>(builder.Configuration.GetSection("eBay"));
builder.Services.AddSingleton<ICredentialStore, WebCredentialStore>();
builder.Services.AddSingleton<IEbayAuthService, OmniCard.eBay.EbayAuthService>();
builder.Services.AddSingleton<EbayOAuthStateStore>();
builder.Services.AddSingleton<IEbaySellingSettingsService, EbaySellingSettingsService>();
builder.Services.AddSingleton<IEbayCatalogService, OmniCard.eBay.EbayCatalogService>();
builder.Services.AddSingleton<IEbaySellerSetupService, OmniCard.eBay.EbaySellerSetupService>();
builder.Services.AddSingleton<IEbaySyncService, OmniCard.eBay.EbaySyncService>();
builder.Services.AddSingleton<IEbayListingService, OmniCard.eBay.EbayListingService>();
// CardNexus (issue #344): the API client and the store's connection. Server only (CardNexusController).
builder.Services.AddCardNexus(builder.Configuration);
// Its orders (issue #345): webhooks (CardNexusWebhooksController) and polling both end in CardNexusOrderSync.
builder.Services.AddSingleton<OmniCard.Collection.Sales.CardNexus.CardNexusOrderImporter>();
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusExchange>();
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusOrderSync>();
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusFulfillment>();
// Its money and buyers' offers (issue #348) run in the same worker, after the orders.
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusFinance>();
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusOffers>();
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusOrderPollingService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<OmniCard.Web.Services.CardNexus.CardNexusOrderPollingService>());
// Its listings (issue #346): the stock sync makes the lines there equal to the copies free to sell.
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusStockSync>();
builder.Services.AddSingleton<OmniCard.Web.Services.CardNexus.CardNexusEbayGuard>();
builder.Services.AddHostedService<OmniCard.Web.Services.CardNexus.CardNexusStockWorker>();
// Slabs: certificates are checked with the grading company (PSA) through one provider each, and the answers kept.
builder.Services.AddSingleton<OmniCard.Shared.Slabs.ISlabVerificationProvider, OmniCard.Collection.Slabs.PsaSlabVerificationProvider>();
builder.Services.AddSingleton<OmniCard.Collection.Slabs.SlabSettingsService>();
builder.Services.AddSingleton<OmniCard.Collection.Slabs.SlabVerificationService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Slabs.SlabService>();
// eBay order sync (issue #308): orders, buyers, payouts, watchers/views, tracking push, offers. Polling is the source of
// truth (EbaySyncCoordinator, a hosted service); eBay's notifications (EbayNotificationsController) only wake it.
builder.Services.AddSingleton<IEbaySyncSettingsService, OmniCard.Collection.Sales.Ebay.EbaySyncSettingsService>();
builder.Services.AddSingleton<OmniCard.eBay.EbayApi>();
builder.Services.AddSingleton<IEbayFulfillmentClient, OmniCard.eBay.EbayFulfillmentClient>();
builder.Services.AddSingleton<IEbayFinancesClient, OmniCard.eBay.EbayFinancesClient>();
builder.Services.AddSingleton<IEbayEngagementClient, OmniCard.eBay.EbayEngagementClient>();
builder.Services.AddSingleton<IEbayNegotiationClient, OmniCard.eBay.EbayNegotiationClient>();
builder.Services.AddSingleton<IEbayNotificationClient, OmniCard.eBay.EbayNotificationClient>();
builder.Services.AddSingleton<OmniCard.eBay.EbayNotificationVerifier>();
builder.Services.AddSingleton<OmniCard.Collection.Sales.Ebay.EbayOrderImporter>();
builder.Services.AddSingleton<OmniCard.Web.Services.Ebay.EbayNotificationSetup>();
builder.Services.AddSingleton<OmniCard.Web.Services.Ebay.EbaySyncCoordinator>();
builder.Services.AddSingleton<IEbaySyncTrigger>(sp => sp.GetRequiredService<OmniCard.Web.Services.Ebay.EbaySyncCoordinator>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<OmniCard.Web.Services.Ebay.EbaySyncCoordinator>());
// In-app notifications (the top bar's bell).
builder.Services.AddSingleton<NotificationService>();
builder.Services.AddSingleton<IInventoryService, InventoryService>();
builder.Services.AddSingleton<ICustomerService, CustomerService>();
builder.Services.AddSingleton<IOrderService, OrderService>();

// Import/export + PDF generation (QuestPDF exporters set their own Community license internally).
builder.Services.AddSingleton<ICsvExportImportService, CsvExportImportService>();
builder.Services.AddSingleton<IOrderCsvImportService, OrderCsvImportService>();
builder.Services.AddSingleton<IOrderImportTemplateService, OrderImportTemplateService>();
builder.Services.AddSingleton<IReceiptService, ReceiptService>();
builder.Services.AddSingleton<IReceiptPdfExporter, ReceiptPdfExporter>();
builder.Services.AddSingleton<ISlipPdfExporter, SlipPdfExporter>();
builder.Services.AddSingleton<ISetChecklistPdfExporter, SetChecklistPdfExporter>();
builder.Services.AddSingleton<IPriceSheetService, PriceSheetService>();
builder.Services.AddSingleton<IPriceSheetPdfExporter, PriceSheetPdfExporter>();
builder.Services.AddSingleton<IPickListPdfExporter, PickListPdfExporter>();
builder.Services.AddSingleton<IDecklistPrintExporter, DecklistPrintExporter>();

// --- Binder editor: the one deliberate WRITE surface in the otherwise read-only web app ---
// A single writable factory against inventory.db, injected only into the binder-edit services so the
// read-only invariant holds everywhere else. Editing is gated by a passphrase (Binder:EditPassphrase)
// held in the session.
var writableFactory = new WritableOmniCardDbContextFactory(storeOptions);
builder.Services.AddSingleton(writableFactory);
builder.Services.AddSingleton<IStorageContainerService>(_ => new StorageContainerService(writableFactory));
// Binder section dividers (named bookmarks; BinderEditController divider/*, shown in the binder state).
builder.Services.AddSingleton(_ => new BinderDividerService(writableFactory));
builder.Services.AddSingleton<IDeckTypeService>(_ => new DeckTypeService(writableFactory));
builder.Services.AddSingleton<IDeckLegalityService>(sp =>
    new DeckLegalityService(writableFactory, sp.GetRequiredService<IDeckTypeService>()));
builder.Services.AddSingleton<ITagService>(_ => new TagService(writableFactory));
builder.Services.AddSingleton<ISalesSettingsService, SalesSettingsService>();
builder.Services.AddSingleton<IScanBadgeSettingsService, ScanBadgeSettingsService>();
// Watched scan folders (Settings ▸ Scan); ScanBatchHostedService reconfigures on Changed.
builder.Services.AddSingleton<IScanFolderSettingsService, ScanFolderSettingsService>();
// Scanner profiles (Settings ▸ Scan): how each scanner frames a card; scans are normalized into the
// reference layout the OCR is calibrated on before matching (interactive scans and batches).
builder.Services.AddSingleton<IScannerCalibrationSettingsService, ScannerCalibrationSettingsService>();
builder.Services.AddSingleton<IScanNormalizer, ScanNormalizationService>();
// Per-game "languages to download" (Settings ▸ Catalog data); applied by CatalogRefreshService.
builder.Services.AddSingleton<ICatalogLanguageSettingsService, CatalogLanguageSettingsService>();
// Catalog set-code corrections (Settings ▸ Catalog data ▸ Set codes): applied by CatalogRefreshService,
// which hands the sets whose code changed to SetCodeChangeService so owned cards and saved searches follow.
builder.Services.AddSingleton<ISetCodeOverrideService, SetCodeOverrideService>();
builder.Services.AddSingleton(sp => new OmniCard.Collection.Sets.SetCodeChangeService(writableFactory,
    sp.GetRequiredService<IScanFolderSettingsService>(),
    sp.GetRequiredService<ILogger<OmniCard.Collection.Sets.SetCodeChangeService>>()));
builder.Services.AddSingleton<IListingService>(sp =>
    new ListingService(writableFactory, sp.GetRequiredService<ISalesSettingsService>()));
builder.Services.AddSingleton(sp =>
    new WebBinderCardService(writableFactory, sp.GetRequiredService<IDataPathService>(),
        sp.GetRequiredService<IEnumerable<ICardGameService>>().ToDictionary(s => s.Game)));
builder.Services.AddSingleton<LocationImportService>();
// Deck box ↔ Moxfield/Archidekt link + "Sync from URL" (LocationsController deck-link / deck-sync).
builder.Services.AddSingleton<DeckBoxSyncService>();
// Deck deconstruct / "return to where it came from" + saved put-back reports (LocationsController deck-return).
builder.Services.AddSingleton<DeckReturnService>();
// Locations page ▸ Select: bulk game/sets, site, flags and the verified bulk delete.
builder.Services.AddSingleton<LocationBulkService>();
builder.Services.AddSingleton<OmniCard.Collection.Inventory.StorageLaneService>();
builder.Services.AddSingleton<LocationMergeService>();
// User-named location types + the departments they take (Settings ▸ Location types), and who moved what (Locations ▸ Movements).
builder.Services.AddSingleton<OmniCard.Web.Services.Locations.LocationTypeService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Locations.LocationMovementService>();
builder.Services.AddSingleton<IDeckReturnPdfExporter, DeckReturnPdfExporter>();
// Pick reports (Reports ▸ Stock aging ▸ Generate pick report, Reports ▸ Pick reports): printed with a barcode, checked off later.
builder.Services.AddSingleton<IPickReportPdfExporter, PickReportPdfExporter>();
builder.Services.AddSingleton<IShrinkageReportPdfExporter, ShrinkageReportPdfExporter>();
builder.Services.AddSingleton<IFinancialReportPdfExporter, FinancialReportPdfExporter>();
// Buy Lists: per-game cards the owner wants (flagged in scan + intake, shown on the kiosk). Singleton so
// its count-down lock is shared.
builder.Services.AddSingleton<OmniCard.Shared.BuyList.IBuyListSettingsService, OmniCard.Web.Services.BuyList.BuyListSettingsService>();
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.BuyList.BuyListService(
    writableFactory,
    sp.GetRequiredService<OmniCard.Shared.BuyList.IBuyListSettingsService>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.BuyList.BuyListService>>()));
// Shared scan → lots write path (interactive scan commit + watched-folder batch commits).
builder.Services.AddSingleton<ScanCommitService>();
// Admin-defined auto-tagging rules (Settings ▸ Tag rules): checked in scan review, applied to imports.
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.TagRules.TagRuleService(
    writableFactory,
    sp.GetRequiredService<IEnumerable<ICardGameService>>(),
    sp.GetRequiredService<ITagService>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.TagRules.TagRuleService>>()));
// Scan validation (Scan page): flag scanned cards that don't match a search; saved per-game rules.
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.ScanValidation.ScanValidationService(
    writableFactory,
    sp.GetRequiredService<IEnumerable<ICardGameService>>(),
    sp.GetRequiredService<TimeProvider>()));
// Card labels (Settings ▸ Labels): shared, user-designed label templates + the card data a print run
// fills them with. The PDF is rendered in the browser (pdfme).
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.Labels.LabelTemplateService(
    writableFactory,
    sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.Labels.LabelDataService(
    writableFactory,
    sp.GetRequiredService<IEnumerable<ICardGameService>>(),
    sp.GetRequiredService<ICardService>(),
    sp.GetService<IDbContextFactory<ScryfallDbContext>>()));

// Watched-folder scan batches: images dropped in a per-game folder are picked up, matched in the
// background (ScanBatchHostedService) and reviewed/committed from the Scan page.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<OmniCard.Web.Services.ScanBatches.ScanBatchStorage>();
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.ScanBatches.ScanFolderIngestor(
    writableFactory,
    sp.GetRequiredService<OmniCard.Web.Services.ScanBatches.ScanBatchStorage>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.ScanBatches.ScanFolderIngestor>>()));
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.ScanBatches.ScanBatchProcessor(
    writableFactory,
    sp.GetRequiredService<IScanMatcher>(),
    sp.GetRequiredService<WebBinderCardService>().IsNewCard,
    sp.GetRequiredService<OmniCard.Web.Services.ScanBatches.ScanBatchStorage>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.ScanBatches.ScanBatchProcessor>>(),
    sp.GetRequiredService<IScanNormalizer>()));
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.ScanBatches.ScanBatchService(
    writableFactory,
    sp.GetRequiredService<ScanCommitService>(),
    sp.GetRequiredService<OmniCard.Web.Services.ScanBatches.ScanBatchStorage>(),
    sp.GetRequiredService<IScanFolderSettingsService>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.ScanBatches.ScanBatchService>>()));
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.ScanBatches.ScanBatchUploadService(
    writableFactory,
    sp.GetRequiredService<OmniCard.Web.Services.ScanBatches.ScanBatchStorage>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.ScanBatches.ScanBatchUploadService>>()));
// Scan ▸ Diagnostics: a batch's scans, matches and corrections (and optionally a fresh match trace) as
// one zip to send to whoever improves the matching. Written under {data}/scan-diagnostics, kept a day.
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.ScanBatches.ScanBatchDiagnosticsService(
    writableFactory,
    sp.GetRequiredService<OmniCard.Web.Services.ScanBatches.ScanBatchStorage>(),
    Path.Combine(sp.GetRequiredService<IDataPathService>().DataDirectory, OmniCard.Web.Services.ScanBatches.ScanBatchDiagnosticsService.FolderName),
    sp.GetRequiredService<IScanMatcher>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.ScanBatches.ScanBatchDiagnosticsService>>(),
    sp.GetRequiredService<IScanNormalizer>(),
    sp.GetRequiredService<IScannerCalibrationSettingsService>(),
    sp.GetRequiredService<CardImageCacheService>(),
    edition.Edition.ToString()));
// Scan ▸ Upload zip: a zip arrives in pieces under {data}/scan-uploads and unpacks into batches.
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.ScanBatches.ScanZipUploadService(
    writableFactory,
    sp.GetRequiredService<OmniCard.Web.Services.ScanBatches.ScanBatchStorage>(),
    sp.GetRequiredService<IDataPathService>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<OmniCard.Web.Services.ScanBatches.ScanZipUploadService>>()));
builder.Services.AddHostedService<OmniCard.Web.Services.ScanBatches.ScanBatchHostedService>();
// Automatic catalog updates (Settings ▸ Catalog data, admin-only schedule): refreshes card data +
// prices through CatalogRefreshService at the configured times. Resolvable directly for "Run now".
builder.Services.AddSingleton<ICatalogScheduleSettingsService>(sp =>
    new CatalogScheduleSettingsService(sp.GetRequiredService<IDataPathService>(), sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<CatalogScheduleHostedService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<CatalogScheduleHostedService>());
builder.Services.AddScoped<BinderStateBuilder>();

// User accounts + authentication. Passwords are stored only as salted PBKDF2 hashes; the built-in
// Admin account (default password "admin") is seeded at startup below. Identity is carried in an
// encrypted, HttpOnly cookie (DataProtection keys persisted above), so "remember me" survives
// app-pool recycles and browser restarts. This replaces the old shared-passphrase gate.
builder.Services.AddSingleton(new UserService(writableFactory));
builder.Services.AddSingleton(sp => new UserPreferenceService(writableFactory, sp.GetRequiredService<TimeProvider>()));
// Resolves + caches each user's effective permission set from live DB state (singleton so the cache
// is shared). RequirePermissionAttribute reads it per request; user/role edits invalidate it, so
// permission changes apply immediately without a re-login.
// Personal leaves out the permissions of the store features it doesn't offer (AppEdition.ServerOnlyPermissions).
builder.Services.AddSingleton(new PermissionService(writableFactory, edition.IsPersonal ? edition.Offers : null));
// Personal: no sign-in — requests from the owner's browser on this PC are signed in as the owner. Its data
// is backed up to {dataDir}/backups: daily, before a database update, and on request (Settings ▸ Backup).
if (edition.IsPersonal)
{
    builder.Services.AddSingleton<PersonalEditionMiddleware>();
    builder.Services.AddSingleton(sp => new OmniCard.Web.Services.Backup.PersonalBackupService(storeDb, dataDir,
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<ILogger<OmniCard.Web.Services.Backup.PersonalBackupService>>()));
    builder.Services.AddHostedService<OmniCard.Web.Services.Backup.PersonalBackupHostedService>();
    // Settings ▸ Move to OmniCard Server: transfer files written to {dataDir}/transfer.
    builder.Services.AddSingleton(sp => new OmniCard.Web.Services.Transfer.TransferExportService(dataDir,
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<ILogger<OmniCard.Web.Services.Transfer.TransferExportService>>()));
    // Started by the tray launcher (OmniCard.Personal.exe): stop when it closes our standard input.
    if (builder.Configuration.GetValue<bool>(PersonalLauncherLink.ConfigKey))
        builder.Services.AddHostedService<PersonalLauncherLink>();
}
// Sites (major physical locations holding many storage locations): per-user site visibility, cached
// like permissions and invalidated on any site/grant/user/role edit. RequestSiteAccess is the
// per-request view the controllers + [RequireSiteAccess] consult; SiteService is the admin CRUD.
builder.Services.AddHttpContextAccessor();
var siteAccessService = new SiteAccessService(writableFactory);
builder.Services.AddSingleton(siteAccessService);
// Settings ▸ Import from OmniCard Personal: a transfer file uploaded in pieces to {dataDir}/transfer-uploads
// and imported into a server that has no collection yet.
if (!edition.IsPersonal)
    builder.Services.AddSingleton(sp => new OmniCard.Web.Services.Transfer.TransferImportService(storeDb, dataDir,
        sp.GetRequiredService<PermissionService>(), siteAccessService,
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<ILogger<OmniCard.Web.Services.Transfer.TransferImportService>>()));
// Deleting a site moves its per-site settings (buy-list set-aside, for-sale and intake locations, counter tax,
// automatic reprice, hold location) to the target site.
builder.Services.AddSingleton(sp => new SiteService(writableFactory, siteAccessService,
    sp.GetRequiredService<OmniCard.Shared.BuyList.IBuyListSettingsService>(),
    sp.GetRequiredService<ISalesSettingsService>(), sp.GetRequiredService<IIntakeSettingsService>(),
    sp.GetRequiredService<OmniCard.Web.Services.Sales.CounterSettingsService>(),
    sp.GetRequiredService<OmniCard.Web.Services.Pricing.PricingSettingsService>(),
    sp.GetRequiredService<OmniCard.Shared.CustomerHolds.ICustomerHoldSettingsService>()));
// Admin "Reset collection" (Settings ▸ Reset collection): wipes owned cards/locations, keeps sales data.
builder.Services.AddSingleton(sp => new CollectionResetService(writableFactory,
    sp.GetRequiredService<ISalesSettingsService>(), sp.GetRequiredService<IScanFolderSettingsService>(),
    siteAccessService, sp.GetRequiredService<ILogger<CollectionResetService>>()));
builder.Services.AddScoped(sp => new RequestSiteAccess(
    sp.GetRequiredService<IHttpContextAccessor>(), siteAccessService, writableFactory));
// Customer kiosk (/kiosk): admin-enrolled devices where customers browse chosen locations and hold
// cards on a pick list for staff to pull (Sales ▸ Kiosk). One singleton so its write lock is shared.
builder.Services.AddSingleton<IKioskSettingsService, KioskSettingsService>();
builder.Services.AddSingleton<IKioskCardEnricher, KioskCardEnricher>();
builder.Services.AddSingleton<KioskService>();
// Customers' own accounts at the kiosk (/api/kiosk/account). Singletons: sessions and the sign-in limits live in memory.
builder.Services.AddSingleton<KioskCatalog>();
builder.Services.AddSingleton<OmniCard.Web.Services.Email.SmtpEmailService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Email.IEmailService>(sp =>
    sp.GetRequiredService<OmniCard.Web.Services.Email.SmtpEmailService>());
builder.Services.AddSingleton<KioskCustomerService>();
// The public browsing page (/browse, /api/public/browse): the kiosk's cards, read-only and signed out, behind a per-address
// rate limit (PublicBrowse:RequestsPerMinute). Off until an admin turns it on in Settings ▸ Kiosk.
builder.Services.AddPublicBrowse();
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.SellableStockService>();
// Counter checkout (Sales ▸ Counter): carts are draft Counter orders; completing one records the payments and
// takes the stock out through SaleRecorder, the same path as shipping an order.
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.CounterSettingsService>();
// Pricing rules + reprice (Settings ▸ Pricing rules, Reprice on Sales ▸ Listings and Inventory): rules price listings,
// sealed shelf prices and the counter's unlisted singles; the automatic reprice runs after scheduled price updates.
builder.Services.AddSingleton<OmniCard.Web.Services.Pricing.PricingSettingsService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Pricing.BulkPricingSettingsService>();
builder.Services.AddSingleton<OmniCard.Shared.Pricing.IBulkPricingSettingsService>(sp =>
    sp.GetRequiredService<OmniCard.Web.Services.Pricing.BulkPricingSettingsService>());
builder.Services.AddSingleton<OmniCard.Web.Services.Pricing.PricingRuleService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Pricing.RepriceService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Reports.SalesReportService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Reports.CustomerPurchaseReportService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Reports.PickReportService>();
// Customer buy lists + holds (Sales ▸ Customer holds / Customer buy lists): cards coming in are matched to customers'
// requests and held for them; one singleton so its write lock is shared. The sweep releases expired holds.
builder.Services.AddSingleton<OmniCard.Shared.CustomerHolds.ICustomerHoldSettingsService, OmniCard.Web.Services.CustomerHolds.CustomerHoldSettingsService>();
builder.Services.AddSingleton<OmniCard.Web.Services.CustomerHolds.CustomerHoldService>();
builder.Services.AddHostedService<OmniCard.Web.Services.CustomerHolds.CustomerHoldSweepService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.RegisterShiftService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Purchasing.PurchasingService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Inventory.ProductOpeningService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Inventory.DepartmentService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Inventory.InventoryWriteOffService>();
// Stock transfers between sites (Inventory ▸ Transfers); one singleton so its write lock is shared.
builder.Services.AddSingleton<OmniCard.Web.Services.Ebay.ListingEnder>();
builder.Services.AddSingleton<OmniCard.Web.Services.Inventory.StockTransferService>();
builder.Services.AddSingleton<IStockTransferPdfExporter, StockTransferPdfExporter>();
builder.Services.AddSingleton<OmniCard.Web.Services.Reports.ShrinkageReportService>();
// Accounting (Reports ▸ Accounting export / Sales tax, Settings ▸ Accounting).
builder.Services.AddSingleton<OmniCard.Web.Services.Accounting.AccountingChartService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Accounting.AccountingJournalService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Accounting.SalesTaxReportService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.GiftCardService>();
// Reward program (Settings ▸ Reward program): department rates, levels and the customers' points ledger.
builder.Services.AddSingleton<OmniCard.Web.Services.Rewards.RewardProgramService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Rewards.RewardService>();
builder.Services.AddSingleton<OmniCard.Collection.Rewards.IOrderRewards>(sp =>
    sp.GetRequiredService<OmniCard.Web.Services.Rewards.RewardService>());
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.CheckoutService>();
// Store events (Events page, kiosk sign-up, public list): seats move under the checkout's lock, a sweep ends unpaid ones on
// time, and published events are written one-way to the store's Google Calendar (Settings ▸ Google Calendar).
builder.Services.AddSingleton<OmniCard.Web.Services.Events.EventSettingsService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Events.GoogleCalendarService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Events.IEventCalendar>(sp =>
    sp.GetRequiredService<OmniCard.Web.Services.Events.GoogleCalendarService>());
builder.Services.AddSingleton<OmniCard.Web.Services.Events.EventService>();
builder.Services.AddHostedService<OmniCard.Web.Services.Events.EventSweepService>();
builder.Services.AddHostedService<OmniCard.Web.Services.Events.GoogleCalendarSyncWorker>();
// Staff controls: registers (PIN pads), manager approval, the audit log.
builder.Services.AddSingleton<OmniCard.Web.Services.Staff.RegisterDeviceService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Staff.StaffApprovalService>();
builder.Services.AddScoped<OmniCard.Web.Services.Staff.StaffRights>();
builder.Services.AddSingleton<OmniCard.Web.Services.Staff.AuditLogService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.OrderPaymentService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.PreOrderService>();
builder.Services.AddSingleton<OmniCard.Web.Services.Sales.ReturnService>();
// Intake (/intake): buying singles over the counter — scan, quote cash/trade from the catalog price with
// the admin's percentages (intake-settings.json), then buy into the intake location; customers' store
// credit ledger. Singletons so the credit ledger's write lock is shared.
builder.Services.AddSingleton<IIntakeSettingsService, IntakeSettingsService>();
builder.Services.AddSingleton<StoreCreditService>();
builder.Services.AddSingleton<IntakeService>();
// Saved views of the Collection / Location pages (per user, plus admin-shared views and defaults).
builder.Services.AddSingleton(sp => new SavedViewService(writableFactory, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton(sp => new OmniCard.Web.Services.Search.SavedSearchService(writableFactory, sp.GetRequiredService<TimeProvider>()));
// Dashboard widgets: per-user layouts + everyone's default, each widget's data, and the read-only SQL
// widgets. SQL runs against the main store or one game's catalog; ConnectionStrings:OmniCardDashboard
// (optional) points it at a read-only login instead of the app's own (the catalog DB names are kept).
builder.Services.AddSingleton(sp => new DashboardLayoutService(writableFactory, sp.GetRequiredService<TimeProvider>(), edition));
builder.Services.AddSingleton(_ =>
{
    // SQL widgets are T-SQL: Personal (SQLite) offers no SQL targets.
    if (storeDb.IsSqlite)
        return new DashboardSqlRunner([]);
    var dashboardConn = builder.Configuration.GetConnectionString("OmniCardDashboard");
    string Readable(string conn) => string.IsNullOrWhiteSpace(dashboardConn)
        ? conn
        : new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(dashboardConn)
        {
            InitialCatalog = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(conn).InitialCatalog,
        }.ConnectionString;
    DashboardSqlTarget Target(string key, string label, string conn)
    {
        var readable = Readable(conn);
        return new DashboardSqlTarget(key, label, () => new Microsoft.Data.SqlClient.SqlConnection(readable));
    }
    return new DashboardSqlRunner(
    [
        Target(DashboardSqlRunner.MainDatabase, "OmniCard", storeDb.StoreConnectionString),
        .. CatalogDatabases.All.Select(c => Target(c.Game.ToString(),
            OmniCard.Web.Api.Mapping.DtoMapping.GameDisplayName(c.Game),
            storeDb.CatalogConnectionString(c.Suffix))),
        Target(SealedCatalogDbContext.Suffix, "Sealed products", storeDb.CatalogConnectionString(SealedCatalogDbContext.Suffix)),
    ]);
});
builder.Services.AddSingleton<DashboardDataService>();

// Custom SQL reports (Reports ▸ Custom SQL reports): the same read-only runner as SQL widgets, in both editions.
// SQL Server: ConnectionStrings:OmniCardReports (else OmniCardDashboard) may name a read-only login. SQLite (Personal):
// the files are opened read-only and SQLite's authorizer refuses anything but reading (SqliteReadGuard).
builder.Services.AddSingleton<ICustomReportPdfExporter, CustomReportPdfExporter>();
builder.Services.AddSingleton(sp =>
{
    var readOnlyConn = builder.Configuration.GetConnectionString("OmniCardReports") is { Length: > 0 } reportsConn
        ? reportsConn
        : builder.Configuration.GetConnectionString("OmniCardDashboard");
    DashboardSqlTarget Target(string key, string label, string conn)
    {
        if (storeDb.IsSqlite)
        {
            var readOnly = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(conn)
            {
                Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly,
            }.ConnectionString;
            return new DashboardSqlTarget(key, label, () => new Microsoft.Data.Sqlite.SqliteConnection(readOnly), SqlDialect.Sqlite);
        }
        var readable = string.IsNullOrWhiteSpace(readOnlyConn)
            ? conn
            : new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(readOnlyConn)
            {
                InitialCatalog = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(conn).InitialCatalog,
            }.ConnectionString;
        return new DashboardSqlTarget(key, label, () => new Microsoft.Data.SqlClient.SqlConnection(readable));
    }
    var runner = new DashboardSqlRunner(
    [
        Target(DashboardSqlRunner.MainDatabase, "OmniCard", storeDb.StoreConnectionString),
        .. CatalogDatabases.All.Select(c => Target(c.Game.ToString(),
            OmniCard.Web.Api.Mapping.DtoMapping.GameDisplayName(c.Game),
            storeDb.CatalogConnectionString(c.Suffix))),
        Target(SealedCatalogDbContext.Suffix, "Sealed products", storeDb.CatalogConnectionString(SealedCatalogDbContext.Suffix)),
    ]);
    return new OmniCard.Web.Services.Reports.CustomSqlReportService(
        writableFactory,
        sp.GetRequiredService<TimeProvider>(),
        runner,
        OmniCard.Web.Services.Reports.CustomReportLimits.From(builder.Configuration),
        sp.GetRequiredService<ICustomReportPdfExporter>());
});

// MCP OAuth resource-server mode (Phase 2). When configured (Mcp:OAuth:Enabled + Authority/Audience/
// PublicBaseUrl), /mcp is exposed to remote MCP clients and gated by JWTs from an external IdP;
// otherwise /mcp stays loopback-only (Phase 1). Bound once here and reused when mapping the endpoint.
var mcpOAuth = OmniCard.Web.Mcp.McpOAuthOptions.FromConfiguration(builder.Configuration);

var authBuilder = builder.Services
    .AddAuthentication(AppAuthGate.Scheme)
    .AddCookie(AppAuthGate.Scheme, options =>
    {
        options.Cookie.Name = "OmniCard.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = AppAuthGate.RememberDuration;
        // This is an API, not a server-rendered site: never 302-redirect to a login page — return the
        // status code so the SPA's fetch layer can react (surface the login screen / a 403).
        options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    });
// Kiosk devices carry their own cookie (scoped to /api/kiosk), never the staff sign-in — see KioskAuth.
authBuilder.AddCookie(KioskAuth.Scheme, KioskAuth.Configure);
// A register (counter browser) carries its own cookie too, naming only the register — see RegisterAuth.
authBuilder.AddCookie(OmniCard.Web.Services.Staff.RegisterAuth.Scheme, OmniCard.Web.Services.Staff.RegisterAuth.Configure);

// Cookie stays the app-wide default scheme (above); the JWT + MCP schemes are added only as named
// schemes scoped to the /mcp endpoint, so the SPA's cookie auth is unaffected.
if (mcpOAuth.IsValid)
    authBuilder.AddOmniCardMcpAuth(mcpOAuth);

// Persist DataProtection keys to the data dir so WebCredentialStore's encrypted eBay tokens survive
// app-pool recycles and don't depend on the IIS identity having a roaming profile.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "dataprotection-keys")));

// --- MCP server: read-only tools over the collection/inventory/sales data, so MCP clients (Claude,
// Gemini, etc.) can query the collection directly. Streamable-HTTP transport mapped at /mcp below.
// This phase has NO authentication — the /mcp endpoint is gated to loopback only (see LoopbackOnly);
// do not expose it remotely without adding auth first. Tool classes are scoped so they resolve the
// DbContext factory + service singletons per MCP request, exactly like the API controllers. -->
builder.Services.AddScoped<OmniCard.Web.Mcp.Tools.CollectionTools>();
builder.Services.AddScoped<OmniCard.Web.Mcp.Tools.InventoryTools>();
builder.Services.AddScoped<OmniCard.Web.Mcp.Tools.SalesTools>();
builder.Services.AddScoped<OmniCard.Web.Mcp.Tools.CatalogTools>();
builder.Services.AddScoped<OmniCard.Web.Mcp.Tools.SiteTools>();
builder.Services
    .AddMcpServer(o => o.ServerInfo = new() { Name = "OmniCard", Version = "1.0.0" })
    .WithHttpTransport()
    .WithTools<OmniCard.Web.Mcp.Tools.CollectionTools>()
    .WithTools<OmniCard.Web.Mcp.Tools.InventoryTools>()
    .WithTools<OmniCard.Web.Mcp.Tools.SalesTools>()
    .WithTools<OmniCard.Web.Mcp.Tools.CatalogTools>()
    .WithTools<OmniCard.Web.Mcp.Tools.SiteTools>();

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromHours(8);
});

var app = builder.Build();
if (catalogRedirects.Count > 0)
    app.Logger.LogWarning("Catalog sources redirected (CatalogSources): {Redirects}",
        string.Join(", ", catalogRedirects.Select(r => $"{r.Key} → {r.Value}")));

// Personal: restore a backup (--restore <zip>, or one picked in Settings ▸ Backup, which restarts the app)
// before anything reads a settings file or opens a database.
var personalBackups = edition.IsPersonal ? app.Services.GetRequiredService<OmniCard.Web.Services.Backup.PersonalBackupService>() : null;
var restoredBackup = personalBackups?.RestoreIfRequested(builder.Configuration.GetValue<string>("restore"));

// Register card languages a catalog source was found to serve beyond the built-in list (e.g. a new
// Scryfall language) before any request reads CardLanguages — the settings service loads them.
app.Services.GetRequiredService<ICatalogLanguageSettingsService>();
// Publish the bulk pricing rules (BulkRules.Current) before any search or price hydration reads them.
app.Services.GetRequiredService<OmniCard.Shared.Pricing.IBulkPricingSettingsService>();

// Personal: create {dataDir}/db and put every SQLite file in write-ahead-log mode before first use.
storeDb.PrepareFiles();

// Apply any pending migrations to the store on startup (creates the DB on first run): SQL Server's from
// OmniCard.Web/Migrations, SQLite's from OmniCard.Migrations.Sqlite.
using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<OmniCardDbContext>>();
    using var db = factory.CreateDbContext();
    // Personal: back the data up before a new version changes the database.
    if (personalBackups is not null && db.Database.GetAppliedMigrations().Any() && db.Database.GetPendingMigrations().Any())
        personalBackups.Create(OmniCard.Web.Services.Backup.BackupKind.Safety);
    db.Database.Migrate();
}

// Seed the built-in Admin account (username "Admin", password "admin") if no users exist yet. The
// admin can change the password after first sign-in. Runs after Migrate() so the Users table exists.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<UserService>().EnsureSeeded();
}

// Seed the built-in per-game deck types (Commander, Standard, …) if missing. Idempotent — keyed on
// each type's stable BuiltInKey — so it never duplicates and never clobbers a user-renamed built-in.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<IDeckTypeService>().EnsureSeeded();
}

// Ensure the per-game catalog databases + schemas exist (one DB per game). EnsureCreated
// creates the DB and tables on first run and is a no-op once they exist; catalogs are disposable
// reference caches so they use EnsureCreated rather than migrations. Data is copied in from the old
// SQLite files by OmniCard.DbMigrator, and refreshed in-place by CatalogController.
using (var scope = app.Services.CreateScope())
{
    void EnsureCatalog<TContext>() where TContext : DbContext
    {
        try
        {
            using var ctx = scope.ServiceProvider.GetRequiredService<IDbContextFactory<TContext>>().CreateDbContext();
            ctx.Database.EnsureCreated();
            // EnsureCreated never alters an existing DB — add columns introduced since (e.g. Lang).
            CatalogDatabases.ApplySchemaUpgrades(ctx);
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(ex, "Failed to ensure catalog schema for {Context}", typeof(TContext).Name);
        }
    }
    EnsureCatalog<ScryfallDbContext>();
    EnsureCatalog<OptcgDbContext>();
    EnsureCatalog<RiftboundDbContext>();
    EnsureCatalog<PokemonDbContext>();
    EnsureCatalog<YugiohDbContext>();
    EnsureCatalog<FinalFantasyDbContext>();
    EnsureCatalog<CyberpunkDbContext>();
    EnsureCatalog<LorcanaDbContext>();
    EnsureCatalog<StarWarsUnlimitedDbContext>();
    EnsureCatalog<UnionArenaDbContext>();
    EnsureCatalog<FleshAndBloodDbContext>();
    EnsureCatalog<GundamDbContext>();
    EnsureCatalog<SorceryDbContext>();
    EnsureCatalog<DigimonDbContext>();
    EnsureCatalog<DragonBallSuperDbContext>();
    try
    {
        using var sealedCatalog = scope.ServiceProvider.GetRequiredService<IDbContextFactory<SealedCatalogDbContext>>().CreateDbContext();
        sealedCatalog.Database.EnsureCreated();
        sealedCatalog.ApplySchemaUpgrades();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Failed to ensure the sealed product catalog schema");
    }
}

// Personal: a restored backup's match corrections go back into the catalogs, now that they exist.
if (personalBackups is not null)
{
    var corrections = personalBackups.ApplyRestoredCorrections();
    if (restoredBackup is not null)
        app.Logger.LogWarning("Restored backup {Backup}; {Corrections} match correction(s) merged.", restoredBackup, corrections);
}

// One-time rewrite of MTG Product.CardType to the full catalog type line, so t:vampire/t:legendary
// (which need the subtypes/supertypes the old collapsed bucket dropped) match owned cards. Guarded by a
// MigrationState marker and no-ops until the Scryfall catalog has data — so it runs after the catalog
// EnsureCreated above and safely retries on a later launch if the catalog hasn't been downloaded yet.
using (var scope = app.Services.CreateScope())
{
    try
    {
        var changed = scope.ServiceProvider.GetRequiredService<CollectionRepairService>().RepairCardTypesIfNeeded();
        if (changed > 0)
            app.Logger.LogInformation("MTG type-line repair updated {Count} product(s) at startup.", changed);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "MTG type-line repair failed at startup.");
    }
}

// Apply any finalized-but-unapplied trade drafts left in the shared trades folder (e.g. a session
// finalized just before the app was stopped). Idempotent — already-applied drafts are skipped.
using (var scope = app.Services.CreateScope())
{
    try
    {
        var applied = scope.ServiceProvider.GetRequiredService<ITradeImportService>().ImportPendingTrades();
        if (applied > 0)
            app.Logger.LogInformation("Applied {Count} pending trade draft(s) at startup.", applied);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Failed to apply pending trades at startup.");
    }
}

// Personal: refuse anything that isn't the owner's browser on this PC before serving a single byte (see
// PersonalEditionMiddleware); after authentication below, sign the request in as the owner.
PersonalEditionMiddleware? personal = edition.IsPersonal ? app.Services.GetRequiredService<PersonalEditionMiddleware>() : null;
if (personal is not null)
    app.Use((context, next) => personal.Guard(context, () => next(context)));

// Everything the public browsing page serves: security headers, read-only + anonymous + rate limited API.
app.UsePublicBrowse();

// Long-lived streams (SignalR, MCP's streamable HTTP) stay uncompressed so their messages aren't held
// in a compression buffer.
app.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/hubs") && !ctx.Request.Path.StartsWithSegments("/mcp"),
    branch => branch.UseResponseCompression());

// Vite content-hashes everything under /app/assets, so a file there never changes: let browsers keep
// it for a year instead of re-checking it on every page load. index.html (no-cache, below) is what
// points them at a new build's files.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (ctx.Context.Request.Path.StartsWithSegments("/app/assets"))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        else if (ctx.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            ctx.Context.Response.Headers.CacheControl = "no-cache";
    },
});
// Scanner-software settings files offered with the built-in scanner profiles (Settings ▸ Scan): vendor
// formats the default content-type map doesn't know, so the plain static-file handler 404s them. Public by
// design (no personal data; cleaned before they were committed), and sent as downloads.
{
    var scannerSettingsDir = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot"),
        "downloads", "scanner-settings");
    if (Directory.Exists(scannerSettingsDir))
    {
        var types = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
        types.Mappings[".pav"] = "application/octet-stream";
        types.Mappings[".cot"] = "application/octet-stream";
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(scannerSettingsDir),
            RequestPath = "/downloads/scanner-settings",
            ContentTypeProvider = types,
            OnPrepareResponse = ctx =>
                ctx.Context.Response.Headers.ContentDisposition = $"attachment; filename=\"{ctx.File.Name}\"",
        });
    }
}
app.UseSession();
app.UseAuthentication();
if (personal is not null)
    app.Use((context, next) => personal.SignIn(context, () => next(context)));
app.UseAuthorization();

// Serve scan images from the data directory
if (Directory.Exists(scansDir))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(scansDir),
        RequestPath = "/scans"
    });
}

// Serve locally-cached card artwork (populated by CardImageCacheService / the catalog "images"
// refresh) so the SPA can self-host images instead of hot-linking CDNs.
{
    var cardImagesDir = Path.Combine(dataDir, "card-images");
    Directory.CreateDirectory(cardImagesDir);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(cardImagesDir),
        RequestPath = CardImageCacheService.RequestPath,
        // A card grid requests dozens of these at once; a day's caching spares the re-checks on every
        // revisit. Kept short because an art refresh overwrites a card's image at the same URL.
        OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=86400",
    });
}

// Serve branding assets (the receipt logo uploaded in Settings ▸ Receipts) so the SPA can preview it.
// A dedicated subdir keeps the served surface off the data-dir root (which holds settings + keys).
{
    var brandingDir = Path.Combine(dataDir, "branding");
    Directory.CreateDirectory(brandingDir);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(brandingDir),
        RequestPath = "/branding",
    });
}

// Phase-1 fallback: with no OAuth configured, restrict /mcp to the local machine (unless
// Mcp:AllowRemote). Branched on the /mcp path so it never touches the SPA/API pipeline. Skipped
// entirely under OAuth, where a valid IdP token is the trust boundary and remote access is the point.
if (!mcpOAuth.IsValid)
{
    app.UseWhen(
        ctx => ctx.Request.Path.StartsWithSegments("/mcp"),
        branch => branch.UseMiddleware<OmniCard.Web.Mcp.LoopbackOnly>());
}

app.MapControllers();
app.MapHub<OmniCard.Web.Hubs.ScanHub>("/hubs/scan");

// MCP server (Streamable HTTP). Mapped before the SPA fallback so /mcp isn't swallowed by it. When
// OAuth is configured, require a validated JWT (challenge/metadata served by the MCP auth scheme);
// otherwise it's open to loopback per the branch above.
var mcpEndpoint = app.MapMcp("/mcp");
if (mcpOAuth.IsValid)
{
    mcpEndpoint.RequireAuthorization(policy => policy
        .RequireAuthenticatedUser()
        .AddAuthenticationSchemes(McpAuthenticationDefaults.AuthenticationScheme));
}

// OpenAPI document at /openapi/v1.json — consumed by the SPA's typed client generator.
app.MapOpenApi();

// The React SPA (built into wwwroot/app by `npm run build`) is the entire app now — the legacy Razor
// pages have been retired. Serve it at /app, with a fallback so client-side deep links (e.g.
// /app/collection) resolve to its index.html, and redirect the site root to it.
app.MapFallbackToFile("/app/{*path:nonfile}", "/app/index.html", new StaticFileOptions
{
    // Always revalidate the shell, so a deploy's new content-hashed bundles are picked up at once.
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});
// The customer kiosk is a separate, shell-less page of the same build (kiosk.html); /kiosk and any
// deep link under it serve it.
var kioskShell = new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
};
app.MapFallbackToFile("/kiosk", "/app/kiosk.html", kioskShell);
app.MapFallbackToFile("/kiosk/{*path:nonfile}", "/app/kiosk.html", kioskShell);
// The public browsing page is a third page of the build (browse.html), also without the staff shell.
app.MapFallbackToFile(PublicBrowseSecurity.PagePath, "/app/browse.html", kioskShell);
app.MapFallbackToFile(PublicBrowseSecurity.PagePath + "/{*path:nonfile}", "/app/browse.html", kioskShell);
app.MapGet("/app/browse", () => Results.Redirect(PublicBrowseSecurity.PagePath));
app.MapGet("/", () => Results.Redirect("/app/"));

Console.WriteLine($"Serving collection from: {dataDir}");
// Apply catalog set-code corrections (admin overrides + automatic fixes such as FFTCG's opus check) once
// the app is up, so a new correction lands without waiting for the next catalog download.
app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
{
    try { await app.Services.GetRequiredService<CatalogRefreshService>().ApplySetCodesForAllAsync(CancellationToken.None); }
    catch (Exception ex) { app.Logger.LogWarning(ex, "Set code corrections failed at startup."); }
}));

app.Run();
// Personal stops itself with PersonalBackupService.RestartExitCode to restore a backup.
return Environment.ExitCode;
