# Bulk pricing: value cheap cards at a bulk rate

Cheap singles don't sell one by one at their market price: they sell as bulk, **$X per Y cards** (e.g. $5 per
1,000). Holdings totals that add up each card's market price overstate what thousands of commons are worth.
Bulk pricing lets the owner say, per game and finish, which cards are bulk (market price under a threshold)
and what bulk is worth; every value total then counts those cards at the bulk rate.

## Decisions (approved 2026-12-15)

1. **Rules per game × finish.** A rule is for one game (or *all games*, the default for any game with no rule
   of its own) and one finish: **Non-foil**, **Any foil**, or **a named foil type** (`FoilTypes` vocabulary,
   free text). The most specific rule wins: game + foil type → game + non-foil/any-foil → all games + foil
   type → all games + non-foil/any-foil. Each rule: `Threshold`, `Price` per `PerCards` cards.
2. **The printing's plain market price decides**, strictly below the threshold (`market < Threshold`).
   Condition plays no part (regrading never moves a card in or out of bulk).
3. **A card with no market price (missing or 0) is bulk** when a rule covers it, and is counted separately as
   *unpriced* so a gap in the price data still shows.
4. **Pro-rated:** bulk is a per-card rate, `Price / PerCards`. Breakdowns (by game, location, site) still add
   up to the total; pooling doesn't matter.
5. **Global per game** (no per-site rates in v1).
6. **Never stored:** bulk is decided when value is calculated, from current prices. A card that spikes leaves
   bulk at the next price refresh, one that falls back rejoins it.
7. **Totals only.** Every value *total* uses the bulk rate. Card rows keep their real market price, with a
   **Bulk** chip and the bulk value beside it. Unrealized = bulk-adjusted market − cost. Realized P&L untouched.
8. **Permission `sales.pricing.manage`**, both editions; Settings ▸ Pricing gets a **Bulk pricing** card.
   Reading the rules (for the chips) is open to any signed-in user.

Gaps, approved:

- **A. Bulk breakouts.** `is:bulk` search flag (`loc:Bulk -is:bulk` = cards to pull out of bulk), and the
  movers widget gets a **Left bulk** mode (held items bulk at the window's start, not bulk now).
- **B. No hysteresis** (left out).
- **C. One threshold.** The scan tiles show a Bulk chip from the rule; Intake decides bulk with the rule
  covering the card (its own `BulkThreshold` stays only for cards no rule covers). Intake's buy rate stays
  its own.
- **D. Valuation only** in v1 (selling bulk by the count is a follow-up).
- **E. Listed copies are valued at market** like everything else.
- **F. Price movers: Hide bulk** (items bulk at both ends of the window) on the dialog and the widget.
- **G. Totals show the bulk share** ("incl. 3,812 bulk cards = $19.06"): holdings carry bulk units/value, new
  dashboard metrics `bulkUnits`/`bulkValue`, a caption on the location page.
- **H. Singles only**; sealed is never bulk. Non-English copies keep using the English printing's price.

## Model

- `OmniCard.Shared/Pricing/BulkPricingSettings.cs`: `BulkPricingSettings { List<BulkPricingRule> Rules }`,
  `BulkPricingRule { CardGame? Game; BulkFinish Finish; string? FoilType; decimal Threshold; decimal Price;
  int PerCards }`, `enum BulkFinish { NonFoil, Foil, FoilType }`. File `bulk-pricing.json` in the data directory
  (`DataDirectoryFiles.Settings`, Carry). No rules = no bulk (nothing changes on upgrade).
- `OmniCard.Shared/Pricing/BulkRules.cs`: the one rule — `RuleFor(game, foil, foilType)`,
  `IsBulk(game, foil, foilType, unitMarket)`, `UnitValue(...)` (bulk → `Price / PerCards`, else market).
  `BulkRules.Current` is the process-wide rules for static helpers (search, price hydration), set by the
  settings service; `BulkRules.Use(rules)` overrides it for the current async flow (tests).
- `IBulkPricingSettingsService` (Shared) / `BulkPricingSettingsService` (Web): file-backed, normalizes
  (positive `PerCards`, non-negative money, one rule per game × finish × foil type), publishes
  `BulkRules.Current` on load and save.

## Where totals change

| Total | Code |
|---|---|
| Dashboard totals, unrealized, by game/category/location/site; MCP | `AnalyticsService.GetHoldings` (+ `BulkUnits`, `BulkValue`, `UnpricedBulkUnits` on `HoldingsValuation`) |
| Dashboard metric widgets | `DashboardDataService` (new metrics `bulkUnits`, `bulkValue`) |
| Dashboard search widget summary/groups/value sort | `DashboardDataService.Value` → bulk unit value |
| Location tiles + location page header | `CollectionQueryService.GetLocationOverviewsAsync` (+ `BulkCards`, `BulkValue`) |
| Location bulk-delete preview | `LocationBulkService` |
| Reports ▸ Aging totals | `SalesReportService.Aging` rows (per-item list keeps real market) |
| Inventory valuation | `InventoryService.GetValuation` |

Rows: `CollectionCard.IsBulk` / `BulkUnitValue`, filled by `MarketPriceHydrator` and the search's price pass;
`CardDto.IsBulk` / `BulkUnitValue`; SPA `CardTable` price cell shows a **Bulk** chip.

## Search

`is:bulk` is an owned-copy flag answered in memory (like `price:`): `CollectionQueryBuilder` forces
`ApplyInMemory`, prices the cards and marks them with `BulkRules.Current`; `CollectionCardMatcher` reads
`IsBulk`. Allowed in collection/listings search and pricing rules (they price their cards), refused in tag,
lane and scan-validation rules (no prices there). Offered by `SearchContexts.OwnedFlags`.

## Movers

`PriceMoversQuery.Bulk` = `All` / `Hide` / `Left`; `PriceHistoryService.Movers(query, siteIds, bulkRules)`.
Left ignores `MinPercent`/`MinPrice` (crossing the threshold is the news). `GET /api/prices/movers?bulk=`,
movers widget `Bulk` (`DashboardWidgetDto.Bulk`, sanitized), preset "Left bulk", dialog toggle "Hide bulk".

## Intake + scan

`IntakePricingInput.BulkThreshold` (the covering rule's threshold, null = none): bulk = not wanted and
`(manual ?? market) < threshold`; null keeps the old condition-adjusted `IntakeSettings.BulkThreshold`.
Scan tiles: `lib/bulkPricing.ts` mirrors `BulkRules.RuleFor`/`IsBulk` over `GET /api/bulk-pricing`;
`ScanValueBadges` shows a Bulk chip.

## API

`GET /api/bulk-pricing` (signed in) → rules + per-card rates; `PUT /api/bulk-pricing` (`sales.pricing.manage`).

## Tests

`BulkRulesTests` (resolution order, unpriced, threshold edge, pro-rating), `BulkPricingSettingsServiceTests`,
`AnalyticsServiceTests` (bulk-adjusted totals + breakdowns add up), `CollectionQueryBuilder` `is:bulk`,
movers Hide/Left, `IntakePricingTests` (rule threshold vs fallback), `DataDirectoryFilesTests` (automatic).

## Docs

Help: `pricing-rules.md` (Bulk pricing section), `search-syntax.md` (`is:bulk`), `dashboard.md` (metrics, Left
bulk), `intake.md` (bulk follows the rule). CLAUDE.md: a short *Bulk pricing* section (a new value total must
go through `BulkRules`).
