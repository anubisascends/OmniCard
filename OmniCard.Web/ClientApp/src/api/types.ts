// Mirrors OmniCard.Api.Contracts DTOs. Kept in sync by hand for now; can be replaced with a
// generated client from /openapi/v1.json later.

export interface PagedResult<T> {
  total: number;
  skip: number;
  take: number;
  items: T[];
}

export interface GameDto {
  id: string;
  displayName: string;
}

export interface ComponentDto {
  category: string;
  name: string;
  version: string;
  license: string;
  homepageUrl: string | null;
  licenseUrl: string | null;
}

export interface SearchFieldDto {
  canonical: string;
  aliases: string[];
  valueAliases: string[]; // "f=Fire" display strings
  description: string;
  example: string;
  kind: 'core' | 'game' | 'special';
  /** Operator tokens the field accepts (":", "=", "!=", "<", ">", "<=", ">="). */
  ops: string[];
  /** The value editor the query builder shows. */
  valueKind: SearchValueKind;
  /** Known values for a pick-list field (formats, conditions, is: flags…). */
  choices: string[];
  /** Only understood outside any group (Sales ▸ Listings' channel:/status:). */
  topLevelOnly: boolean;
}

export type SearchValueKind =
  | 'text'
  | 'number'
  | 'money'
  | 'date'
  | 'choice'
  | 'flag'
  | 'boolean'
  | 'set'
  | 'rarity'
  | 'color'
  | 'condition'
  | 'language'
  | 'location'
  | 'tag'
  | 'site';

/** Which search bar a query is for — each understands a different set of fields. */
export type SearchContext =
  | 'collection'
  | 'listings'
  | 'tagRule'
  | 'laneRule'
  | 'scanValidation'
  | 'catalog'
  | 'pricingRule';

export interface SearchSchemaDto {
  game: string; // enum name, or "all" for the core schema
  fields: SearchFieldDto[];
  context: SearchContext;
  /** Rule bars: an unknown field is an error, not a name search. */
  strict: boolean;
}

/** A parsed search: `field` (field/op/value/negated), `and`/`or` (children) or `not` (one child). */
export interface SearchNodeDto {
  kind: 'field' | 'and' | 'or' | 'not';
  field?: string | null;
  op?: string | null;
  value?: string | null;
  negated: boolean;
  children?: SearchNodeDto[] | null;
}

/** A named search kept for the query builder (`game` is a game id or "all"). */
export interface SavedSearchDto {
  id: number;
  name: string;
  query: string;
  context: SearchContext;
  game: string;
  /** Shared by an administrator with everyone. */
  shared: boolean;
  /** The user may rename / delete it (their own; shared ones: administrators). */
  canEdit: boolean;
  updatedAt: string;
}

/** One of the user's recent query-builder searches. */
export interface RecentSearchDto {
  id: number;
  query: string;
  usedAt: string;
}

export interface SavedSearchListDto {
  saved: SavedSearchDto[];
  recent: RecentSearchDto[];
}

export interface SearchParseResultDto {
  tree: SearchNodeDto | null;
  /** The bar's own complaints (rule bars only; server text). */
  issues: string[];
}

export interface CardDto {
  id: number;
  game: string;
  gameCardId: string;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  rarity: string;
  imageUri?: string | null;
  scanImagePath?: string | null;
  condition: string;
  /** Printed language code of this copy ("en", "ja", …). */
  language: string;
  isFoil: boolean;
  foilType?: string | null;
  quantity: number;
  stackedIds: number[];
  tags: string[];
  purchasePrice?: number | null;
  note?: string | null;
  marketPrice: number;
  /** Counts as bulk (Settings ▸ Pricing ▸ Bulk pricing): value totals count it at `bulkUnitValue` a copy. */
  isBulk?: boolean;
  bulkUnitValue?: number | null;
  containerId?: number | null;
  containerName?: string | null;
  /** The copy's site — only sent where the Site column shows (the Collection page). */
  siteName?: string | null;
  page?: number | null;
  slot?: number | null;
  section?: string | null;
  color?: string | null;
  cardType?: string | null;
  isMissing: boolean;
  isTraded: boolean;
  /** "Listed" or "Picked" when this lot is already on the market, else null. Used to block re-listing. */
  listingStatus?: string | null;
  /** How its CardNexus listing is doing (see CardNexusListingDto.status), else null. */
  cardNexusStatus?: string | null;
  /** Copies of this lot held for customers (pending, held or contacted holds), and for whom (names, comma-separated). */
  heldCopies?: number;
  heldFor?: string | null;
  /** TCGplayer product (or search) link — only on the single-card read. */
  tcgPlayerUrl?: string | null;
  /** Grading details of a graded copy (a slab), which is always a single copy; null for a raw card. */
  slab?: SlabDto | null;
}

/** A copy's grading details. */
export interface SlabDto {
  /** "Psa", "Bgs", "Cgc", "Sgc", "Tag" or "Other". */
  company: string;
  certNumber?: string | null;
  grade?: string | null;
  gradeDescription?: string | null;
  autographGrade?: string | null;
  totalPopulation?: number | null;
  populationHigher?: number | null;
  /** When the company last confirmed the certificate; null = typed in by hand. */
  verifiedAt?: string | null;
  /** The certificate in full — only on the single-card read. */
  cert?: SlabCertDto | null;
}

/** A certificate as the grading company describes it. */
export interface SlabCertDto {
  company: string;
  certNumber: string;
  specId?: number | null;
  grade?: string | null;
  gradeDescription?: string | null;
  cardName?: string | null;
  setName?: string | null;
  category?: string | null;
  year?: string | null;
  cardNumber?: string | null;
  variety?: string | null;
  labelType?: string | null;
  isPsaDna: boolean;
  isDualCert: boolean;
  autographGrade?: string | null;
  totalPopulation?: number | null;
  populationHigher?: number | null;
  itemStatus?: string | null;
  statusWarning: boolean;
  verifiedAt: string;
  /** Photos, front first; null = not asked for yet, empty = there are none. */
  imageUrls?: string[] | null;
}

/** Administration ▸ CardNexus, for the whole store (no site) or one site. Secrets are only ever masked. */
export interface CardNexusSettingsDto {
  siteId?: number | null;
  /** A site without its own settings, while the store has some. */
  usesStoreSettings: boolean;
  hasApiKey: boolean;
  maskedApiKey?: string | null;
  hasWebhookSecret: boolean;
  maskedWebhookSecret?: string | null;
  isEnabled: boolean;
  pollingIntervalMinutes: number;
  connection: 'connected' | 'disconnected' | 'error';
  sellerAccountId?: string | null;
  sellerUsername?: string | null;
  /** Missing when the account can't sell yet. */
  sellerCurrency?: string | null;
  shippingManagedByCardNexus: boolean;
  grantedScopes: string[];
  missingScopes: string[];
  lastTestedAt?: string | null;
  lastTestStatus?: string | null;
  lastTestError?: string | null;
  lastOrderSyncAt?: string | null;
  lastOrderSyncError?: string | null;
  lastWebhookAt?: string | null;
  /** Replaces the account's whole CardNexus stock by OmniCard's every night. */
  nightlyReconcile: boolean;
  webhookUrl: string;
}

/** A copy about to be listed on CardNexus. */
export interface CardNexusPreviewItemDto {
  lotId: number;
  name: string;
  setCode?: string | null;
  collectorNumber?: string | null;
  condition?: string | null;
  isFoil: boolean;
  language?: string | null;
  free: number;
  /** OmniCard's price: in its own currency, and in `currency` at today's rate (null when the rate isn't known). */
  storePrice?: number | null;
  omniCardPrice?: number | null;
  /** The CardNexus price set for it already. */
  price?: number | null;
  isListed: boolean;
  currency?: string | null;
  connected: boolean;
}

export interface CardNexusListingDto {
  lotId: number;
  /** Missing when the copies are gone. */
  name?: string | null;
  setCode?: string | null;
  collectorNumber?: string | null;
  condition?: string | null;
  isFoil: boolean;
  slab?: string | null;
  locationName?: string | null;
  siteName?: string | null;
  customId: string;
  /** "listed", "pending", "soldOut", "error", "removing" or "notConnected". */
  status: string;
  free: number;
  onCardNexus: number;
  price?: number | null;
  targetPrice?: number | null;
  listedPrice?: number | null;
  currency?: string | null;
  errorCode?: string | null;
  error?: string | null;
  settleUntil?: string | null;
  lastSyncedAt?: string | null;
}

export interface CardNexusListingAccountDto {
  settingsId: number;
  siteId?: number | null;
  siteName?: string | null;
  username?: string | null;
  currency?: string | null;
  lastSyncAt?: string | null;
  lastError?: string | null;
  nightlyReconcile: boolean;
}

export interface CardNexusListingPageDto extends PagedResult<CardNexusListingDto> {
  statusCounts: Record<string, number>;
  accounts: CardNexusListingAccountDto[];
}

/** A full reconciliation. */
export interface CardNexusJobDto {
  id: number;
  siteName?: string | null;
  status: 'pending' | 'processing' | 'completed' | 'failed';
  isNightly: boolean;
  startedBy?: string | null;
  startedAt: string;
  completedAt?: string | null;
  total: number;
  succeeded: number;
  failed: number;
  error?: string | null;
  hasRowErrors: boolean;
}

export interface CardNexusJobErrorDto {
  lotId?: number | null;
  name?: string | null;
  code: string;
  message?: string | null;
}

/** One account's money with CardNexus, in `currency`. */
export interface CardNexusFinanceAccountDto {
  settingsId: number;
  siteId?: number | null;
  siteName?: string | null;
  seller?: string | null;
  currency?: string | null;
  /** Null until CardNexus has told the balance. */
  available?: number | null;
  pending?: number | null;
  balanceAt?: string | null;
  underWay?: { awaitingShipment: number; awaitingShipmentValue: number; shipped: number; shippedValue: number; pendingFunds: number } | null;
  lastSyncAt?: string | null;
  lastError?: string | null;
  missingScopes: string[];
  statements: CardNexusStatementDto[];
}

export interface CardNexusStatementDto {
  id: number;
  year: number;
  month: number;
  /** pending, generating, completed or failed. */
  status: string;
  sellerFees: number;
  currency: string;
  orderCount: number;
  hasInvoice: boolean;
  hasCsv: boolean;
  /** The fees of the orders OmniCard knows were paid out that month. */
  omniCardFees?: number | null;
}

/** An account's totals for a period; the days are yyyy-MM-dd. */
export interface CardNexusReportDto {
  currency: string;
  from: string;
  to: string;
  orders: number;
  cards: number;
  revenue: number;
  itemSales: number;
  shipping: number;
  refunded: number;
  sellerFees: number;
  net: number;
  cancelledOrders: number;
  otherCurrencyOrders: number;
}

export interface CardNexusOrderMoneyPageDto {
  total: number;
  skip: number;
  take: number;
  items: CardNexusOrderMoneyDto[];
}

/** What one order brought in. `cost` is in OmniCard's own currency. */
export interface CardNexusOrderMoneyDto {
  orderId?: number | null;
  orderNumber: string;
  placedAt: string;
  status: string;
  currency: string;
  items: number;
  shipping: number;
  fee: number;
  refunded: number;
  net: number;
  /** CardNexus's own payout; otherwise worked out from the rest. */
  netIsFinal: boolean;
  paidOutAt?: string | null;
  cost?: number | null;
  /** `net` in OmniCard's own currency; null when it is in that already, or there is no rate yet. */
  netInStore?: number | null;
}

export interface CardNexusOfferPageDto {
  total: number;
  skip: number;
  take: number;
  items: CardNexusOfferDto[];
  /** Offers waiting for the store's answer, whatever the filter. */
  toAnswer: number;
  accounts: { settingsId: number; siteName?: string | null; lastSyncAt?: string | null; lastError?: string | null; missingScopes: string[] }[];
}

/** A buyer's offer. Market and cost are in OmniCard's own currency, the rest in `currency`. */
export interface CardNexusOfferDto {
  id: number;
  siteName?: string | null;
  buyerUsername: string;
  /** pending, countered, accepted, declined, cancelled or voided. */
  status: string;
  voidReason?: string | null;
  /** The proposal on the table; an answer sends it back. */
  proposalId?: string | null;
  proposalBy?: 'buyer' | 'seller' | null;
  offeredAmount: number;
  originalAmount: number;
  currency: string;
  totalQuantity: number;
  awaitingResponseFrom?: 'buyer' | 'seller' | null;
  createdAt: string;
  updatedAt: string;
  /** Once agreed: until when the buyer can buy. */
  expiresAt?: string | null;
  /** accept, decline, counter, cancel: what the user can do now. */
  actions: string[];
  minCounter: number;
  marketTotal?: number | null;
  costTotal?: number | null;
  lines: CardNexusOfferLineDto[];
}

/** An item of an offer; `lotId` is null when it isn't linked to one of OmniCard's copies. */
export interface CardNexusOfferLineDto {
  productName: string;
  imageUrl?: string | null;
  quantity: number;
  originalUnitPrice: number;
  offeredUnitPrice?: number | null;
  lotId?: number | null;
  setCode?: string | null;
  collectorNumber?: string | null;
  condition?: string | null;
  isFoil: boolean;
  language?: string | null;
  free?: number | null;
  marketPrice?: number | null;
  unitCost?: number | null;
}

/** The CardNexus order sync of the account(s) used at a site; not connected = none set up and turned on. */
export interface CardNexusSyncStatusDto {
  connected: boolean;
  lastSyncAt?: string | null;
  lastError?: string | null;
  lastWebhookAt?: string | null;
}

export interface CardNexusSyncResultDto {
  created: number;
  updated: number;
  cancelled: number;
  unlinkedCopies: number;
  errors: string[];
}

/** What the Orders board shows of an order's CardNexus side. */
export interface CardNexusOrderSummaryDto {
  status: string;
  shipBy?: string | null;
  shipsOn?: string | null;
  shippingManagedByCardNexus: boolean;
  hasLabel: boolean;
  shippingService?: string | null;
  cancelAutoAcceptAt?: string | null;
  shipping: boolean;
  shipError?: string | null;
}

/** The carrier services an order can get a label with. They cost the seller nothing, so there is no price. */
export interface CardNexusShippingOptionsDto {
  weightGrams: number;
  customsRequired: boolean;
  options: {
    methodId: string;
    carrier: string;
    service: string;
    /** "home_delivery", "service_point" or "locker". */
    deliveryType?: string | null;
    labelless: boolean;
    dropOff: boolean;
    signatureOnDelivery: boolean;
  }[];
}

export interface MarkCardNexusShippedRequest {
  trackingNumber: string | null;
  carrier: string | null;
  trackingUrl: string | null;
  signatureConfirmed: boolean;
}

export interface CardNexusShipResultDto {
  orderId: number;
  state: 'waiting' | 'shipped' | 'failed';
  error?: string | null;
}

export interface CardNexusPostponeResultDto {
  orderId: number;
  /** "postponed", or why not. */
  outcome: string;
  shipsOn?: string | null;
}

/** What CardNexus says about an order; amounts are in `currency`. */
export interface CardNexusOrderDto {
  orderNumber: string;
  /** CardNexus's own status, e.g. "pending_shipment". */
  status: string;
  webUrl?: string | null;
  placedAt: string;
  shipBy?: string | null;
  /** Pre-orders only: the day (no time) it ships from. */
  shipsOn?: string | null;
  shippingManagedByCardNexus: boolean;
  /** "tracked" or "untracked". */
  shippingService?: string | null;
  untrackedCloseAt?: string | null;
  shippedAt?: string | null;
  trackingNumber?: string | null;
  carrier?: string | null;
  trackingUrl?: string | null;
  /** The carrier's own word for where the parcel is. */
  trackingStatus?: string | null;
  /** "none" or "created" when CardNexus manages the shipping. */
  labelState?: string | null;
  labelService?: string | null;
  /** "label", "qr" or "external"; null when the label was made on CardNexus itself. */
  labelDocumentKind?: string | null;
  labelHasCustoms?: boolean | null;
  /** CardNexus is marking it shipped right now. */
  shipping: boolean;
  /** Why CardNexus wasn't told that it shipped. */
  shipError?: string | null;
  buyerUsername: string;
  buyerContactEmail?: string | null;
  shipToName?: string | null;
  shipToAddress?: string | null;
  /** "ioss" or "uk_omp". */
  importVatScheme?: string | null;
  importVatNumber?: string | null;
  currency: string;
  subtotal: number;
  shippingAmount: number;
  sellerFeePercent: number;
  sellerFee: number;
  refunded: number;
  payoutAmount?: number | null;
  /** What the order is counted at, in `storeCurrency`; null when it is the same currency, or there is no rate yet. */
  exchangeRate?: number | null;
  storeCurrency: string;
  payoutEligibleAt?: string | null;
  paidOutAt?: string | null;
  cancelReason?: string | null;
  cancelAutoAcceptAt?: string | null;
  stampError?: string | null;
  lines: CardNexusOrderLineDto[];
  lastSyncedAt: string;
}

export interface CardNexusOrderLineDto {
  productName: string;
  condition?: string | null;
  language?: string | null;
  finish?: string | null;
  quantity: number;
  unitPrice: number;
  customId?: string | null;
  lotId?: number | null;
  /** Copies OmniCard found no copy of its own for. */
  unlinkedQuantity: number;
}

export interface UpdateCardNexusSettingsRequest {
  apiKey?: string | null;
  webhookSecret?: string | null;
  isEnabled: boolean;
  pollingIntervalMinutes: number;
  /** Left out: stays as it is. */
  nightlyReconcile?: boolean;
}

export interface CardNexusConnectionTestResultDto {
  success: boolean;
  status: string;
  error?: string | null;
  settings: CardNexusSettingsDto;
}

export interface SlabSettingsDto {
  configured: boolean;
  maskedToken?: string | null;
  cacheDays: number;
}

export interface SlabTestResultDto {
  /** "ok", "notConfigured", "unauthorized", "blocked", "rateLimited" or "unavailable". */
  status: string;
  message?: string | null;
  /** What the grading company answered ("HTTP 401: …"), when it answered. */
  detail?: string | null;
}

export interface VerifySlabResultDto {
  certNumber: string;
  found: boolean;
  cert?: SlabCertDto | null;
  fromCache: boolean;
  game?: string | null;
  candidates: ScanSearchResultDto[];
  /** The first candidate stands out: it can be picked without asking. */
  confident: boolean;
  language?: string | null;
  existingLotId?: number | null;
  existingName?: string | null;
}

export interface SlabInput {
  company: string;
  certNumber?: string | null;
  grade?: string | null;
}

export interface AddSlabRequest extends SlabInput {
  containerId: number;
  game: string;
  gameCardId?: string | null;
  name: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  rarity?: string | null;
  imageUri?: string | null;
  language?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  purchasePrice?: number | null;
  note?: string | null;
  /** Scanned in on purpose: count it off the Buy List when an entry takes slabs. */
  applyBuyList?: boolean;
}

export interface AddSlabResultDto {
  lotId: number;
  buyList?: BuyListCommitResultDto | null;
  customerHolds?: CustomerHoldDto[] | null;
}

/**
 * A group header in a grouped card list. `key` is the raw value ("MH3", "true", "Listed", "" = none);
 * `label` is display text for data values (set / location / game names) and equals `key` otherwise.
 * `rows` counts grid rows (stacks when stacking), `quantity` copies, `value` their market value.
 * `continued` marks a header repeated at the top of a page that starts mid-group.
 */
export interface CardGroupDto {
  id: string;
  level: number;
  field: string;
  key: string;
  label: string;
  rows: number;
  quantity: number;
  value: number;
  collapsed: boolean;
  continued: boolean;
}

/** One row of a grouped card list page: a group header or a card. */
export interface GroupedCardRowDto {
  group?: CardGroupDto | null;
  card?: CardDto | null;
}

export interface LocationSummaryDto {
  id: number;
  name: string;
  type: string;
  isSystem: boolean;
  isAlwaysAvailable: boolean;
  cardCount: number;
  uniquePrintCount: number;
  /** Units of store products (sealed, supplies…) here and how many of each department it holds. Not part of
   *  `cardCount` or the values, which are about single cards. */
  productCount: number;
  productDepartments: { department: string; quantity: number }[];
  totalMarketValue: number;
  /** Cards valued as bulk and their part of `totalMarketValue`. */
  bulkCards?: number;
  bulkValue?: number;
  totalPurchaseCost: number;
  priceDelta: number;
  priceDeltaPercent: number;
  coverImageUri?: string | null;
  /** The game this location is fixed to (enum id, e.g. "Mtg"), or null for any game. Cards of other games
   * can't be added. Always set on deck boxes (except legacy ones); optional on other types. */
  game?: string | null;
  /** Set codes the location's card searches start on (binder Sets filter, Add card) — only a default,
   * never enforced. Empty without a game. */
  defaultSets: string[];
  /** Assigned deck type (format) id; only ever set for deck boxes. */
  deckTypeId?: number | null;
  /** Assigned deck type display name. */
  deckTypeName?: string | null;
  /** The site (major physical location — a home, a shop) this location sits in. */
  siteId: number;
  siteName?: string | null;
  /** False when the current user only has read access to the location's site. */
  canWrite: boolean;
  /** Lists (find in collection, owned counts, putting a list away) and decklist checks ignore this
   * location's cards — e.g. a sales binder or a deck in use. */
  ignoredForLists: boolean;
  /** The Moxfield/Archidekt deck URL a deck box is linked to. */
  sourceUrl?: string | null;
  /** Deck site of `sourceUrl` ("Moxfield", "Archidekt"). */
  sourceName?: string | null;
  /** When the deck box was last synced from `sourceUrl` (UTC ISO). */
  sourceSyncedAt?: string | null;
  /** A supported deck site serves this deck box's game, so it can be linked. */
  deckLinkSupported?: boolean;
  /** The location's type (Settings ▸ Location types): its id and the name the store gave it. `type` stays how it
   *  behaves (Binder, Box, …), whatever it's called. */
  typeId: number;
  typeName: string;
  /** Departments (LocationDepartment names) its type doesn't take; empty = takes everything. */
  disallowedDepartments: string[];
  /** Lanes of a box / display case split into 2+ lanes, in order; empty otherwise. A card's lane is its
   *  `section`. With lanes, `game` is their common game (null when mixed) and `defaultSets` is empty. */
  lanes: LocationLaneDto[];
}

