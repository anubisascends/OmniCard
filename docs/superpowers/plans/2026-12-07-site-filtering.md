# Site filtering (global site picker)

A second physical site is being set up. Today only the Locations page can be narrowed to one site, and
only Collection-type reads respect site grants. Goal: one **global site picker** in the top bar (like the
game picker) that Collection, Sets, Inventory, Buy List and Sales follow, **and** site grants that hide
other sites' data on those pages too.

## Decisions (2026-12-07)

- **Filter and permission both.** The picker narrows; `SiteAccessGrant`s decide what can be picked and
  what the server returns at all (today sealed inventory and sales ignore sites — that changes).
- **One global picker** in the top bar next to the game picker, "All Sites" + every readable site. Hidden
  while the user can see only one site. Remembered per user (`UserPreference` key `site`). The
  Locations page drops its own site dropdown and follows the global one. The Dashboard does not follow
  it (same rule as the game picker). *Changed 2026-12-07 at the user's request: Dashboard widgets follow
  the site (SQL widgets excepted); they still ignore the game.*
- **Buy List:** a global want list *and* site-specific want lists (`BuyListEntry.SiteId`, null = global).
- **Orders:** new `Order.SiteId`; existing orders whose site can't be worked out go to the Default site.
- **Kiosk:** each enrolled device belongs to a site; an opt-in lets its customers search other sites and
  place holds there (the counter's pick list shows which site each held copy is in).
- Customers and store credit stay shared across sites.

## Findings

- Collection API (`CollectionController.Get`, grouped, export) already takes `siteId`; the SPA never sent it.
- **Leak:** `SetsController.Owned` / `Checklist` / `WantList` count copies in every site, ignoring grants.
- `BuyListService.List` already limits owned counts to readable sites; set-aside is one location per game.
- Sealed lots carry `LocationId` (site derivable; unlocated = Default site, as `RequestSiteAccess.SitesOfLots`).
- Listings: site derivable (listing → lot → location → site). Orders have no site at all.

## Phases

### Phase 1 — global picker, Collection, Sets (built 2026-12-07, branch `feat/site-filtering`)
- SPA `SiteContext` (`useSite()`), picker in `AppShell`; stale/unreadable stored site → All Sites.
- Collection: `CardTable` takes `siteId` (list, grouped, group cards). Location pages don't pass it.
- Locations page follows the global site (its own dropdown + localStorage key removed).
- Sets: `ISetChecklistService` takes `siteIds`; `SetsController` passes `ScopeTo(siteId)` (fixes the leak).
- `site:` search field (site name, contains / exact / not): parser alias, `SharedSearchSchema`, SQL
  builder, in-memory matcher, Query builder value picker. Not allowed in tag/lane rules.
- Site column on the card table + group by Site (`CollectionGrouping`, `GROUPABLE_FIELDS`).
- Help, i18n, CLAUDE.md.
- Built: `context/SiteContext.tsx`, `LotSiteScope` (OmniCard.Collection), `CollectionQueryBuilder.BuildSiteExpression`
  + `PopulateSiteNames`, `SearchValueKind.Site`, `CollectionGrouping` `siteName`, MCP `set_checklist` `site` arg.
  Tests: `CollectionSiteSearchTests`, `SetChecklistServiceTests` (sites), validator + parameterization cases.

### Phase 2 — sealed Inventory + Buy List (built 2026-12-07, same branch)
- Inventory: products/valuation/lots limited to readable sites and the picked site; per-site quantities;
  "hide products with none here". Writes (`AddLot`/`UpdateLot`/`DeleteLot`) checked with `RequireSiteAccess`.
- Buy List: `BuyListEntry.SiteId` (migration), list = global + picked site's entries; a site list counts
  copies at that site, the global list counts every readable site. Scan/intake matching at site X uses
  global + X entries. Set-aside location per game **per site** (`buy-list-settings.json` grows a site key).
- Built: `InventoryService.GetProductsWithQuantity/GetLots/GetValuation(..., siteIds)` via `LotSiteScope`
  (lot-less products stay visible), `InventoryController` site checks + lot Location/Site column;
  `BuyListEntry.SiteId` + migration `AddBuyListEntrySite`, `BuyListMatcher.AppliesAt`, site-first
  `InMatchOrder`, `BuyListSettings.SiteSetAsideLocationIds`, `SiteOfLocation` in scan/intake commits,
  `POST /api/scan/buy-list` takes `LocationId`, site delete moves entries. SPA: Inventory + Buy List follow
  the picker; entry List dropdown (global/site), site chips, set-aside per picked site.
  Tests: `InventorySiteScopeTests`, `BuyListSiteTests`.

### Phase 3 — Sales (built 2026-12-07, same branch)
- Listings: filter + hide by the listed copy's site (no migration).
- Orders: `Order.SiteId` (migration, backfill from line lots, else Default). New orders take the site of the
  copies picked, else the picker's site; editable. Order list, kanban, pick-list PDF, Ship page filtered;
  order endpoints check site access.
- Kiosk: `KioskDevice` site + per-device "search other sites"; holds at other sites marked with the site.
- Built: `Order.SiteId` + `KioskDevice.SiteId`/`SearchOtherSites` (migration `AddOrderAndKioskSites`, SQL
  backfill = site holding most of the order's copies); `RequireSiteAccess` gains `Order`/`OrderLine`/
  `Listing`/`Site`; `OrdersController` filtered + checked, empty order adopts first copy's site
  (`OrderService.AddLine(s)`), sellable = writable sites; `ListingService` reads take `siteIds`, pick list
  prefixes sites when several; ship-scan filtered. Gap filler: **per-site for-sale location**
  (`SalesSettings.SiteForSaleLocationIds`, Settings ▸ Sales follows the picker; pick refuses a site
  without one). Kiosk: `LocationsFor`, per-site group keys, `otherSites` toggle, queue site/line sites +
  `CanWrite`, buy list global + device site, device site/toggle in Settings ▸ Kiosk. Site delete moves
  orders/kiosks/for-sale (and fixes Program.cs never passing buy-list settings to `SiteService`).
  Tests: `SalesSiteScopeTests`, kiosk site tests in `KioskServiceTests`.
- Not done: kiosk enrollment picks no site (devices start at Default; set in Settings ▸ Kiosk).

### Phase 4 — intake, order search, lists, dashboard (built 2026-12-07, same branch)
- Intake records stamped with the site bought at; intake history filter.
- Order "sellable" search prefers / limits to the current site's copies.
- List fulfillment / pick plans limited to one site.
- Dashboard "by site" breakdown.
- Built: per-site **intake location** (`IntakeSettings.SiteLocationIds`, legacy `LocationId` serves only its
  own site; `IntakeService.LocationFor`/`SaveSettings`; Settings ▸ Intake location follows the picker),
  `IntakeRecord.SiteId` (migration `AddIntakeSite`, backfilled from the location's site), quote/accept take
  `SiteId` (counter follows the picker; All Sites with several sites = quote only), history scoped + Site
  column, site delete moves intakes + intake location, merge repoints it. Sellable: `siteId` (order's site
  first, others named) + `onlySite`. Lists: every plan read/PDF/export/substitutes/fulfill takes `siteId`
  (`ScopeTo`), Lists page follows the picker. Dashboard: `GetHoldings/GetRealized(siteIds)` (gap fix: totals
  ignored grants), `BySite`, breakdowns `site`/`salesSite` (shown only with several sites).
  Tests: `IntakeSiteTests`, sellable/analytics/lists site cases.
