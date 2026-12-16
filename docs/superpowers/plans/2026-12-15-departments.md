# Store departments, department tax rates and Sales by Department (issue #272)

## Goal
Group what the store sells into **departments** (TCG Singles, TCG Sealed, Accessories…), let a department carry
its own tax rate (or follow the site's rate), snapshot the department and applied rate on every sold line, and
report sales by department.

## Decisions (made while building; tell the user)
- **Both editions.** Departments classify products and drive the report in Personal too; the tax part only
  matters at the counter (Server-only), so Personal hides the tax column.
- **"Global default" = the site's tax rate** (`CounterSettings.SiteTax[site].RatePercent`): OmniCard has no single
  store-wide rate, each site has its own. A department override is one rate used at **every** site.
- **Rates are percent** (`8.25`), like `SiteTaxSettings.RatePercent` and `Order.TaxRate`, not fractions.
  `TaxRatePercent` is `decimal(7,4)`, null = follow the site, `0` = tax-exempt.
- **Precedence** (`DepartmentTax.RateFor`): line not taxable (the site's *Tax singles / Tax sealed* default or the
  cashier's switch) or the sale tax-exempt → 0 ▸ department override ▸ site rate. Prices-include-tax and the tax
  label stay per site. No item-level override (the per-line taxable switch is the item-level control).
- **Product → department:** `Product.DepartmentId` (FK, restrict). Null = by category: Single → `tcg_singles`,
  anything else (sealed) → `tcg_sealed` (`Departments.KeyForCategory`). No backfill needed, every product path works.
- **Seeds:** the 9 departments in the issue, ids 1–9 via `HasData`, `SystemKey` immutable. `tcg_singles` and
  `tcg_sealed` can be renamed but not archived (they are the fallbacks). No seeded department can be deleted.
- **Delete** only a custom department nothing uses (no product, no order line); else archive (`IsActive = false`).
  Names unique (case-insensitive) among active departments; restoring a clashing one is refused (409).
- **Tax math:** `CheckoutMath` taxes each **rate group** once (rounded per group) — a cart with one rate gives
  exactly the old result. Each line gets its share of its group's tax (`CheckoutLineTotal.Tax`).
- **Snapshots** on `OrderLine` when a sale completes (counter checkout, pre-order pickup) and, for the
  department only, when stock goes out (`SaleRecorder.TakeOut`, so shipped/eBay orders get one too):
  `DepartmentId` (no FK), `DepartmentNameSnapshot`, `TaxRatePercent` (applied, 0 when untaxed), `TaxAmount`.
  Older lines have nulls: reports fall back to the product's current department and the old pro-rata tax share.
- **Receipt:** one tax row per rate when a sale has several rates.
- **Report:** Reports ▸ Departments (`GET /api/reports/departments`, `.csv`), `reports.read`: gross, discounts,
  returns, net, tax, units, transactions, % of net; totals row; filters date range, site (top-bar), status
  (active / archived / all), payment method (orders paid at least partly with it). Also a `department`
  breakdown in Reports ▸ Sales.
- **Management:** Settings ▸ Departments (`DepartmentsController`, `/api/departments`): read for any signed-in
  user, writes admin-only (like counter tax settings).
- **Transfer:** `Department` is a replaced seed table (`TransferImporter.ReplacedSeeds`); only custom departments
  block an import.

## Steps
1. Model: `Department`, `Product.DepartmentId`, `OrderLine` snapshots; migration `AddDepartments` (both providers).
2. `CheckoutMath` rate groups + line tax; `OrderTax.LineShares` shared by returns + reports.
3. `DepartmentService` + controller + DTOs; product DTO/upsert carry `DepartmentId`.
4. Counter + pre-orders: per-line rate, snapshots; `SaleRecorder` department snapshot; receipt rows.
5. Report service + endpoints + CSV; Sales breakdown `department`.
6. SPA: Settings ▸ Departments card, product editor dropdown, Reports ▸ Departments tab; i18n; help; CLAUDE.md.
7. Tests: tax inheritance (null vs 0 vs custom), mixed-rate math, rename seeded keeps key, archive/delete rules,
   snapshot survives rename/rate change, report totals incl. archived.