/** A store product in a location (one row per product and lane). `marketPrice`/`sellPrice` are for one unit. */
export interface LocationProductDto {
  productId: number;
  name: string;
  department: string;
  game: string | null;
  setName: string | null;
  brand: string | null;
  lane: string | null;
  quantity: number;
  totalCost: number | null;
  marketPrice: number | null;
  sellPrice: number | null;
}

/** One lane of a box or display case (id 0 = the single virtual lane of a location without lanes). */
export interface LocationLaneDto {
  id: number;
  name: string;
  game: string | null;
  defaultSets: string[];
  ruleQuery: string | null;
  /** Card rows in the lane. */
  cardCount: number;
}

export interface LocationLanesDto {
  lanes: LocationLaneDto[];
  /** Free-text sections the cards of a location without lanes already carry. */
  legacySections: { name: string; cardCount: number }[];
}

export interface LaneSpecDto {
  /** Existing lane id (0 = the virtual lane), or null for a new lane. */
  id: number | null;
  name: string;
  game: string | null;
  defaultSets: string[];
  ruleQuery: string | null;
}

/** One lane (laneId 0 = a whole location without lanes) of a location being merged → the merged lane it becomes. */
export interface MergeLaneSourceDto {
  locationId: number;
  laneId: number;
  laneName: string;
}

export interface MergeLocationsRequest {
  /** Every location being merged, keepId included. */
  locationIds: number[];
  keepId: number;
  name: string | null;
  lanes: MergeLaneSourceDto[];
}

export interface MergeLocationsPreviewDto {
  name: string;
  game: string | null;
  lanes: { name: string; game: string | null; defaultSets: string[]; cardCount: number; sources: string[] }[];
  movedCards: number;
  movedSealedLots: number;
  removed: string[];
  /** kind: kiosk, forSale, intakeLocation, buyListSetAside, holdLocation, scanFolder, savedViews, listings, intakes, scanBatches, deckOrigins, soldFrom. */
  repointed: { kind: string; count: number; detail: string | null }[];
}

export interface SetLocationLanesRequest {
  lanes: LaneSpecDto[];
  /** Where the cards of each removed lane go (index into `lanes`). */
  moves: { fromLaneId: number; toIndex: number }[];
}

/** Owned cards in one location that match a collection search (card rows, like `cardCount`). */
export interface LocationSearchMatchDto {
  locationId: number;
  matchCount: number;
}

// --- Bulk location edits (Locations page ▸ Select) ---

export type BulkGameMode = 'keep' | 'any' | 'set';
export type BulkSetsMode = 'keep' | 'replace' | 'add' | 'remove' | 'clear';

export interface BulkLocationCardFilterRequest {
  ids: number[];
  gameMode: BulkGameMode;
  game?: string | null;
  setsMode: BulkSetsMode;
  sets?: string[];
}

/** A location a bulk edit couldn't apply to (422 body `failures`). Nothing was saved. */
export interface LocationBulkFailureDto {
  id: number;
  name: string;
  error: string;
}

// --- Location types and movements (issue #331) ---

/** A location type the store names. `kind` is how its locations behave (Bulk, Binder, Box, DeckBox, DisplayCase). */
export interface LocationTypeDto {
  id: number;
  name: string;
  kind: string;
  /** One of the five built-in types (renamed or not): it can't be deleted. */
  isBuiltIn: boolean;
  supportsBinderLayout: boolean;
  isActive: boolean;
  sortOrder: number;
  allowedDepartments: string[];
  disallowedDepartments: string[];
  locationCount: number;
}

export interface LocationTypeSaveRequest {
  name: string;
  /** Only counts when creating. */
  kind?: string;
  disallowedDepartments?: string[];
  isActive?: boolean;
}

/** A location holding what its type is being told to refuse. */
export interface LocationTypeConflictDto {
  locationId: number;
  locationName: string;
  departments: string[];
}

/** A type a location could be given; `disabledReason` says why it can't. */
export interface AvailableLocationTypeDto {
  id: number;
  name: string;
  kind: string;
  isCurrent: boolean;
  isCompatible: boolean;
  conflictingDepartments: string[];
  disabledReason?: string | null;
  /** What the change would clear (needs confirming). */
  clears: ('binderLayout' | 'deckDetails')[];
}

export interface LocationMovementItemDto {
  id: number;
  itemType: 'Card' | 'InventoryProduct';
  lotId?: number | null;
  productId?: number | null;
  name: string;
  detail?: string | null;
  department: string;
  quantity: number;
  /** Taken off the movement by an edit (kept for the record). */
  isRemoved: boolean;
}

export interface LocationMovementChangeDto {
  kind: 'quantity' | 'removed' | 'added' | 'destination';
  item?: string | null;
  before?: number | null;
  after?: number | null;
  from?: string | null;
  to?: string | null;
}

export interface LocationMovementEditDto {
  id: number;
  editedAt: string;
  editedByUserName: string;
  reason: string;
  changes: LocationMovementChangeDto[];
}

/** Copies that went from one location to another in one action. `items` and `edits` come only with one movement. */
export interface LocationMovementDto {
  id: number;
  fromLocationId?: number | null;
  fromLocationName?: string | null;
  toLocationId?: number | null;
  toLocationName?: string | null;
  /** Copies added to a location rather than moved between two. */
  isNewStock: boolean;
  /** Null = the server itself. */
  movedByUserId?: number | null;
  movedByUserName: string;
  movedAt: string;
  sourceAction: string;
  notes?: string | null;
  lastEditedByUserName?: string | null;
  lastEditedAt?: string | null;
  lastEditReason?: string | null;
  /** Times edited; sent back with an edit. */
  revision: number;
  itemCount: number;
  totalQuantity: number;
  departments: string[];
  /** The first few item names. */
  preview: string[];
  canEdit: boolean;
  noEditReason?: 'newStock' | 'edition' | 'fromGone' | 'toGone' | null;
  items: LocationMovementItemDto[];
  edits: LocationMovementEditDto[];
}

export interface LocationMovementPageDto {
  items: LocationMovementDto[];
  total: number;
  page: number;
  pageSize: number;
}

export interface LocationMovementUserDto {
  id?: number | null;
  name: string;
}

/** Copies in a movement's From location that could be added to it. */
export interface LocationMovementCandidateDto {
  lotId: number;
  itemType: 'Card' | 'InventoryProduct';
  name: string;
  detail?: string | null;
  department: string;
  available: number;
}

export interface EditLocationMovementRequest {
  reason: string;
  revision: number;
  toLocationId?: number | null;
  /** Quantity 0 takes the item off. */
  items?: { itemId: number; quantity: number }[];
  add?: { lotId: number; quantity: number }[];
}

export interface LocationBulkResultDto {
  changed: number;
  unchanged: number;
}

/** A location a bulk delete would remove, with everything hanging off it (every game's cards). */
export interface BulkDeleteLocationDto {
  id: number;
  name: string;
  /** ContainerType enum name ("Binder", "Box", "DeckBox", "DisplayCase"). */
  type: string;
  siteName?: string | null;
  game?: string | null;
  lots: number;
  copies: number;
  marketValue: number;
  sealedLots: number;
  listedCopies: number;
  openOrderCopies: number;
  heldCopies: number;
  listReferences: number;
  deckLinked: boolean;
  dividers: number;
  putBackReports: number;
}

export interface BulkLocationDeletePreviewDto {
  moveCardsToBulk: boolean;
  locations: BulkDeleteLocationDto[];
  totalLots: number;
  totalCopies: number;
  totalMarketValue: number;
  totalSealedLots: number;
  totalListedCopies: number;
  totalOpenOrderCopies: number;
  totalHeldCopies: number;
  totalListReferences: number;
  /** Fingerprint of what was previewed; the delete must send it back. */
  token: string;
}

export interface BulkLocationDeleteResultDto {
  locationsDeleted: number;
  copiesMovedToBulk: number;
  copiesDeleted: number;
}

/** An owned copy that could go into a deck box during a sync. `ignoredReason`: "Location" (its location is
 * ignored for lists — usable, never suggested) or "Listed" (listed for sale — not usable). */
export interface DeckSyncSourceDto {
  lotId: number;
  cardName: string;
  setCode: string | null;
  collectorNumber: string | null;
  isFoil: boolean;
  language: string | null;
  condition: string | null;
  locationId: number;
  locationName: string;
  section: string | null;
  page: number | null;
  slot: number | null;
  available: number;
  suggested: number;
  isExactPrinting: boolean;
  ignoredReason: 'Location' | 'Listed' | null;
  imageUri: string | null;
}

/** A card the linked deck wants more copies of than the deck box holds. */
export interface DeckSyncAddDto {
  cardName: string;
  setCode: string | null;
  collectorNumber: string | null;
  isFoil: boolean;
  needed: number;
  imageUri: string | null;
  /** The previous sync marked it "not in collection". */
  markedNotInCollection: boolean;
  sources: DeckSyncSourceDto[];
}

/** A deck-box lot (or part of one) the linked deck no longer wants. */
export interface DeckSyncCutDto {
  lotId: number;
  cardName: string;
  setCode: string | null;
  collectorNumber: string | null;
  isFoil: boolean;
  quantity: number;
  /** Already tagged sideboard (kept by default). */
  isSideboard: boolean;
  imageUri: string | null;
  /** Where the copy was before it went into a deck box, when known ("Return" sends it back there). */
  originName?: string | null;
}

export interface DeckSyncPreviewDto {
  deckBoxId: number;
  deckBoxName: string;
  sourceUrl: string;
  deckName: string;
  deckCardCount: number;
  keepCount: number;
  adds: DeckSyncAddDto[];
  cuts: DeckSyncCutDto[];
}

export type DeckSyncCutAction = 'Return' | 'Move' | 'Sideboard' | 'Keep';

export interface DeckBoxMissingCardDto {
  cardName: string;
  setCode: string | null;
  collectorNumber: string | null;
  quantity: number;
}

export interface DeckSyncApplyRequest {
  picks: { lotId: number; quantity: number }[];
  cuts: { lotId: number; quantity: number; action: DeckSyncCutAction; destinationId: number | null }[];
  notInCollection: DeckBoxMissingCardDto[];
}

export interface DeckSyncResultDto {
  added: number;
  removed: number;
  sideboarded: number;
  notInCollection: number;
  /** The put-back report written for cards returned to where they came from, if any. */
  returnReportId?: number | null;
}

/** Why a returned copy didn't go back where it came from (`None` = it did). */
export type DeckReturnIssue = 'None' | 'NoOrigin' | 'LocationGone' | 'NoAccess' | 'WrongGame' | 'SlotTaken';

/** Body of a deck-return preview/apply. No `lots` and no `lotIds` = the whole deck (deconstruct). */
export interface DeckReturnRequest {
  lots?: { lotId: number; quantity: number }[] | null;
  /** Whole lots to return (every copy). */
  lotIds?: number[] | null;
  /** Where copies with no known origin go (null = Bulk). */
  fallbackLocationId?: number | null;
  /** Whole deck only: save the deck's cards as a card list of this name first. */
  saveAsListName?: string | null;
}

/** One put-back line: copies of a card and where they go (position at the destination). */
export interface DeckReturnLineDto {
  lotId: number;
  cardName: string;
  setCode: string | null;
  collectorNumber: string | null;
  isFoil: boolean;
  condition: string | null;
  language: string | null;
  quantity: number;
  destinationId: number;
  destinationName: string;
  destinationType: string | null;
  siteName: string | null;
  page: number | null;
  slot: number | null;
  section: string | null;
  /** Added to an identical stack already there. */
  rejoinedStack: boolean;
  issue: DeckReturnIssue;
  /** When there's an issue: where it would have gone. */
  originName: string | null;
  originPage: number | null;
  originSlot: number | null;
  originSection: string | null;
  /** SlotTaken: the card now in that pocket. */
  slotTakenBy: string | null;
}

export interface DeckReturnPreviewDto {
  deckBoxId: number;
  deckBoxName: string;
  wholeDeck: boolean;
  fallbackLocationId: number;
  fallbackLocationName: string;
  cardCount: number;
  lines: DeckReturnLineDto[];
}

export interface DeckReturnResultDto {
  reportId: number;
  cardCount: number;
  listId: number | null;
  lines: DeckReturnLineDto[];
}

export interface DeckReturnReportSummaryDto {
  id: number;
  createdUtc: string;
  createdBy: string | null;
  wholeDeck: boolean;
  cardCount: number;
}

/** A site: a MAJOR physical location (a home, a shop) holding many storage locations. `access` is
 * the current user's level on it. The default site is always present and visible to everyone. */
export interface SiteDto {
  id: number;
  name: string;
  description?: string | null;
  isDefault: boolean;
  sortOrder: number;
  access: 'Read' | 'Write';
  locationCount: number;
}

/** Admin "Reset collection": what a reset removes (preview) or removed (result), plus what it keeps. */
export interface CollectionResetCountsDto {
  lots: number;
  units: number;
  products: number;
  movements: number;
  locations: number;
  sites: number;
  lists: number;
  trades: number;
  tradeSessions: number;
  tags: number;
  tagRules: number;
  keptListedLots: number;
  keptLocations: number;
  keptOrders: number;
  keptCustomers: number;
  /** The exact phrase the admin must type to confirm. */
  confirmationPhrase: string;
}

/** One access grant on a site (admin). `level` "None" removes the grant when saving. */
export interface SiteGrantDto {
  principalType: 'User' | 'Role';
  principalId: number;
  level: 'None' | 'Read' | 'Write';
}

export interface DeckTypeDto {
  id: number;
  game: string;
  name: string;
  isBuiltIn: boolean;
  deckSizeMin?: number | null;
  deckSizeMax?: number | null;
  maxCopiesPerCard?: number | null;
  singleton: boolean;
  basicLandsExempt: boolean;
  copiesCountByCollectorNumber: boolean;
  commanderSlots: number;
}

export interface DeckTypeUpsertRequest {
  game: string;
  name: string;
  deckSizeMin?: number | null;
  deckSizeMax?: number | null;
  maxCopiesPerCard?: number | null;
  singleton: boolean;
  basicLandsExempt: boolean;
  copiesCountByCollectorNumber: boolean;
  commanderSlots: number;
}

export interface DeckBoxNeedsGameDto {
  id: number;
  name: string;
  /** Inferred game (enum id) when all the box's cards are one game; null if empty/mixed. */
  inferredGame?: string | null;
  cardGames: string[];
}

export interface DeckLegalityWarningDto {
  code: string;
  message: string;
}

export interface DeckLegalityDto {
  ok: boolean;
  deckTypeName?: string | null;
  mainDeckCount: number;
  commanderCount: number;
  /** Whole-deck count used for size rules: main deck + command zone (99 + 1 = 100 for Commander). */
  totalDeckCount: number;
  warnings: DeckLegalityWarningDto[];
}

export interface ValuationLineDto {
  key: string;
  units: number;
  cost: number;
  market: number;
}

export interface RealizedDto {
  totalSold: number;
  totalProceeds: number;
  totalCost: number;
  totalFees: number;
  profit: number;
}

export interface DashboardDto {
  totalUnits: number;
  totalCost: number;
  totalMarket: number;
  unrealizedDelta: number;
  bulkUnits?: number;
  bulkValue?: number;
  unpricedBulkUnits?: number;
  byGame: ValuationLineDto[];
  byCategory: ValuationLineDto[];
  byLocation: ValuationLineDto[];
  realized: RealizedDto;
}

// --- Dashboard widgets (mirror OmniCard.Api.Contracts DashboardLayoutDto & co.) ---

export type DashboardWidgetType = 'metric' | 'breakdown' | 'search' | 'sql' | 'note' | 'movers' | 'lowStock';
export type DashboardDisplay = 'stat' | 'table' | 'chart';
export type DashboardChart = 'bar' | 'horizontalBar' | 'line' | 'area' | 'pie';
export type DashboardFormat = 'number' | 'money' | 'percent' | 'text' | 'date';
export type DashboardColumnKind = DashboardFormat | 'bool';

/** One widget: grid position (x/w in `DASHBOARD_COLUMNS` columns, y/h in rows), source and display. */
export interface DashboardWidgetDto {
  id: string;
  type: DashboardWidgetType;
  /** Null = a title derived from the widget's settings (translated). */
  title?: string | null;
  x: number;
  y: number;
  w: number;
  h: number;
  metric?: string | null;
  groupBy?: string | null;
  /** Card search: a game id, or null for every game. Never the top-bar game. */
  game?: string | null;
  query?: string | null;
  output?: 'summary' | 'cards' | 'groups' | null;
  sort?: string | null;
  limit?: number | null;
  sql?: string | null;
  database?: string | null;
  text?: string | null;
  /** Price movers: window in days, smallest move in percent, direction. */
  days?: number | null;
  minPercent?: number | null;
  direction?: 'both' | 'up' | 'down' | null;
  /** Price movers and bulk cards: all, hide (bulk before and after) or left (only cards that left bulk). */
  bulk?: 'all' | 'hide' | 'left' | null;
  display?: DashboardDisplay | null;
  chart?: DashboardChart | null;
  labelColumn?: string | null;
  valueColumns?: string[] | null;
  statColumn?: string | null;
  formats?: Record<string, DashboardFormat> | null;
  colorBySign?: boolean;
}

export interface DashboardLayoutDto {
  version: number;
  widgets: DashboardWidgetDto[];
}

export interface DashboardColumnDto {
  key: string;
  kind: DashboardColumnKind;
}

export interface DashboardDataDto {
  columns: DashboardColumnDto[];
  rows: (string | number | boolean | null)[][];
  truncated: boolean;
}

export interface DashboardSqlDatabaseDto {
  key: string;
  label: string;
}

export interface DashboardStateDto {
  layout: DashboardLayoutDto;
  source: 'personal' | 'default' | 'builtIn';
  defaultLayout: DashboardLayoutDto;
  defaultSource: 'default' | 'builtIn';
  canEditDefault: boolean;
  canWriteSql: boolean;
  canSearchCollection: boolean;
  canSeeLowStock: boolean;
  sqlDatabases: DashboardSqlDatabaseDto[];
}

export interface DashboardSqlTableDto {
  name: string;
  columns: { name: string; type: string }[];
}

export interface DashboardSqlSchemaDto {
  tables: DashboardSqlTableDto[];
}

// ── Custom SQL reports (Reports ▸ Custom SQL reports) ──────────────────────────────────────────────

export type ReportOrientation = 'Auto' | 'Portrait' | 'Landscape';

export interface CustomReportDto {
  id: number;
  name: string;
  description?: string | null;
  database: string;
  sql: string;
  orientation: ReportOrientation;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  updatedByName: string;
}

export interface CustomReportSaveRequest {
  name: string;
  description?: string | null;
  database?: string | null;
  sql: string;
  orientation?: ReportOrientation | null;
}

export interface CustomReportsStateDto {
  reports: CustomReportDto[];
  canWriteSql: boolean;
  databases: DashboardSqlDatabaseDto[];
  maxRows: number;
  timeoutSeconds: number;
  /** `SqlServer` (T-SQL) or `Sqlite` (OmniCard Personal). */
  dialect: 'SqlServer' | 'Sqlite';
}

/** A saved report's query (`reportId`, no `sql`) or your own `sql` against `database`. */
export interface CustomReportRunRequest {
  reportId?: number | null;
  database?: string | null;
  sql?: string | null;
}

export interface CustomReportResultDto {
  columns: DashboardColumnDto[];
  rows: (string | number | boolean | null)[][];
  truncated: boolean;
  maxRows: number;
  elapsedMs: number;
}

export interface CustomReportExportRequest extends CustomReportRunRequest {
  name?: string | null;
  description?: string | null;
  orientation?: ReportOrientation | null;
  format: 'pdf' | 'csv';
}

export interface AuthStatusDto {
  authRequired: boolean;
  authenticated: boolean;
  username?: string | null;
  isAdmin?: boolean;
  /** Effective permission keys for the signed-in user (admins hold every key, except in Personal, where
   *  the features it doesn't offer are left out). */
  permissions?: string[] | null;
  /** `Server` (SQL Server, many users) or `Personal` (one user on one PC, no sign-in). */
  edition?: 'Server' | 'Personal';
  /** Signed in with a PIN at a register: only the counter is reachable. */
  pinSession?: boolean;
  /** This browser's register, when it is one (it shows the PIN pad and locks when idle). */
  register?: RegisterInfoDto | null;
}

// --- Staff controls: registers, PINs, manager approval, audit log ---

export interface RegisterInfoDto {
  id: number;
  name: string;
  siteId: number;
  /** Minutes without input before the register locks (0 = never). */
  idleLockMinutes: number;
}

export interface PinPersonDto {
  id: number;
  name: string;
}

export interface RegisterLockDto {
  register: RegisterInfoDto;
  cashiers: PinPersonDto[];
}

export interface RegisterDeviceDto {
  id: number;
  name: string;
  siteId: number;
  siteName?: string | null;
  createdAt: string;
  createdBy?: string | null;
  lastSeenAt?: string | null;
  revokedAt?: string | null;
  thisBrowser: boolean;
}

export interface ApprovalDto {
  token: string;
  approvedBy: string;
}

export interface AuditEventDto {
  id: number;
  at: string;
  kind: string;
  userId?: number | null;
  userName: string;
  approvedByUserId?: number | null;
  approvedByName?: string | null;
  siteId?: number | null;
  siteName?: string | null;
  orderId?: number | null;
  customerId?: number | null;
  customerName?: string | null;
  amount?: number | null;
  summary: string;
  reason?: string | null;
  details?: string | null;
}

export interface AuditPageDto {
  items: AuditEventDto[];
  total: number;
  page: number;
  pageSize: number;
}

