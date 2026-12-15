# Game store readiness: selling singles + sealed at the counter and online

OmniCard is strong at getting cards **in** (scan identification for 10 games, scan batches, intake
quotes, Buy List) and at knowing **where every copy is** (sites, locations, lanes, binder pockets,
audits, labels). It is not yet something a trading card game store can run its sales floor on: it has no
counter checkout, it can't sell sealed product at all, and it has no tax, payment types, discounts,
returns or spendable store credit. Marketplace selling (TCGplayer) is a CSV export plus an order import
with no cards on it.

Goal: a store can receive, price and sell **singles and sealed product** at the counter and online with
OmniCard as the system of record, in three phases:

1. **Usable at the counter:** sealed catalog + automatic sealed prices, sealed product sellable, counter
   checkout with tax/payment types/discounts/store credit, returns and voids.
2. **Running the business:** TCGplayer inventory + order sync, pricing rules + repricing, price history,
   reports + end of day, receiving sealed stock from distributors, staff controls.
3. **Pulling ahead:** open sealed into singles with cost flow, trade-in at the register, reserve online
   and pick up in store, customer want lists with back-in-stock alerts.

Every phase ships on its own and leaves the app consistent; later phases build on earlier ones but
nothing in Phase 1 waits for Phase 2.

## Decisions (proposed 2026-12-13, confirm before Phase 1 starts)

- **Payments are recorded, not processed (v1).** The counter records tenders (cash, card, store credit,
  other) and the amount; card payments run on the store's existing terminal. No card data ever touches
  OmniCard (no PCI scope). An integrated processor (Stripe Terminal / Square) can come later behind the
  same `OrderPayment` model.
- **Tax: one rate per site**, a taxable flag per product category (singles / sealed / other, all on by
  default), a per-line override, and a tax-exempt flag on the customer. Tax is computed on the sale's
  taxable total and rounded once, half away from zero, to the cent. Prices are tax-exclusive by default
  with a per-site "prices include tax" switch for stores outside the US. No external tax service.
- **A counter sale is an `Order`** (new channel `Counter`), not a new kind of record. Receipts, history,
  analytics, site scoping and permissions already work on orders. The cart is a **draft order** on the
  server (so copies in it are reserved through the existing `ReservedCopies`, and a cart can be parked
  and resumed); drafts stay off the Orders board.
- **One sale path.** Counter checkout and an order reaching a shipped lane both go through one
  `SaleRecorder` (stock out, Sell movements, listings sold, eBay ended, kiosk holds released), so a
  counter sale and a shipped order end identically.
- **The counter can sell listed copies.** Selling a copy that's listed marks the listing sold and ends a
  live eBay listing (as shipping does today). Copies listed on TCGplayer are flagged so the Phase 2 sync
  takes them down there.
- **Store features stay Server-only**, like Intake, Kiosk and store credit today:
  `AppEdition.ServerOnlyPermissions` + `[ServerEditionOnly]`. (Revisit if a one-person shop on Personal
  becomes a target.)
- **Sealed catalog = TCGplayer products via TCGCSV**, in one new shared catalog database (below), for all
  ten games including MTG. eBay median pricing stays only as the fallback for unlinked products.
- **Counter shelf price for singles (until Phase 2 pricing rules):** listed price if listed, else the
  catalog market price for the copy's finish × a condition multiplier (a sell-side table shaped like
  `IntakeSettings.ConditionPercents`, not the buy percentages themselves); editable
  per line with permission. Sealed: the product's new `SellPrice`, else its market price.
- **TCGplayer integration is CSV-based** (Seller Portal exports/imports). No API access is assumed.
  *Update 2026-12-14:* the store's seller level has no Seller Portal pricing/inventory exports, and
  TCGplayer's API is closed to new applications, so 2a is set aside (see 2a).

## Findings (from the 2026-12-13 review)

- **Selling requires a listing.** The order add-card search only returns active listings
  (`OrdersController.Sellable` → `ActiveListings`), so a card must be listed before it can be sold.
- **Sealed product can't be sold at all.** `ListingService.ListForSaleSplitting` only accepts
  `ProductCategory.Single` lots, `Sellable` only searches listings, and the kiosk only shows singles
  (`KioskService` `p.Category == ProductCategory.Single`).
- **Stock only goes down when an order reaches a shipped lane** (`OrderService.SetStatusAsync`).
  `AddLine`/`AddLines` always write `Quantity = 1` (one line per copy); the ship path already subtracts
  `line.Quantity`, so multi-unit lines (sealed) need only the add side changed.
- **Re-shipping double-records a sale.** `SetStatusAsync` records the sale whenever an order enters
  Shipped from Created/Packed, so moving a shipped order back and forward again subtracts stock twice
  (documented as a warning in `help/en-US/sales.md`). Moving it back never restores stock.
- **No tax, payment, discount, refund or return code exists** anywhere in Shared/Collection/Web.
- **Store credit can't be spent.** `StoreCreditService` is used by intake (earn) and the manual adjust
  (permission `sales.customers.credit`); no order path debits it.
- **Sealed products have no catalog.** Every product is typed in. `SealedPriceUpdateService` prices
  them only from an eBay median and only when eBay is connected. `Product.LastMarketPrice` /
  `PriceUpdatedAt` exist; `Product.GameCardId`/`ImageUri` are unused for sealed.
- **TCGCSV already serves sealed products with prices.** `TcgCsvGameService` downloads every product in
  every group, so sealed rows already land in the seven `TcgCsvCard` catalogs with
  `CollectorNumber == ""` (the hash index already skips them). `OptcgService` and `RiftboundService` map
  only numbered products (sealed skipped). MTG already reads TCGCSV (low prices by
  `Card.TcgplayerId`), but Scryfall has no sealed products. A shared sealed catalog avoids changing seven catalog schemas and
  covers MTG/One Piece/Riftbound the same way.
- **UPC lookup isn't in the web app.** `UpcLookupService` (UPCitemdb) exists from the desktop era but no
  controller or SPA code calls it.
- **Opening sealed exists but isn't exposed.** `InventoryService.OpenUnits` writes an `Open` movement;
  no endpoint calls it.
- **Realized profit** (`AnalyticsService.GetRealized`) prorates each sold lot's cost from its Acquire
  movements; a returned copy must reverse proceeds on the **original** lot id for this to stay right.
- **Receipts** (`ReceiptDocument`) carry items total, shipping and grand total only: no tax, discount,
  tenders or change.
- **Labels** already print QR/barcodes that resolve to `/card/:id`, so a scanned label can be decoded to a
  lot at the counter.
- **Kiosk** already computes availability as lot qty − other holds − open-order copies − TCGplayer/eBay
  listed copies; the counter's availability should be the same rule in one place.

## Cross-cutting rules (from CLAUDE.md; apply in every phase)

- Store model change → migrations in **both** `OmniCard.Web/Migrations` and `OmniCard.Migrations.Sqlite`
  (`StoreMigrationsTests`).
- New column holding a user id (cashier, approver, receiver) → `TransferColumns.UserIds`.
- New settings file → `DataDirectoryFiles.Settings` with its rule. New per-site setting → moved by
  `SiteService.Delete`, repointed by `LocationMergeService` if it stores a location id.
- New path that creates an order → sets its site. New path that sells or reserves copies → subtracts
  `KioskService.HeldCopies`. New card-in path (returns, receiving, opening) → `LocationGameGuard.ValidateIncoming`,
  `LanePlacer.SectionFor`, `TagRuleService.ApplyToNewLots` for new lots, `DeckOrigin.BeforeMove` if it
  moves an existing lot.
