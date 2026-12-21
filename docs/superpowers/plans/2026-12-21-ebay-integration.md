# Tighter eBay integration (issue #308)

## Audit (what was there)
- `OmniCard.eBay`: OAuth (`EbayAuthService`, broker or own CertId, tokens in `WebCredentialStore`), seller setup,
  Inventory API listings (`EbayListingService`, SKU `omnicard-{lotId}`), and an `EbaySyncService` that read the last
  50 orders and seeded Sell movements, **registered but never called**: eBay sales never reached OmniCard.
- `EbayListing` (one per lot) is bridged to the generic `Listing` (channel Ebay). Shipping/counter sales go through
  `SaleRecorder`, which **ended** the eBay listing of any sold lot (even when copies were left listed).
- No in-app notifications. Customers had no eBay key. Realized P&L reads `Order.MarketplaceFees`.

## Design
Polling is the source of truth; a webhook only verifies eBay's signature and nudges an immediate sync, so a LAN-only
install loses nothing but latency. Everything idempotent by eBay ids (unique indexes) and one sync gate.

### Phase 1 — orders + notifications
- `EbayOrder`/`EbayOrderLine` (unique `EbayOrderId`, `LineItemId`) keep eBay's financials: subtotal, delivery cost,
  taxes / collect-and-remit, fee basis + marketplace fee, total due seller, payments (JSON), ship-to, ship-by,
  max delivery, fulfillment type, best offer / ad campaign, cancel + payment status, refunds.
- `EbayOrderParser` (pure) turns a Fulfillment API order into `EbayOrderSnapshot`; `EbayOrderImporter`
  (OmniCard.Collection) applies it: first sight makes an OmniCard `Order` (channel Ebay, Created, number = eBay order
  id, site = first matched copy's) with lines for the copies it sold (SKU `omnicard-{lot}`, else the listing's item
  id), clamped to what the lot holds; nothing matched → a line-less order with `ImportedProductValue`. Open order lines
  reserve the copies; stock goes out when it ships (as before). eBay's listing is Sold once open eBay orders hold all
  its listed copies. Later syncs update the financials, cancel an unshipped order eBay cancelled, flag refunds.
- `AppNotification` (+ `NotificationService`, per-user "seen up to" in `UserPreference` key `notifications`),
  top-bar bell + toast (SPA polls), eBay orders-to-ship badge on Orders.
- `EbaySyncCoordinator` (hosted): orders every N minutes (`lastmodifieddate` filter, from the last sync less a margin),
  finances hourly, engagement every 6 h, tracking push and drift check; `Nudge()` from webhooks and buttons.
- Webhook `/api/ebay/notifications` (anonymous): GET challenge (`sha256(code + token + endpoint)`), POST verified with
  `X-EBAY-SIGNATURE` (ECDSA, key from `getPublicKey`, cached 1 h) → 412 when wrong. Setup subscribes the destination
  to the topics eBay offers that we want (`GET /topic`), each at its newest payload schema.
- Scopes: + `sell.finances`, `sell.analytics.readonly`, `commerce.notification.subscription`. Granted scopes are
  stored at connect; refresh asks only for those; status reports what needs a reconnect.

### Phase 2 — customers
`Customer.EbayUsername` (match key) + `EbayContactAsOf`; contact is taken only from an order at least as new as the
one it came from, field by field, never blank or masked (`EbayPii.IsMasked`).

### Phase 3 — payouts
`EbayPayout` (unique payout id, status, amount, bank reference, instrument), `EbayFinanceTransaction` (unique id + type),
funds summary in the sync state. Per order: net, fees (sale fees + order-linked charges − credits), payout status.
Fees replace `Order.MarketplaceFees` (unless someone changed it by hand), shipping labels fill `ShippingCost`.
Notifications on payout Initiated / Succeeded / failed.

### Phase 4 — engagement
`EbayListing` + watchers (Trading `GetMyeBaySelling`), views/impressions/conversion + view sources (Analytics
`traffic_report`, last 30 days). Listings grid columns + sort + `watchers:N` token. No viewer identities (eBay has none).

### Phase 5
Offers to watchers (Negotiation API), tracking push (`shipping_fulfillment`, automatic once shipped + button),
two-way delist (`SaleRecorder` lowers the eBay quantity when copies are left instead of ending), cancellation/refund
sync (above), drift alerts (eBay listings more than X % off market → notification + grid flag).