export interface AuditFiltersDto {
  kinds: string[];
  people: PinPersonDto[];
}

export interface AuditQuery {
  from?: string;
  to?: string;
  kind?: string;
  userId?: number;
  orderId?: number;
  siteId?: number;
  q?: string;
  page?: number;
  pageSize?: number;
}

export interface UserDto {
  id: number;
  username: string;
  isSystem: boolean;
  isAdmin: boolean;
  createdAt: string;
  roleId?: number | null;
  grant?: string[] | null;
  deny?: string[] | null;
  email?: string | null;
  /** True while the user still has to sign in with an admin-issued setup key and choose a password. */
  setupPending?: boolean;
  /** The user has a counter PIN. */
  hasPin?: boolean;
}

/** The signed-in user's own account details (Account page). */
export interface AccountDto {
  id: number;
  username: string;
  email?: string | null;
  isAdmin: boolean;
  createdAt: string;
  /** The user has a counter PIN (Server only). */
  hasPin?: boolean;
}

/** What the sign-in screen asks for after the username/email step. */
export interface SignInStepDto {
  step: 'password' | 'setupKey' | 'locked';
}

/** A reusable permission bundle. System roles can't be deleted. */
export interface RoleDto {
  id: number;
  name: string;
  isSystem: boolean;
  permissions: string[];
}

/** The permission catalog for the admin checklist UI: sections, each with their permissions. */
export interface PermissionCatalogDto {
  groups: PermissionGroupDto[];
}
export interface PermissionGroupDto {
  key: string;
  label: string;
  permissions: PermissionItemDto[];
}
export interface PermissionItemDto {
  key: string;
  action: string;
  label: string;
}

export interface WorkflowLaneDto {
  key: string;
  name: string;
  color: string;
  behavior: string;
}

export interface OrderDto {
  id: number;
  customerId: number;
  customerName?: string | null;
  channel: string;
  orderNumber?: string | null;
  orderDate: string;
  status: string;
  stageKey?: string | null;
  lineItemCount: number;
  lineTotal: number;
  shippingChargedToBuyer: number;
  shippingCost: number;
  marketplaceFees: number;
  trackingNumber?: string | null;
  carrier?: string | null;
  shippedAt?: string | null;
  notes?: string | null;
  /** The site the order is sold and fulfilled at. */
  siteId: number;
  siteName?: string | null;
  /** Counter sales: every discount, the tax charged and who rang it up. */
  discountTotal?: number;
  taxTotal?: number;
  taxLabel?: string | null;
  pricesIncludeTax?: boolean;
  cashierName?: string | null;
  completedAt?: string | null;
  /** On the board, for an order from CardNexus. */
  cardNexus?: CardNexusOrderSummaryDto | null;
}

/** Result of scanning a shipping label on the Ship page (see `ShipScanResultDto` on the server). */
export interface ShipScanResultDto {
  outcome: 'shipped' | 'ready' | 'alreadyShipped' | 'ambiguous' | 'notFound';
  /** The tracking number read from the barcode (carrier routing prefixes stripped). */
  tracking: string;
  orders: OrderDto[];
}

// --- Order CSV import ---

export interface OrderImportTemplateDto {
  id: string;
  name: string;
  isBuiltIn: boolean;
  channel: string;
  columnMappings: Record<string, string>;
}

export interface OrderImportRowDto {
  orderNumber: string;
  customerName: string;
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  country?: string | null;
  orderDate: string;
  shippingFeePaid: number;
  itemCount: number;
  valueOfProducts: number;
  trackingNumber?: string | null;
  carrier?: string | null;
  matchedCustomerId?: number | null;
  isNewCustomer: boolean;
  isDuplicateOrder: boolean;
  include: boolean;
  canInclude: boolean;
  statusText: string;
}

export interface OrderImportPreviewDto {
  rows: OrderImportRowDto[];
  warnings: string[];
}

/** A copy (single or sealed) the order editor can add; `available` = copies not on an open order or held
 *  at the kiosk. `listedPrice`/`status` are the listing's (unlisted: the suggested price and ''). */
export interface SellableListingDto {
  lotId: number;
  name: string;
  setName: string;
  setCode: string;
  collectorNumber?: string | null;
  condition?: string | null;
  isFoil: boolean;
  listedPrice: number;
  status: string;
  available: number;
  siteId: number;
  /** Set only when the copy is kept at a site other than the order's. */
  siteName?: string | null;
  /** 'Single', or the sealed product's category; sealed rows have no condition or finish. */
  category: string;
  isListed: boolean;
  /** The listing's channel when listed. */
  channel?: string | null;
  /** Suggested unit price: listed price, else a sealed product's shelf price, else market. */
  price: number;
  marketPrice?: number | null;
}

export interface ActiveListingDto {
  lotId: number;
  name: string;
  setName: string;
  setCode: string;
  condition?: string | null;
  isFoil: boolean;
  listedPrice: number;
  status: string;
}

export interface ListingDetailDto {
  id: number;
  lotId: number;
  name: string;
  setName: string;
  setCode: string;
  condition?: string | null;
  isFoil: boolean;
  channel: string;
  status: string;
  listedPrice: number;
  quantity: number;
  note?: string | null;
  ebayItemId?: string | null;
  ebayStatus?: string | null;
  ebayViewUrl?: string | null;
}

/** One active listing in the Listings grid, with the card's current per-copy market price (0 = none).
 *  `containerName` is null when the copy is in a site the user can't read. */
export interface ListingRowDto {
  id: number;
  lotId: number;
  game: string;
  /** The catalog card id (View on TCGplayer resolves the printing from it). */
  gameCardId: string;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  rarity: string;
  /** 'Single', or the sealed product's category (sealed rows have no condition, language or finish). */
  category: string;
  condition: string;
  language: string;
  isFoil: boolean;
  foilType?: string | null;
  imageUri?: string | null;
  containerName?: string | null;
  /** The site the listed copy is in. */
  siteName?: string | null;
  channel: string;
  status: string;
  listedPrice: number;
  /** The price was set by hand: a reprice leaves it alone. */
  priceLocked?: boolean;
  quantity: number;
  marketPrice: number;
  note?: string | null;
  listedAt: string;
  pickedAt?: string | null;
  ebayItemId?: string | null;
  ebayStatus?: string | null;
  ebayViewUrl?: string | null;
  /** eBay watchers (null until the engagement sync read it). eBay never says who they are. */
  watchCount?: number | null;
  /** Views, impressions and sales conversion (a fraction) over eBay's traffic window. */
  viewCount?: number | null;
  impressionCount?: number | null;
  conversionRate?: number | null;
  /** Where views came from: search, direct, store, offEbay, otherEbay. */
  viewSources?: Record<string, number> | null;
  /** eBay lets an offer go to this listing's interested buyers now. */
  offerEligible?: boolean;
  offerSentAt?: string | null;
  engagementSyncedAt?: string | null;
  /** Listed price's distance from market as a fraction (+0.25 = 25 % above); null without a market price. */
  marketDrift?: number | null;
}

/** One row of a Listings grid page: a group header or a listing. */
export interface ListingGridRowDto {
  group?: CardGroupDto | null;
  listing?: ListingRowDto | null;
}

export interface ListingSearchBody {
  game?: string;
  q?: string;
  skip: number;
  take: number;
  sort?: string;
  dir?: 'asc' | 'desc';
  groupBy: string[];
  collapsedByDefault: boolean;
  toggled: string[];
  /** Only listings of copies in this site (omit = every readable site). */
  siteId?: number;
}

/** A Listings grid page plus totals over every listing the search matched. */
export interface ListingSearchResultDto {
  total: number;
  skip: number;
  take: number;
  items: ListingGridRowDto[];
  listings: number;
  copies: number;
  listedValue: number;
  marketValue: number;
  /** Matched listings still waiting to be picked. */
  listedLotIds: number[];
}

export interface SalesSettingsDto {
  forSaleLocationId?: number | null;
  movePickedToForSaleLocation: boolean;
  /** Order add-card search covers every game instead of following the game selector. */
  orderSearchAllGames: boolean;
}

/** Value-tier badge config for the scan page. `thresholds` is an ascending list of price ceilings
 * (four of them → five tiers); `currencyCode` is the ISO code they're denominated in. */
export interface ScanBadgeSettingsDto {
  currencyCode: string;
  thresholds: number[];
}

/** Store/company identity printed on receipts. `logoPath` is the stored relative path (managed via the
 * logo upload/delete endpoints); `logoUrl` is a ready-to-render URL (with cache-busting) or null. */
export interface CompanyProfileDto {
  name?: string | null;
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  country?: string | null;
  email?: string | null;
  phone?: string | null;
  logoPath?: string | null;
  logoUrl?: string | null;
}

/** Physical layout of a printed receipt. `widthMm` is the roll/paper width — the PDF is generated at
 * exactly this width so it prints on a thermal printer without scaling. */
export interface ReceiptLayoutDto {
  widthMm: number;
  marginMm: number;
  fontPointSize: number;
  showPrices: boolean;
  footerText?: string | null;
}

export interface ReceiptConfigDto {
  company: CompanyProfileDto;
  receipt: ReceiptLayoutDto;
}

export interface LogoUploadResultDto {
  company: CompanyProfileDto;
}

export interface CustomerDto {
  id: number;
  name: string;
  email?: string | null;
  phone?: string | null;
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  country?: string | null;
  /** Store credit balance. */
  storeCredit?: number;
  /** Counter sales to this customer charge no tax. */
  taxExempt?: boolean;
  /** Their reward level and points (null/0 without a reward program). */
  rewardLevel?: RewardLevelRefDto | null;
  points?: number;
  /** Cards still wanted on their buy list, and copies held for them now. */
  buyListOpen?: number;
  holdsActive?: number;
  /** They can sign in at a kiosk. */
  kioskPinSet?: boolean;
  /** The buyer's eBay user name (set by the eBay order sync). */
  ebayUsername?: string | null;
  /** eBay orders not cancelled, and what was paid for them less refunds (list reads only). */
  ebayOrders?: number;
  ebaySpend?: number;
  /** The same for CardNexus. */
  cardNexusUsername?: string | null;
  cardNexusOrders?: number;
  cardNexusSpend?: number;
}

// --- Reward program (OmniCard Server) ---

export interface RewardStatusDto {
  enabled: boolean;
  allowRedemption: boolean;
}

export interface RewardLevelRefDto {
  id: number;
  name: string;
  badgeColor?: string | null;
}

export type RewardQualification = 'LifetimePoints' | 'RollingPoints' | 'LifetimeSpend' | 'RollingSpend';

export interface RewardLevelSaveRequest {
  name: string;
  badgeColor?: string | null;
  qualificationType: RewardQualification;
  qualificationThreshold: number;
  /** The rolling kinds' window. */
  qualificationDays?: number | null;
  pointMultiplier: number;
  levelUpBonusPoints: number;
  perOrderBonusPoints: number;
}

export interface RewardLevelDto extends RewardLevelSaveRequest {
  id: number;
  sortOrder: number;
  /** Customers on the level now. */
  customers: number;
}

export interface RewardDepartmentRuleDto {
  departmentId: number;
  name: string;
  isActive: boolean;
  /** Null = the program's default rate. */
  dollarsPerPoint?: number | null;
  isEligible: boolean;
}

export interface RewardProgramDto {
  enabled: boolean;
  defaultDollarsPerPoint: number;
  allowRedemption: boolean;
  pointsPerDollar: number;
  minimumRedemptionPoints: number;
  /** Whether a refund of points already spent takes the balance below zero (off: they are let go). */
  allowNegativeBalance: boolean;
  departments: RewardDepartmentRuleDto[];
  levels: RewardLevelDto[];
}

export interface RewardProgramSaveRequest {
  enabled: boolean;
  defaultDollarsPerPoint: number;
  allowRedemption: boolean;
  pointsPerDollar: number;
  minimumRedemptionPoints: number;
  /** Whether a refund of points already spent takes the balance below zero (off: they are let go). */
  allowNegativeBalance: boolean;
  departments: { departmentId: number; dollarsPerPoint: number | null; isEligible: boolean }[];
}

/** A customer's rewards on a sale that isn't paid yet. */
export interface RewardPreviewDto {
  level?: RewardLevelRefDto | null;
  multiplier: number;
  balance: number;
  creditValue: number;
  pointsPerDollar: number;
  allowRedemption: boolean;
  minimumPoints: number;
  /** The most this sale can use, never for its tax (0 = none). */
  maxPoints: number;
  maxCredit: number;
  /** On the sale now. */
  redeemPoints: number;
  redeemCredit: number;
  /** What the sale earns as it stands. */
  estimatedPoints: number;
}

export interface RewardProgressDto {
  level: RewardLevelRefDto;
  qualificationType: RewardQualification;
  qualificationDays?: number | null;
  current: number;
  threshold: number;
}

export interface RewardTransactionDto {
  id: number;
  type: string;
  points: number;
  balanceAfter: number;
  description: string;
  createdAt: string;
  createdByName: string;
  orderId?: number | null;
}

export interface CustomerRewardsDto {
  customerId: number;
  enabled: boolean;
  walkIn: boolean;
  level?: RewardLevelRefDto | null;
  levelLocked: boolean;
  balance: number;
  creditValue: number;
  lifetimePoints: number;
  next?: RewardProgressDto | null;
  levels: RewardLevelRefDto[];
  entries: RewardTransactionDto[];
}

export interface ProductDto {
  id: number;
  /** Game id; null for a general retail product (no game). */
  game: string | null;
  /** Packaging type (Box, Pack…; Other for general retail). */
  category: string;
  /** What kind of store product (SealedTcg, Supplies, BoardGames, MiniaturesAndRpg, SnacksAndBeverages,
   *  ApparelAndMerch, Other). */
  retailCategory: string;
  name: string;
  setName?: string | null;
  setCode?: string | null;
  upc?: string | null;
  /** Other barcodes the product is found by. */
  alternateBarcodes: string[];
  sku?: string | null;
  brand?: string | null;
  /** False = its sale lines start untaxed. */
  isTaxable: boolean;
  lastMarketPrice?: number | null;
  totalQuantity: number;
  /** The sealed catalog product this product is linked to; its market price then comes from the catalog. */
  tcgplayerProductId?: number | null;
  /** The store's shelf price for one unit; null = the market price. */
  sellPrice?: number | null;
  /** The shelf price was set by hand: a reprice leaves it alone. */
  sellPriceLocked?: boolean;
  imageUri?: string | null;
  /** ISO-8601 UTC. */
  priceUpdatedAt?: string | null;
  /** The product's own department; null = its category's (singles: TCG Singles, sealed: TCG Sealed). */
  departmentId?: number | null;
}

// ── Departments ──────────────────────────────────────────────────────────────────────────────────────

/** A store department. taxRatePercent null = the site's rate, 0 = tax-exempt. */
export interface DepartmentDto {
  id: number;
  systemKey: string | null;
  name: string;
  description: string | null;
  taxRatePercent: number | null;
  isActive: boolean;
  sortOrder: number;
  /** Products in it (products without a department count in their category's). */
  products: number;
  hasSales: boolean;
  canArchive: boolean;
  canDelete: boolean;
}

export interface DepartmentSaveRequest {
  name: string;
  description: string | null;
  taxRatePercent: number | null;
}

/** A sealed product in the TCGplayer sealed catalog. `category` is a guess from the name. */
export interface SealedCatalogProductDto {
  productId: number;
  game: string;
  setCode: string;
  setName: string;
  name: string;
  category: string;
  upc?: string | null;
  imageUrl?: string | null;
  url?: string | null;
  /** yyyy-MM-dd */
  releasedOn?: string | null;
  marketPrice?: number | null;
  lowPrice?: number | null;
  priceUpdatedAt?: string | null;
}

/** A looked-up barcode: catalog products carrying it, else a barcode database's title and similar products. */
export interface UpcLookupDto {
  upc: string;
  exact: SealedCatalogProductDto[];
  title?: string | null;
  similar: SealedCatalogProductDto[];
  /** The maker, from the barcode database (with the title). */
  brand?: string | null;
  imageUrl?: string | null;
}

/** What a code scanned at Inventory ▸ Receive names: the product (→ Add lot) or none (→ New product). */
export interface InventoryCodeLookupDto {
  /** The code as looked up (a numeric barcode as its digits). */
  code: string;
  isBarcode: boolean;
  product?: ProductDto | null;
  /** Barcode, AlternateBarcode or Sku. */
  matchedBy?: string | null;
  /** More products sharing the code (should be none). */
  others: ProductDto[];
}

export interface SealedLinkSuggestionDto {
  productId: number;
  productName: string;
  productSetCode?: string | null;
  candidate: SealedCatalogProductDto;
  score: number;
  byUpc: boolean;
}

export interface InventoryValuationDto {
  totalUnits: number;
  totalCost: number;
  totalMarket: number;
  /** Units on their way between two sites, included in the totals (only when both sites are in view). */
  inTransitUnits?: number;
}

export interface InventoryLotDto {
  id: number;
  productId: number;
  quantity: number;
  unitCost?: number | null;
  locationId?: number | null;
  /** The lot's location name (null when it has none). */
  locationName?: string | null;
  /** The lot's site name (no location = the default site). */
  siteName?: string | null;
  source?: string | null;
  acquisitionDate?: string | null;
  note?: string | null;
  /** Pre-orders the new copies were set aside for (Add lot only). */
  preOrders?: PreOrderAllocationDto[] | null;
  /** The lot's active listing, if any. */
  listingChannel?: string | null;
  listingStatus?: string | null;
  cardNexusStatus?: string | null;
  listedPrice?: number | null;
  listedQuantity?: number | null;
}

/** An owned copy allocated to a decklist entry: which lot to pull, how many copies, and where it is. */
export interface DecklistPickDto {
  lotId: number;
  locationId?: number | null;
  locationName: string;
  locationType?: string | null;
  page?: number | null;
  slot?: number | null;
  section?: string | null;
  setCode: string;
  collectorNumber: string;
  isFoil: boolean;
  condition: string;
  quantity: number;
  isListed: boolean;
}

export interface DecklistEntryDto {
  cardName: string;
  quantityNeeded: number;
  setCode?: string | null;
  marketPrice?: number | null;
  imageUri?: string | null;
  collectorNumber?: string | null;
  /** Owned entries only: the copies chosen to fill this entry. */
  picks?: DecklistPickDto[] | null;
}

/** The decklist source for a check (and for re-running it to print): a URL, or pasted text. */
export interface DecklistCheckRequest {
  url?: string;
  text?: string;
  game: string;
}

export interface DecklistCheckDto {
  deckName: string;
  game: string;
  totalOwned: number;
  totalMissing: number;
  totalCards: number;
  estimatedCost: number;
  owned: DecklistEntryDto[];
  missing: DecklistEntryDto[];
}

export interface CsvImportResultDto {
  imported: number;
  totalRows: number;
  detectedFormat: string;
  warnings: string[];
  /** New cards the tag rules tagged. */
  ruleTagged?: number;
}

/** One problem (or note) about an import line. `row` is the CSV spreadsheet row (header = row 1);
 *  null for deck-URL imports and whole-file problems. */
export interface LocationImportIssueDto {
  row: number | null;
  card: string | null;
  message: string;
}

/** A successful all-or-nothing location import. `format` is the detected CSV format (null for URLs). */
export interface LocationImportResultDto {
  source: string;
  format: string | null;
  lines: number;
  copies: number;
  substitutions: LocationImportIssueDto[];
  /** New cards the tag rules tagged. */
  ruleTagged?: number;
  /** The target was an unlinked deck box, and it's now linked to the imported deck URL. */
  linkedDeckBox?: boolean;
}

/** A rejected location import (HTTP 422): nothing was written. */
export interface LocationImportFailureDto {
  error: string;
  errors: LocationImportIssueDto[];
}

export interface ImportUrlResultDto {
  deckName: string;
  imported: number;
  skipped: number;
  totalCards: number;
  unresolvedNames: string[];
  substitutedNames: string[];
  /** New cards the tag rules tagged. */
  ruleTagged?: number;
  /** The target was an unlinked deck box, and it's now linked to the imported deck URL. */
  linkedDeckBox?: boolean;
}

export interface SetInfoDto {
  setCode: string;
  setName: string;
}

export interface SetChecklistCardDto {
  gameCardId: string;
  collectorNumber: string;
  name: string;
  rarity: string;
  imageUri?: string | null;
  ownedQuantity: number;
  normalPrice?: number | null;
  foilPrice?: number | null;
  hasFoil: boolean;
}

export interface SetChecklistDto {
  game: string;
  setCode: string;
  setName: string;
  ownedCount: number;
  totalCount: number;
  ownedPhysicalCount: number;
  completionPercent: number;
  cards: SetChecklistCardDto[];
}

// --- Binder (matches OmniCard.Web.Services.BinderStateDto) ---

export interface BinderCardDto {
  id: number;
  game: number;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  rarity: string;
  color?: string | null;
  cardType?: string | null;
  foil: boolean;
  foilType?: string | null;
  condition: string;
  purchasePrice?: number | null;
  price?: string | null;
  marketPriceRaw: number;
  imageUrl?: string | null;
  isTraded: boolean;
  tags: string[];
  page?: number | null;
  slot?: number | null;
  containerId?: number | null;
  tcgPlayerUrl: string;
  /** Active-listing badges — null unless the card is on the market. */
  listingStatus?: string | null; // "Listed" | "Picked"
  listingChannel?: string | null; // "Manual" | "TcgPlayer" | "Ebay"
  listedPriceRaw?: number | null;
  listedPrice?: string | null; // pre-formatted currency
  /** The catalog card id (View on TCGplayer resolves the printing from it). */
  gameCardId?: string | null;
}

export interface BinderSlotDto {
  slotIndex: number;
  card: BinderCardDto | null;
  reverseGame?: number | null;
}

export interface SpreadTabDto {
  index: number;
  label: string;
  isCurrent: boolean;
}