- New endpoints that read/write cards or locations → site access (`[RequireSiteAccess]`, `ScopeTo`).
- Hand-built search expressions → `QueryValue.Of(...)`, never `Expression.Constant`.
- SPA: every string through `t()`, every number/money/date through `useFormatters()`, every dropdown a
  `SelectField`, new query boxes get the Query builder + autocomplete with the right context.
- Help topic for every user-visible feature (exact en-US labels), README for config/setup changes.
- Concurrency: load-then-patch through the DB factory (rowversion on SQL Server).

## Phases

### Phase 1: usable at the counter

Deliverable: a store can find any in-stock single or sealed item, ring it up with tax, discounts and
mixed payment (including store credit), print a receipt, and later return or void it, with stock,
store credit and profit staying correct. Sealed products come from a catalog with automatic prices.

Work in this order; each step is a mergeable PR.

#### 1a. Sealed catalog + automatic sealed prices (built 2026-12-13, branch `feat/game-store-phase1`)

**Built:** as planned below, with these choices: the catalog database is **not** in `CatalogDatabases.All`
(its entries are keyed by game) but wired on its own (`SealedCatalogDbContext.Suffix`: DI, startup
`EnsureCreated`, Personal WAL prep, a "Sealed products" dashboard SQL target). Sealed = no `Number` and no
`Rarity` in extendedData (puzzle inserts and code cards carry a rarity). TCGplayer's extendedData carries a
**UPC** for many products (MTG, Yu-Gi-Oh!), so a scanned box barcode finds the exact catalog product; a
barcode the catalog lacks goes to `UpcLookupService` (UPCitemdb, now registered) and the catalog is ranked
by word overlap with its title. Set code = the game catalog's code for the set by name, then by code,
else TCGplayer's abbreviation. Prices are fetched only for groups that have sealed products. Linked
products' `LastMarketPrice` belongs to the catalog (the API ignores a typed one while linked);
`SealedPriceUpdateService` (eBay) now skips linked products. The camera `BarcodeScanner` gained `retail`
(UPC/EAN). Personal's first-run welcome saves the schedule with sealed off (keeps the first download quick).
Tests: `SealedCategoryGuesserTests`, `SealedCatalogServiceTests`, `SealedCatalogLinkServiceTests`,
`InventoryCatalogLinkTests`, schedule runner; fast suite 3400/3400 before the SPA work.

