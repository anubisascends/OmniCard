# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository. It holds the rules most tasks need; each area's full notes are in `docs/architecture/` (index at the bottom) — **read the matching file before changing that area.**

## What this is

OmniCard is a web app (ASP.NET Core backend + React/TypeScript SPA, .NET 10) for scanning and managing trading card collections. It identifies physical cards from uploaded images / phone-camera photos using perceptual image hashing + OCR, then tracks them across storage locations, sealed-product inventory, and sales/fulfillment (including eBay listing). It is LAN-accessible and IIS-hostable; matching runs server-side. The old WPF desktop app and TWAIN scanner projects are **retired** — everything runs through `OmniCard.Web`.

Games: MTG (Scryfall) and, via TCGCSV, One Piece, Riftbound, Pokémon, Yu-Gi-Oh!, Final Fantasy, Cyberpunk, Lorcana, Star Wars: Unlimited, Union Arena, Flesh and Blood, Gundam, Sorcery, Digimon, Dragon Ball Super (the CCG / Masters, not Fusion World).

## Commands

```bash
# Build everything
dotnet build OmniCard.slnx

# Run the web app (backend on :5000; point --db at the data directory)
dotnet run --project OmniCard.Web/OmniCard.Web.csproj -- --db "%LOCALAPPDATA%\OmniCard"

# Run the SPA dev server (Vite, HMR, proxies /api → :5000) — separate terminal
cd OmniCard.Web/ClientApp && npm install && npm run dev   # http://localhost:5173

# Run as OmniCard Personal (single user, SQLite files under <dir>/db, no SQL Server)
dotnet run --project OmniCard.Web/OmniCard.Web.csproj -- --edition personal --db "<dir>"

# Build the OmniCard Personal download (self-contained web app + AOT launcher; -Pack = Velopack Setup/portable/update packages)
./OmniCard.Personal/publish-personal.ps1 [-Version x.y.z] [-Pack]

# A store model change needs a migration for BOTH providers (StoreMigrationsTests enforces it)
dotnet ef migrations add <Name> -p OmniCard.Web -s OmniCard.Web                                # SQL Server
dotnet ef migrations add <Name> -p OmniCard.Migrations.Sqlite -s OmniCard.Migrations.Sqlite    # SQLite

# Build the SPA into wwwroot/app (required before publish / prod-ish serving at :5000/app)
cd OmniCard.Web/ClientApp && npm run build

# One-time data copy: desktop SQLite (inventory.db + per-game catalogs) → SQL Server
dotnet run --project OmniCard.DbMigrator -- "X:\TCG Card Scanner"

# Run all tests / a single fixture
dotnet test OmniCard.Tests/OmniCard.Tests.csproj
dotnet test OmniCard.Tests/OmniCard.Tests.csproj --filter "FullyQualifiedName~InventoryServiceTests"

# SPA logic tests (Node's runner) and the Playwright browser suite (builds SPA + server itself; needs local SQL Server)
cd OmniCard.Web/ClientApp && npm test
cd OmniCard.Web/ClientApp && npm run test:e2e                      # = npx playwright test
cd OmniCard.Web/ClientApp && npx playwright test --project=personal  # no SQL Server needed; specs that add a second site go in e2e/server-sites

# Publish for IIS (framework-dependent; build the SPA first so wwwroot/app is populated)
dotnet publish OmniCard.Web/OmniCard.Web.csproj -c Release -r win-x64 --self-contained false
```