export interface BinderStateDto {
  containerName: string;
  slotsPerPage: number;
  columns: number;
  totalPages: number;
  spreadIndex: number;
  totalSpreads: number;
  leftPageNumber?: number | null;
  rightPageNumber?: number | null;
  pageRangeLabel: string;
  leftSlots: BinderSlotDto[];
  rightSlots: BinderSlotDto[];
  spreadTabs: SpreadTabDto[];
  /** Side count (1 or 2) of each physical sheet, in reading order. */
  sheetSides: number[];
  /** The furthest-placed card's pocket (highest page, then slot); null when no card is placed. */
  lastPlacedPocket?: { page: number; slot: number } | null;
  /** The binder's named dividers (section bookmarks), in page order. */
  dividers?: BinderDividerDto[] | null;
}

/** A named divider: a tab that sits just before `page` (its section's first page). Never touches a card. */
export interface BinderDividerDto {
  id: number;
  page: number;
  name: string;
  /** A BinderDivider.Colors key ("red", "blue", …), or null for the default tab color. */
  color?: string | null;
}

// --- Scan (server-side image matching; mirrors OmniCard.Api.Contracts scan DTOs) ---

/** Which scanner profile a scan was read as (`detected`: chosen from its framing); `suggestedProfileId`
 * when its framing fits that profile and not the one used. */
export interface ScanScannerDto {
  profileId: string;
  profileName: string;
  detected: boolean;
  suggestedProfileId?: string | null;
  suggestedProfileName?: string | null;
}

export interface ScanMatchDto {
  matched: boolean;
  game: string;
  gameCardId?: string | null;
  name?: string | null;
  setName?: string | null;
  setCode?: string | null;
  collectorNumber?: string | null;
  rarity?: string | null;
  imageUri?: string | null;
  confidence?: number | null;
  /** Current market price of the matched card (catalog currency, USD), or null if unknown. Drives the
   * value-tier "currency sign" badge. */
  marketPrice?: number | null;
  /** The finish `marketPrice` is for (true = foil); null on matches stored before it was recorded. */
  marketPriceFoil?: boolean | null;
  /** True when the collection holds no copy of this card yet — drives the "new card" gold-star badge. */
  isNew?: boolean;
  scanHash: string;
  /** Server-rendered JPEG data URI, set only when the upload's own format (e.g. TIFF) can't render
   * in a browser <img>. Null for JPEG/PNG. */
  scanPreviewDataUri?: string | null;
  error?: string | null;
  /** The scanner profile the scan was read as, and a better fit when its framing says it came from
   * another scanner. Null for webcam / photo captures. */
  scanner?: ScanScannerDto | null;
  /** Printed edition read from the scan (Yu-Gi-Oh! only): "1st Edition" / "Limited Edition", or null
   * when no edition text is printed (Unlimited) or not applicable. Informational at review time. */
  edition?: string | null;
  /** True when the MTG Planeswalker glyph was detected, marking this as a The List (plst) reprint —
   * a distinct, cheaper printing. When set, the match is remapped to the plst printing. Drives the
   * "The List" badge. MTG only. */
  isListReprint?: boolean;
  /** True when the List glyph was detected but the plst printing wasn't found in the catalog, so the
   * match fell back to the original (pricier) printing — the price should be sanity-checked. */
  listReprintUnresolved?: boolean;
  /** The copy's printed language: read off the card (MTG "• JP", Yu-Gi-Oh! "-DE"), else the session's
   * chosen language, else the matched catalog row's. Null when unmatched. */
  language?: string | null;
  /** True when `language` was read from the card rather than assumed. */
  languageDetected?: boolean;
  /** The finish read off the card (MTG: star between set code and language = foil, bullet = non-foil; Final
   * Fantasy TCG: a Premium foil's sparkle against the catalog art); null when not read. Matching and
   * `marketPrice` already used it. */
  foilDetected?: boolean | null;
  /** The finish a detected foil takes (the game's basic one, FFTCG "Premium"); null otherwise. */
  foilType?: string | null;
  /** True when `foilDetected` comes from the matched printing, which is only made in foil (a Star Wars:
   * Unlimited "(Foil)" product), not from a mark read off the card. */
  foilFromPrinting?: boolean;
  /** Other printings that matched about as well (Sorcery: Alpha/Beta prints share their art). Set only
   * when the match was flagged for review; one click picks one instead. */
  alternatives?: ScanSearchResultDto[] | null;
}

/** One card + finish to price (`POST /api/scan/prices`). */
export interface ScanPriceKey {
  gameCardId: string;
  foil: boolean;
}

/** A card's current market price in one finish from the game's catalog; null when it has none. */
export interface ScanPriceDto {
  gameCardId: string;
  foil: boolean;
  marketPrice?: number | null;
}

export interface ScanSearchResultDto {
  gameCardId: string;
  name: string;
  setCode: string;
  setName: string;
  collectorNumber: string;
  rarity: string;
  imageUri?: string | null;
  /** Catalog row language, for catalogs that hold several (MTG / One Piece / Pokémon Japan). */
  language?: string | null;
  /** The printing comes in one finish only: true = foil only, false = non-foil only; null = both / unknown. */
  foil?: boolean | null;
  /** That finish's foil type, when it is specific (MTG "Etched"). */
  foilType?: string | null;
}

export interface ScanCommitItem {
  game: string;
  gameCardId: string;
  name: string;
  setCode: string;
  setName: string;
  collectorNumber: string;
  rarity: string;
  imageUri?: string | null;
  condition: string;
  /** Printed language code of this copy; omitted/unknown ⇒ English. */
  language?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  quantity: number;
  purchasePrice?: number | null;
  note?: string | null;
  tags?: string[];
  /** The scan's perceptual hash (from ScanMatchDto.scanHash); lets the server record a
   * scan-hash → this-card mapping so future scans of the same card auto-match. */
  scanHash?: string | null;
  /** The lane of a box split into lanes this copy goes into (overrides the commit's lane). */
  lane?: string | null;
}

export interface ScanCommitResultDto {
  imported: number;
  /** Cards the tag rules tagged (only when the commit asked for `applyTagRules`). */
  ruleTagged?: number;
  /** The created lots, in input order unless the Buy List moved some. */
  lotIds?: number[] | null;
  /** What the commit did with the Buy List (when asked to apply it and a card was on it). */
  buyList?: BuyListCommitResultDto | null;
  /** Copies flagged for customers waiting for them (see `CustomerHoldAlert`). */
  customerHolds?: CustomerHoldDto[] | null;
}

/** One card line in an audit summary bucket. */
export interface AuditLineDto {
  name: string;
  setCode: string;
  collectorNumber: string;
  condition?: string | null;
  isFoil: boolean;
  quantity: number;
}

/** Outcome of committing a location audit. `notFound` lots were deleted; `added` lots were created;
 * `updatedCount` counts matched copies whose condition/foil was overwritten from the scan;
 * `shrinkageRecords` write-offs (cost `shrinkageCost`) were recorded for the copies not found when asked. */
export interface AuditCommitResultDto {
  matched: AuditLineDto[];
  notFound: AuditLineDto[];
  added: AuditLineDto[];
  updatedCount: number;
  shrinkageRecords?: number;
  shrinkageCost?: number;
}

// --- Scan batches (watched scan folders, matched in the background) ---

/** Collecting = files still untouched in the watched folder; Starting = Run pressed (or timer up), files being taken in.
 * Uploading = being saved from the Scan page (never listed). */
export type ScanBatchStatus = 'Uploading' | 'Collecting' | 'Starting' | 'Matching' | 'Ready' | 'Committed' | 'Discarded';

export interface ScanBatchSummaryDto {
  id: number;
  name: string;
  game: string;
  status: ScanBatchStatus;
  /** Items still open for review. */
  total: number;
  pending: number;
  matched: number;
  errors: number;
  committed: number;
  /** Images set aside at pickup as exact copies of ones already scanned (not in `total`). */
  duplicates: number;
  /** Collecting with auto-processing off: the batch waits for Run. */
  awaitingRun: boolean;
  /** While Collecting/Starting: image files still sitting untouched in the watched folder. */
  waitingFiles: number;
  /** While Collecting with auto-processing on: when the batch starts by itself if its files don't change again. */
  startsUtc?: string | null;
  /** Committing/discarding also deletes the originals in _processed. */
  deletesOriginalsOnClose: boolean;
  claimedBy?: string | null;
  claimedByMe: boolean;
  createdUtc: string;
  lastFileUtc: string;
  readyUtc?: string | null;
  closedUtc?: string | null;
  defaultContainerId?: number | null;
}

export interface ScanBatchItemDto {
  id: number;
  sequence: number;
  fileName: string;
  imageUrl: string;
  status: 'Pending' | 'Matched' | 'Error';
  match?: ScanMatchDto | null;
  override?: ScanSearchResultDto | null;
  error?: string | null;
  include: boolean;
  verified: boolean;
  condition: string;
  language?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  quantity: number;
  purchasePrice?: number | null;
  tags: string[];
  note?: string | null;
}

export interface ScanBatchDto {
  summary: ScanBatchSummaryDto;
  isFoil: boolean;
  condition?: string | null;
  language?: string | null;
  setCodes: string[];
  items: ScanBatchItemDto[];
  /** Exact duplicates set aside at pickup, folded into repeated runs. */
  duplicateRuns: ScanBatchDuplicateRunDto[];
}

/** Consecutive images that byte-for-byte repeat consecutive earlier ones (a re-saved scan run).
 * `originalBatchName` is null when the originals are in the same batch. */
export interface ScanBatchDuplicateRunDto {
  firstFile: string;
  lastFile: string;
  count: number;
  originalFirstFile: string;
  originalLastFile: string;
  originalBatchName?: string | null;
}

export interface ScanBatchItemEdit {
  id: number;
  include: boolean;
  verified: boolean;
  override?: ScanSearchResultDto | null;
  condition: string;
  language?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  quantity: number;
  purchasePrice?: number | null;
  tags: string[];
  note?: string | null;
}

/** Start saving the Scan page's scans as a batch (blank name = the user's name and the time). */
export interface ScanBatchUploadStartRequest {
  name?: string | null;
  game: string;
  isFoil: boolean;
  condition?: string | null;
  /** The session's card language; blank = auto. */
  language?: string | null;
  setCodes: string[];
  defaultContainerId?: number | null;
}

/** One scan sent to a batch being saved: its list position, the browser's match (null = the server
 * matches it) and its per-copy properties (`id` unused). */
export interface ScanBatchUploadItem {
  sequence: number;
  match?: ScanMatchDto | null;
  props: ScanBatchItemEdit;
  /** The scanner profile the image came from (`reference` for captures); null = the default. */
  scanner?: string | null;
}

/** A saved batch, released for review: `items` scans, `duplicates` exact copies set aside. */
/** What a scan batch's diagnostics file holds: only the problem cards, and/or a fresh match trace (slow). */
export interface ScanBatchDiagnosticsRequest {
  problemsOnly: boolean;
  includeTrace: boolean;
}

/** A scan batch diagnostics file being prepared (`Running`), ready (`Done`) or `Failed`. */
export interface ScanBatchDiagnosticsJobDto {
  id: string;
  batchId: number;
  status: 'Running' | 'Done' | 'Failed';
  done: number;
  total: number;
  fileName: string;
  sizeBytes: number | null;
  error: string | null;
}

export interface ScanBatchUploadFinishedDto {
  id: number;
  name: string;
  items: number;
  duplicates: number;
}

/** Start uploading a zip of scan images (Scan ▸ Upload zip); it becomes one batch per top-level folder. */
export interface ScanZipUploadStartRequest {
  game: string;
  /** Blank = the zip's name without its extension. */
  name: string | null;
  fileName: string;
  size: number;
  isFoil: boolean;
  condition: string | null;
  language: string | null;
  setCodes: string[];
  defaultContainerId: number | null;
  /** Blank = the default of the location's site. */
  scannerProfileId: string | null;
}

export type ScanZipUploadState = 'Receiving' | 'Unpacking' | 'Done' | 'Failed';

/** A zip upload: how much has arrived and, once unpacked, what came of it. */
export interface ScanZipUploadDto {
  id: string;
  game: string;
  name: string;
  fileName: string;
  size: number;
  received: number;
  chunkSize: number;
  state: ScanZipUploadState;
  error: string | null;
  createdUtc: string;
  batches: number;
  images: number;
  duplicates: number;
  skipped: number;
  skippedFiles: string[];
}

export interface ScanZipUploadLimitsDto {
  maxZipBytes: number;
  chunkSize: number;
  maxImageBytes: number;
}

export interface ScanBatchCommitResultDto {
  imported: number;
  /** True once the batch has no open items left. */
  batchClosed: boolean;
  buyList?: BuyListCommitResultDto | null;
  customerHolds?: CustomerHoldDto[] | null;
}

export interface ScanFolderConfigDto {
  game: string;
  path: string;
  enabled: boolean;
  isFoil: boolean;
  condition: string;
  language?: string | null;
  setCodes: string[];
  defaultContainerId?: number | null;
  /** The scanner saving into this folder; null = the default. */
  scannerProfileId?: string | null;
}

export interface ScanFolderSettingsDto {
  enabled: boolean;
  /** Start batches on their own after the quiet period; false = wait for Run on the Scan page. */
  autoProcess: boolean;
  quietPeriodSeconds: number;
  retentionDays: number;
  /** Delete a batch's originals from _processed when it's committed or discarded. */
  deleteOriginalsOnClose: boolean;
  /** Batch images matched at once in the background (1 – the server's logical processors). */
  matchWorkers: number;
  folders: ScanFolderConfigDto[];
}

export interface ScanFolderStatusDto {
  game: string;
  exists: boolean;
  writable: boolean;
  lastError?: string | null;
}

export interface ScanFolderSettingsResponse {
  settings: ScanFolderSettingsDto;
  status: ScanFolderStatusDto[];
  /** The server's logical processors, and the matching worker count suggested for them. */
  processorCount: number;
  suggestedMatchWorkers: number;
}

/** One setting to make in the scanner's own software (Settings ▸ Scan ▸ Scanner profiles). */
export interface ScannerSettingLineDto {
  setting: string;
  value: string;
}

/** A scanner the app knows how to read: its scans are normalized into the reference layout before
 * matching. Built-in profiles are read-only; Verified ones are proven on paired sample scans. */
export interface ScannerProfileDto {
  id: string;
  name: string;
  software: string | null;
  builtIn: boolean;
  verified: boolean;
  /** The reference scanner: its scans are used as they are. */
  isReference: boolean;
  settings: ScannerSettingLineDto[];
  /** The scanner-software settings file to import, when there is one. */
  settingsDownloadUrl: string | null;
  calibration: ScannerCalibrationDto;
  /** "Detect from the image": not a scanner, picks one per scan. */
  detect: boolean;
}

/** A per-channel colour curve: output levels at inputs 0, 16 … 240, 255 (17 each). */
export interface ToneCurveDto {
  red: number[];
  green: number[];
  blue: number[];
}

/** How a scanner frames a card. Only `isReference` counts when it's true. */
export interface ScannerCalibrationDto {
  isReference: boolean;
  centerOffsetXMm: number;
  centerOffsetYMm: number;
  stretchX: number;
  stretchY: number;
  defaultDpi: number;
  minCoverage: number;
  maxCoverage: number;
  tone: ToneCurveDto | null;
}

/** A site's own default scanner. */
export interface ScannerSiteDefaultDto {
  siteId: number;
  profileId: string;
}

export interface ScannerProfilesResponse {
  profiles: ScannerProfileDto[];
  defaultProfileId: string;
  siteDefaults: ScannerSiteDefaultDto[];
}

/** Creates or replaces a custom scanner profile (admin). */
export interface ScannerProfileSaveRequest {
  name: string;
  software: string | null;
  calibration: ScannerCalibrationDto;
  settings: ScannerSettingLineDto[];
}

// --- eBay ---

export interface EbayStatusDto {
  connected: boolean;
  configured: boolean;
  missingConfig: string[];
  /** Sign-in runs through the eBay token broker, so Connect returns here on its own. */
  usesBroker: boolean;
}

export interface EbayCategoryOptionDto {
  categoryId: string;
  title: string;
  price?: number | null;
}

export interface EbayListingDraftDto {
  suggestedTitle: string;
  suggestedDescription: string;
  condition: string;
  isFoil: boolean;
  game: string;
  categories: EbayCategoryOptionDto[];
}

export interface EbayListingResultDto {
  lotId: number;
  success: boolean;
  ebayItemId?: string | null;
  error?: string | null;
}

export interface EbaySetupResultDto {
  success: boolean;
  message?: string | null;
}

// --- In-app notifications ---

/** A notification; the SPA words it from `kind` + `args` (`notifications.kinds.*`). */
export interface NotificationDto {
  id: number;
  kind: string;
  args: Record<string, unknown>;
  link?: string | null;
  warning: boolean;
  createdAt: string;
}

export interface NotificationListDto {
  items: NotificationDto[];
  unseen: number;
  seenUpTo: number;
  latestId: number;
}

// --- eBay order sync (issue #308) ---

export interface EbaySyncSettingsDto {
  enabled: boolean;
  pollMinutes: number;
  pushTracking: boolean;
  driftAlerts: boolean;
  driftAlertPercent: number;
  /** This server's public HTTPS address of /api/ebay/notifications; blank = polling only. */
  notificationEndpointUrl?: string | null;
}

export interface EbaySubscriptionDto {
  topicId: string;
  subscriptionId?: string | null;
  error?: string | null;
}

export interface EbayFundsDto {
  total: number;
  available: number;
  processing: number;
  onHold: number;
  currency: string;
  at: string;
}

export interface EbaySyncStatusDto {
  connected: boolean;
  /** Scopes this version needs that the connection lacks (connect again to grant them). */
  missingScopes: string[];
  settings: EbaySyncSettingsDto;
  suggestedEndpointUrl: string;
  notificationsReady: boolean;
  destinationId?: string | null;
  subscriptions: EbaySubscriptionDto[];
  lastOrderSyncAt?: string | null;
  lastFinanceSyncAt?: string | null;
  lastEngagementSyncAt?: string | null;
  lastWebhookAt?: string | null;
  errors: Record<string, string>;
  funds?: EbayFundsDto | null;
  ordersToShip: number;
}

export interface EbaySyncRunResultDto {
  ordersCreated?: number | null;
  ordersUpdated?: number | null;
  ordersCancelled?: number | null;
  newPayouts?: number | null;
  newTransactions?: number | null;
  listingsUpdated?: number | null;
  trackingPushed?: number | null;
  drifting?: number | null;
  errors: Record<string, string>;
}

export interface EbaySubscribeResultDto {
  ok: boolean;
  error?: string | null;
  subscriptions: EbaySubscriptionDto[];
}

export interface EbaySyncLogEntryDto {
  id: number;
  at: string;
  kind: string;
  topic?: string | null;
  ok: boolean;
  message?: string | null;
}

export interface EbayPayoutDto {
  payoutId: string;
  payoutDate?: string | null;
  status: string;
  amount: number;
  currency: string;
  transactionCount: number;
  bankReference?: string | null;
  instrument?: string | null;
  orders: number;
}

export interface EbayPayoutListDto {
  payouts: EbayPayoutDto[];
  funds?: EbayFundsDto | null;
  pendingNet: number;
  pendingOrders: number;
}

export interface EbayPaymentDto {
  method?: string | null;
  referenceId?: string | null;
  date?: string | null;
  amount: number;
  status?: string | null;
}

export interface EbayOrderLineDto {
  lineItemId: string;
  itemId?: string | null;
  sku?: string | null;
  title: string;
  quantity: number;
  lineItemCost: number;
  tax: number;
  collectAndRemitTax: number;
  shipByDate?: string | null;
  fromBestOffer: boolean;
  soldViaAdCampaign: boolean;
  lotId?: number | null;
  unmatchedQuantity: number;
}

/** An OmniCard order's eBay side (the order drawer's eBay section). */
export interface EbayOrderDto {
  ebayOrderId: string;
  buyerUsername?: string | null;
  creationDate: string;
  fulfillmentStatus?: string | null;
  paymentStatus?: string | null;
  cancelState?: string | null;
  currency: string;
  priceSubtotal: number;
  deliveryCost: number;
  priceDiscount: number;
  tax: number;
  collectAndRemitTax: number;
  total: number;
  totalFeeBasisAmount: number;
  totalMarketplaceFee: number;
  totalDueSeller: number;
  refundTotal: number;
  payments: EbayPaymentDto[];
  fulfillmentInstructionsType?: string | null;
  shipByDate?: string | null;
  maxEstimatedDeliveryDate?: string | null;
  shipToName?: string | null;
  shipToAddress?: string | null;
  fromBestOffer: boolean;
  soldViaAdCampaign: boolean;
  netProceeds?: number | null;
  financeFees?: number | null;
  shippingLabelCost?: number | null;
  /** pending (no payout yet), initiated, paid or failed. */
  payoutState: 'pending' | 'initiated' | 'paid' | 'failed';
  payoutId?: string | null;
  payoutDate?: string | null;
  bankReference?: string | null;
  trackingPushedAt?: string | null;
  trackingPushedNumber?: string | null;
  trackingPushError?: string | null;
  canPushTracking: boolean;
  lines: EbayOrderLineDto[];
  viewUrl?: string | null;
  lastSyncedAt: string;
}

export interface EbaySendOfferResultDto {
  offersSent: number;
}

export interface EbaySendOfferBody {
  lotId: number;
  discountPercent: number;
  quantity: number;
  message?: string | null;
  durationDays: number;
}

export interface EbaySellingSettingsDto {
  // Inventory location (editable)
  locationName?: string | null;
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  country?: string | null; // ISO 3166-1 alpha-2, e.g. "US"
  phone?: string | null;
  // Shipping policy (editable)
  freeShipping: boolean;
  shippingCost: number;
  handlingTimeDays: number;
  shippingServiceCode: string;
  // Return policy (editable)
  returnsAccepted: boolean;
  returnWindowDays: number;
  returnShippingPaidBy: 'Buyer' | 'Seller';
  // Setup results (read-only)
  locationProvisioned: boolean;
  fulfillmentPolicyId?: string | null;
  paymentPolicyId?: string | null;
  returnPolicyId?: string | null;
  setupCompletedAt?: string | null;
}