**Verified live** (Personal on an empty scratch folder): `sealed` for Lorcana stored 188 products in ~1 s,
MTG 3,847 in 13 s; search, barcode with a leading zero, create-linked (typed market price replaced by
TCGplayer's), suggestions + bulk link all as designed. SPA type-checks and builds; **not yet clicked
through in a browser**, and the `inventory-new-product.png` help screenshot is now out of date (no
Find in catalog button) and needs re-shooting on HelpDemo.


**Fixes from the user's testing on gizmo (2026-12-13):** one product per item: create/edit/link refuse a
catalog product another product is linked to, or a barcode another product has (UPC key), with a 409 carrying
`duplicateProductId/Name/Game` (`SealedCatalogLinkService.FindDuplicate`, `DuplicateProductException`; an edit
checks only a changed link/barcode); suggestions skip catalog products already linked, bulk link skips clashes.
The scanned barcode (not the catalog's) is kept when a product is picked from a barcode search. The New
product / Add lot dialogs start empty each time. The drawer shows delete errors (they were silent). After a
save the product opens, and when the game filter hides it the page says so with **Show {game}**.
"Can't delete" was the desktop top bar (`zIndex.drawer + 1`, above the permanent sidebar) covering every
right-hand side panel's header, so its Delete click hit the account icon; temporary drawers now sit at
`zIndex.drawer + 2` (`theme.ts`, `MuiDrawer` root override; card editor + order panel had the same hidden strip).

- **`SealedCatalogContext`**, a new catalog database (`OmniCard_Sealed` / `catalog-sealed.db`), added to
  `CatalogDatabases` as a non-game slot (check DI, the dashboard runner's catalog targets, Personal
  backups and the transfer code, which all walk that list). Disposable like the other catalogs:
  `EnsureCreated`, refresh rewrites. Table `SealedCatalogProducts`: `ProductId` (TCGplayer, PK), `Game`,
  `GroupId`, `SetCode`, `SetName`, `Name`, `CleanName`, `Category` (guessed), `ImageUrl`, `Url`,
  `MarketPrice`, `LowPrice`, `PriceUpdatedAt`, `ExtendedDataJson`.
- **Refresh job `sealed`** in `CatalogRefreshService` (bulk + prices), per game with a TCGCSV category
  (MTG 1, One Piece 68, Riftbound 89 + the seven TCGCSV games): fetch groups → products with no
  `Number` in extendedData → prices (`TcgCsvCatalogClient`). Set code: the game catalog's code for that
  `GroupId` where it has one (TCGCSV games), else the group abbreviation through the game's
  `SetCodeResolver` rules; MTG: group abbreviation lower-cased, matched to Scryfall set codes where they
  agree. Add `sealed` to the catalog schedule options (`CatalogScheduleSettings`).
- **Category guess** (`SealedCategoryGuesser`, unit-tested on real names): Case / Booster Box / Pack /
  Deck / Bundle (Bundle, Elite Trainer Box, Gift Box, Collection) / Other. A guess only; the user can
  change it.
- **`Product.TcgplayerProductId int?`** (migration, both providers) + `Product.SellPrice decimal?` (the
  store's shelf price) + `Product.ImageUri` filled from the catalog.
- **Linking:** New/Edit product gets **Find in catalog** (search by name/set code, filtered by game;
  pick → fills name, set, category, image, link). **UPC:** expose `UpcLookupService` (`GET
  /api/inventory/upc/{code}`) and, on a UPC scan, search the sealed catalog by the returned title. A
  linked product's UPC is remembered on the product as today.
- **Bulk link** (Inventory ▸ Link to catalog): suggests a catalog product for each unlinked product
  (name + set similarity), the user confirms per row.
- **Prices:** `SealedPriceUpdateService` takes the linked catalog price (no eBay needed) and falls back to
  the eBay median only for unlinked products. Runs after each `sealed` prices job. The Inventory page
  shows the price source and age.
- Tests: guesser, refresh mapping (fixture JSON), linking, price precedence. Help: `inventory.md`.

#### 1b. Sellable stock: one availability rule for singles and sealed (built 2026-12-13, same branch)

**Built:** `StockAvailability` (Collection/Sales) is the one rule: `OpenLines` (open-order lines whose stock
hasn't gone out) → `CommittedCopies`, plus `ExternallyListedCopies`; the kiosk, `LocationBulkService` and
`ListingService.GetActiveListings` use it. `SellableStockService` (Web/Services/Sales) adds kiosk holds
(`ReservedCopies`), `Available(lotId)` and `Search` (name/set code/set name words, collector number, UPC 8+
digits by key, a card label's `…/card/{id}` link; singles + sealed; listed-only or every copy in stock;
preferred site first in SQL; suggested price = listed price, else sealed `SellPrice`, else market).
`OrdersController.Sellable` takes `inStock`; `AddLine` takes `Quantity`, sells any free copy (listed or not;
409 past what's free) and refuses a shipped/cancelled order. **Re-ship fix is per line, not per order:**
`OrderLine.StockRecordedAt` (migration `AddOrderLineStockRecorded`, both providers, backfilled for lines of
Shipped/Completed orders and lines with a Sell movement). Entering Shipped sells only unrecorded lines; a
recorded line reserves nothing, can't be removed (409) and blocks deleting its order; `EditCompletedOrder`'s
added lines are recorded. `ListingService.MarkSold` now shrinks a listing to the copies left (unlisted copies
sell first) and marks it Sold only when the lot is empty. `ListForSaleSplitting` accepts sealed lots and won't
list copies on open orders; `POST /api/listings/ebay` refuses sealed. The Listings grid adds sealed listings
(`SealedListedCards`, matched in memory with `CollectionCardMatcher`; `ListingRowDto.Category`; rarity
column shows the category, foil blank). Inventory lots carry their listing (`InventoryLotDto.Listing*`) and a
**List for sale** button (`ListForSaleDialog` `sealed` hides eBay). SPA order editor: **Listed only / In
stock** toggle, **Qty** per result, listed channel chip, disabled delete on `stockOut` lines. Help: `sales.md`
(add search, ship-once, move back), `inventory.md` ▸ Sell sealed product. Tests: `OrdersSellableTests`,
`OrderServiceTests` (re-ship, multi-unit listing shrink), `ListingServiceTests` (MarkSold, sealed split,
open-order guard), `ListingsSearchTests` (sealed rows); fast suite 3409/3409.

**Verified live** (Personal, scratch folder): migration applied to an existing SQLite store; in-stock search
by name, UPC and label link; add 2 units (409 for 5 of 4 free); list 3 on TCGplayer (split); ship → lot −2;
back to Created → line not removable, order not deletable, its units not reserved; add a listed unit, ship
again → only that unit sold, listing 3 → 2. Not clicked through in a browser.

**Not done / later:** kiosk still singles-only (sealed storefront is Phase 3); plain lot-id barcodes (the
label's Code 128 `cardId`) aren't searched, only the QR link; bulk `ListForSale` (whole lots) doesn't check
open orders.


- **`SellableStockService`** (Web): search in-stock copies by name / set code / set name / collector
  number / UPC / label code, for singles **and** sealed, scoped to writable sites. Availability = lot qty
  − open-order copies (`ReservedCopies`) − kiosk holds (`KioskService.HeldCopies`); listed copies are
  returned with their listing (channel, price) so the caller can decide. `OrdersController.Sellable` and
  the kiosk availability move onto it (the kiosk keeps excluding listed copies).
- Orders: the add-card search gets **In stock / Listed only** (default Listed only, as today) and
  `AddLine(orderId, lotId, price, quantity)` accepts a quantity (sealed units, a stack of singles), still
  one line per lot.
- Allow listing sealed lots (`ListForSaleSplitting` drops the Single-only check; condition/foil columns
  blank for sealed in `ListingGrid` and the Listings tab). Kiosk sealed browsing is Phase 3 (storefront).
- Fix **re-shipping**: `Order.StockRecordedAt` set the first time stock goes out; the ship path skips an
  order that has it. Moving a shipped order back keeps its stock out; giving stock back goes through
  returns (1e). Migration + update the warning in `sales.md`.

#### 1c. Counter checkout

**Status (2026-12-14): built, uncommitted.** As planned, with these changes:
- **Gift cards added** (owner's call): `GiftCard` + `GiftCardEntry` ledger (`GiftCardService`), sold as an
  untaxed, undiscounted cart line (pre-printed number scanned/typed, or a generated 16-character one),
  loaded when the sale completes, spent as tender `GiftCard` (code in `Reference`, stored masked
  `••••XXXX`), top-ups, no expiry; admins adjust (with a reason) or disable. Refunds to a gift card are 1e.
- Settings live in their own `CounterSettings` (`counter-settings.json`, Administration ▸ **Counter**),
  not `SalesSettings`; the walk-in customer id is kept there too.
- Taking tax off (cart or line) needs `sales.counter.discount`, like a discount; putting it back doesn't.
- Staff preset gets `sales.counter.sell`; admins hold every permission anyway.
- Movement `UnitValue` precision is now (18,4) so a sell movement records the exact net unit price.
- Help: `counter.md` (Selling group), `sales.md`, `administration.md`. Tests: `CheckoutMathTests`,
  `CheckoutServiceTests` (20).

**Verified live** (Server, scratch SQL Server DB, headless Chromium): UPC scan straight into the cart, name
search + Add, gift card (new number), 10% cart discount, 8.25% tax → $210.75; card $100 + cash $120 →
change $9.25; receipt HTML lines/totals/payments/change; order panel summary; Administration ▸ Counter.

**Not done / later:** Kiosk tab **Open at counter**; Help screenshots on HelpDemo; the counter on a
phone was not checked.

- **Model** (migrations, both providers):
  - `SalesChannel.Counter`.
  - `Order`: `DiscountTotal`, `TaxTotal`, `TaxRate`, `TaxExempt`, `CashierUserId` (→
    `TransferColumns.UserIds`), `CompletedAt`.
  - `OrderLine`: `LanguageSnapshot`, `FoilTypeSnapshot`, `UnitCostSnapshot` (lot cost at sale, for
    returns and margin reports), `DiscountAmount`, `Taxable`, `PriceOverriddenByUserId` (→ UserIds).
  - `OrderPayment`: `OrderId`, `Tender` (Cash, Card, StoreCredit, Other), `Amount` (negative = refund),
    `Reference`, `CreatedAt`, `CreatedByUserId` (→ UserIds).
  - `StoreCreditEntry.OrderId` (spend/refund entries point at their sale).
  - `Customer.TaxExempt`.
  - Tax settings in `SalesSettings`: `SiteTax` (site → rate %, label, prices include tax, taxable
    categories). Per-site → `SiteService.Delete` moves it. Also `ConditionPricePercents` (NM 100, LP
    90, … the shelf-price multipliers) in `SalesSettings`, edited on Administration ▸ Sales.
- **`SaleRecorder`** (Collection/Sales): the stock-out half of `SetStatusAsync` moved into one service:
  Sell movements, lot decrement/removal, listings sold, eBay end (best-effort, logged), kiosk holds
  released, `StockRecordedAt`. Used by shipping and by checkout.
- **`CheckoutService`** (Web): draft cart = `Order` with `Channel = Counter`, `Status = Created` at the
  counter's site; add/remove/quantity lines through `SellableStockService`; price per line (shelf price
  rule above; overrides need `sales.counter.price`); line and cart discounts ($ or %, need
  `sales.counter.discount`); tax per site settings; `Complete(orderId, payments)` in **one transaction**:
  re-validates availability and totals (409 if they moved, like `IntakeService.Accept`), checks tenders
  cover the total (cash may overpay → change due), debits store credit through `StoreCreditService`'s
  lock (409 on insufficient balance), writes payments, runs `SaleRecorder`, sets `Completed`. Park /
  resume / abandon drafts; abandoned drafts older than a day are purged (releases their reservation).
- **API** `CounterController` (`/api/counter/*`, `[ServerEditionOnly]`): stock search, cart CRUD,
  totals preview, complete, drafts list. Permissions `sales.counter.sell`, `.discount`, `.price`
  (+ `.refund` in 1e), all in `ServerOnlyPermissions`, seeded onto Admin.
- **SPA `/counter`** (nav item under Sales, mobile-friendly): one search box that takes typing, a USB
  barcode scanner (UPC or label code) and the camera (existing barcode capture); results with stock,
  location (pocket/lane), price and a listed badge; the cart with quantity, price, discount and taxable
  toggles; customer picker (optional; quick add; shows store credit + tax-exempt); **Pay** dialog with
  split tenders, store-credit balance, cash given → change due; **Complete** → receipt. Parked carts
  list. Kiosk tab gets **Open at counter** next to Create order (pick list → draft cart).
- **Receipts:** `ReceiptDocument` gains discount, tax (label + rate), tenders, change due, cashier;
  `ReceiptHtmlRenderer` + QuestPDF exporter updated; counter receipts print without addresses.
- Tests: checkout totals (tax rounding, inclusive tax, exempt, discounts), concurrency (two carts, one
  copy), store-credit race, listed-copy sale ends listing, site scoping, permissions, migrations.
  Help: new `counter.md` (Sales group), `sales.md`, `administration.md` (tax settings), screenshots on
  HelpDemo. i18n: new `counter` namespace.

#### 1d. Store credit everywhere

**Status (2026-12-14): built, uncommitted.** Manual orders (kiosk orders included) record payments on the
order panel (`OrderPaymentService`, `/api/orders/{id}/payments`, Server-only): any tender incl. store credit
and gift cards, never more than is due, removable while Created/Packed (credit / gift card money goes
back), and an order with payments can't be deleted; receipts print **Balance due**. The credit history links
sale entries to their order (`StoreCreditEntryDto.OrderId`, opens the order panel). Intake's success
message has **Start a sale** (`/counter?customer=<id>`; `IntakeAcceptResultDto.CustomerId`). Also fixed: a
stale walk-in id (settings kept across a database swap) made a real customer "walk-in"; the id is now
checked with the customer's creation time (`CounterSettings.WalkInCustomerCreatedAt`). Tests:
`OrderPaymentServiceTests` (5) + a checkout walk-in test; verified live headless (credit + cash split,
delete refused, history link, Start a sale).

- Store credit as a tender on counter sales (1c) **and** on manual orders (order panel ▸ payments).
- Customer credit history shows sale entries with a link to the order.
- Intake **Buy** can end with **Start a sale** (the trade-in-at-register flow in Phase 3 builds on it).

#### 1e. Returns, refunds and voids

**Status (2026-12-14): built (uncommitted).** `ReturnService` + `OrderReturnsController` (Server-only), `OrderReturn` /
`OrderReturnLine` + `OrderPayment.ReturnId` + `OrderLine.LocationIdSnapshot`/`SectionSnapshot` (migration
`AddOrderReturns`, both providers), `MovementType.Return` (restocked) and `Refund` (money only, cost stays realized),
`GetRealized` nets both. Refund default = the copies' share of the line's net + its tax share (cents add up per line);
capped by what the lines paid and by payments less refunds. Void = same-day counter sale, nothing returned yet, every
payment back to its tender, gift card loads taken back off. Return receipt (`ReceiptDocument.IsReturn`/`Title`); the
sale receipt shows **Refunded**. SPA: Return dialog on the order panel, **Return or void** on the Counter banner.
Permission `sales.counter.refund`. Tests: `ReturnServiceTests` (6); verified live headless (return → credit, receipt,
void from the banner).

**Follow-up after the HelpDemo walkthrough (uncommitted):** realized cost was short for copies whose lot has no Acquire
movement (scan commits, imports, splits — most demo lots), so `GetRealized` now costs each Sell/Return at its order
line's `UnitCostSnapshot` (refreshed when `SaleRecorder` takes the copies out), falling back to the lot's Acquire
average, then its unit cost. eBay-sync Sells still have no order line (they use the fallback). A binder copy now goes
back into its old pocket while it's free: `OrderLine.PageSnapshot`/`SlotSnapshot` (migration
`AddOrderLinePocketSnapshot`, both providers), moved by binder sheet insert/move/remove and shift
(`StorageContainerService.RemapSoldPockets`), cleared by a location merge. Test:
`ABinderCopy_GoesBackIntoItsPocket_ThatFollowsPageEdits_UnlessTheSpotIsTaken`.

- **Return** (any Completed/Shipped order): pick lines + quantities → restock location (default: the
  copy's last location if it still exists and accepts the game, else the site's intake location) → new
  lot from the line snapshots (condition, language, foil type, cost = `UnitCostSnapshot`), placed through
  `LocationGameGuard` + `LanePlacer`, tag rules applied (`ApplyToNewLots`). Optional **Don't restock**
  (damaged / not returned).
- **Refund:** negative `OrderPayment`s by tender (cash, card, store credit → credit entry). The refund
  total defaults to what was paid for the returned lines (incl. their tax and discount share).
- **Movements:** new `MovementType.Return` on the **original** lot id (quantity, refund per unit) so
  `GetRealized` subtracts proceeds and cost; the restocked lot gets its own Acquire at the original cost.
  Update `GetRealized`, `GetMovements`, dashboard breakdowns.
- **Void** (same-day counter sale, `sales.counter.refund`): a full return + full refund in one step.
- `OrderReturn` / `OrderReturnLine` records (who, when, reason) shown on the order and the receipt
  ("Return receipt" print).
- Tests: realized profit after partial return, restock lane/game rules, refund to credit, void.
  Help: `counter.md` ▸ Returns, `sales.md` (replaces the "moving back doesn't restore" warning).

**Phase 1 done when:** a HelpDemo store can receive a linked sealed product, sell it plus two singles
(one listed on eBay) at the counter with tax, a discount and cash + store credit, print the receipt,
return one single to stock, and the dashboard's realized profit, store credit and stock all agree.

### Phase 2: running the business

Deliverable: the store prices its stock by rules instead of by hand, sees how prices and sales move, closes
the register each day, receives distributor orders against purchase orders, controls what staff can do at
the counter. (Keeping TCGplayer in step, 2a, is set aside: see 2a.)

**Order of work (decided 2026-12-14):** 2c → 2b → 2d → 2e → 2f. Price history comes first because the
repricer's movers and guards read it; reports and shifts next because Phase 1 now produces the data. 2a is
set aside: the store has neither Seller Portal exports nor TCGplayer API access. Each step is a mergeable PR on its own branch.

**Phase 2 decisions (proposed 2026-12-14; I made these, the user can overturn them):**
- Price history is keyed by **price identity**, not by store product: singles by game + catalog card id +
  foil (what `GetCurrentPrices` prices; foil types share their finish's price), sealed by TCGplayer product
  id. So history survives a product row going away and two products of one printing share one series.
- History is **written only on change** (plus the first sighting), one row per item per day at most, and
  only for items the store holds (a lot with copies) at the time; it is never back-filled.
- Pricing rules write **listing prices and `Product.SellPrice`**, never catalog prices; a hand price is kept
  by `PriceLocked`. Automatic repricing is off by default.
- Register shifts are **optional per site** (a counter without an open shift still sells; the setting can
  require one).
- Staff PIN switching is a convenience on the counter only; it never replaces sign-in elsewhere.

#### 2c. Price history (first)

**Status (2026-12-14): built (uncommitted).** As designed below, with these details: the writer also runs after
`bulk` jobs (a download brings prices); the movers list is a dialog behind **Price movers** on the Collection page
(not a separate page); the widget's columns are name, set, foil, was, now, change, copies, listed at. Migration
`AddPriceHistory` (both providers). Tests: `PriceHistoryServiceTests` (3), movers sanitize test; verified on SQL
Server with seeded rows on HelpDemo (movers, both history kinds, widget, site scope), rows removed afterwards. Not
yet seen with a real price refresh writing rows (the demo shares the real catalogs).

- **Model:** `PriceSnapshot` in the store (`OmniCardDbContext`): `Id`, `Kind` (`Single` | `Sealed`), `Game`,
  `ItemId` (catalog card id, or the TCGplayer product id as text for sealed; ≤ 100), `Foil` (false for sealed),
  `Date` (UTC day), `Market`, `Low` (both decimal?). Unique `(Kind, Game, ItemId, Foil, Date)`; index
  `(Kind, Game, ItemId, Foil)` for series reads. No user ids, no location ids. Collection reset keeps it
  (market data, not collection data); transfer copies it like any store table.
- **Writer:** `PriceHistoryService.Record(game)` runs after each `prices` job and `RecordSealed(game)` after
  each `sealed` job (`CatalogRefreshService`; the schedule runs through the same jobs). It collects the
  held items (lots with quantity > 0, not traded; singles via `GetCurrentPrices` + `ILowPriceSource`,
  sealed from the sealed catalog's market/low), compares each with its latest row and writes today's row only
  when market or low moved (updating today's row if there already is one). Batches keep SQL parameter lists
  small. Settings ▸ Catalog data shows nothing new: it just happens.
- **Reads:** `GET /api/prices/history?game=&cardId=&foil=` and `?productId=` (resolves the product's identity)
  → points (date, market, low), plus the current price as the last point. `GET /api/prices/movers?game=&days=
  &minPercent=&minPrice=&direction=&siteId=` → held items whose market moved at least `minPercent` since the
  price on or before `days` ago: name, set, number, foil, old → new, change %, copies held, copies listed and
  the listed price (a listing well under the new market stands out). Site-scoped like the collection
  (`ScopeTo`), needs `collection.view`.
- **SPA:** a **Price history** chart (MUI X line chart, steps; market + low) in the card details drawer and the
  sealed product drawer; a **Price movers** dashboard widget (type `movers`: days, min %, direction, game;
  follows the top-bar site like other widgets) and the same list behind a **Price movers** button on the
  Collection page toolbar. Help: `collection.md` (history + movers), `dashboard.md` (widget).
- **Tests:** writer (first sighting, unchanged = no row, same-day update, only held items, sealed via catalog),
  movers math (window edge, direction, min price), site scope.

#### 2b. Pricing rules + repricer

**Status (2026-12-14): built (uncommitted).** As designed below, with these details and choices:
- The permission is `sales.pricing.manage` (group `sales.pricing`); a product reprice also needs `inventory.edit`.
- `PriceRuleEngine` lives in `OmniCard.Collection/Pricing`. Rounding goes **up** to the ending; None rounds to the cent.
- The `pricingRule` query context also allows `loc:`, `site:`, `lane:` and `date:`. An empty query means everything.
- The first matching rule decides even when it can't price the item, so a rule can fence stock off.
- Sealed shelf prices have no site of their own, so they use every-site rules only.
- Typing a price locks it: `ListingService.UpdateListing` does this unless it is told otherwise. Applying a reprice unlocks it.
- eBay prices go through a new price-only `UpdatePriceAsync` (`bulk_update_price_quantity`). This has not been run against real eBay. Auctions are skipped.
- The automatic reprice works as follows:
  - Settings: `pricing-settings.json` (the sites, sealed on/off, maximum change).
  - It runs after `CatalogScheduleHostedService` updates prices, cards or sealed stock.
  - It never reprices TCGplayer listings, because nobody would type those in.
  - Every run is logged in `RepriceRun` (with its lines as JSON).
- Migration `AddPricingRules` for both providers.
- Help: new topic `pricing-rules.md`; `sales.md`, `counter.md`, `inventory.md` and `administration.md` link to it.

Tests:
- `PriceRuleEngineTests`
- `RepriceServiceTests` (8): validation, preview, apply (eBay / manual / stale), eBay errors, read-only sites, site rules, sealed, automatic, counter
- `EbayPriceUpdateTests` (4)

The fast suite passes (3,498). Checked live on SQL Server (HelpDemo): the migration applies; rule validation, preview, apply, the stale-price guard, locks and sealed shelf prices work through the API and the UI; help screenshots taken from it; demo rules, runs and prices restored afterwards. The automatic reprice was not run live: it needs a scheduled catalog update, and the demo shares the real catalogs.

- **Model:** `PricingRule` (store): `Id`, `Game`, `SiteId?` (null = every site), `Position`, `Name`, `Query`
  (search language; new query context `pricingRule` with a strict validator like tag rules, except that
  `tag:` and `price:` are allowed: stores price tagged stock and price bands), `Applies` (`Singles` | `Sealed`), `Base` (`Market` | `Low` | `HigherOfMarketAndLow` |
  `LowerOfMarketAndLow`), `Percent`, `Floor?`, `Ceiling?`, `Rounding` (`None` | `Cents99` | `Cents49And99` |
  `Quarter` | `WholeDollar`), `ConditionPercents` (JSON; null = the counter's), `FoilPercent?`,
  `Enabled`. First matching enabled rule wins, ordered by `Position`; site rules before global ones.
- **Engine:** `PriceRuleEngine` (`OmniCard.Collection/Sales`, pure): base → × % → × condition/foil → clamp →
  round; returns the price and the rule that set it (explainable). Rule matching reuses
  `CollectionCardMatcher` on the in-memory rows (like the Listings grid), so `price:` and `tag:` work.
- **Where it applies:** (1) **Reprice** dialog on Sales ▸ Listings and Inventory: preview old → new per active
  listing / sealed product, filters (channel, game, change ≥ x%, only up / only down), select, Apply
  (load-then-patch, one save, 409 on concurrency). (2) The counter's shelf price for unlisted singles
  (`SellableStockService`) uses the rules before falling back to market × condition. (3) **Automatic
  reprice** (per site, off by default) after each scheduled price refresh, capped by a max change per run
  (e.g. 20%) and skipping `PriceLocked` listings; results in the job message and a `RepriceRun` log.
- `Listing.PriceLocked` (set when a user types a price, clearable), `Product.SellPriceLocked`. Permission
  `sales.pricing` (rules + reprice; both editions, since Personal sellers list and reprice too).
- **eBay:** applying a new price to an eBay listing goes through the existing revise path; TCGplayer prices
  are shown as "update on TCGplayer" (old → new) for the seller to type in by hand, since 2a is set aside.
- Tests: engine table (base/percent/round/clamp/condition), first-match order, preview vs apply, lock,
  max-change guard. Help: `sales.md` ▸ Pricing rules, Settings topic.

#### 2d. Reports + end of day

**Design decisions (2026-12-14, made by me; the user can overturn them).** Built in two parts: reports first, then register shifts.

Reports:
- **When something is sold:** when its stock went out: `OrderLine.StockRecordedAt`. A line with no stock counts at its Shipped/Completed order's `CompletedAt ?? ShippedAt`. This is the moment `GetRealized` counts the sale, so the two agree.
- **Sales without an order** are counted too, as "No order": the old eBay listing sync writes a Sell movement with no order line. Imported orders without lines count their `ImportedProductValue`.
- **Days** split at midnight in the server's time zone, like the catalog schedule. Weeks start on Monday.
- **Gift cards sold are not sales** (they're owed to the customer). They get their own column. Spending one is a tender.
- **Tax:** each line's tax is its share of the order's tax, shared like `ReturnService` does. In prices-include-tax mode, gross and discounts are scaled to net of tax, so gross − discounts − returns = net sales, always before tax.
- **Returns** count on the day of the return, before tax (the refund minus its tax share). A restocked copy takes its items and cost back off; a money-only refund leaves them counted. A refund on a gift card line comes off gift cards sold.
- **Cost** is `UnitCostSnapshot`, else the lot's average Acquire cost, else the lot's unit cost (as in `GetRealized`).
- **Margin** = net sales − cost. **Profit** = margin + shipping charged − fees − shipping cost. Shipping, fees and order counts belong to the order, so in a game or category breakdown they sit under "—".
- **Payments** are counted on their `CreatedAt`. Refunds are negative payments.
- **Stock aging:** unlisted copies (lot quantity − its active listings) by days since `AcquisitionDate`, in buckets 0–30, 31–90, 91–180, 181–365 and over 365. Market price is per copy, from the catalog (singles) or `LastMarketPrice` (sealed).
- **Permission:** `reports.read`, in both editions (not `reports.view`: every `*.view` permission goes to the Viewer role, which must not see costs and margins). Reports follow the top-bar site (`ScopeTo`).
- **CSV:** each table exports from the browser. The daily journal is a server CSV with one row per sale, return, payment and (later) cash movement.

Shifts:
- **One register per site:** at most one open shift per site.
- **Stamping:** every `OrderPayment` (any tender) recorded on an order of a site with an open shift is stamped with that shift: counter sales, manual-order payments, refunds and voids.
- **Expected cash** = float + the shift's cash payments (cash `Amount` is already net of change) + cash movements (payouts and drops out, float adds in).
- **Blind count:** closing asks for the counted cash without showing the expected amount. The Z report shows over/short.
- **New permission** `sales.counter.shift`, Server only.
- **Require the register** per site (`CounterSettings.ShiftRequiredSiteIds`, off by default): checkout and cash refunds are refused while the site's register is closed. Manual-order payments are only stamped, never refused (they're often paid away from the till).
- **An open register blocks deleting its site** (the target may have its own open shift); closed shifts move with the site.
- **X/Z reports** print on the receipt roll through a small generic slip layout (`SlipDocument`) that reuses the receipt's header and paper settings.

- **Reports page** (`/reports`, permission `reports.view`): one query service over orders + lines + payments +
  returns + movements: sales by day/week/month × channel / tender / site / game / category, tax collected,
  discounts, returns/refunds, margin from `UnitCostSnapshot` (fallback as in `GetRealized`), inventory value
  and **aging** (copies unlisted for N days by acquisition date), sealed stock levels. Every table exports CSV;
  a **daily journal** CSV (one row per sale/refund/payout) for the accountant.
- **Register shifts:** `RegisterShift` per site (opened by/at, opening float, closed by/at, counted cash,
  expected cash = float + cash sales − cash refunds − change − payouts ± cash drawer adjustments, over/short,
  notes) + `CashMovement` (payout / drop / float add, reason, user). Counter: open shift / close shift with a
  count, cash sales stamped with the shift. **Z report** (HTML + PDF like receipts). `CounterSettings`:
  require an open shift per site (off by default). User-id columns → `TransferColumns.UserIds`.
- Tests: totals vs hand-built sales, returns netting, shift expected-cash math, Z report rows.

**Status (2026-12-14): 2d built, uncommitted.** Reports: `SalesReportService` + `ReportsController` (`/api/reports/sales|aging|sealed|journal.csv`), SPA `/reports` (Sales, Payments, Register shifts, Stock aging, Sealed stock; CSV per table; daily journal). Shifts: `RegisterShift`/`CashMovement` + `OrderPayment.ShiftId` (migration `AddRegisterShifts`, both providers), `RegisterShiftService` + `RegisterShiftsController` (`/api/counter/shifts`), payments stamped in checkout, manual-order payments and refunds, "Open register to sell" per site, X/Z slip (HTML + PDF), Counter page register strip + dialogs. Tests: `SalesReportServiceTests` (20), `RegisterShiftServiceTests` (9); fast suite 3,527 passed. Live on HelpDemo (SQL Server): migration applied; December report figures match `GetRealized`; shift opened at 150, cash sale 2.19 (5 tendered), payout 3.50, paid in 20 → expected 168.69, counted 168 → short 0.69; require-register 409 checked. The demo's October orders were seeded by hand, so their all-year totals differ from `GetRealized` (one Sell movement at 1.00 for a 1.75 line; one Completed order with stock recorded but no Sell movement): seed data, not a report bug.

#### 2e. Receiving sealed stock

**Design decisions (2026-12-14, made by me; the user can overturn them).** Built in two parts: purchasing first, then pre-orders.

Part 1 (purchasing):
- **Suppliers are shared by every site.** A purchase order belongs to one site (site grants apply: unreadable → 404, read-only → 403).
- **Lines snapshot** name, set code and UPC. `ProductId` has no FK, so deleting a product leaves the line readable, and such a line can't be received.
- **Only sealed products** go on orders and take reorder points. Singles come in through intake and scanning.
- **Landed cost** = unit cost × (1 + (shipping + fees) / subtotal by ordered value), so every copy pays the same percentage whenever it arrives. With a zero subtotal, extras are shared per copy. Rounded to cents (lot cost is decimal(18,2)). Changing shipping or fees after copies arrived only affects later receipts.
- **Receiving:** by line or by UPC (leading zeros ignored; the product's barcode or the one it had when ordered).
  - Copies go into the order's receiving location or a chosen place at its site. The section comes from `LanePlacer`, and the game rule holds.
  - Each receipt writes an Acquire movement at landed cost and runs tag rules on new lots.
  - More copies of a line into the same place top up the lot its last receipt made, while that lot is still there at the same cost.
  - Over-receipt answers 409 `overReceipt`; the user confirms and it's sent again with `AllowOver`.
  - Receiving on a Draft marks it ordered.
- **Status** follows receipts: Partly received, then Received. **Close** finishes a partly received order (the rest stops counting as on order). **Cancel** and **Delete** need nothing received. Delete is for Draft or Cancelled. Once Received, only notes change. The supplier changes only in Draft.
- **Stock figures:**
  - On hand = lots not missing or traded, at their location's site (no location = default site).
  - On order = draft, ordered and partly received lines' ordered − received.
  - Low when on hand ≤ reorder at. Suggested = order up to − on hand − on order (never below 0).
- **Reorder** goes per (site, supplier): the reorder point's supplier, else the last purchase's. It adds to an open draft for that pair or makes one that delivers where that supplier's last order at the site went, at the last unit cost paid. Products with no supplier are named and left out. The SPA sends picks as (product, site) pairs.
- **Permissions:** `purchasing.view` (orders, low stock, suppliers), `purchasing.manage` (suppliers, orders, reorder points, Reorder), `purchasing.receive` (receive, close). All in both editions.
- **Housekeeping:**
  - Site delete moves orders and reorder points; a reorder-point clash keeps the target's.
  - Location merge repoints receiving locations and receipt locations.
  - Collection reset keeps sites that have orders and clears doomed receiving locations.
  - A deleted receiving location reads as unset.

- `Supplier` (name, contact, account no., notes), `PurchaseOrder` (site, supplier, status Draft / Ordered /
  Partly received / Received / Cancelled, expected date, shipping, fees, notes), `PurchaseOrderLine`
  (product, qty ordered, qty received, unit cost). **Receive** screen: scan a UPC (or pick) → increments the
  matching line → lot at the PO's receiving location with landed cost (shipping + fees spread by line value),
  Acquire movement, tag rules; partial receipts; over-receipt asks. Reorder point per product + site,
  **Low stock** list + dashboard widget, **Reorder** → draft PO per supplier (last supplier of the product).
- **Pre-orders:** a pre-order `Order` (customer, product, qty, deposit = `OrderPayment`), allocated from the
  PO receipt in booking order (reserving copies like an open order), picked up through the counter (the
  deposit counts as paid). Help: `inventory.md` ▸ Purchase orders.

**Status (2026-12-14): 2e part 1 (purchasing) built, uncommitted.**
- **Model and server:** `Supplier`/`PurchaseOrder`/`PurchaseOrderLine`/`PurchaseReceipt`/`ReorderPoint`, migration `AddPurchasing` (both providers); `PurchasingMath`, `PurchasingService`, and `PurchasingController` (`/api/purchasing`).
- **SPA:** `/purchasing` (Purchase orders, Low stock, Suppliers) and `/purchasing/orders/:id` (header, lines, receive by line or barcode/camera, deliveries). Reorder levels sit in the Inventory product drawer, and there is a `lowStock` dashboard widget.
- **Help:** new topic `purchasing`.
- **Tests:** `PurchasingServiceTests` (16), plus merge, dashboard and sanitize tests.

**Status (2026-12-14): 2e part 2 (pre-orders) built, uncommitted.** As decided below, with these details:
- **Server:** `PreOrderService` (singleton, one `_lock`; lock order `_lock` → `StoreCreditService` → `GiftCardService` → `RegisterShiftService`), `PreOrdersController` (`/api/preorders`, Server-only), `CounterTenders` (the counter's tender recording, shared by checkout and pickup; `GiveBack` for refunds). `CheckoutService` carts and the Orders board leave open pre-orders out; the Orders endpoints answer 409 for them. `OrderPaymentService` takes deposits on open pre-orders (cap = pre-tax total − paid). `PurchasingService.Receive` calls `AllocateReceived` (the receipt's lot first) and returns `PreOrders`; Low stock subtracts pre-ordered copies (`PreOrderService.PreOrdered`) and shows a Pre-ordered column.
- **SPA:** `/preorders` (list with status filter + search, By product tab, Book pre-order, Set aside stock), `PreOrderDrawer` (items, totals, deposits, told, notes, Pick up, Cancel with refund), Counter page **Pre-orders** button (badge = ready count) → `PickUpDialog` (wraps the generalized `PayDialog`), receive feedback on the purchase order page.
- **Help:** new topic `preorders`; links from `counter`, `purchasing`, `administration`.
- **Tests:** `PreOrderServiceTests` (7).
- **Checked live** on HelpDemo (SQL Server; restored afterwards from `OmniCard_HelpDemo_before_2e2_2026-12-14.bak`, taken before `AddPreOrders`): booking (walk-in refused, deposit cap 409), waiting → a PO receipt set 2 + 1 aside in booking order, full pickup (303.08, deposit 50, cash 300 → change 46.92), partial pickup (669.29 paid from a 700 deposit, 30.71 moved to the new pre-order, same booking date), cancel refunding 15 of 20, Orders board hiding open pre-orders + 409, receipt; the SPA list, drawer, By product, Book dialog and the counter's Pick up dialog driven headless (help screenshots `preorders-list|drawer|pickup.png`). Fast suite 3,554 passed.

Next: 2f staff controls (built 2026-12-14, see 2f).

Part 2 (pre-orders), design decisions (2026-12-14, made by me; the user can overturn them):
- **A pre-order is an `Order`** with `IsPreOrder` (channel Counter, a named customer, never the walk-in), at one site,
  for sealed products only. Its lines are the products at a price fixed when booked (the product's shelf price,
  else market; a different price needs `sales.counter.price` unless there was none). While it's open (Created)
  it stays off the Orders board and out of the counter's carts, and the Orders endpoints refuse to change it.
- **Lines and allocation:** a line without a lot is *waiting*; allocating gives it a lot (splitting the line
  when one lot covers part of it), so allocated copies are reserved like any open order's (`StockAvailability`).
  Allocation goes in **booking order** (`OrderDate`, then id), from the site's free copies (quantity − open
  orders − kiosk holds − copies listed on TCGplayer/eBay), oldest lot first. It runs when a pre-order is booked
  or changed, after every **purchase order receipt** (the receipt's lot first; the receive answer names who got
  copies), and from an **Allocate** button. A line whose lot is gone, moved to another site or short is released
  first. The SPA shows a pre-order per product (ordered, set aside + where, waiting); the split lines are internal.
- **Deposits** are `OrderPayment`s taken through `OrderPaymentService` (any tender, stamped into an open shift,
  never refused, at most the pre-tax total less what's paid; removable while open). Reports count them as
  payments when taken; the sale counts when it's picked up.
- **Pick up** happens at the counter (Counter ▸ Pre-orders, `sales.counter.sell`) and works like checkout: tax at
  the site's rate then, the deposit counts as paid, the rest in any tenders (cash change), refused while a
  required register is closed, stock out through `SaleRecorder`, the order Completed (it then is a normal
  completed counter sale: receipt, returns, void). When only part is here, **Pick up what's here** moves the
  waiting rest to a new pre-order with the same booking date; money paid beyond what this pickup costs moves
  with it as a pair of `Other` payments ("Moved to/from pre-order #n"). Overpaid (the price went down) gives the
  excess back to a chosen tender (needs `sales.counter.refund`).
- **Cancel** releases the copies and refunds any part of what was paid to a chosen tender (cash, card, store
  credit, other; a refund needs `sales.counter.refund`; cash refunds need an open register where required);
  the rest is kept (a forfeited deposit stays a payment on the cancelled order).
- **Told:** a ready pre-order can be marked as told (`Order.CustomerToldAt`), for the call list.
- **Stock figures:** Low stock subtracts open pre-orders' copies from on hand (they're promised), so Reorder
  orders for them too. The Pre-orders page's **By product** view shows per product + site: pre-ordered,
  set aside, waiting, free on hand, on order (+ expected date) and short.
- **Permissions:** `sales.preorders.view` (list) and `sales.preorders.manage` (book, change, deposits,
  allocate, cancel, told), Server only like the counter; pickup is `sales.counter.sell`.
- **Housekeeping:** site delete already moves orders; nothing stores a location id; migration `AddPreOrders`
  (both providers): `Order.IsPreOrder`, `Order.CustomerToldAt`.

#### 2f. Staff controls

- Counter **PIN switch** (`User.PinHash`, PBKDF2 like passwords; Account ▸ PIN): the counter locks to the
  cashier who typed the PIN; idle lock after N minutes; full sign-in stays for everything else.
- `AuditEvent` (who, when, kind, order/customer/card ids, before/after JSON, reason): price override,
  discount over a threshold, void, refund, store-credit and gift-card adjust, register over/short, reprice
  run. Settings ▸ **Audit log** viewer with filters + CSV. Optional **manager approval** (PIN of a user with
  the permission) for voids, overrides and discounts over the threshold.

**Design decisions (2026-12-14, made by me; the user can overturn them):**
- **PINs work only on registers.** A PIN is 4–8 digits, so it must never be a way in from the internet (the
  app is reachable through the tunnel). An admin turns a browser into a **register** (`RegisterDevice`: name,
  site, enrolled by/at, last seen, revoked; a long-lived `OmniCard.Register` cookie on `/api`, its own scheme
  like `KioskAuth`). Only a register shows the PIN pad and accepts a PIN; Administration ▸ Counter lists the
  registers (rename, site, revoke).
- **Name + PIN, not a bare PIN.** The pad shows the people who have a PIN and may ring up sales; the cashier
  taps their name, then types the PIN. PINs need not be unique (a "PIN taken" answer would give away a
  colleague's PIN). PBKDF2 like passwords; 5 wrong PINs lock that PIN for 15 minutes (audited). Trivial PINs
  (all one digit, straight runs) are refused. A user sets their own PIN on Account (with their password); an
  admin can clear it (Users).
- **A PIN sign-in is a real sign-in, limited to the counter.** It issues the normal auth cookie with a
  `pin` claim (never persistent, 12 h at most). A PIN session reaches only the counter's surface (counter,
  register shifts, pre-orders, returns, receipts, customer lookup, sites/meta, its own account
  preferences): everything else answers 403 `pinSession` ("sign in with your password"). The SPA shows only
  Counter + Pre-orders + Help and a **Lock** button. Switching cashier = Lock → next PIN. A carted sale
  stays (carts are per site); whoever takes payment is the sale's cashier.
- **Idle lock:** on a register, any session (PIN or password) signs out after `CounterSettings.IdleLockMinutes`
  (default 5; 0 = never) without input, back to the PIN pad. Client-side; the 12 h cap is the server backstop.
- **Manager approval** (registers only): when the cashier lacks a permission the action needs, the 403
  carries `approval: "<permission>"`; **Ask a manager** opens a pad of people who hold it; their PIN buys a
  single-use token (2 minutes, bound to the cashier, the register and the permission) and the request is sent
  again with `X-OmniCard-Approval`. Approvable: `sales.counter.price`, `sales.counter.discount`,
  `sales.counter.largediscount`, `sales.counter.refund`. The event it causes records the approver.
- **Discount limit:** `CounterSettings.DiscountLimitPercent` (null = none). Checked when the sale is paid
  (where discounts take effect, so removing lines after a discount can't slip past it): when all discounts
  are more than the limit of the discountable subtotal, paying needs `sales.counter.largediscount` (new) or
  a manager's approval, and is audited.
- **AuditEvent** (store table; at, kind, user id + name, approver id + name, site, order, customer, amount,
  summary, reason, details JSON with before/after). Written in the same transaction as the thing it
  records (`AuditLog.Add(ctx, …)`). Kinds: `PriceOverride` (every counter price change away from the shelf
  price, as it happens), `Discount` (a discount or tax-off given on a manager's approval; a paid sale over the
  limit), `Void`, `Refund` (returns that give money back, pre-order cancel refunds), `StoreCreditAdjust`,
  `GiftCardAdjust` (balance, disable/enable), `RegisterClose` (expected/counted/over-short), `CashMovement`
  (paid in/out, drops), `Reprice` (an applied run), `PinLockout`, `PinCleared` (by an admin),
  `RegisterEnrolled`/`RegisterRevoked`. No sign-in events (sales already name their cashier).
- **Viewer:** Settings ▸ **Audit log** (filters: dates, kind, person, site, order; paged; CSV through the
  formula-safe escape), permission `audit.read` (not `*.view`: the Viewer role gets every view). The audit
  log, PINs and registers are Server-only (`AppEdition.ServerOnlyPermissions`); Personal still writes the
  events it has (reprice, credit) so a move to Server carries them. Kept forever; collection reset keeps
  them; user ids go through `TransferColumns.UserIds`; site delete moves `AuditEvent.SiteId` and
  `RegisterDevice.SiteId`.
- Migration `AddStaffControls` (both providers): `User.PinHash/PinFailedAttempts/PinLockedUntil`,
  `RegisterDevices`, `AuditEvents`.

**Status (2026-12-14): 2f built, uncommitted, not checked live.** As decided above, with these details:
- **Server:** `OmniCard.Web/Services/Staff/` (`AuditLog`/`AuditActor`, `PinPolicy`, `RegisterAuth`, `RegisterDeviceService`, `StaffApprovalService`, `StaffRights`, `AuditLogService`), `PinSessionFilter` + `[CounterSurface]`, `AuthController` `register`/`pin-login`, `AccountController` `pin`, `UsersController` clear PIN, `CounterController` `registers/*`, `approvers`, `approvals`, `AuditController` (`/api/audit`, `audit.csv`, `filters`). Audits written by checkout (price override, approved discount, over-limit sale), returns (void/refund), pre-order cancel refunds, register close + cash movements, store credit + gift card adjusts, reprice, PIN lockout/clear, register enroll/revoke. Collection reset keeps sites that have registers (the FK restricts).
- **SPA:** `components/staff/` (`PinPad`, `RegisterLockScreen`, `ManagerApproval` with `useCanOrAsk`, `RegisterSetup`, `useIdleLock`), AuthGate lock screen, AppShell PIN-session nav + Lock + banner, approval on Counter / returns / pre-order pickup + cancel, Account ▸ Register PIN, Users PIN chip + clear, Administration ▸ Counter (idle lock, discount limit, registers list), Administration ▸ Audit log (`AuditLogCard`). Strings in the new `staff` namespace + account/settings/counter.
- **Help:** `counter` (Registers and PINs, Manager approval, setup), `account` (Set a register PIN), `administration` (Users PIN, Counter, Audit Log section + permissions). No new screenshots yet.
- **Tests:** `StaffControlsTests`, new cases in `CheckoutServiceTests` and `ReturnServiceTests`. Full suite 3,581 passed; SPA type-check + build pass.
- **Not done:** a live check on HelpDemo (take a backup first) and help screenshots; a price set by hand on a pre-order booking isn't audited.

#### 2a. TCGplayer inventory + order sync (CSV) (SET ASIDE 2026-12-14)

**Set aside:** the store's TCGplayer seller level has no Seller Portal pricing/inventory export or import,
and TCGplayer no longer grants API access to new applications. What already covers the gap: TCGplayer is a
listing channel (listed copies are tracked, sold through `ListingService.MarkSold`, and kiosk availability
leaves them out), counter sales of listed copies shrink the listing, and TCGplayer orders come in through
the column-mapping order CSV import (`OrderCsvImportService`) from whatever order export the account has.
Revisit if the store reaches a seller level with the exports (or gets API access); the design below stands.


- **Needs from the store first:** a current Seller Portal pricing/inventory export, a pull sheet and a
  packing-slip export (formats change; pin them with fixture files in tests).
- **Inventory export** in Seller Portal format, keyed by TCGplayer product id (MTG `Card.TcgplayerId` /
  `TcgplayerEtchedId`, TCGCSV `ProductId`, sealed `TcgplayerProductId`) + condition/printing → SKU
  columns, quantity = copies listed on the TCGplayer channel, price = listing price.
- **Delta export:** only what changed since the last export (counter sales of TCGplayer-listed copies
  become negative "Add to Quantity"), so TCGplayer stays in step without a full re-upload. Last-export
  state per site.
- **Order import with lines:** pull sheet / packing slip → orders with lines matched to TCGplayer-listed
  lots (product id + condition + language + price), unmatched lines reported; the pick list then gives
  pocket-level locations. Extends `OrderCsvImportService` / templates.
- **Oversell guard:** copies listed on TCGplayer are excluded from counter/kiosk availability unless the
  user sells them anyway (then flagged for the next delta).

### Phase 3: pulling ahead

- **3a. Open sealed into singles:** expose `InventoryService.OpenUnits`; **Open box** starts a scan session
  (Scan page in an `opening` mode, like intake) for the pulls; commit allocates the opened units' cost
  across the pulls (by market share; bulk at zero, configurable) through `ScanCommitService`, and an
  `OpeningSession` links the Open movement to the new lots. Report: value pulled vs cost per product and
  set (the store's real "expected value").
- **3b. Trade-in at the register:** intake quote → **Apply to sale**: buys the cards to store credit and
  opens the counter cart with that credit as a tender (builds on 1d).
- **3c. Reserve online, pick up in store:** a public, read-only storefront (`/shop`) on the kiosk engine
  (holds, availability, per-site locations) plus linked sealed products; customer name + email/phone,
  longer holds, staff confirm → **Ready for pickup** → counter cart. No online payment in v1. Rate
  limiting and a separate cookie scheme like `KioskAuth`.
- **3d. Customer want lists + back in stock:** `CustomerWant` (matching like `BuyListMatcher`: name or
  pinned printing, condition floor, max price); new lots (scan commit, intake, import, receiving,
  returns) are checked; matches go to a **Call list** (and email once SMTP settings exist).
- **3e. Events + prize support** (optional): events that draw prize packs from sealed lots (Adjust
  movements with the event as reason), entry fees as counter sales.
- **3f. Outside the US** (optional): currency setting per install (today fixed USD), Cardmarket CSV
  export/import.

## Open questions for the store

- Which tenders besides cash/card/store credit (gift cards, checks)? Gift cards would be a tender plus a
  liability ledger like store credit.
- ~~Does the store have TCGplayer Pro / Seller Portal access (2a)?~~ No (2026-12-14): no exports, no API; 2a set aside.
- Tax: any category exempt in the store's state (e.g. sealed vs singles), or one rate for everything?
- Should a counter sale require a customer (for credit history) or default to "Walk-in"?