Requires the .NET 10 SDK, Node 18+, SQL Server 2019+. Runs on Windows and Linux (`net10.0`; Linux OCR uses the distro's Tesseract via `OmniCard.Imaging/TesseractNativeSetup.cs`). **Gotcha:** `dotnet run` leaves `OmniCard.Web.exe` running and locking DLLs — `taskkill //F //IM OmniCard.Web.exe` before rebuilding. Deployment/ops (SQL Server, config keys, eBay, Docker) is in **`OmniCard.Web/README.md`**; CI and release workflows in `docs/architecture/testing.md`.

**Imaging is cross-platform — never reintroduce `System.Drawing`.** Decode/crop/rotate/encode go through `OmniCard.Imaging/ImageOps` (SkiaSharp + LibTiff.NET, 32-bit BGRA non-premultiplied). Every resize goes through `GdiPlusResampler` (a managed copy of GDI+ `HighQualityBicubic`, keeps stored hashes valid); `ImagingBaselineTests` / `OcrBaselineTests` must stay within their documented tolerance.

## Solution layout

Dependencies flow downward; `OmniCard.Shared` is the common core everything references for interfaces/models.

```
OmniCard.Shared/       Interfaces (I*Service) and models shared across every project — no implementation logic
OmniCard.Data/         EF Core DbContexts — per-game catalog contexts + the unified OmniCardDbContext (multi-provider: SQLite + SQL Server)
OmniCard.Migrations.Sqlite/ EF migrations of OmniCardDbContext on SQLite (OmniCard Personal); SQL Server's are in OmniCard.Web/Migrations
OmniCard.Imaging/      Perceptual hashing (pHash, foil-aware edge hash), OCR, image I/O (ImageOps, GdiPlusResampler)
OmniCard.CardMatching/ Per-game ICardGameService implementations (Scryfall, OPTCG, Riftbound, TCGCSV-backed games)
OmniCard.Collection/   Business logic: collection queries, CSV import/export, decklists, inventory, sales/fulfillment
OmniCard.eBay/         eBay OAuth, catalog lookup, listing create/sync, seller setup
OmniCard.CardNexus/    CardNexus API client (retries, idempotency keys) + the encrypted connection settings + webhook signatures (Server only)
OmniCard.Audit/        Location auditing + PDF export (QuestPDF)
OmniCard.Api.Contracts/ Pure DTO records — the SPA's request/response contract (never serialize EF/domain types)
OmniCard.Web/          ASP.NET Core API + React/TS SPA (ClientApp/, built to wwwroot/app). The app.
OmniCard.Personal/     OmniCard Personal's tray launcher (NativeAOT, plain Win32 + Velopack) + publish-personal.ps1
OmniCard.DbMigrator/   Console tool: one-time SQLite → SQL Server copy (unified store + per-game catalogs)
OmniCard.Tests/        xUnit tests for everything above
tools/ebay-broker/     Cloudflare Worker holding the eBay CertId: token proxy + OAuth redirect relay (not part of the .NET build)
```

`OmniCard.Web/Program.cs` is the composition root (singleton services, one `IDbContextFactory<T>` per DB, `Migrate()` the store, `EnsureCreated()` the catalogs, SPA at `/app`) — read it before touching startup/DI/serving.

## Core model (one paragraph each — details in docs/architecture)

- **Editions:** one app, **Server** (SQL Server, many users) and **Personal** (one user, SQLite under `{dataDir}/db`, no sign-in, loopback only). `StoreDb` is the only place that picks the provider.
- **Databases:** the unified store `OmniCardDbContext` (EF migrations, SQL Server rowversion → 409 via `ConcurrencyExceptionFilter`) + one disposable catalog DB per game (`EnsureCreated`) + the shared sealed catalog.
- **Sites:** `Site ▸ StorageContainer (location) ▸ InventoryLot`. A location's `ContainerType` is how it behaves; its `LocationTypeDefinition` is what the store calls it and which departments it takes. Default site (id 1) is always visible; others by `SiteAccessGrant`. Location names are unique per name + game + site.
- **Games:** every game is an `ICardGameService` resolved by `.Game`; TCGCSV games subclass `TcgCsvGameService<TContext>`. Matching = pHash + foil edge hash + per-game OCR + learned corrections.

## Edition gate (before designing or building any feature)

Answer this first: **"Does a personal collector need this, does a store need this, or do both need it?"** Write the answer as the feature's **Edition scope** in its PRD/plan and PR description.

| Scope                         | It is                                                                                                             | How to build it                                                                                          | Examples                                                                                                                                                                                                                                                            |
| ----------------------------- | ----------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Personal**                  | Useful only to one collector on one PC                                                                            | `[PersonalEditionOnly]`, `personalOnly: true` in `navConfig.tsx`; never on the counter surfaces          | Backup, Move to OmniCard Server                                                                                                                                                                                                                                     |
| **Store** (= OmniCard Server) | Suppliers and purchasing, customer requests, shrinkage and write-offs, staff, the counter, several users or sites | The checklist below                                                                                      | Purchase orders, Low stock, Suppliers, Customer buy lists + holds, Shrinkage, Write-offs & gifts, Transfers between sites, Register, Counter, Kiosk + customer accounts + public browsing page, Intake, Pre-orders, Events, Rewards , Accounting export + sales tax, CardNexus |
| **Both**                      | Collection and inventory work a collector and a shop share                                                        | Build it for both; hide each store-only sub-action in Personal, and list those sub-actions in the PRD/PR | Scanning, Collection, Binders, Location types, Location movements (correcting one is Store), Sets, Lists, Trades, Slabs, Inventory, Orders, Listings, Customers, Ship, eBay                                                                                         |

Selling (Orders, Listings, Customers, Ship, eBay, the sales reports) is **Both** by decision: collectors sell too.

Checklist for a **Store** feature, or a store-only part of a **Both** one:

- [ ] Its permissions are in `AppEdition.ServerOnlyPermissions` (drops them for the owner, so `can()` hides buttons).
- [ ] Its controller/actions have `[ServerEditionOnly]` (404 in Personal; this is the "StoreEditionOnly" gate). `EditionGatingTests` fails for an endpoint that also takes a permission Personal has.
- [ ] `requiresStoreEdition: true` on its `navConfig.tsx` items (hides the sidebar item, the menu search result and the section; an empty group goes too) and `requiresStoreEdition` on its route's `<RequirePermission>`.
- [ ] Its buttons, columns, filters and drawer sections on shared pages are hidden with `can()` or `useEdition().isPersonal`.
- [ ] Its Dashboard widgets/totals are in `DashboardLayoutService.StoreOnlyTypes`/`StoreOnlyMetrics` (and `STORE_ONLY_METRICS` in `widgetModel.ts`), and shared totals leave its amounts out in Personal.
- [ ] Rows it left in a Personal database can't block anything there (e.g. holds that reserve copies).
- [ ] Its tables and migrations stay in **both** providers: never strip them, the transfer to Server needs them.
- [ ] Covered by `PersonalEditionHostTests` (404) and `e2e/personal/edition.spec.ts` (hidden), and listed in the `omnicard-personal` Help topic.

## Rules every change must follow

These are the cross-cutting "a new X must Y" rules. The area files explain why and list the exceptions.

**Data + editions** (`editions-and-data.md`)

- Build contexts / connection strings through `StoreDb` (or `SqliteStore`/`SqlServerDb`), never `UseSqlServer`/`UseSqlite` directly.
- A store model change needs a migration in **both** `OmniCard.Web/Migrations` and `OmniCard.Migrations.Sqlite`; a new catalog column goes through `CatalogSchema.AddColumnIfMissing`.
- Web edits **load-then-patch** through the DB factory — a detached `Update()` fails the rowversion check on SQL Server.
- A multi-user, multi-site or store-operations feature is Server-only: follow the **Edition gate** checklist above.
- A new data-dir settings file → `DataDirectoryFiles.Settings`; a column holding a user id → `TransferColumns.UserIds`; a full data-folder path → `TransferColumns.Paths`; a folder of user pictures → `DataDirectoryFiles.CarriedFolders`.
- A new permission an already-seeded built-in role should have → `UserService.LaterPermissions`.

**Sites + locations** (`sites.md`, `locations.md`)

- Any endpoint that reads or writes cards/locations applies site access (`[RequireSiteAccess]`, `siteAccess.Current.ScopeTo(siteId)` / `ReadableSiteIds`, `LotSiteScope.Apply`).
- A path that changes a location's name, game or site checks `StorageContainerService.FindNameClashes` (→ 409). Never look a location up by name alone.
- A new entity or settings file that stores a location id → `LocationMergeService` (`Apply`/`Repoints`/`RepointSettings`) and bulk delete. A new per-site setting → moved by `SiteService.Delete`, repointed by `LocationMergeService`.
- A new path that creates an order sets its site.
- A path that renumbers binder pages renumbers dividers (`BinderDividerService.ApplyRemap`) and sold pockets (`StorageContainerService.RemapSoldPockets`).

**Card-in paths** (anything that creates singles or moves them into a location)

- Anything that puts a product other than a single into a location passes its `department` (`LocationDepartments.Of`) to `LocationGameGuard`/`LanePlacer`; its location picker gets `departments`. The save hook refuses what a type doesn't take either way.
- Location movements are recorded by the save hook (`LocationMoveTracker`): take copies out of one lot and add them to another in **one** `SaveChanges`. A new controller that moves stock gets a line in `LocationMoveFilter.SourceOf`.
- `LocationGameGuard.ValidateIncoming`; section through `LanePlacer.SectionFor` (catch `LocationRuleException` → 409).
- `TagRuleService.ApplyToNewLots(newLotIds)`, then `CustomerHoldService.MatchNewLots(lotIds, access)` and return the holds as `customerHolds`.
- Changing a lot's location: `DeckOrigin.BeforeMove` first (`ForSplit` for split-off copies). Copy `Language` wherever `Condition` is copied.
- A slab (`lot.IsSlab()`) is one copy: never merge it, stack it or set its quantity above 1; compare with `IsSlab()` before joining lots, carry it with `CopySlabFrom`/`Slab` (order lines and write-offs keep a snapshot), and never price it from the raw card's market price (`slabs.md`).
- Buying or scanning in on purpose: claim Buy List copies (`ScanCommitService.CommitWithBuyList` / `BuyListService.Allocate`).

**Selling, money + stock** (`sales.md`, `counter.md`, `inventory.md`, `pricing-and-reports.md`)

- Availability/reservations through `SellableStockService` (open orders, kiosk holds, customer holds, pre-orders). Stock goes out through `SaleRecorder` (sets `OrderLine.StockRecordedAt`, ends/lowers eBay listings).
- New order lines come from `OrderLineFactory.For`; per-line department/tax through `LineDepartments.Of` / `OrderTax.LineShares`; a completed taxed sale uses department rates + `RecordTax`.
- Every `OrderPayment` is stamped `ShiftId = RegisterShiftService.Stamp(...)` inside `RegisterShiftService.Locked`. Payments are append-only (a void is a negative payment); net them only through `PaymentLedger`.
- Store credit moves only through `StoreCreditService.Post` inside its `Locked` (entry + `Customer.StoreCreditBalance` together); entries are never edited or deleted.
- A completed sale calls `RewardService.Earn`; a refund/void calls `AfterReturn`/`Reverse` (+ `GiveBack` for a points tender).
- An event's seats change only through `EventService`/`EventSeats` under the checkout's lock; a new path that pays, drops, voids or returns a counter ticket calls the `EventSeats` hooks (`events.md`).
- Removing copies without a sale goes through `InventoryWriteOffService` (write-off + movement + audit event).
- Copies in transit between sites are in no `InventoryLot`: a new total of what the store owns adds them through `InTransitStock.AsLots`. Ending a listing goes through `ListingEnder`.
- Finding a product by a scanned/typed code (barcode, other barcode, SKU) goes through `ProductCodes`; one product per code (`FindClash` → 409). `Product.Game` null = general retail: a singles-only path reads `RequiredGame()`, a game-lock check lets a null game in, a search narrowed to a game also offers products of no game.
- Price overrides, discounts, voids, refunds, credit/gift-card/points adjusts, register close, reprices → `AuditLog.Add(...)` with `AuditActor.Of(...)`. A hand-set price locks it.
- A CardNexus call goes through `CardNexusApiClient.SendAsync`; set `honoursKey` only for a write endpoint whose reference page documents `Idempotency-Key` (it is then repeated after a lost connection). Inventory sent to CardNexus carries `CardNexusCustomId`'s `oc-card-{lotId}` / `oc-inv-{lotId}`: a sale is linked to its copies by it.
- An order that ships in OmniCard is marked shipped on CardNexus by itself (`CardNexusFulfillment.RunAsync`): a new path that ships orders only sets the status. A CardNexus document link (label, packing slip, statement) opens without signing in: never store, log or return it.
- What CardNexus offers follows a lot's free copies by itself (`CardNexusStockSync`): a new path that takes stock out or reserves it makes no CardNexus call, only counts in `SellableStockService`. `CardNexusListing.LastSyncedQuantity` changes only relatively, and a write to CardNexus's inventory goes through the `CardNexusPush` outbox.
- Answering a CardNexus offer sends the `proposalId` the user saw; when another is on the table nothing is answered (409 `offerChanged` with the new offer), and it is never retried blindly.
- A cart mutation takes `revision` through `OpenCart`. An endpoint a register's PIN session needs gets `[CounterSurface]` (and nothing else does). Compare the walk-in through `CounterSettingsService.WalkInCustomerId(ctx)`.
- A new path that moves money, stock value, store credit or tax is posted by `AccountingJournalService.Events` (balanced, through `JournalMath.Event`), or is listed as not posted in the Reports Help topic. Never rename an `AccountingAccount`.
- A new value total counts singles through `BulkRules`; a new P&L view subtracts shrinkage and CardNexus refunds (`CardNexusRefundEntry`, never `CardNexusOrder.Refunded`); an amount taken from a `CardNexusOrder` goes through its `ToStore` (currency), and an OmniCard price sent to CardNexus through `CardNexusExchange.FromStore`; a new reader of Sell movements accounts for Return/Refund; one totalling Acquire/Open spend skips movements with an `OpeningId`.
- Nothing under `/api/public` (the signed-out `/browse` page) writes, and it returns only `Public*` DTOs: a field added there is visible to the whole internet. An endpoint reachable without signing in is listed in `PublicBrowseTests.KnownOpen`.
- A kiosk customer's session (`/api/kiosk/account`) names its own customer: an action there has `[KioskCustomer]`, takes the id from `SessionOf` only, and returns `Kiosk*` DTOs without staff notes. A table holding a secret or its hash goes in `DashboardSqlValidator.DeniedTables`.
- A new SQL-running path on SQLite installs `SqliteReadGuard`. A new notification kind needs its en-US string; a new eBay API scope goes in `EbayScopes` + `HasScope`.

**Search + catalogs** (`search.md`, `card-matching.md`)

- Hand-built search expressions use `QueryValue.Of(value)`, never `Expression.Constant(value)`; never put an id list under OR/NOT in SQL (`ApplyInMemory`).
- A new search field sets `SupportedOps`/`ValueKind`/`Choices`; a new query box gets the Query builder button with the right context and `useQueryAutocomplete`.
- A new entity or settings file that stores set codes or a search query → `SetCodeChangeService`.
- A new TCGCSV game subclasses `TcgCsvGameService<TContext>`, gets a case in `WebScanMatchingService`'s OCR switch and implements `ILowPriceSource`. Never hard-code a language list — use `CardLanguages`.
- A new dashboard widget type → `Sanitize`, `DashboardDataService.GetAsync`, `widgetModel.ts`, the editor's `SourceFields`. A new groupable column → `CollectionGrouping.Fields`/`KeyOf` + `GROUPABLE_FIELDS`.

**SPA** (`spa.md`)

- No hard-coded text: `t('<ns>.<key>')` with strings in `src/i18n/locales/en-US/*.json`; format numbers/money/dates with `useFormatters()`, never `toLocaleString`/`toFixed`. Don't translate server data.
- Dropdowns are `SelectField`, never `<TextField select>`/bare `<Select>`; picking one game is `GameSelector`.
- A new page needs an item in `NAV_TREE`; split pages are `/<page>/:section?` via `useSectionRoute` — link by path, never `?tab=`.
- Card-list layout on Collection/Location pages is controlled state from `useSavedViews`; remembered per-user UI settings use `useUserPreference`.

## Tests

xUnit, one class per service/feature under `OmniCard.Tests/<Area>/`; DB tests use in-memory SQLite (`Data Source=:memory:`, kept open) + `EnsureCreated()`. **Every user-facing feature, route, workflow or UI fix gets Playwright coverage** (`ClientApp/e2e/`; import `test`/`expect` from `e2e/fixtures.ts`, make your own rows with `unique(...)`, `openLoaded` before creating on a list page, never `waitForTimeout`) — read `docs/architecture/testing.md` before writing one.

**Before calling a change done:** `dotnet build OmniCard.slnx`, `dotnet test OmniCard.Tests/OmniCard.Tests.csproj`, and in `OmniCard.Web/ClientApp`: `npm test`, `npm run typecheck:e2e`, `npm run test:e2e` (stop any running `OmniCard.Web.exe` first).

## Keeping docs current

- **Architecture notes:** when you change an area, update its `docs/architecture/*.md` file; when you add a cross-cutting "a new X must Y" rule, add it to the list above as well.
- **In-app Help:** a user-visible change updates its topic in `OmniCard.Web/ClientApp/src/help/<culture>/<topic-id>.md` (order/groups in `help/content.ts`; small Markdown subset — no raw HTML, no code fences; `help:<id>#anchor` and `/route` links; `> [!TIP]`/`[!NOTE]`/`[!WARNING]`), using exact en-US UI labels, and refreshes its screenshot in `help/images/` (never real customer data).
- **`OmniCard.Web/README.md`:** keep setup/config/major surfaces accurate.
- **Packages:** adding/removing/upgrading one updates `THIRD-PARTY-NOTICES.txt` (name, version, license, homepage; flag special terms like QuestPDF's). Bump `<Version>`/`<InformationalVersion>` in `Directory.Build.props` for a release.

## Architecture notes index (`docs/architecture/`)

| File                     | Covers                                                                                                                                                  |
| ------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `editions-and-data.md`   | DI root, Server vs Personal (middleware, backups, launcher, transfer to Server), databases, SQLite parity                                               |
| `sites.md`               | Site access enforcement, site picker, per-site sales/intake settings                                                                                    |
| `card-matching.md`       | Per-game matching + OCR (every game), padded scans, set-code corrections, card languages, artwork, scheduled catalog updates                            |
| `scan-batches.md`        | Watched folders, batch review, Save as batch, zip upload, diagnostics                                                                                   |
| `locations.md`           | Location types + department rules, location movements, location game + default sets, box lanes + merge, binder dividers, deck box links, deck origins   |
| `buying-and-holds.md`    | Intake, Buy List, customer buy lists + holds, purchasing                                                                                                |
| `inventory.md`           | Store products (retail categories, barcodes, Receive), sealed catalog, open product, write-offs, shrinkage, stock transfers between sites, pick reports |
| `slabs.md`               | Graded cards: grading fields on a lot, PSA certificate look-ups + cache, what must treat slabs apart                                                    |
| `sales.md`               | Selling stock, eBay order sync + notifications, CardNexus, pre-orders, customer kiosk + customer accounts, public browsing page                                    |
| `counter.md`             | Counter checkout + gift cards, store credit, customer tabs, register POS, departments + tax, staff controls, rewards                                    |
| `events.md`              | Store events: seats, waitlist, entry-fee tickets, kiosk sign-up, Google Calendar sync                                                                   |
| `pricing-and-reports.md` | Price history, pricing rules + reprice, bulk pricing, reports, accounting export + sales tax, custom SQL, register shifts                               |
| `search.md`              | Tag rules, owned-card search, query builder                                                                                                             |
| `spa.md`                 | Saved views, user preferences, dashboard widgets, sidebar + section routes, dropdowns, i18n                                                             |
| `testing.md`             | CI + release workflows, xUnit conventions, Playwright layout/isolation/fixtures/locators                                                                |