// --- Catalog refresh ---

export interface CatalogJobDto {
  game: string;
  operation: string;
  state: string;
  message: string;
  startedAt: string;
  finishedAt?: string | null;
  /** Started by the automatic update schedule. */
  scheduled?: boolean;
}

/** The automatic catalog update schedule (Settings ▸ Catalog data). Times are "HH:mm" in the server's
 * time zone; days are English day names (Sunday…Saturday); games are game ids. */
export interface CatalogScheduleDto {
  enabled: boolean;
  times: string[];
  days: string[];
  games: string[];
  updateCards: boolean;
  updatePrices: boolean;
  updateSealed: boolean;
}

export interface CatalogScheduleResponse {
  schedule: CatalogScheduleDto;
  /** ISO-8601 UTC; null when the schedule is off or has no slots. */
  nextRunAt?: string | null;
  lastRunStartedAt?: string | null;
  lastRunFinishedAt?: string | null;
  lastRunJobCount: number;
  lastRunFailedCount: number;
  lastRunFailures: string[];
  isRunning: boolean;
  /** The server's time zone display name — the schedule's times are in it. */
  timeZone: string;
  /** Admins only. */
  canEdit: boolean;
}

export interface CatalogStatusDto {
  running?: CatalogJobDto | null;
  recent: CatalogJobDto[];
}

/** A game's catalog language options (Settings ▸ Catalog data). */
/** One catalog set's code (Settings ▸ Catalog data ▸ Set codes). */
export interface CatalogSetCodeDto {
  groupId: number;
  setName: string;
  lang: string;
  /** TCGplayer's code. */
  upstreamCode: string;
  /** The code OmniCard uses. */
  setCode: string;
  source: 'Upstream' | 'Override' | 'Automatic';
  /** Set when an override exists: Active, FixedUpstream (TCGplayer now agrees) or UpstreamChanged. */
  overrideStatus: 'Active' | 'FixedUpstream' | 'UpstreamChanged' | null;
  overrideCode: string | null;
  overrideNote: string | null;
  overrideBy: string | null;
  overrideAt: string | null;
  /** The game's automatic correction, when it has one for this set. */
  automaticCode: string | null;
  cardCount: number;
  /** Other sets with the same code. */
  sharedWith: string[];
}

export interface CatalogSetCodesDto {
  game: string;
  /** False when the game's set codes can't be corrected (its catalog isn't from TCGplayer). */
  supported: boolean;
  sets: CatalogSetCodeDto[];
}

export interface CatalogLanguagesDto {
  game: string;
  /** Languages the game's source can download (English first). */
  downloadable: string[];
  /** Saved download selection (always includes "en"). */
  selected: string[];
  /** Every language an owned copy can be tagged with. */
  cardLanguages: string[];
}

// --- Trades ---

export interface TradeCardDto {
  game: string;
  cardName: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  foil: boolean;
  isOffDatabase: boolean;
  estimatedValue?: number | null;
}

export interface TradeSummaryDto {
  id: number;
  label: string;
  note: string;
  createdAt: string;
  outgoingValue: number;
  receivedValue?: number | null;
  valueDelta?: number | null;
  replacementCount: number;
  hasPhoto: boolean;
  outgoingCards: TradeCardDto[];
}

// Trade builder (in-progress draft session)
export interface TradeSessionItem {
  index: number;
  lotId?: number | null;
  isOffDatabase: boolean;
  game: number;
  cardName: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  foil: boolean;
  estimatedValue?: number | null;
  imageUrl?: string | null;
  tcgPlayerUrl?: string | null;
}

export interface TradeSessionState {
  sessionId: string;
  note: string;
  receivedValue?: number | null;
  outgoingTotal: number;
  items: TradeSessionItem[];
}

export interface TradeSearchResult {
  lotId: number;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  isFoil: boolean;
  condition: string;
  marketPrice?: number | null;
  imageUrl?: string | null;
}

// --- Card lists ---

export interface CardListDto {
  id: number;
  name: string;
  game: string;
  notes?: string | null;
  itemCount: number;
  /** Forced card language (a language code), or null/absent for any language. */
  language?: string | null;
  /** The Moxfield / Archidekt URL the list was imported from ("update from URL" re-fetches it). */
  sourceUrl?: string | null;
}

export interface CardListItemDto {
  id: number;
  gameCardId: string;
  cardName: string;
  setCode?: string | null;
  collectorNumber?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  quantity: number;
  marketPrice?: number | null;
  isUnpriced: boolean;
  /** True when the collection covers at least one copy (`ownedQuantity > 0`). */
  inCollection: boolean;
  /** Best display art (local cache when downloaded, else catalog CDN) for hover previews. */
  imageUri?: string | null;
  /** How many of `quantity` the collection already covers with this exact printing (readable sites). */
  ownedQuantity: number;
  /** The owned copies were already moved by a fulfillment; what's left is to buy. */
  awaitingPurchase: boolean;
  /** An owned copy of another printing, approved to stand in for a card the collection didn't have. */
  isSubstitute: boolean;
  /** Copies of this printing that don't count: in a location ignored for lists, or listed for sale. */
  ignoredQuantity: number;
  /** The printing's catalog language; only set when the list forces a language and the game's catalog serves
   * other languages. Differs from the list's language when the card wasn't printed (or downloaded) in it. */
  language?: string | null;
}

/** Which part of a list an export covers: every card, the copies still to buy, or the copies already owned. */
export type ListExportScope = 'all' | 'buy' | 'owned';
export type ListExportFormat = 'text' | 'csv';

/** One difference between a list and a fresh fetch of its deck URL. Applying it sets the printing's
 * quantity on the list to `newQuantity` (0 removes it). */
export interface ListUpdateRowDto {
  kind: 'Add' | 'Remove' | 'Change';
  gameCardId: string;
  cardName: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  rarity?: string | null;
  imageUri?: string | null;
  isFoil: boolean;
  oldQuantity: number;
  newQuantity: number;
  price?: number | null;
  /** A removal of a card that wasn't imported from a URL (added by hand or as a stand-in). */
  handAdded: boolean;
  /** For an added card: copies the collection already covers. */
  ownedQuantity: number;
}

export interface ListUpdatePreviewDto {
  deckName: string;
  url: string;
  rows: ListUpdateRowDto[];
  unchangedCount: number;
  unresolvedNames: string[];
}

/** An owned copy of another printing that could stand in for a missing list card. */
export interface ListSubstituteCandidateDto {
  lotId: number;
  gameCardId: string;
  cardName: string;
  setCode?: string | null;
  collectorNumber?: string | null;
  isFoil: boolean;
  language: string;
  condition: string;
  locationName: string;
  page?: number | null;
  slot?: number | null;
  section?: string | null;
  available: number;
  suggested: number;
  imageUri?: string | null;
  /** Set when this copy is shown for information only: its location is ignored for lists, or it's listed for sale. */
  ignoredReason?: 'Location' | 'Listed' | null;
}

export interface ListItemSubstitutesDto {
  itemId: number;
  cardName: string;
  setCode?: string | null;
  collectorNumber?: string | null;
  isFoil: boolean;
  missing: number;
  candidates: ListSubstituteCandidateDto[];
}

export interface ListSubstitutionDto {
  itemId: number;
  lotId: number;
  quantity: number;
}

/** One-click list fulfillment: either location may be omitted to do only that half. */
export interface FulfillListRequest {
  moveToContainerId?: number | null;
  addToContainerId?: number | null;
  condition: string;
}

export interface FulfillListResultDto {
  moved: number;
  added: number;
  remaining: number;
  listDeleted: boolean;
  /** New cards the tag rules tagged. */
  ruleTagged?: number;
}

/** Add a single catalog card ("a wholly new card") to a list. Records a frozen printing only — it never
 * creates a lot or touches the collection. */
export interface AddListItemRequest {
  gameCardId: string;
  name: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  rarity?: string | null;
  imageUri?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  quantity: number;
}

export interface ImportListResultDto {
  listId: number;
  listName: string;
  listCreated: boolean;
  addedCount: number;
  unresolvedNames: string[];
}

// --- Order detail / lines ---

export interface OrderLineDto {
  id: number;
  lotId?: number | null;
  name: string;
  set?: string | null;
  condition?: string | null;
  isFoil: boolean;
  quantity: number;
  unitSalePrice: number;
  /** The copies already left inventory (the order shipped before): the line can't be removed. */
  stockOut?: boolean;
  /** Counter sales: the line's discount (its own + its share of the cart discount) and whether it was taxed. */
  discount?: number;
  /** Copies of this line that came back. */
  returned?: number;
  taxable?: boolean;
}

export interface OrderDetailDto {
  order: OrderDto;
  lines: OrderLineDto[];
  /** How a counter sale was paid. */
  payments?: OrderPaymentDto[];
  /** Copies that came back, oldest first. */
  returns?: OrderReturnDto[];
}

// --- Returns, refunds and voids ---

export interface ReturnLinePreviewDto {
  orderLineId: number;
  name: string;
  set?: string | null;
  condition?: string | null;
  isFoil: boolean;
  language?: string | null;
  sold: number;
  returned: number;
  /** Copies that can still come back (0 with notReturnable saying why). */
  returnable: number;
  /** The default refund (tax and discounts included) for 1, 2, … returnable copies. */
  refundSteps: number[];
  /** Where the copies go back by default (null = nowhere known). */
  locationId?: number | null;
  locationName?: string | null;
  notReturnable?: string | null;
  /** An ad-hoc item: refunded, never put back into stock. */
  refundOnly?: boolean;
  /** The tax in each of refundSteps. */
  taxSteps?: number[];
}

export interface ReturnPreviewDto {
  orderId: number;
  lines: ReturnLinePreviewDto[];
  /** What can still be refunded (paid less refunds); null when the order has no payments on record. */
  maxRefund?: number | null;
  canVoid: boolean;
  canRefund: boolean;
  /** Money back (or a void) on this counter sale needs a manager's approval at this register. */
  refundNeedsApproval?: boolean;
  /** The customer's store credit; null for the walk-in customer (no credit refunds). */
  customerCredit?: number | null;
  /** The most that can go back as reward points, and the points the order was paid with (0 = none). */
  pointsCredit?: number;
  pointsRedeemed?: number;
  /** The tax on everything not returned yet: money that stays on an order paid partly with points. */
  taxKept?: number;
  payments: OrderPaymentDto[];
}

export interface ReturnLineRequest {
  orderLineId: number;
  quantity: number;
  restock: boolean;
  locationId?: number | null;
}

export interface ReturnRequest {
  lines: ReturnLineRequest[];
  refunds: CounterPaymentRequest[];
  reason?: string | null;
}

export interface OrderReturnLineDto {
  orderLineId: number;
  name: string;
  quantity: number;
  refund: number;
  restocked: boolean;
  locationName?: string | null;
}

export interface OrderReturnDto {
  id: number;
  createdAt: string;
  createdByName: string;
  reason?: string | null;
  refundTotal: number;
  isVoid: boolean;
  lines: OrderReturnLineDto[];
  refunds: OrderPaymentDto[];
}

// --- Counter checkout (Sales ▸ Counter) ---

export type PaymentTender = 'Cash' | 'Card' | 'Check' | 'StoreCredit' | 'GiftCard' | 'RewardPoints' | 'Other';

export interface OrderPaymentDto {
  id: number;
  tender: PaymentTender;
  amount: number;
  tendered?: number | null;
  reference?: string | null;
  createdAt: string;
  createdByName: string;
  /** A refund (negative) names its return. */
  returnId?: number | null;
  /** A void (negative) names the payment it took back. */
  reversesPaymentId?: number | null;
  /** Reward points used (negative: given back). */
  pointsRedeemed?: number | null;
  /** When this payment was voided, and by whom. */
  voidedAt?: string | null;
  voidedByName?: string | null;
}

export type OrderPaymentStatus = 'Unpaid' | 'PartiallyPaid' | 'Paid';

/** A copy the counter can ring up: its free copies, shelf price and where it is kept. */
export interface CounterStockDto {
  lotId: number;
  category: string;
  name: string;
  setName: string;
  setCode: string;
  collectorNumber?: string | null;
  condition?: string | null;
  language?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  available: number;
  price: number;
  marketPrice?: number | null;
  /** Set when the copy is listed (Manual/TcgPlayer/Ebay): selling it here ends the listing. */
  listingChannel?: string | null;
  locationName?: string | null;
  section?: string | null;
  page?: number | null;
  slot?: number | null;
}

/** A department the register can ring an ad-hoc item under. */
export interface CounterDepartmentDto {
  id: number;
  systemKey?: string | null;
  name: string;
  /** Its own tax rate (null = the site's, 0 = exempt). */
  taxRatePercent?: number | null;
}

export interface CounterAdHocRequest {
  departmentId: number;
  unitPrice: number;
  quantity?: number;
  note?: string | null;
}

/** A scanned barcode matched exactly (card label or UPC): every copy it names, and the one to ring up. */
export interface CounterBarcodeResultDto {
  code: string;
  lotId?: number | null;
  matches: CounterStockDto[];
}

export interface CounterLineDto {
  id: number;
  lotId?: number | null;
  /** Single, a sealed category, or GiftCard. */
  category: string;
  name: string;
  set?: string | null;
  condition?: string | null;
  language?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  quantity: number;
  unitPrice: number;
  priceOverridden: boolean;
  discount: number;
  cartShare: number;
  net: number;
  taxable: boolean;
  available: number;
  locationName?: string | null;
  section?: string | null;
  page?: number | null;
  slot?: number | null;
  giftCardCode?: string | null;
  /** The copy had no shelf price: anyone who sells may price it. */
  unpriced?: boolean;
  /** The department the line sells under. */
  department?: string | null;
  /** Its tax rate in percent: the department's, else the site's; 0 when untaxed. */
  taxRatePercent?: number;
  tax?: number;
  /** An ad-hoc item (category "AdHoc"): a department and a typed price, no stock; anyone who sells may reprice it. */
  adHoc?: boolean;
  /** An event's entry fee: one seat for the ticket's customer. Taking it off gives the seat up. */
  eventEntry?: boolean;
}

/** The tax at one rate on a sale. */
export interface CounterTaxGroupDto {
  ratePercent: number;
  taxable: number;
  tax: number;
}

export interface CounterCartDto {
  id: number;
  siteId: number;
  status: string;
  customerId: number;
  customerName: string;
  walkIn: boolean;
  customerCredit?: number | null;
  customerTaxExempt: boolean;
  taxExempt: boolean;
  cartDiscountPercent?: number | null;
  cartDiscountAmount: number;
  lines: CounterLineDto[];
  subtotal: number;
  lineDiscounts: number;
  cartDiscount: number;
  taxableAmount: number;
  tax: number;
  taxRate: number;
  taxLabel: string;
  pricesIncludeTax: boolean;
  total: number;
  note?: string | null;
  cashierName?: string | null;
  createdAt: string;
  completedAt?: string | null;
  /** The tax per rate, lowest first (several when departments have their own rates). */
  taxGroups?: CounterTaxGroupDto[];
  /** The customer's reward points on this sale; null for the walk-in or without a reward program. */
  rewards?: RewardPreviewDto | null;
  /** Goes up with every change; sent back with the next one, which is refused when another register came first. */
  revision: number;
  parkedAt?: string | null;
  /** Every payment so far, oldest first (a tab is paid over several visits). */
  payments: OrderPaymentDto[];
  paid: number;
  /** What's still to pay, reward points on the ticket not counted. */
  balanceDue: number;
  paymentStatus: OrderPaymentStatus;
  /** Paid beyond the total (items were taken off since); `overpaidPoints` of it goes back as points. */
  overpaid: number;
  overpaidPoints: number;
}

export interface CounterPartialPaymentRequest {
  tender: PaymentTender;
  amount: number;
  /** Cash handed over, when it's more than the amount (the rest is change). */
  tendered?: number | null;
  reference?: string | null;
}

export interface CounterPaymentResultDto {
  cart: CounterCartDto;
  paymentId: number;
  change: number;
}

export interface CounterCompleteRequest {
  expectedTotal: number;
  /** What the ticket was shown as already paid. */
  paidBefore: number;
  /** What its reward points were shown to pay. */
  pointsCredit: number;
  payments: CounterPaymentRequest[];
}

export interface CounterDraftDto {
  id: number;
  createdAt: string;
  customerName: string;
  walkIn: boolean;
  items: number;
  total: number;
  note?: string | null;
  cashierName?: string | null;
  parkedAt?: string | null;
  paid: number;
  balanceDue: number;
  paymentStatus: OrderPaymentStatus;
}

export interface CounterLineUpdateRequest {
  quantity?: number;
  unitPrice?: number;
  discount?: number;
  taxable?: boolean;
}

export interface CounterCartUpdateRequest {
  discountPercent?: number | null;
  discountAmount?: number | null;
  taxExempt?: boolean;
  note?: string | null;
}

export interface CounterPaymentRequest {
  tender: PaymentTender;
  amount: number;
  reference?: string | null;
}

export interface CounterCompleteResultDto {
  orderId: number;
  total: number;
  paid: number;
  change: number;
  customerCredit?: number | null;
  /** Reward points: what the sale earned, the customer's points now, and the level it took them to (if it did). */
  pointsEarned?: number | null;
  pointsBalance?: number | null;
  newLevel?: string | null;
}

export interface GiftCardEntryDto {
  createdAt: string;
  amount: number;
  reason: string;
  createdByName: string;
  orderId?: number | null;
}

export interface GiftCardDto {
  id: number;
  code: string;
  balance: number;
  disabled: boolean;
  createdAt: string;
  entries: GiftCardEntryDto[];
}

export interface CounterSiteTaxDto {
  siteId: number;
  siteName: string;
  ratePercent: number;
  label: string;
  pricesIncludeTax: boolean;
  taxSingles: boolean;
  taxSealed: boolean;
  /** The site's counter sells only while the register is open. */
  requireShift: boolean;
}

export interface CounterSettingsDto {
  sites: CounterSiteTaxDto[];
  conditionPricePercents: Record<string, number>;
  /** Minutes without input before a register locks back to the PIN pad (0 = never). */
  idleLockMinutes?: number | null;
  /** Discounts over this percentage of a sale need the right or a manager (null = no limit). */
  discountLimitPercent?: number | null;
}

// --- Saved views (Collection / Location pages) ---

/** Which card list a saved view belongs to. `AllLocations` views are shared (admin-published) only. */
export type SavedViewPage = 'Collection' | 'Location' | 'AllLocations' | 'Listings';

/** The layout a saved view restores. `display` / `groupBy` only apply on Location pages. */
export interface SavedViewStateDto {
  q: string;
  sort: string;
  dir: 'asc' | 'desc';
  pageSize: number;
  stacked: boolean;
  hiddenColumns: string[];
  columnOrder: string[];
  display?: 'table' | 'stacks' | null;
  groupBy?: 'type' | 'tag' | null;
  /** Table row-grouping columns, outermost first (grid field names). Absent on older views. */
  groupColumns?: string[];
}

export interface SavedViewDto {
  id: number;
  name: string;
  page: SavedViewPage;
  containerId?: number | null;
  /** A game id, "all" (the All Games selection) or null (any game). */
  game?: string | null;
  /** Published by an administrator for everyone; read-only unless `canEdit`. */
  shared: boolean;
  canEdit: boolean;
  isMyDefault: boolean;
  isEveryoneDefault: boolean;
  state: SavedViewStateDto;
}

export interface SavedViewListDto {
  views: SavedViewDto[];
  /** The view the page opens with; null = the built-in layout. */
  defaultViewId?: number | null;
}

export interface CreateSavedViewRequest {
  name: string;
  page: SavedViewPage;
  containerId?: number | null;
  game?: string | null;
  shared: boolean;
  state: SavedViewStateDto;
}

// ---- Tag rules (Settings ▸ Tag rules) ----

/** An admin-defined auto-tagging rule: cards of `game` matching `query` get every tag in `tags`.
 * Additive only — rules never remove tags. */
export interface TagRuleDto {
  id: number;
  name: string;
  game: string;
  query: string;
  tags: string[];
  enabled: boolean;
  updatedAt: string;
}

export interface TagRuleInput {
  name: string;
  game: string;
  query: string;
  tags: string[];
  enabled: boolean;
}

export interface TagRuleValidationDto {
  errors: string[];
}

export interface TagRulePreviewCardDto {
  id: number;
  name: string;
  setCode: string;
  collectorNumber: string;
  location: string | null;
  condition: string;
  isFoil: boolean;
  missingTags: string[];
}

/** `matchCount` owned cards match; `changeCount` of them lack at least one of the rule's tags. */
export interface TagRulePreviewDto {
  matchCount: number;
  changeCount: number;
  sample: TagRulePreviewCardDto[];
  errors: string[];
}

export interface TagRuleRunResultDto {
  cardsTagged: number;
}

/** One unsaved scanned card to check against the tag rules; `key` is echoed back. */
export interface ScanTagRuleItem {
  key: string;
  gameCardId: string;
  name: string;
  setCode: string;
  collectorNumber: string;
  rarity: string;
  condition: string;
  language?: string | null;
  isFoil: boolean;
  foilType?: string | null;
  /** The scan's tags (only scan validation looks at them). */
  tags?: string[];
}

export interface ScanTagRuleResultDto {
  key: string;
  tags: string[];
}

/** A saved scan validation rule: a named search query for one game, shared by everyone who scans. */
export interface ScanValidationRuleDto {
  id: number;
  game: string;
  name: string;
  query: string;
  updatedAt: string;
}

/** The scanned cards that don't match a validation query; `errors` (invalid query) ⇒ nothing checked. */
export interface ScanValidationResultDto {
  failedKeys: string[];
  errors: string[];
}

// ---- Labels ----

/** A label template: the sheet layout (millimetres) and the pdfme design JSON of one label. The label
 * size is derived from the sheet. */
export interface LabelTemplateDto {
  id: number;
  name: string;
  pageWidthMm: number;
  pageHeightMm: number;
  marginTopMm: number;
  marginRightMm: number;
  marginBottomMm: number;
  marginLeftMm: number;
  columns: number;
  rows: number;
  columnGapMm: number;
  rowGapMm: number;
  labelWidthMm: number;
  labelHeightMm: number;
  design: string;
  updatedAt: string;
}

export type LabelTemplateInput = Omit<LabelTemplateDto, 'id' | 'labelWidthMm' | 'labelHeightMm' | 'updatedAt'>;

/** The cards to label: `lotIds` (in that order), or every card in `containerId` (narrowed by game + search). */
export interface LabelDataRequest {
  lotIds?: number[];
  containerId?: number;
  game?: string;
  q?: string;
}

/** The printable facts of one owned card — what a label's fields are filled from. */
export interface LabelCardDto {
  id: number;
  game: string;
  gameName: string;
  name: string;
  setCode: string;
  setName: string;
  collectorNumber: string;
  rarity: string;
  condition: string;
  language: string;
  finish: string;
  quantity: number;
  marketPrice: number;
  tcgPlayerUrl: string;
  tcgPlayerId: number | null;
  location: string | null;
}

export interface LabelDataDto {
  cards: LabelCardDto[];
  truncated: boolean;
}

// --- Customer kiosk (/kiosk) ---

export interface KioskSessionItemDto {
  key: string;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  condition: string;
  language: string;
  isFoil: boolean;
  imageUri?: string | null;
  quantity: number;
  /** Null when prices are hidden. */
  unitPrice?: number | null;
  /** The other site these copies are at; null when they're at this kiosk's own site. */
  siteName?: string | null;
}

export interface KioskSessionDto {
  id: number;
  customerName: string;
  status: string;
  items: KioskSessionItemDto[];
  totalQuantity: number;
  totalPrice?: number | null;
}

export interface KioskStatusDto {
  enrolled: boolean;
  deviceName?: string | null;
  enabled: boolean;
  hasLocations: boolean;
  showPrices: boolean;
  showBuyList: boolean;
  /** Slabs are on show, in a list of their own. */
  showSlabs: boolean;
  idleTimeoutMinutes: number;
  welcomeMessage?: string | null;
  /** The site this kiosk stands in (only set when there are several sites). */
  siteName?: string | null;
  /** Customers here may also search other sites' kiosk locations. */
  canSearchOtherSites: boolean;
  session?: KioskSessionDto | null;
  /** Customers can sign in to their account here, and whether one is now. */
  customerAccounts: boolean;
  customerSignedIn: boolean;
  /** New customers can make their own account here. */
  customerSignUp: boolean;
  /** Customers on file can set or reset their PIN with an emailed code. */
  pinByEmail: boolean;
}

/** A customer's own account, as they see it at the kiosk. */
export interface KioskCustomerAccountDto {
  name: string;
  /** Mostly hidden, e.g. a•••@example.com. */
  contactEmail: string | null;
  contactPhone: string | null;
  /** Null while the store runs no reward program. */
  rewards?: { level?: RewardLevelRefDto | null; points: number; next?: RewardProgressDto | null } | null;
  storeCreditBalance: number;
  /** The last changes, newest first. */
  storeCreditHistory: KioskStoreCreditEntryDto[];
  address: KioskAddressDto;
  canEditAddress: boolean;
  buyListActive: number;
  buyListMax: number;
  /** Copies waiting at the counter for them. */
  onHold: number;
  timeoutSeconds: number;
}

export interface KioskStoreCreditEntryDto {
  type: StoreCreditType;
  amount: number;
  balanceAfter: number;
  at: string;
  /** The order's number, if it was one. */
  order?: string | null;
}

export interface KioskAddressDto {
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  country?: string | null;
}

export interface KioskCatalogCardDto {
  game: string;
  cardId: string;
  name: string;
  setCode: string;
  setName: string;
  number: string;
  rarity: string;
  imageUri?: string | null;
}

export interface KioskWantRequest {
  matchSpecificity: CustomerBuyListMatchSpecificity;
  finish: CustomerBuyListFinish;
  minCondition?: string | null;
  maxPrice?: number | null;
  desiredQuantity: number;
  note?: string | null;
}

/** A card on the customer's buy list. `Matched`: a copy came in and staff are checking it; `OnHold`: it's waiting. */
export interface KioskWantDto extends KioskWantRequest {
  id: number;
  game: string;
  gameName: string;
  name: string;
  setCode?: string | null;
  setName?: string | null;
  number?: string | null;
  imageUri?: string | null;
  fulfilledQuantity: number;
  onHoldQuantity: number;
  status: 'Active' | 'Matched' | 'OnHold' | 'Expired' | 'Fulfilled';
  /** On an add: it was on the list already, so its quantity went up instead. */
  merged: boolean;
}

export type BuyListPriority = 'Normal' | 'High' | 'Grail';

/** One Buy List entry. `foil`: true = foil only, false = non-foil only, null = either. */
export interface BuyListEntryDto {
  id: number;
  game: string;
  /** The site whose want list it's on; null = the global list. */
  siteId?: number | null;
  siteName?: string | null;
  name: string;
  gameCardId: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  imageUri?: string | null;
  /** Only the printing above matches, rather than any printing of the card. */
  pinPrinting: boolean;
  foil?: boolean | null;
  /** Graded copies (slabs) count too. */
  includeSlabs: boolean;
  wantedQuantity: number;
  acquiredQuantity: number;
  priority: BuyListPriority;
  note?: string | null;
  /** Copies in the collection this user can see that match an active entry. */
  ownedCopies: number;
  createdAt: string;
  /** On a create: the card was already listed, so its wanted quantity went up instead. */
  merged?: boolean;
}

export interface BuyListEntryCreateRequest {
  game: string;
  /** The site whose want list it goes on; null = the global list. */
  siteId?: number | null;
  name: string;
  gameCardId: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  imageUri?: string | null;
  pinPrinting: boolean;
  foil?: boolean | null;
  /** Graded copies (slabs) count too. */
  includeSlabs: boolean;
  wantedQuantity: number;
  priority: BuyListPriority;
  note?: string | null;
}

export interface BuyListEntryUpdateRequest {
  /** The site whose want list it's on; null = the global list. */
  siteId?: number | null;
  pinPrinting: boolean;
  foil?: boolean | null;
  /** Graded copies (slabs) count too. */
  includeSlabs: boolean;
  wantedQuantity: number;
  priority: BuyListPriority;
  note?: string | null;
}

export interface BuyListPageDto {
  items: BuyListEntryDto[];
  activeCount: number;
  fulfilledCount: number;
  setAsideLocationId?: number | null;
  setAsideLocationName?: string | null;
}

/** Why a card is flagged: the best matching entry and the copies wanted across every match. */
export interface BuyListHitDto {
  entryId: number;
  priority: BuyListPriority;
  wantedQuantity: number;
  /** Staff only: never sent to customers. */
  note?: string | null;
  setAsideLocationName?: string | null;
  /** The best matching entry's site; null = the global list. */
  siteName?: string | null;
}

export interface ScanBuyListResultDto {
  key: string;
  hit: BuyListHitDto;
}

/** What a commit did with the Buy List. */
export interface BuyListCommitResultDto {
  matchedCopies: number;
  setAsideCopies: number;
  setAsideLocations: string[];
  /** Copies left with the rest because the user can't write to the set-aside location's site. */
  notSetAside: number;
}

/** A Buy List card as customers see it: no quantities, prices or notes. */
export interface KioskBuyListEntryDto {
  game: string;
  gameName: string;
  name: string;
  /** Filled only when a specific printing is wanted. */
  setName?: string | null;
  setCode?: string | null;
  imageUri?: string | null;
  foil?: boolean | null;
  priority: BuyListPriority;
}

export interface KioskGameDto {
  id: string;
  displayName: string;
  cardCount: number;
}

export interface KioskCardDto {
  key: string;
  /** The other site these copies are at; null when they're at this kiosk's own site. */
  siteName?: string | null;
  game: string;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  rarity: string;
  condition: string;
  language: string;
  isFoil: boolean;
  foilType?: string | null;
  imageUri?: string | null;
  price?: number | null;
  available: number;
  inMyList: number;
}

export interface KioskSubmitResultDto {
  sessionId: number;
  customerName: string;
  itemCount: number;
}

export interface KioskQueueLineDto {
  holdId: number;
  lotId: number;
  name: string;
  setName: string;
  setCode: string;
  number: string;
  condition: string;
  language: string;
  isFoil: boolean;
  imageUri?: string | null;
  quantity: number;
  unitPrice: number;
  locationId?: number | null;
  locationName?: string | null;
  page?: number | null;
  slot?: number | null;
  section?: string | null;
  /** The site the copy is in. */
  siteId: number;
  siteName?: string | null;
}

export interface KioskQueueEntryDto {
  id: number;
  customerName: string;
  status: 'Browsing' | 'Queued' | 'Picking' | string;
  deviceName?: string | null;
  /** The site of the kiosk the list came from (where its order is made). */
  siteId: number;
  siteName?: string | null;
  /** Whether you can work this list (write access to its kiosk's site). */
  canWrite: boolean;
  createdAt: string;
  submittedAt?: string | null;
  lastActivityAt: string;
  claimedByName?: string | null;
  lines: KioskQueueLineDto[];
  totalQuantity: number;
  totalPrice: number;
}

export interface KioskQueueCountDto {
  queued: number;
  browsing: number;
}

export interface KioskCreateOrderResultDto {
  orderId: number;
  customerId: number;
}

/** The store's mail server. The password never comes back, only whether one is saved. */
export interface EmailSettingsDto {
  host?: string | null;
  port: number;
  useTls: boolean;
  username?: string | null;
  fromAddress?: string | null;
  fromName?: string | null;
  hasPassword: boolean;
  configured: boolean;
}

export interface KioskSettingsDto {
  enabled: boolean;
  locationIds: number[];
  idleTimeoutMinutes: number;
  showPrices: boolean;
  showBuyList: boolean;
  /** Customers may also browse slabs, on the kiosk and the public page. */
  showSlabs: boolean;
  /** Customers can sign in to their account at a kiosk with a PIN; how long before it signs them out, and what they may do. */
  customerAccounts: boolean;
  /** New customers can make their own account at a kiosk. */
  allowSignUp: boolean;
  customerTimeoutSeconds: number;
  allowAddressEdit: boolean;
  maxActiveBuyListItems: number;
  welcomeMessage?: string | null;
  /** Anyone may browse the same locations, read-only, at /browse without signing in. */
  publicBrowsing: boolean;
  publicTitle?: string | null;
  publicMessage?: string | null;
}

/** What one game's cards can be filtered by (kiosk and public browsing page). A set's `name` is the filter value. */
export interface BrowseFiltersDto {
  sets: { name: string; code: string }[];
  conditions: string[];
  rarities: string[];
}

// --- Public browsing page (/browse) ---

export interface PublicBrowseInfoDto {
  title?: string | null;
  message?: string | null;
  showPrices: boolean;
  showSlabs: boolean;
}

export interface PublicGameDto {
  id: string;
  name: string;
}

export interface PublicCardDto {
  id: string;
  name: string;
  game: string;
  setCode: string;
  setName: string;
  collectorNumber: string;
  rarity: string;
  condition: string;
  language: string;
  isFoil: boolean;
  foilType?: string | null;
  availableQuantity: number;
  /** Null when the store hides prices or has none for the card. */
  displayPrice?: number | null;
  imageUrl?: string | null;
  /** The store the copies are at, when there is more than one. */
  publicLocationName?: string | null;
}

export interface KioskDeviceDto {
  id: number;
  name: string;
  createdAt: string;
  createdBy?: string | null;
  lastSeenAt?: string | null;
  revoked: boolean;
  siteId: number;
  siteName?: string | null;
  /** Its customers may also search other sites' kiosk locations. */
  searchOtherSites: boolean;
}

// --- Intake (buying singles over the counter) ---

export type IntakePriceBasis = 'Market' | 'Low';
export type IntakePayout = 'Cash' | 'Trade';
export type IntakeBulkMode = 'FlatRate' | 'Exclude';
export type IntakeRoundingScope = 'PerCard' | 'Total';

/** What the seller sees on a quote's customer view (offer totals always show). */
export interface IntakeCustomerViewDto {
  showCardImages: boolean;
  showCardDetails: boolean;
  showCardPrices: boolean;
  showCardOffers: boolean;
  showMarketTotal: boolean;
}

export interface IntakeSettingsDto {
  cashPercent: number;
  tradePercent: number;
  /** Percentages for copies still wanted on the Buy List; null = the regular percentage. */
  buyListCashPercent?: number | null;
  buyListTradePercent?: number | null;
  /** Percent of the price paid per condition code (NM, LP, MP, HP, DMG). */
  conditionPercents: Record<string, number>;
  bulkThreshold: number;
  bulkMode: IntakeBulkMode;
  bulkRate: number;
  /** Offers round down to a multiple of this (0 = whole cents). */
  roundingStep: number;
  roundingScope: IntakeRoundingScope;
  /** The intake location of `siteId` (each site has its own). */
  locationId?: number | null;
  /** Read-only: the intake location's name. */
  locationName?: string | null;
  /** The site `locationId` belongs to; on save, the site whose intake location is set. */
  siteId?: number | null;
  customerView: IntakeCustomerViewDto;
}

export interface IntakeQuoteLineRequest {
  item: ScanCommitItem;
  /** Staff-entered per-copy price replacing the catalog's. */
  manualPrice?: number | null;
  /** null/omitted = the default (bulk under the Exclude rule starts excluded). */
  excluded?: boolean | null;
  payout: IntakePayout;
}

export interface IntakeQuoteLineDto {
  marketPrice?: number | null;
  lowPrice?: number | null;
  basePrice?: number | null;
  isManualPrice: boolean;
  usedMarketFallback: boolean;
  conditionPercent: number;
  isBulk: boolean;
  excluded: boolean;
  needsPrice: boolean;
  /** Per copy, averaged when only some copies get the Buy List rate. */
  cashUnit: number;
  tradeUnit: number;
  /** The Buy List entry this card matches. Staff only: the customer view never shows it. */
  buyList?: BuyListHitDto | null;
  /** Copies on this line still wanted on the Buy List. */
  buyListCopies: number;
}

export interface IntakeQuoteDto {
  lines: IntakeQuoteLineDto[];
  cardCount: number;
  marketTotal: number;
  cashOffer: number;
  tradeOffer: number;
  cashPaid: number;
  tradePaid: number;
  cashPercent: number;
  tradePercent: number;
  /** Cash and trade pay the same percentage — show one offer. */
  singleOffer: boolean;
  /** Some included copy pays the Buy List rate, so the offers aren't a flat percentage. */
  buyListRateApplied: boolean;
  needsPrices: boolean;
}

export interface IntakeAcceptRequest {
  priceBasis: IntakePriceBasis;
  lines: IntakeQuoteLineRequest[];
  customerId?: number | null;
  note?: string | null;
  expectedCashPaid: number;
  expectedTradePaid: number;
  /** The site buying: the cards go to its intake location. */
  siteId?: number;
}

export interface IntakeAcceptResultDto {
  intakeId: number;
  cardCount: number;
  cashPaid: number;
  tradePaid: number;
  customerCreditBalance?: number | null;
  buyList?: BuyListCommitResultDto | null;
  /** The seller (null = an anonymous cash buy). */
  customerId?: number | null;
  customerHolds?: CustomerHoldDto[] | null;
}

export interface IntakeSummaryDto {
  id: number;
  createdAt: string;
  createdByName: string;
  customerId?: number | null;
  customerName?: string | null;
  priceBasis: IntakePriceBasis;
  locationName: string;
  siteId: number;
  siteName?: string | null;
  cardCount: number;
  marketTotal: number;
  cashPaid: number;
  tradePaid: number;
}

export interface IntakeLineDto {
  id: number;
  game: string;
  gameCardId: string;
  name: string;
  setCode: string;
  setName: string;
  collectorNumber: string;
  isFoil: boolean;
  foilType?: string | null;
  condition: string;
  language?: string | null;
  quantity: number;
  marketPrice?: number | null;
  lowPrice?: number | null;
  basePrice: number;
  isManualPrice: boolean;
  conditionPercent: number;
  isBulk: boolean;
  payout: IntakePayout;
  unitPaid: number;
  lotId?: number | null;
  onBuyList: boolean;
  setAsideLocationName?: string | null;
}

export interface IntakeDetailDto {
  summary: IntakeSummaryDto;
  cashPercent: number;
  tradePercent: number;
  locationId: number;
  note?: string | null;
  lines: IntakeLineDto[];
  settings?: IntakeSettingsDto | null;
}

export interface IntakePageDto {
  items: IntakeSummaryDto[];
  total: number;
}

export type StoreCreditType = 'TradeInBuylist' | 'ReturnRefund' | 'ManualAdjustment' | 'OrderRedemption' | 'OrderVoidReversal' | 'EventPrize';

export interface StoreCreditEntryDto {
  id: number;
  type: StoreCreditType;
  amount: number;
  balanceAfter: number;
  createdAt: string;
  createdByName: string;
  reason: string;
  intakeId?: number | null;
  /** The sale (or order payment) the entry was spent on or given back from. */
  orderId?: number | null;
}

export interface StoreCreditDto {
  balance: number;
  /** One page, newest first. */
  entries: StoreCreditEntryDto[];
  /** Entries on every page. */
  total: number;
}

export interface StoreCreditQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  type?: StoreCreditType | '';
}

/** One game's catalog: `setCount` 0 = no card data downloaded yet. */
export interface CatalogGameSummaryDto {
  game: string;
  displayName: string;
  setCount: number;
  sealedProductCount: number;
}

/** One OmniCard Personal backup. `kind`: Manual, Daily, or Safety (before a database update or a restore). */
export interface BackupDto {
  name: string;
  createdUtc: string;
  sizeBytes: number;
  kind: 'Manual' | 'Daily' | 'Safety';
}

export interface BackupListDto {
  backups: BackupDto[];
  lastDailyUtc?: string | null;
  folder: string;
}

/** How far a transfer file being written or imported has got (`step`: checking, database, files,
 * corrections, settings, done; `fraction` 0..1). */
export interface TransferProgressDto {
  step: string;
  fraction: number;
}

export interface TransferFileDto {
  name: string;
  createdUtc: string;
  sizeBytes: number;
}

/** Personal ▸ Move to OmniCard Server. `state`: Idle, Running, Done, Failed. */
export interface TransferExportStatusDto {
  state: 'Idle' | 'Running' | 'Done' | 'Failed';
  progress?: TransferProgressDto | null;
  error?: string | null;
  files: TransferFileDto[];
  folder: string;
}

export interface TransferImportStartRequest {
  fileName: string;
  size: number;
}

export interface TransferTableResultDto {
  table: string;
  expected: number;
  copied: number;
  skipped: boolean;
}

export interface TransferImportReportDto {
  appVersion: string;
  machineName: string;
  createdUtc: string;
  tables: TransferTableResultDto[];
  filesCopied: number;
  filesKept: number;
  settingsWritten: string[];
  settingsKept: string[];
  corrections: Record<string, number>;
  games: string[];
  warnings: string[];
}

export interface TransferImportDto {
  id: string;
  fileName: string;
  size: number;
  received: number;
  state: 'Receiving' | 'Importing' | 'Done' | 'Failed';
  progress?: TransferProgressDto | null;
  error?: string | null;
  createdUtc: string;
  report?: TransferImportReportDto | null;
}

/** Server ▸ Import from OmniCard Personal: whether this server can take a transfer file and the latest import. */
export interface TransferImportStatusDto {
  canImport: boolean;
  blocking: string[];
  maxBytes: number;
  chunkSize: number;
  latest?: TransferImportDto | null;
}

// ── Price history (Phase 2c) ──

/** One step of a price series: a price holds until the next point. */
export interface PricePointDto {
  date: string; // yyyy-MM-dd
  market: number | null;
  low: number | null;
}

export interface PriceHistoryDto {
  kind: 'Single' | 'Sealed';
  game: string;
  itemId: string;
  foil: boolean;
  points: PricePointDto[];
  current: PricePointDto | null;
}

/** A held item whose market price moved over the window. */
export interface PriceMoverDto {
  kind: 'Single' | 'Sealed';
  game: string;
  itemId: string;
  foil: boolean;
  productId: number;
  name: string;
  setCode: string | null;
  setName: string | null;
  collectorNumber: string | null;
  imageUri: string | null;
  oldPrice: number;
  oldDate: string;
  newPrice: number;
  newDate: string;
  changePercent: number;
  copies: number;
  listedCopies: number;
  listedPrice: number | null;
}

export interface PriceMoversParams {
  game?: string | null;
  days?: number;
  minPercent?: number;
  minPrice?: number;
  direction?: 'Both' | 'Up' | 'Down';
  /** Bulk cards: every mover, hide cards bulk before and after, or only cards that left bulk. */
  bulk?: 'All' | 'Hide' | 'Left';
  limit?: number;
  siteId?: number | null;
}

// ---- Bulk pricing ----

export type BulkFinish = 'NonFoil' | 'Foil' | 'FoilType';

/** A bulk pricing rule: cards of `game` (null = every game without its own rule) in `finish` priced under
 * `threshold` (or unpriced) count `price` per `perCards` cards. */
export interface BulkPricingRuleDto {
  game: string | null;
  finish: BulkFinish;
  foilType?: string | null;
  threshold: number;
  price: number;
  perCards: number;
  /** One card's share (read-only). */
  unitValue?: number;
}

export interface BulkPricingDto {
  rules: BulkPricingRuleDto[];
}

// ---- Pricing rules + reprice (Phase 2b) ----

export type PricingTarget = 'Singles' | 'Sealed';
export type PriceBase = 'Market' | 'Low' | 'HigherOfMarketAndLow' | 'LowerOfMarketAndLow';
export type PriceRounding = 'None' | 'Cents99' | 'Cents49And99' | 'Quarter' | 'WholeDollar';

/** A pricing rule. `conditionPercents` null = the counter's table. */
export interface PricingRuleDto {
  id: number;
  game: string;
  siteId?: number | null;
  siteName?: string | null;
  position: number;
  name: string;
  query: string;
  applies: PricingTarget;
  base: PriceBase;
  percent: number;
  floor?: number | null;
  ceiling?: number | null;
  rounding: PriceRounding;
  conditionPercents?: Record<string, number> | null;
  foilPercent?: number | null;
  enabled: boolean;
  updatedAt: string;
}

export interface PricingRuleInput {
  game: string;
  siteId?: number | null;
  name: string;
  query: string;
  applies: PricingTarget;
  base: PriceBase;
  percent: number;
  floor?: number | null;
  ceiling?: number | null;
  rounding: PriceRounding;
  conditionPercents?: Record<string, number> | null;
  foilPercent?: number | null;
  enabled: boolean;
}

export interface PricingRuleSampleDto {
  name: string;
  setCode?: string | null;
  number?: string | null;
  condition?: string | null;
  foil: boolean;
  market?: number | null;
  low?: number | null;
  price?: number | null;
}

export interface PricingRulePreviewDto {
  errors: string[];
  matchCount: number;
  sample: PricingRuleSampleDto[];
}

export interface PricingSettingsDto {
  autoRepriceSiteIds: number[];
  autoRepriceSealed: boolean;
  maxChangePercent: number;
}

export interface RepriceRequest {
  game?: string | null;
  siteId?: number | null;
  listings: boolean;
  products: boolean;
  channels?: string[] | null;
  includeLocked: boolean;
}

/** One price a reprice would change. `kind` 'listing' (id = listing id) or 'product' (id = product id, its shelf
 * price). `changePercent` is a fraction. `manual`: a TCGplayer listing, typed in on TCGplayer by hand. */
export interface RepriceCandidateDto {
  kind: 'listing' | 'product';
  id: number;
  lotId?: number | null;
  productId: number;
  game: string;
  name: string;
  setCode?: string | null;
  number?: string | null;
  condition?: string | null;
  language?: string | null;
  foil: boolean;
  channel?: string | null;
  siteName?: string | null;
  quantity: number;
  oldPrice: number;
  newPrice: number;
  changePercent: number;
  market?: number | null;
  low?: number | null;
  ruleId: number;
  ruleName: string;
  baseUsed: PriceBase;
  locked: boolean;
  manual: boolean;
  imageUri?: string | null;
}

export interface RepricePreviewDto {
  changes: RepriceCandidateDto[];
  unchanged: number;
  noRule: number;
  noPrice: number;
  locked: number;
  auctions: number;
}

export interface RepriceApplyItem {
  kind: 'listing' | 'product';
  id: number;
  oldPrice: number;
  newPrice: number;
}

/** One line of an applied reprice; `outcome` 'changed', 'manual' (type it in on TCGplayer) or 'failed'. */
export interface RepriceRunLineDto {
  kind: 'listing' | 'product';
  id: number;
  name: string;
  setCode?: string | null;
  number?: string | null;
  condition?: string | null;
  foil: boolean;
  channel?: string | null;
  quantity: number;
  oldPrice: number;
  newPrice: number;
  outcome: 'changed' | 'manual' | 'failed';
  error?: string | null;
  ruleName?: string | null;
}

export interface RepriceRunDto {
  id: number;
  at: string;
  userName?: string | null;
  automatic: boolean;
  changed: number;
  failed: number;
  manualUpdates: number;
  lines: RepriceRunLineDto[];
}

// ── Reports ──────────────────────────────────────────────────────────────────────────────────────────

export type ReportPeriod = 'day' | 'week' | 'month' | 'total';
export type ReportBreakdown = 'channel' | 'site' | 'game' | 'category' | 'cashier' | 'department';

export interface SalesReportRequest {
  from: string;
  to: string;
  period: ReportPeriod;
  breakdown: ReportBreakdown | null;
  siteId: number | null;
}

/** Money before tax: netSales = gross − discounts − returns; marginPercent is a fraction. */
export interface SalesReportRowDto {
  period: string | null;
  key: string | null;
  orders: number;
  items: number;
  gross: number;
  discounts: number;
  returns: number;
  netSales: number;
  tax: number;
  shipping: number;
  fees: number;
  shippingCost: number;
  cost: number;
  margin: number;
  marginPercent: number | null;
  profit: number;
  giftCardsSold: number;
  shrinkage: number;
}

export interface TenderReportRowDto {
  tender: string;
  payments: number;
  taken: number;
  refunded: number;
  net: number;
}

export interface SalesReportDto {
  rows: SalesReportRowDto[];
  totals: SalesReportRowDto;
  tenders: TenderReportRowDto[];
}

export type DepartmentReportStatus = 'all' | 'active' | 'archived';

/** One department's sales, before tax. departmentId/name null = no department (or, on totals, every one);
 *  share is a fraction of all net sales in the report. */
export interface DepartmentReportRowDto {
  departmentId: number | null;
  name: string | null;
  isActive: boolean;
  transactions: number;
  units: number;
  gross: number;
  discounts: number;
  returns: number;
  netSales: number;
  tax: number;
  share: number | null;
}

export interface DepartmentReportDto {
  rows: DepartmentReportRowDto[];
  totals: DepartmentReportRowDto;
}

export interface AgingRowDto {
  game: string;
  bucket: number;
  copies: number;
  cost: number;
  market: number;
}

export interface AgingItemDto {
  lotId: number;
  game: string;
  category: string;
  name: string;
  setCode: string | null;
  number: string | null;
  condition: string | null;
  foil: boolean;
  location: string | null;
  siteName: string | null;
  acquired: string;
  days: number;
  copies: number;
  unitCost: number | null;
  unitMarket: number | null;
}

export interface AgingReportDto {
  rows: AgingRowDto[];
  oldest: AgingItemDto[];
}

export type PickReportStatus = 'Open' | 'PartiallyVerified' | 'Completed';
export type PickLineOutcome = 'Pending' | 'Moved' | 'Confirmed' | 'Skipped';
/** Where a pick line's copies are now: still in the place printed, somewhere else, or no longer in stock. */
export type PickLineState = 'atSource' | 'moved' | 'gone';
export type PickVerifyAction = 'move' | 'confirm' | 'skip';

export interface PickReportSummaryDto {
  id: number;
  code: string;
  status: PickReportStatus;
  createdAt: string;
  createdByName: string;
  siteName: string | null;
  lines: number;
  copies: number;
  verified: number;
  completedAt: string | null;
}

export interface PickReportLineDto {
  id: number;
  position: number;
  lotId: number;
  productId: number;
  category: string;
  game: string;
  productName: string;
  setCode: string | null;
  collectorNumber: string | null;
  condition: string | null;
  foil: boolean;
  quantity: number;
  daysAging: number;
  sourceLocationId: number | null;
  sourceLocationName: string | null;
  sourceSection: string | null;
  sourcePage: number | null;
  sourceSlot: number | null;
  sourceSiteName: string | null;
  state: PickLineState;
  currentLocationId: number | null;
  currentLocationName: string | null;
  currentSection: string | null;
  currentQuantity: number;
  outcome: PickLineOutcome;
  isVerified: boolean;
  destinationLocationId: number | null;
  destinationLocationName: string | null;
  destinationSection: string | null;
  movedQuantity: number | null;
  verifiedAt: string | null;
  verifiedByName: string | null;
  canWrite: boolean;
}

export interface PickReportDto {
  id: number;
  code: string;
  status: PickReportStatus;
  createdAt: string;
  createdByName: string;
  siteName: string | null;
  note: string | null;
  completedAt: string | null;
  lines: PickReportLineDto[];
}

export interface SealedStockRowDto {
  productId: number;
  game: string;
  name: string;
  setCode: string | null;
  category: string;
  siteName: string | null;
  copies: number;
  cost: number;
  shelfPrice: number | null;
  market: number | null;
  sold30: number;
  lastSold: string | null;
}

// ── Register shifts (Sales ▸ Counter) ─────────────────────────────────────────

export interface RegisterShiftDto {
  id: number;
  siteId: number;
  siteName: string;
  openedAt: string;
  openedByName: string;
  openingFloat: number;
  closedAt: string | null;
  closedByName: string | null;
  countedCash: number | null;
  /** Null for a cashier while the shift is open (the drawer is counted blind). */
  expectedCash: number | null;
  /** Counted − expected, once closed. */
  overShort: number | null;
  notes: string | null;
  sales: number;
}

export type CashMovementType = 'PaidIn' | 'Payout' | 'Drop';

export interface CashMovementDto {
  id: number;
  type: CashMovementType;
  amount: number;
  reason: string | null;
  createdAt: string;
  createdByName: string;
}

export interface ShiftTenderDto {
  tender: string;
  count: number;
  taken: number;
  refunded: number;
  net: number;
}

export interface RegisterShiftReportDto {
  shift: RegisterShiftDto;
  items: number;
  gross: number;
  discounts: number;
  returns: number;
  netSales: number;
  tax: number;
  giftCardsSold: number;
  tenders: ShiftTenderDto[];
  movements: CashMovementDto[];
  cashSales: number | null;
  cashRefunds: number | null;
  paidIn: number;
  paidOut: number;
  expectedCash: number | null;
}

// ── Purchasing (suppliers, purchase orders, receiving, reorder points) ────────────────────────────────

export type PurchaseOrderStatus = 'Draft' | 'Ordered' | 'PartlyReceived' | 'Received' | 'Cancelled';

export interface SupplierDto {
  id: number;
  name: string;
  contactName?: string | null;
  email?: string | null;
  phone?: string | null;
  accountNumber?: string | null;
  notes?: string | null;
  /** Draft, ordered and partly received orders from this supplier. */
  openOrders: number;
}

export interface SupplierRequest {
  name: string;
  contactName?: string | null;
  email?: string | null;
  phone?: string | null;
  accountNumber?: string | null;
  notes?: string | null;
}

/** A purchase order in the list. `total` = subtotal + shipping + fees. Dates are ISO-8601 UTC. */
export interface PurchaseOrderSummaryDto {
  id: number;
  siteId: number;
  siteName: string;
  supplierId: number;
  supplierName: string;
  status: PurchaseOrderStatus;
  reference?: string | null;
  createdAt: string;
  orderedAt?: string | null;
  expectedAt?: string | null;
  receivedAt?: string | null;
  lines: number;
  quantityOrdered: number;
  quantityReceived: number;
  subtotal: number;
  total: number;
}

export interface PurchaseOrderLineDto {
  id: number;
  productId: number;
  name: string;
  setCode?: string | null;
  upc?: string | null;
  game?: string | null;
  category?: string | null;
  imageUri?: string | null;
  quantityOrdered: number;
  quantityReceived: number;
  unitCost: number;
  /** Unit cost with the order's shipping and fees shared in by value: what received copies cost. */
  landedUnitCost: number;
  /** False when the product was deleted after it was ordered. */
  productExists: boolean;
  /** The department (LocationDepartment) its copies are in; null when the product was deleted. */
  department?: string | null;
}

export interface PurchaseReceiptDto {
  id: number;
  lineId: number;
  name: string;
  quantity: number;
  landedUnitCost: number;
  lotId?: number | null;
  locationId?: number | null;
  locationName?: string | null;
  receivedAt: string;
  receivedByName: string;
}

export interface PurchaseOrderDto {
  id: number;
  siteId: number;
  siteName: string;
  supplierId: number;
  supplierName: string;
  status: PurchaseOrderStatus;
  reference?: string | null;
  createdAt: string;
  createdByName: string;
  orderedAt?: string | null;
  expectedAt?: string | null;
  receivedAt?: string | null;
  receivingLocationId?: number | null;
  receivingLocationName?: string | null;
  shipping: number;
  fees: number;
  notes?: string | null;
  subtotal: number;
  total: number;
  lines: PurchaseOrderLineDto[];
  receipts: PurchaseReceiptDto[];
  /** The user may change this order (it's at a site they can write to). */
  canWrite: boolean;
}

export interface PurchaseOrderFields {
  supplierId: number;
  receivingLocationId?: number | null;
  reference?: string | null;
  /** ISO-8601 date. */
  expectedAt?: string | null;
  shipping: number;
  fees: number;
  notes?: string | null;
}

export interface PurchaseReceiveRequest {
  lineId?: number | null;
  upc?: string | null;
  quantity: number;
  locationId?: number | null;
  allowOver: boolean;
}

export interface PurchaseReceiveResultDto {
  order: PurchaseOrderDto;
  receipt: PurchaseReceiptDto;
  /** Copies of this delivery set aside for customers' pre-orders. */
  preOrders?: PreOrderAllocationDto[];
}

export interface ReorderPointDto {
  siteId: number;
  siteName: string;
  /** Null = no reorder point at this site. */
  reorderAt?: number | null;
  orderUpTo?: number | null;
  supplierId?: number | null;
  supplierName?: string | null;
  onHand: number;
  onOrder: number;
}

export interface LowStockRowDto {
  productId: number;
  name: string;
  setCode?: string | null;
  game: string;
  category: string;
  imageUri?: string | null;
  siteId: number;
  siteName: string;
  onHand: number;
  onOrder: number;
  reorderAt: number;
  orderUpTo: number;
  /** Order up to − (on hand − pre-ordered) − on order (never below 0). */
  suggested: number;
  /** Copies promised to open pre-orders: they don't count as on hand for low stock. */
  preOrdered?: number;
  supplierId?: number | null;
  supplierName?: string | null;
  lastUnitCost?: number | null;
}

export interface PurchasableProductDto {
  id: number;
  name: string;
  setCode?: string | null;
  game: string;
  category: string;
  upc?: string | null;
  imageUri?: string | null;
  lastUnitCost?: number | null;
}

export interface ReorderResultDto {
  orderIds: number[];
  lines: number;
  /** Products left out for having no supplier. */
  noSupplier: string[];
}

// --- Pre-orders (Sales ▸ Pre-orders) ---

export type PreOrderStatus = 'Waiting' | 'PartlyReady' | 'Ready' | 'PickedUp' | 'Cancelled';

export interface PreOrderSummaryDto {
  id: number;
  siteId: number;
  siteName: string;
  customerId: number;
  customerName: string;
  customerPhone?: string | null;
  customerEmail?: string | null;
  bookedAt: string;
  status: PreOrderStatus;
  /** "Booster Box ×2, Bundle ×1". */
  items: string;
  quantity: number;
  setAside: number;
  /** Before tax. */
  total: number;
  paid: number;
  customerToldAt?: string | null;
  completedAt?: string | null;
  notes?: string | null;
}

export interface PreOrderPlaceDto {
  lotId: number;
  quantity: number;
  locationName?: string | null;
  section?: string | null;
}

export interface PreOrderItemDto {
  productId: number;
  name: string;
  setCode?: string | null;
  game?: string | null;
  category?: string | null;
  imageUri?: string | null;
  quantity: number;
  unitPrice: number;
  setAside: number;
  waiting: number;
  places: PreOrderPlaceDto[];
  onOrder: number;
  expectedAt?: string | null;
}

export interface PreOrderPickUpDto {
  items: number;
  subtotal: number;
  tax: number;
  total: number;
  due: number;
  /** Paid beyond this pickup, moving on with the rest. */
  movesOn: number;
  /** Paid beyond this pickup with nothing left waiting: given back. */
  givesBack: number;
  partial: boolean;
}

export interface PreOrderDto {
  id: number;
  siteId: number;
  siteName: string;
  customerId: number;
  customerName: string;
  customerPhone?: string | null;
  customerEmail?: string | null;
  customerCredit?: number | null;
  bookedAt: string;
  status: PreOrderStatus;
  items: PreOrderItemDto[];
  subtotal: number;
  tax: number;
  total: number;
  taxLabel: string;
  pricesIncludeTax: boolean;
  taxExempt: boolean;
  paid: number;
  /** How much more deposit can be taken (the price before tax less what's paid). */
  depositLeft: number;
  payments: OrderPaymentDto[];
  pickUp?: PreOrderPickUpDto | null;
  customerToldAt?: string | null;
  createdAt: string;
  completedAt?: string | null;
  notes?: string | null;
  canWrite: boolean;
  /** The customer's reward points on the pickup; null without a reward program. */
  rewards?: RewardPreviewDto | null;
}

export interface PreOrderableProductDto {
  id: number;
  name: string;
  setCode?: string | null;
  game: string;
  category: string;
  upc?: string | null;
  imageUri?: string | null;
  shelfPrice?: number | null;
}

export interface PreOrderItemRequest {
  productId: number;
  quantity: number;
  unitPrice?: number | null;
}

export interface PreOrderCreateRequest {
  siteId?: number;
  customerId: number;
  items: PreOrderItemRequest[];
  notes?: string | null;
}

export interface PreOrderPickUpResultDto {
  orderId: number;
  total: number;
  paid: number;
  change: number;
  givenBack: number;
  customerCredit?: number | null;
  restOrderId?: number | null;
  pointsEarned?: number | null;
  pointsBalance?: number | null;
  newLevel?: string | null;
}

export interface PreOrderAllocationDto {
  orderId: number;
  customerName: string;
  productId: number;
  productName: string;
  quantity: number;
}

export interface PreOrderProductDto {
  productId: number;
  name: string;
  setCode?: string | null;
  game: string;
  imageUri?: string | null;
  siteId: number;
  siteName: string;
  preOrders: number;
  preOrdered: number;
  setAside: number;
  waiting: number;
  freeOnHand: number;
  onOrder: number;
  expectedAt?: string | null;
  short: number;
}

// --- Open product + remove from inventory ---

/** A lot that can be opened (or have copies removed). Only `free` copies can: not on an order, pre-order or kiosk
 * hold (`reserved`), not listed for sale (`listed`). */
export interface OpenableLotDto {
  lotId: number;
  quantity: number;
  free: number;
  unitCost?: number | null;
  locationId?: number | null;
  locationName?: string | null;
  section?: string | null;
  siteId: number;
  siteName?: string | null;
  listed: number;
  reserved: number;
}

export type OpeningOutputKind = 'Product' | 'Cards';
export type OpeningSplit = 'Even' | 'ByValue';

/** One row of what a product holds, per opened copy. */
export interface ProductContentsRowDto {
  kind: OpeningOutputKind;
  productId?: number | null;
  name?: string | null;
  setCode?: string | null;
  category?: string | null;
  marketPrice?: number | null;
  quantity: number;
  game?: string | null;
}

export interface OpenProductDto {
  product: ProductDto;
  lots: OpenableLotDto[];
  contents: ProductContentsRowDto[];
}

/** One row of what came out (totals, not per opened copy). */
export interface OpenProductRowRequest {
  kind: OpeningOutputKind;
  productId?: number | null;
  quantity: number;
  locationId?: number | null;
  lane?: string | null;
  valueEach?: number | null;
}

export interface OpenProductRequest {
  lotId: number;
  quantity: number;
  /** Used only when the lot has no cost (0 = free). */
  unitCost?: number | null;
  split: OpeningSplit;
  rows: OpenProductRowRequest[];
  rememberContents: boolean;
  note?: string | null;
}

export interface OpeningOutputDto {
  kind: OpeningOutputKind;
  productId?: number | null;
  name: string;
  quantity: number;
  unitCost: number;
  lotId?: number | null;
  locationName?: string | null;
  section?: string | null;
}

export interface OpeningDto {
  id: number;
  productId: number;
  productName: string;
  quantity: number;
  unitCost: number;
  totalCost: number;
  split: OpeningSplit;
  siteId: number;
  siteName?: string | null;
  openedAt: string;
  openedByName: string;
  note?: string | null;
  undoneAt?: string | null;
  undoneByName?: string | null;
  outputs: OpeningOutputDto[];
  /** Loose cards to scan, and what one cost. */
  cards: number;
  cardUnitCost?: number | null;
  canUndo: boolean;
  contentsSaved: boolean;
}

export type WriteOffReason =
  | 'Gift'
  | 'Giveaway'
  | 'Damaged'
  | 'Lost'
  | 'Stolen'
  | 'PersonalUse'
  | 'OpenedNotKept'
  | 'Other';
/** The write-off reasons that are shrinkage (theft, loss, damage). */
export type ShrinkageReason = 'Stolen' | 'Lost' | 'Damaged';

// Stock transfers between sites (OmniCard Server)
export type StockTransferStatus = 'Draft' | 'Requested' | 'InTransit' | 'Received' | 'ReceivedWithDiscrepancy' | 'Cancelled';

/** A site one end of a transfer can be, with the user's rights there. */
export interface TransferSiteDto {
  id: number;
  name: string;
  canRead: boolean;
  canWrite: boolean;
}

export interface StockTransferSummaryDto {
  id: number;
  transferNumber: string;
  fromSiteId: number;
  fromSiteName: string;
  toSiteId: number;
  toSiteName: string;
  status: StockTransferStatus;
  /** The receiving site asked for it. */
  isRequest: boolean;
  carrierOrCourier?: string | null;
  trackingNumber?: string | null;
  createdAt: string;
  createdByName: string;
  dispatchedAt?: string | null;
  dispatchedByName?: string | null;
  receivedAt?: string | null;
  receivedByName?: string | null;
  cancelledAt?: string | null;
  cancelledByName?: string | null;
  lines: number;
  copies: number;
}

export interface StockTransferDto extends StockTransferSummaryDto {
  notes?: string | null;
  cancelReason?: string | null;
  /** Sent back with each change; a stale one is refused (409). */
  revision: number;
  /** What the user's sites allow; their permissions still apply. */
  canEdit: boolean;
  canDispatch: boolean;
  canReceive: boolean;
  canCancel: boolean;
  items: StockTransferItemDto[];
  /** Copies of a cancelled transfer that came back without a location. */
  unplaced: number;
  customerHolds?: CustomerHoldDto[] | null;
  preOrders?: PreOrderAllocationDto[] | null;
}

export interface StockTransferItemDto {
  id: number;
  itemType: 'Card' | 'InventoryProduct';
  productId: number;
  productName: string;
  category: string;
  game?: string | null;
  setCode?: string | null;
  collectorNumber?: string | null;
  foil: boolean;
  condition?: string | null;
  language?: string | null;
  slabLabel?: string | null;
  code?: string | null;
  /** What a location must take to receive it. */
  department: string;
  sourceLotId: number;
  fromLocation?: string | null;
  quantityRequested: number;
  quantityDispatched: number;
  quantityReceived: number;
  /** Copies that could go now, listed ones included; null once dispatched. */
  available?: number | null;
  listed?: number | null;
  unitCost?: number | null;
  acquiredDate?: string | null;
  toLocationId?: number | null;
  toLocationName?: string | null;
  toSection?: string | null;
  destinationLotId?: number | null;
  /** None, ShortShipped, DamagedInTransit or FoundExtra. */
  discrepancyReason: string;
  discrepancyNotes?: string | null;
  writeOffId?: number | null;
}

/** Stock that can go on a transfer. `available` counts the `listed` copies but not those on orders or holds. */
export interface TransferStockDto {
  lotId: number;
  productId: number;
  name: string;
  setCode?: string | null;
  collectorNumber?: string | null;
  foil: boolean;
  condition?: string | null;
  language?: string | null;
  slabLabel?: string | null;
  category: string;
  game?: string | null;
  siteId: number;
  location?: string | null;
  quantity: number;
  available: number;
  listed: number;
  unitCost?: number | null;
}

export interface StockTransferUpdateRequest {
  revision: number;
  carrierOrCourier: string | null;
  trackingNumber: string | null;
  notes: string | null;
  items: { lotId: number; quantity: number }[];
}

export interface StockTransferCreateRequest extends Omit<StockTransferUpdateRequest, 'revision'> {
  fromSiteId: number;
  toSiteId: number;
  isRequest: boolean;
}

export interface StockTransferDispatchRequest {
  revision: number;
  lines: { itemId: number; quantity: number }[];
  carrierOrCourier: string | null;
  trackingNumber: string | null;
  endListings: boolean;
}

export interface StockTransferReceiveRequest {
  revision: number;
  lines: {
    itemId: number;
    quantity: number;
    locationId: number | null;
    section?: string | null;
    reason: string | null;
    notes: string | null;
  }[];
  /** Puts everything into stock; otherwise the counts are only saved. */
  complete: boolean;
}

/** Copies on their way between two sites. */
export interface InTransitItemDto {
  transferId: number;
  transferNumber: string;
  productId: number;
  name: string;
  isCard: boolean;
  game?: string | null;
  quantity: number;
  fromSiteName: string;
  toSiteName: string;
}

export interface WriteOffTargetDto {
  lotId: number;
  productId: number;
  name: string;
  setCode?: string | null;
  category: string;
  game: string;
  quantity: number;
  free: number;
  unitCost?: number | null;
  unitMarket?: number | null;
  siteId: number;
  locationName?: string | null;
}

export interface WriteOffRequest {
  lotId: number;
  quantity: number;
  reason: WriteOffReason;
  customerId?: number | null;
  recipientName?: string | null;
  note?: string | null;
  /** When it happened (ISO, UTC); null = now. */
  occurredAt?: string | null;
}

export interface WriteOffBatchRequest {
  lines: { lotId: number; quantity: number }[];
  reason: WriteOffReason;
  customerId?: number | null;
  recipientName?: string | null;
  note?: string | null;
  occurredAt?: string | null;
}

/** Reports ▸ Customer purchases: the search (see the server's CustomerPurchaseRequest). */
export type CustomerPurchaseStatus = 'active' | 'sold' | 'open' | 'cancelled' | 'all';
export type CustomerPurchaseSort = 'date' | 'customer' | 'product' | 'quantity' | 'price' | 'total' | 'order';
export type CustomerPurchaseKind = 'Single' | 'Sealed' | 'AdHoc' | 'GiftCard' | 'Imported' | 'Other';

export interface CustomerPurchaseQuery {
  customer?: string;
  customerId?: number;
  product?: string;
  from?: string;
  to?: string;
  status?: CustomerPurchaseStatus;
  siteId?: number;
  page: number;
  pageSize: number;
  sort?: CustomerPurchaseSort;
  dir?: 'asc' | 'desc';
}

/** One order line a customer bought; an imported order with no lines is one row with no lineId (kind Imported). */
export interface CustomerPurchaseRowDto {
  lineId?: number | null;
  orderId: number;
  orderNumber?: string | null;
  orderDate: string;
  status: string;
  isPreOrder: boolean;
  voided: boolean;
  channel: string;
  customerId: number;
  customerName?: string | null;
  customerEmail?: string | null;
  isWalkIn: boolean;
  productName?: string | null;
  setName?: string | null;
  condition?: string | null;
  foil: boolean;
  foilType?: string | null;
  language?: string | null;
  kind: CustomerPurchaseKind;
  quantity: number;
  returnedQuantity: number;
  unitPrice: number;
  lineTotal: number;
  siteId: number;
  siteName?: string | null;
}

export interface CustomerPurchaseReportDto {
  rows: CustomerPurchaseRowDto[];
  page: number;
  pageSize: number;
  summary: { lines: number; orders: number; customers: number; quantity: number; returned: number; total: number };
  customerName?: string | null;
}

export interface WriteOffDto {
  id: number;
  createdAt: string;
  reason: WriteOffReason;
  productId: number;
  productName: string;
  category: string;
  game: string;
  lotId?: number | null;
  quantity: number;
  unitCost?: number | null;
  totalCost: number;
  unitMarket?: number | null;
  totalMarket: number;
  customerId?: number | null;
  recipientName?: string | null;
  note?: string | null;
  siteId: number;
  siteName?: string | null;
  createdByName: string;
  /** When it happened (reports count it then); createdAt is when it was recorded. */
  occurredAt: string;
  setCode?: string | null;
  locationName?: string | null;
  isShrinkage: boolean;
  /** The copies had no cost (or $0), so the loss shows as $0. */
  missingCost: boolean;
  voidedAt?: string | null;
  voidedByName?: string | null;
  voidReason?: string | null;
}

export type ShrinkagePeriod = 'day' | 'week' | 'month';
export type ShrinkageItemType = 'all' | 'card' | 'sealed';

// ── Accounting (Settings ▸ Accounting, Reports ▸ Accounting export and Sales tax; OmniCard Server only) ──
export type AccountingAccountType = 'Asset' | 'Liability' | 'Revenue' | 'ContraRevenue' | 'Expense';
export interface AccountingAccountDto {
  account: string;
  type: AccountingAccountType;
  defaultName: string;
  basis: string;
  /** Blank = not mapped. */
  name: string;
  code?: string | null;
  note?: string | null;
}
export interface AccountingDepartmentDto {
  departmentId: number;
  name: string;
  isActive: boolean;
  account: string;
  defaultAccount: string;
}
export interface AccountingChartDto {
  accounts: AccountingAccountDto[];
  departments: AccountingDepartmentDto[];
  departmentTargets: string[];
}
export interface AccountingChartUpdateRequest {
  accounts?: { account: string; name: string; code?: string | null; note?: string | null }[];
  departments?: { departmentId: number; account: string }[];
}
export type AccountingFormat = 'QuickBooks' | 'Xero' | 'Generic';
export type AccountingGranularity = 'Daily' | 'Monthly' | 'Shift';
export interface AccountingJournalQuery {
  from: string;
  to: string;
  siteId?: number;
  granularity: AccountingGranularity;
  format: AccountingFormat;
  unexportedOnly?: boolean;
}
export interface AccountingJournalLineDto {
  account: string;
  accountName: string;
  accountCode?: string | null;
  department?: string | null;
  debit: number;
  credit: number;
}
export interface AccountingJournalEntryDto {
  number: string;
  date: string;
  from: string;
  shiftId?: number | null;
  debits: number;
  credits: number;
  lines: AccountingJournalLineDto[];
}
export interface AccountingExportBatchDto {
  id: number;
  startDate: string;
  endDate: string;
  format: AccountingFormat;
  granularity: AccountingGranularity;
  /** null = every site. */
  sites?: string[] | null;
  totalDebits: number;
  totalCredits: number;
  rowCount: number;
  isReExport: boolean;
  exportedByName: string;
  exportedAt: string;
}
export interface AccountingJournalPreviewDto {
  entries: AccountingJournalEntryDto[];
  totalDebits: number;
  totalCredits: number;
  balanced: boolean;
  rowCount: number;
  /** Accounts it posts to that lack a name (or, for Xero, a code), by their default names. */
  unmapped: string[];
  overlaps: AccountingExportBatchDto[];
  skippedDays: number;
  openShifts: { id: number; siteName: string; openedAt: string; openedByName: string }[];
  partialOrders: number;
  partialPayments: number;
  includesToday: boolean;
}
export interface SalesTaxAmountsDto {
  gross: number;
  discounts: number;
  taxable: number;
  exempt: number;
  taxableRefunds: number;
  exemptRefunds: number;
  netTaxable: number;
  taxCollected: number;
  taxRefunded: number;
  netTax: number;
}
export interface SalesTaxReportDto {
  /** The store's own sales; marketplaces' are only in `marketplaces`. */
  store: SalesTaxAmountsDto;
  /** rate null = untaxed sales. */
  rates: { siteId: number; siteName: string; rate?: number | null; amounts: SalesTaxAmountsDto }[];
  departments: { departmentId?: number | null; name?: string | null; amounts: SalesTaxAmountsDto }[];
  exempt: { reason: 'ExemptSale' | 'NonTaxableItem' | 'ZeroRate' | 'NotCalculated' | 'Shipping'; sales: number; refunds: number; net: number }[];
  marketplaces: { channel: string; orders: number; sales: number; shipping: number; refunds: number; taxRemitted?: number | null }[];
  giftCardsLoaded: number;
}

export interface ShrinkageReportQuery {
  from: string;
  to: string;
  siteId?: number;
  period?: ShrinkagePeriod;
  reason?: ShrinkageReason | null;
  game?: string | null;
  itemType?: ShrinkageItemType;
  location?: string | null;
  includeVoided?: boolean;
}

export interface ShrinkageTotalDto {
  reason?: ShrinkageReason | null;
  records: number;
  units: number;
  cost: number;
  market: number;
  missingCost: number;
}

export interface ShrinkagePeriodDto {
  period: string;
  cost: number;
  units: number;
  byReason: ShrinkageTotalDto[];
}

export interface ShrinkageGroupDto {
  key: string;
  units: number;
  cost: number;
}

export interface ShrinkageReportDto {
  totals: ShrinkageTotalDto;
  byReason: ShrinkageTotalDto[];
  periods: ShrinkagePeriodDto[];
  byGame: ShrinkageGroupDto[];
  byLocation: ShrinkageGroupDto[];
  rows: WriteOffDto[];
  locations: string[];
}

// --- Customer buy lists + holds ---

export type CustomerBuyListMatchSpecificity = 'AnyPrinting' | 'ExactPrinting';
export type CustomerBuyListFinish = 'Any' | 'NonFoil' | 'Foil';
export type CustomerBuyListItemStatus = 'Active' | 'PartiallyMatched' | 'Fulfilled' | 'Cancelled';
export type CustomerHoldStatus = 'PendingHold' | 'OnHold' | 'Contacted' | 'Fulfilled' | 'Released' | 'Cancelled';
export type HoldTimerStart = 'OnHold' | 'OnContacted';

/** One card a customer is looking for; `heldQuantity` = copies held for them now. */
export interface CustomerBuyListItemDto {
  id: number;
  customerId: number;
  customerName: string;
  game: string;
  siteId?: number | null;
  siteName?: string | null;
  name: string;
  gameCardId: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  imageUri?: string | null;
  matchSpecificity: CustomerBuyListMatchSpecificity;
  finish: CustomerBuyListFinish;
  /** Graded copies (slabs) will do too. */
  includeSlabs: boolean;
  minCondition?: string | null;
  maxPrice?: number | null;
  priority: BuyListPriority;
  desiredQuantity: number;
  fulfilledQuantity: number;
  heldQuantity: number;
  status: CustomerBuyListItemStatus;
  notes?: string | null;
  /** What the customer wrote at a kiosk, and whether they added it there themselves. */
  customerNote?: string | null;
  addedAtKiosk: boolean;
  expiresAt?: string | null;
  expired: boolean;
  createdAt: string;
  createdByName?: string | null;
  /** On a create: the customer already asked for this card, so the quantity went up instead. */
  merged?: boolean;
}

export interface CustomerBuyListItemCreateRequest {
  customerId: number;
  game: string;
  siteId?: number | null;
  name: string;
  gameCardId: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  imageUri?: string | null;
  matchSpecificity: CustomerBuyListMatchSpecificity;
  finish: CustomerBuyListFinish;
  /** Graded copies (slabs) will do too. */
  includeSlabs: boolean;
  minCondition?: string | null;
  maxPrice?: number | null;
  priority: BuyListPriority;
  desiredQuantity: number;
  notes?: string | null;
  expiresAt?: string | null;
}

export interface CustomerBuyListItemUpdateRequest {
  siteId?: number | null;
  matchSpecificity: CustomerBuyListMatchSpecificity;
  finish: CustomerBuyListFinish;
  /** Graded copies (slabs) will do too. */
  includeSlabs: boolean;
  minCondition?: string | null;
  maxPrice?: number | null;
  priority: BuyListPriority;
  desiredQuantity: number;
  notes?: string | null;
  expiresAt?: string | null;
  cancelled: boolean;
}

export interface CustomerBuyListBulkRequest {
  customerId: number;
  game: string;
  siteId?: number | null;
  text: string;
  finish: CustomerBuyListFinish;
  /** Graded copies (slabs) will do too. */
  includeSlabs: boolean;
  priority: BuyListPriority;
}

export interface CustomerBuyListBulkResultDto {
  added: number;
  merged: number;
  unresolved: string[];
}

export interface CustomerBuyListPageDto {
  items: CustomerBuyListItemDto[];
  openCount: number;
  closedCount: number;
}

/** Copies held (or flagged to hold) for a customer, with where they are and how to reach the customer. */
export interface CustomerHoldDto {
  id: number;
  itemId: number;
  customerId: number;
  customerName: string;
  customerEmail?: string | null;
  customerPhone?: string | null;
  customerNotes?: string | null;
  game: string;
  lotId: number;
  quantity: number;
  status: CustomerHoldStatus;
  active: boolean;
  expired: boolean;
  expiringSoon: boolean;
  name: string;
  setCode?: string | null;
  setName?: string | null;
  collectorNumber?: string | null;
  condition?: string | null;
  language?: string | null;
  isFoil: boolean;
  imageUri?: string | null;
  siteId?: number | null;
  siteName?: string | null;
  locationId?: number | null;
  locationName?: string | null;
  section?: string | null;
  page?: number | null;
  slot?: number | null;
  unitPrice?: number | null;
  priority: BuyListPriority;
  desiredQuantity: number;
  holdStartedAt?: string | null;
  holdExpiresAt?: string | null;
  expiresSetByHand: boolean;
  contactedAt?: string | null;
  lastContactedAt?: string | null;
  contactCount: number;
  contactNote?: string | null;
  resolvedAt?: string | null;
  resolvedByName?: string | null;
  resolvedNote?: string | null;
  orderId?: number | null;
  createdAt: string;
  canWrite: boolean;
}

export interface CustomerHoldCountDto {
  pending: number;
  expired: number;
  active: number;
}

export interface CustomerBuyListOverviewDto {
  items: CustomerBuyListItemDto[];
  holds: CustomerHoldDto[];
  history: CustomerHoldDto[];
}

/** What a hold action did: the holds acted on, new holds it flagged for the next customer, orders it made. */
export interface CustomerHoldActionResultDto {
  holds: CustomerHoldDto[];
  customerHolds: CustomerHoldDto[];
  orderIds: number[];
}

export interface CustomerHoldStockDto {
  lotId: number;
  name: string;
  setCode?: string | null;
  collectorNumber?: string | null;
  condition?: string | null;
  isFoil: boolean;
  freeCopies: number;
  siteId?: number | null;
  siteName?: string | null;
  locationName?: string | null;
  price?: number | null;
}

export interface CustomerHoldLocationDto {
  siteId: number;
  siteName?: string | null;
  locationId?: number | null;
  locationName?: string | null;
}

export interface CustomerHoldSettingsDto {
  /** null or 0 = holds don't expire. */
  defaultHoldHours?: number | null;
  timerStartsOn: HoldTimerStart;
  autoReleaseExpired: boolean;
  expiringSoonHours: number;
  holdLocations: CustomerHoldLocationDto[];
}

// ── Store events ─────────────────────────────────────────────────────────────────────────────

export type StoreEventType = 'Tournament' | 'PreRelease' | 'SpecialRelease' | 'League' | 'OpenPlay' | 'Other';
export type StoreEventStatus = 'Draft' | 'Published' | 'InProgress' | 'Completed' | 'Cancelled';
export type EventAvailability = 'Unlimited' | 'Open' | 'Waitlist' | 'Full';
export type EventRegistrationStatus = 'PendingPayment' | 'Registered' | 'Waitlisted' | 'CheckedIn' | 'NoShow' | 'Expired' | 'Cancelled';

export interface StoreEventDto {
  id: number;
  siteId: number;
  siteName: string;
  title: string;
  eventType: StoreEventType;
  game?: string | null;
  gameName?: string | null;
  /** UTC. Show it in {@link timeZone}, the store's zone. */
  startsAt: string;
  endsAt: string;
  /** Wall times in the store's zone (`yyyy-MM-ddTHH:mm`): what the editor edits. */
  startsAtLocal: string;
  endsAtLocal: string;
  timeZone: string;
  /** Null = no limit. */
  maxSlots?: number | null;
  enableWaitlist: boolean;
  checkInCutoffMinutes?: number | null;
  checkInClosesAt: string;
  entryFee: number;
  isTaxable: boolean;
  reservationHoldHours: number;
  description?: string | null;
  /** Staff only. */
  prizeSupportNotes?: string | null;
  linkedInventoryProductId?: number | null;
  linkedProductName?: string | null;
  seriesId?: string | null;
  status: StoreEventStatus;
  /** Unpaid seats included. */
  seatsTaken: number;
  pending: number;
  checkedIn: number;
  waitlisted: number;
  spotsLeft?: number | null;
  availability: EventAvailability;
  syncToGoogle: boolean;
  syncState: 'Off' | 'Pending' | 'Synced' | 'Failed';
  lastSyncedAt?: string | null;
  syncError?: string | null;
}

export interface EventRegistrationDto {
  id: number;
  customerId: number;
  customerName: string;
  email?: string | null;
  phone?: string | null;
  playerId?: string | null;
  status: EventRegistrationStatus;
  paymentStatus: 'Free' | 'Unpaid' | 'Paid' | 'Refunded';
  source: 'Staff' | 'Kiosk';
  createdAt: string;
  reservationExpiresAt?: string | null;
  /** The counter ticket (or sale) the entry fee is on. */
  orderId?: number | null;
  checkedInAt?: string | null;
  kitGiven: boolean;
  prizeCredit: number;
  /** The event was cancelled and the fee wasn't given back yet. */
  needsRefund: boolean;
  waitlistPosition?: number | null;
}

export interface StoreEventDetailDto {
  event: StoreEventDto;
  registrations: EventRegistrationDto[];
  /** Players who should have a kit and don't yet. */
  kitsDue: number;
  kitsInStock: number;
  /** Later dates of the same series, still open to change. */
  laterInSeries: number;
  checkInClosed: boolean;
}

export type EventRepeat = 'Weekly' | 'BiWeekly' | 'Monthly';

export interface StoreEventRequest {
  siteId: number;
  title: string;
  eventType: StoreEventType;
  game: string | null;
  startsAtLocal: string;
  endsAtLocal: string;
  maxSlots: number | null;
  enableWaitlist: boolean;
  checkInCutoffMinutes: number | null;
  entryFee: number;
  isTaxable: boolean;
  reservationHoldHours: number;
  description: string | null;
  prizeSupportNotes: string | null;
  linkedInventoryProductId: number | null;
  syncToGoogle: boolean;
  /** New events only, for `count` dates or `until` a day (one of them). */
  recurrence?: { frequency: EventRepeat; count: number | null; until: string | null } | null;
  publish?: boolean;
}

export interface EventActionResultDto {
  count: number;
  detail: StoreEventDetailDto;
}

export interface EventSettingsDto {
  /** Null = the server's zone. */
  timeZoneId: string | null;
  reservationHoldHours: number;
  showOnKiosk: boolean;
  showOnPublicPage: boolean;
  serverTimeZone: string;
  googleConnected: boolean;
}

export interface GoogleCalendarStatusDto {
  clientId?: string | null;
  hasClientSecret: boolean;
  connected: boolean;
  calendarId?: string | null;
  calendarName?: string | null;
  redirectUri: string;
  needsReconnect: boolean;
  pending: number;
  failed: number;
}

export interface GoogleCalendarDto {
  id: string;
  name: string;
  primary: boolean;
}

/** An upcoming event at the kiosk; the `my…` fields are the signed-in customer's own place in it. */
export interface KioskEventDto {
  id: number;
  title: string;
  eventType: StoreEventType;
  gameName?: string | null;
  startsAt: string;
  endsAt: string;
  timeZone: string;
  entryFee: number;
  availability: EventAvailability;
  spotsLeft?: number | null;
  description?: string | null;
  myStatus?: EventRegistrationStatus | null;
  myReservationExpiresAt?: string | null;
  myWaitlistPosition?: number | null;
  myPaid: boolean;
  totalWithTax?: number | null;
  canPayWithCredit: boolean;
  lastPlayerId?: string | null;
}

/** An upcoming event on the public page: nothing about who signed up. */
export interface PublicEventDto {
  title: string;
  eventType: StoreEventType;
  game?: string | null;
  startsAt: string;
  endsAt: string;
  timeZone: string;
  entryFee: number;
  availability: EventAvailability;
  spotsLeft?: number | null;
  description?: string | null;
  publicLocationName?: string | null;
}
