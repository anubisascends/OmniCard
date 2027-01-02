import type {
  EventActionResultDto,
  EventSettingsDto,
  GoogleCalendarDto,
  GoogleCalendarStatusDto,
  StoreEventDetailDto,
  StoreEventDto,
  StoreEventRequest,
  StoreEventStatus,
  ApprovalDto,
  AuditFiltersDto,
  AuditPageDto,
  AuditQuery,
  PinPersonDto,
  RegisterDeviceDto,
  RegisterInfoDto,
  RegisterLockDto,
  SalesReportRequest,
  SalesReportDto,
  DepartmentDto,
  DepartmentReportDto,
  DepartmentReportStatus,
  DepartmentSaveRequest,
  AgingReportDto,
  PickReportDto,
  PickReportSummaryDto,
  PickVerifyAction,
  SealedStockRowDto,
  PricingRuleDto,
  PricingRuleInput,
  PricingRulePreviewDto,
  PricingSettingsDto,
  BulkPricingDto,
  RepriceRequest,
  RepricePreviewDto,
  RepriceApplyItem,
  RepriceRunDto,
  PriceHistoryDto,
  PriceMoverDto,
  PriceMoversParams,
  OrderPaymentDto,
  OrderReturnDto,
  ReturnPreviewDto,
  ReturnRequest,
  CounterAdHocRequest,
  CounterBarcodeResultDto,
  CounterCartDto,
  CounterDepartmentDto,
  CounterCartUpdateRequest,
  CounterCompleteRequest,
  CounterCompleteResultDto,
  CounterPartialPaymentRequest,
  CounterPaymentResultDto,
  CounterDraftDto,
  CounterLineUpdateRequest,
  CounterPaymentRequest,
  CounterSettingsDto,
  CashMovementDto,
  CashMovementType,
  RegisterShiftDto,
  RegisterShiftReportDto,
  CounterStockDto,
  GiftCardDto,
  SealedCatalogProductDto,
  SealedLinkSuggestionDto,
  UpcLookupDto,
  BuyListEntryCreateRequest,
  CatalogSetCodesDto,
  BuyListEntryDto,
  BuyListEntryUpdateRequest,
  BuyListPageDto,
  ScanBuyListResultDto,
  ScanPriceDto,
  ScanPriceKey,
  CollectionResetCountsDto,
  AccountDto,
  ActiveListingDto,
  SellableListingDto,
  AuthStatusDto,
  BinderCardDto,
  BinderStateDto,
  BinderDividerDto,
  CardDto,
  GroupedCardRowDto,
  ComponentDto,
  CsvImportResultDto,
  ImportUrlResultDto,
  LocationImportResultDto,
  AddListItemRequest,
  CardListDto,
  CardListItemDto,
  ListExportFormat,
  ListExportScope,
  CatalogLanguagesDto,
  CatalogScheduleDto,
  BackupDto,
  BackupListDto,
  CatalogGameSummaryDto,
  CatalogScheduleResponse,
  CatalogStatusDto,
  FulfillListRequest,
  FulfillListResultDto,
  ListItemSubstitutesDto,
  ListSubstitutionDto,
  ListUpdatePreviewDto,
  ListUpdateRowDto,
  CustomerDto,
  IntakeAcceptRequest,
  IntakeAcceptResultDto,
  IntakeDetailDto,
  IntakePageDto,
  IntakePriceBasis,
  IntakeQuoteDto,
  IntakeQuoteLineRequest,
  IntakeSettingsDto,
  StoreCreditDto,
  StoreCreditQuery,
  StoreCreditType,
  DashboardDto,
  DashboardDataDto,
  DashboardLayoutDto,
  DashboardSqlSchemaDto,
  CustomReportDto,
  CustomReportExportRequest,
  CustomReportResultDto,
  CustomReportRunRequest,
  CustomReportSaveRequest,
  CustomReportsStateDto,
  DashboardStateDto,
  DashboardWidgetDto,
  DeckBoxNeedsGameDto,
  DeckLegalityDto,
  DeckBoxMissingCardDto,
  DeckSyncApplyRequest,
  DeckSyncPreviewDto,
  DeckSyncResultDto,
  DeckReturnLineDto,
  DeckReturnPreviewDto,
  DeckReturnReportSummaryDto,
  DeckReturnRequest,
  DeckReturnResultDto,
  DeckSyncSourceDto,
  DeckTypeDto,
  DeckTypeUpsertRequest,
  ImportListResultDto,
  EbayListingDraftDto,
  EbayListingResultDto,
  EbaySellingSettingsDto,
  EbaySetupResultDto,
  EbayStatusDto,
  EbayOrderDto,
  EbayPayoutListDto,
  EbaySendOfferBody,
  EbaySendOfferResultDto,
  EbaySubscribeResultDto,
  EbaySyncLogEntryDto,
  EbaySyncRunResultDto,
  EbaySyncSettingsDto,
  EbaySyncStatusDto,
  NotificationListDto,
  InventoryCodeLookupDto,
  InventoryLotDto,
  DecklistCheckDto,
  DecklistCheckRequest,
  GameDto,
  InventoryValuationDto,
  ListingDetailDto,
  ListingSearchBody,
  ListingSearchResultDto,
  LocationSearchMatchDto,
  LocationSummaryDto,
  LocationTypeDto,
  LocationTypeSaveRequest,
  AvailableLocationTypeDto,
  LocationMovementDto,
  LocationMovementPageDto,
  LocationMovementUserDto,
  LocationMovementCandidateDto,
  EditLocationMovementRequest,
  LocationLanesDto,
  LocationProductDto,
  SetLocationLanesRequest,
  MergeLocationsRequest,
  MergeLocationsPreviewDto,
  BulkLocationCardFilterRequest,
  BulkLocationDeletePreviewDto,
  BulkLocationDeleteResultDto,
  LocationBulkResultDto,
  SiteDto,
  SiteGrantDto,
  OrderDetailDto,
  OrderDto,
  OrderImportPreviewDto,
  OrderImportRowDto,
  OrderImportTemplateDto,
  OrderLineDto,
  ShipScanResultDto,
  PagedResult,
  ProductDto,
  SalesSettingsDto,
  ScanBadgeSettingsDto,
  CompanyProfileDto,
  ReceiptConfigDto,
  ReceiptLayoutDto,
  CreateSavedViewRequest,
  SavedViewDto,
  SavedViewListDto,
  SavedViewPage,
  SavedViewStateDto,
  LogoUploadResultDto,
  ScanCommitItem,
  ScanCommitResultDto,
  ScanBatchCommitResultDto,
  ScanBatchDto,
  ScanBatchItemEdit,
  ScanBatchUploadFinishedDto,
  ScanBatchDiagnosticsJobDto,
  ScanBatchDiagnosticsRequest,
  ScanBatchUploadItem,
  ScanBatchUploadStartRequest,
  ScanZipUploadDto,
  TransferExportStatusDto,
  TransferImportDto,
  TransferImportStartRequest,
  TransferImportStatusDto,
  ScanZipUploadLimitsDto,
  ScanZipUploadStartRequest,
  ScanBatchSummaryDto,
  ScanFolderSettingsDto,
  ScanFolderSettingsResponse,
  ScannerProfileDto,
  ScannerProfileSaveRequest,
  ScannerProfilesResponse,
  AuditCommitResultDto,
  ShrinkageReason,
  ScanMatchDto,
  ScanSearchResultDto,
  ScanTagRuleItem,
  ScanTagRuleResultDto,
  ScanValidationResultDto,
  ScanValidationRuleDto,
  LabelTemplateDto,
  LabelTemplateInput,
  LabelDataRequest,
  LabelDataDto,
  SearchSchemaDto,
  SearchContext,
  SearchParseResultDto,
  SavedSearchDto,
  SavedSearchListDto,
  TagRuleDto,
  TagRuleInput,
  TagRulePreviewDto,
  TagRuleRunResultDto,
  TagRuleValidationDto,
  SetChecklistDto,
  SetInfoDto,
  TradeSearchResult,
  TradeSessionState,
  TradeSummaryDto,
  SignInStepDto,
  UserDto,
  RoleDto,
  PermissionCatalogDto,
  WorkflowLaneDto,
  KioskCreateOrderResultDto,
  KioskDeviceDto,
  LowStockRowDto,
  PurchasableProductDto,
  PurchaseOrderDto,
  PurchaseOrderFields,
  PurchaseOrderSummaryDto,
  PurchaseReceiveRequest,
  PurchaseReceiveResultDto,
  ReorderPointDto,
  ReorderResultDto,
  PreOrderSummaryDto,
  PreOrderProductDto,
  PreOrderableProductDto,
  PreOrderDto,
  PreOrderCreateRequest,
  PreOrderAllocationDto,
  PreOrderPickUpResultDto,
  PaymentTender,
  CustomerRewardsDto,
  RewardLevelDto,
  RewardLevelSaveRequest,
  RewardPreviewDto,
  RewardProgramDto,
  RewardProgramSaveRequest,
  RewardStatusDto,
  SupplierDto,
  SupplierRequest,
  KioskQueueCountDto,
  KioskQueueEntryDto,
  KioskSettingsDto,
  EmailSettingsDto,
  OpenProductDto,
  OpenProductRequest,
  OpeningDto,
  InTransitItemDto,
  StockTransferCreateRequest,
  StockTransferDispatchRequest,
  StockTransferDto,
  StockTransferReceiveRequest,
  StockTransferSummaryDto,
  StockTransferUpdateRequest,
  TransferSiteDto,
  TransferStockDto,
  WriteOffTargetDto,
  WriteOffRequest,
  WriteOffBatchRequest,
  WriteOffDto,
  AccountingChartDto,
  AccountingChartUpdateRequest,
  AccountingExportBatchDto,
  AccountingJournalPreviewDto,
  AccountingJournalQuery,
  SalesTaxReportDto,
  ShrinkageReportQuery,
  ShrinkageReportDto,
  CustomerPurchaseQuery,
  CustomerPurchaseReportDto,
  CustomerBuyListBulkRequest,
  CustomerBuyListBulkResultDto,
  CustomerBuyListItemCreateRequest,
  CustomerBuyListItemDto,
  CustomerBuyListItemUpdateRequest,
  CustomerBuyListOverviewDto,
  CustomerBuyListPageDto,
  CustomerHoldActionResultDto,
  CustomerHoldCountDto,
  CustomerHoldDto,
  CustomerHoldSettingsDto,
  CustomerHoldStockDto,
  AddSlabRequest,
  AddSlabResultDto,
  SlabInput,
  SlabSettingsDto,
  CardNexusSettingsDto,
  CardNexusConnectionTestResultDto,
  UpdateCardNexusSettingsRequest,
  CardNexusSyncStatusDto,
  CardNexusSyncResultDto,
  CardNexusOrderDto,
  CardNexusPostponeResultDto,
  CardNexusShippingOptionsDto,
  CardNexusShipResultDto,
  MarkCardNexusShippedRequest,
  CardNexusListingAccountDto,
  CardNexusListingPageDto,
  CardNexusPreviewItemDto,
  CardNexusJobDto,
  CardNexusFinanceAccountDto,
  CardNexusOfferDto,
  CardNexusOfferPageDto,
  CardNexusOrderMoneyPageDto,
  CardNexusReportDto,
  CardNexusJobErrorDto,
  SlabTestResultDto,
  VerifySlabResultDto,
} from './types';

/** Write-request bodies (mirror the Contracts upsert records). */
export interface CustomerFields {
  name: string;
  email?: string | null;
  phone?: string | null;
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  country?: string | null;
  /** Counter sales charge this customer no tax (left out = unchanged on edit). */
  taxExempt?: boolean;
}
export interface ListingFields {
  listedPrice: number;
  channel: string;
  quantity: number;
  note?: string | null;
  /** Lock/unlock the price against reprices; left out = locked when the price changes. */
  priceLocked?: boolean | null;
}
export interface CreateListingBody {
  lotId: number;
  quantity: number;
  price: number;
  channel: string;
  note?: string | null;
}
export interface BulkListingBody {
  items: { lotId: number; price: number }[];
  channel: string;
  note?: string | null;
}
export interface CreateEbayListingBody {
  lotId: number;
  quantity: number;
  price: number;
  note?: string | null;
  title: string;
  description: string;
  condition: string;
  listingType: string;
  auctionDuration?: number | null;
  categoryId?: string | null;
}
export interface ReviseEbayListingBody {
  listingId: number;
  lotId: number;
  price: number;
  title: string;
  description: string;
  condition: string;
  listingType: string;
  auctionDuration?: number | null;
  categoryId?: string | null;
}
export interface ProductFields {
  /** Game id; null/'' = no game (allowed for every retail category but SealedTcg). */
  game: string | null;
  /** Packaging type (Box, Pack…; Other for general retail). */
  category: string;
  /** What kind of store product (SealedTcg, Supplies, BoardGames…). */
  retailCategory?: string;
  name: string;
  setName?: string | null;
  setCode?: string | null;
  upc?: string | null;
  /** Other barcodes; left out = unchanged (an edit). */
  alternateBarcodes?: string[];
  sku?: string | null;
  brand?: string | null;
  isTaxable?: boolean;
  lastMarketPrice?: number | null;
  tcgplayerProductId?: number | null;
  sellPrice?: number | null;
  /** Lock/unlock the shelf price against reprices; left out = locked when the shelf price changes. */
  sellPriceLocked?: boolean | null;
  /** The product's department; null = its category's. Always sent: the server replaces it. */
  departmentId?: number | null;
}
export interface LotFields {
  quantity: number;
  unitCost?: number | null;
  locationId?: number | null;
  /** Supplier / where it came from. */
  source?: string | null;
  /** Received date, yyyy-MM-dd; left out = today (a new lot) or unchanged. */
  acquisitionDate?: string | null;
  note?: string | null;
}

/** Filters of the Inventory product list. `game` is a game id or 'none' (products of no game). */
export interface InventoryProductFilters {
  game?: string;
  category?: string;
  retailCategory?: string;
  q?: string;
  lowStock?: boolean;
  siteId?: number;
}

/** Thrown for non-2xx responses; carries the HTTP status so callers can special-case 401, and the
 *  parsed JSON error body (when there was one) for endpoints that return structured errors. */
export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
    public body?: unknown,
  ) {
    super(message);
  }
}

/** A manager's approval waiting to go out with the next request (see `useManagerApproval`). Sent once. */
let pendingApproval: string | null = null;

/** Sends `token` (a manager's approval at a register) with the next API request only. */
export function attachApproval(token: string | null) {
  pendingApproval = token;
}

/** The permission a 403 says a manager could approve, if any. */
export function approvalNeeded(error: unknown): string | null {
  if (!(error instanceof ApiError) || error.status !== 403) return null;
  const approval = (error.body as { approval?: string } | undefined)?.approval;
  return typeof approval === 'string' ? approval : null;
}

/** Who wants to hear about copies flagged for customers (`CustomerHoldAlert`). Any answer carrying a non-empty
 *  `customerHolds` list — a scan commit, an import, intake, a released hold handed to the next customer — is passed on,
 *  so no page has to remember to show them. */
const holdListeners = new Set<(holds: CustomerHoldDto[]) => void>();

export function onCustomerHolds(listener: (holds: CustomerHoldDto[]) => void): () => void {
  holdListeners.add(listener);
  return () => holdListeners.delete(listener);
}

function announceHolds<T>(body: T): T {
  const holds = (body as { customerHolds?: unknown } | null | undefined)?.customerHolds;
  if (Array.isArray(holds) && holds.length > 0) holdListeners.forEach((l) => l(holds as CustomerHoldDto[]));
  return body;
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const approval = pendingApproval;
  pendingApproval = null;
  const res = await fetch(path, {
    ...init,
    headers: {
      'Content-Type': 'application/json',
      ...(approval ? { 'X-OmniCard-Approval': approval } : {}),
      ...(init?.headers ?? {}),
    },
    // Session cookie carries the passphrase-unlock state.
    credentials: 'same-origin',
  });
  if (!res.ok) {
    let message = res.statusText || `HTTP ${res.status}`;
    let body: unknown;
    try {
      body = await res.json();
      if ((body as { error?: string })?.error) message = (body as { error: string }).error;
    } catch {
      /* non-JSON error body */
    }
    throw new ApiError(res.status, message, body);
  }
  if (res.status === 204) return undefined as T;
  return announceHolds((await res.json()) as T);
}

/** POST a multipart/form-data body (for endpoints that accept file uploads). */
async function postForm<T>(path: string, form: FormData, signal?: AbortSignal): Promise<T> {
  const res = await fetch(path, { method: 'POST', body: form, credentials: 'same-origin', signal });
  if (!res.ok) {
    let message = res.statusText || `HTTP ${res.status}`;
    let b: { error?: string } | undefined;
    try {
      b = await res.json();
      if (b?.error) message = b.error;
    } catch {
      /* non-JSON error body */
    }
    throw new ApiError(res.status, message, b);
  }
  if (res.status === 204) return undefined as T;
  return announceHolds((await res.json()) as T);
}

/** POST a JSON body and save the response as a file (name from Content-Disposition, else `fallbackName`). */
function postDownload(path: string, body: unknown, fallbackName: string): Promise<void> {
  return download(path, fallbackName, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
}

/** Fetch `path` (GET unless `init` says otherwise) and save the response as a file (name from
 * Content-Disposition, else `fallbackName`). Server errors surface as an ApiError, not a broken file. */
async function download(path: string, fallbackName: string, init?: RequestInit): Promise<void> {
  const res = await fetchFile(path, init);
  saveBlob(await res.blob(), nameOf(res) ?? fallbackName);
}

/** Fetch `path` and show it in a new tab, or save it when the server sends it as an attachment. The tab opens before the
 * wait: a browser blocks one that opens later. */
async function openDocument(path: string, fallbackName: string): Promise<void> {
  const tab = window.open('', '_blank');
  try {
    const res = await fetchFile(path);
    const blob = await res.blob();
    if (!tab || (res.headers.get('Content-Disposition') ?? '').startsWith('attachment')) {
      tab?.close();
      saveBlob(blob, nameOf(res) ?? fallbackName);
      return;
    }
    const url = URL.createObjectURL(blob);
    tab.location.href = url;
    window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (e) {
    tab?.close();
    throw e;
  }
}

async function fetchFile(path: string, init?: RequestInit): Promise<Response> {
  const res = await fetch(path, { ...init, credentials: 'same-origin' });
  if (!res.ok) {
    let message = res.statusText || `HTTP ${res.status}`;
    let b: { error?: string } | undefined;
    try {
      b = await res.json();
      if (b?.error) message = b.error;
    } catch {
      /* non-JSON error body */
    }
    throw new ApiError(res.status, message, b);
  }
  return res;
}

function nameOf(res: Response): string | null {
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(res.headers.get('Content-Disposition') ?? '');
  return match && decodeURIComponent(match[1]);
}

function saveBlob(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

/** GET `path` as plain text. Server errors surface as an ApiError. */
/** The revision of each counter ticket this browser has on screen, sent back with the next change to it: the server
 * refuses one made from an older copy (another register changed the ticket). */
const cartRevisions = new Map<number, number>();

function seen(cart: CounterCartDto): CounterCartDto {
  cartRevisions.set(cart.id, Math.max(cart.revision, cartRevisions.get(cart.id) ?? 0));
  return cart;
}

/** A change to a counter ticket; the server answers with the whole recalculated ticket. */
const cartRequest = (id: number, path: string, init: RequestInit) =>
  request<CounterCartDto>(`/api/counter/carts/${id}${path}${qs({ revision: cartRevisions.get(id) })}`, init).then(seen);

async function requestText(path: string): Promise<string> {
  const res = await fetch(path, { credentials: 'same-origin' });
  if (!res.ok) {
    let message = res.statusText || `HTTP ${res.status}`;
    try {
      const b = await res.json();
      if (b?.error) message = b.error;
    } catch {
      /* non-JSON error body */
    }
    throw new ApiError(res.status, message);
  }
  return res.text();
}

function qs(params: Record<string, string | number | boolean | undefined | null>): string {
  const sp = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== '') sp.set(k, String(v));
  }
  const s = sp.toString();
  return s ? `?${s}` : '';
}

const cardNexusSite = (siteId?: number) => (siteId == null ? '' : `?siteId=${siteId}`);

export const api = {
  // Auth
  authStatus: () => request<AuthStatusDto>('/api/auth/status'),
  login: (username: string, password: string, rememberMe: boolean) =>
    request<AuthStatusDto>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username, password, rememberMe }),
    }),
  signInStep: (login: string) =>
    request<SignInStepDto>('/api/auth/sign-in-step', {
      method: 'POST',
      body: JSON.stringify({ login }),
    }),
  completeSetup: (login: string, setupKey: string, newPassword: string, rememberMe: boolean) =>
    request<AuthStatusDto>('/api/auth/complete-setup', {
      method: 'POST',
      body: JSON.stringify({ login, setupKey, newPassword, rememberMe }),
    }),
  logout: () => request<AuthStatusDto>('/api/auth/logout', { method: 'POST' }),
  registerLock: () => request<RegisterLockDto>('/api/auth/register'),
  pinLogin: (userId: number, pin: string) =>
    request<AuthStatusDto>('/api/auth/pin-login', { method: 'POST', body: JSON.stringify({ userId, pin }) }),
  accountSetPin: (currentPassword: string, pin: string) =>
    request<void>('/api/account/pin', { method: 'PUT', body: JSON.stringify({ currentPassword, pin }) }),
  accountClearPin: () => request<void>('/api/account/pin', { method: 'DELETE' }),
  userClearPin: (id: number) => request<void>(`/api/users/${id}/pin`, { method: 'DELETE' }),
  registers: () => request<RegisterDeviceDto[]>('/api/counter/registers'),
  registerEnroll: (name: string, siteId?: number) =>
    request<RegisterInfoDto>('/api/counter/registers/enroll', { method: 'POST', body: JSON.stringify({ name, siteId }) }),
  registerLeave: () => request<void>('/api/counter/registers/leave', { method: 'POST' }),
  registerUpdate: (id: number, body: { name?: string; siteId?: number }) =>
    request<void>(`/api/counter/registers/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  registerRevoke: (id: number) => request<void>(`/api/counter/registers/${id}`, { method: 'DELETE' }),
  approvers: (permission: string) =>
    request<PinPersonDto[]>(`/api/counter/approvers${qs({ permission })}`),
  approve: (permission: string, userId: number, pin: string) =>
    request<ApprovalDto>('/api/counter/approvals', { method: 'POST', body: JSON.stringify({ permission, userId, pin }) }),
  auditLog: (query: AuditQuery) => request<AuditPageDto>(`/api/audit${qs({ ...query })}`),
  auditFilters: () => request<AuditFiltersDto>('/api/audit/filters'),
  auditCsvUrl: (query: AuditQuery) => `/api/audit/audit.csv${qs({ ...query, page: undefined, pageSize: undefined })}`,
  changePassword: (currentPassword: string, newPassword: string) =>
    request<void>('/api/auth/change-password', {
      method: 'POST',
      body: JSON.stringify({ currentPassword, newPassword }),
    }),

  // Account (the signed-in user's own details — any signed-in user)
  account: () => request<AccountDto>('/api/account'),
  accountChangeEmail: (email: string | null, currentPassword: string) =>
    request<AccountDto>('/api/account/email', {
      method: 'PUT',
      body: JSON.stringify({ email, currentPassword }),
    }),
  /** The signed-in user's remembered UI settings (key → the SPA's own JSON). */
  accountPreferences: () => request<Record<string, string>>('/api/account/preferences'),
  accountSetPreference: (key: string, value: string | null) =>
    request<void>(`/api/account/preferences/${encodeURIComponent(key)}`, {
      method: 'PUT',
      body: JSON.stringify({ value }),
    }),

  // Users (Administration ▸ Users — admin only)
  users: () => request<UserDto[]>('/api/users'),
  userCreate: (body: {
    username: string;
    email?: string | null;
    setupKey: string;
    isAdmin: boolean;
    roleId?: number | null;
    grant?: string[];
    deny?: string[];
  }) => request<UserDto>('/api/users', { method: 'POST', body: JSON.stringify(body) }),
  userUpdate: (
    id: number,
    body: { email: string | null; roleId: number | null; grant: string[]; deny: string[]; isAdmin: boolean },
  ) => request<UserDto>(`/api/users/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  userDelete: (id: number) => request<void>(`/api/users/${id}`, { method: 'DELETE' }),
  userRequirePasswordReset: (id: number, setupKey: string) =>
    request<void>(`/api/users/${id}/require-password-reset`, {
      method: 'POST',
      body: JSON.stringify({ setupKey }),
    }),

  // Roles (Administration ▸ Roles — admin only)
  roles: () => request<RoleDto[]>('/api/roles'),
  roleCreate: (body: { name: string; permissions: string[] }) =>
    request<RoleDto>('/api/roles', { method: 'POST', body: JSON.stringify(body) }),
  roleUpdate: (id: number, body: { name: string; permissions: string[] }) =>
    request<RoleDto>(`/api/roles/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  roleDelete: (id: number) => request<void>(`/api/roles/${id}`, { method: 'DELETE' }),

  // Meta
  games: () => request<GameDto[]>('/api/meta/games'),
  components: () => request<ComponentDto[]>('/api/meta/components'),
  permissionCatalog: () => request<PermissionCatalogDto>('/api/meta/permissions'),
  searchFields: (game?: string, context?: SearchContext) =>
    request<SearchSchemaDto>(`/api/meta/search-fields${qs({ game, context })}`),
  /** Parse search text into a tree with the search's own parser (the query builder reads queries back with it). */
  searchParse: (game: string | undefined, context: SearchContext, query: string) =>
    request<SearchParseResultDto>('/api/search/parse', {
      method: 'POST',
      body: JSON.stringify({ game, context, query }),
    }),
  /** The query builder's named (own + shared) and recent searches for a search box kind + game. */
  savedSearches: (context: SearchContext, game?: string) =>
    request<SavedSearchListDto>(`/api/saved-searches${qs({ context, game })}`),
  /** Save a search by name (same name = replace); `shared` is for administrators. */
  savedSearchSave: (body: { name: string; query: string; context: SearchContext; game?: string; shared: boolean }) =>
    request<SavedSearchDto>('/api/saved-searches', { method: 'POST', body: JSON.stringify(body) }),
  savedSearchDelete: (id: number) => request<void>(`/api/saved-searches/${id}`, { method: 'DELETE' }),
  /** Remember a search the user just applied from the query builder. */
  recentSearchRecord: (context: SearchContext, game: string | undefined, query: string) =>
    request<void>('/api/saved-searches/recent', { method: 'POST', body: JSON.stringify({ context, game, query }) }),
  recentSearchClear: (context: SearchContext, game?: string) =>
    request<void>(`/api/saved-searches/recent${qs({ context, game })}`, { method: 'DELETE' }),
  /** Suggested values for a search field (owned rarities, lane names, a game field's catalog values). */
  searchValues: (game: string | undefined, field: string) =>
    request<string[]>(`/api/search/values${qs({ game, field })}`),
  /** Languages an owned copy of each game can be tagged with, keyed by game id. */
  cardLanguages: () => request<Record<string, string[]>>('/api/meta/card-languages'),
  /** Languages each game's catalog can hold rows in (what catalog search can filter by), keyed by game id. */
  catalogSearchLanguages: () => request<Record<string, string[]>>('/api/meta/catalog-languages'),

  // Dashboard
  dashboard: (siteId?: number) => request<DashboardDto>(`/api/dashboard${qs({ siteId })}`),
  dashboardState: () => request<DashboardStateDto>('/api/dashboard/layout'),
  saveDashboardLayout: (layout: DashboardLayoutDto) =>
    request<DashboardLayoutDto>('/api/dashboard/layout', { method: 'PUT', body: JSON.stringify(layout) }),
  resetDashboardLayout: () => request<void>('/api/dashboard/layout', { method: 'DELETE' }),
  saveDefaultDashboardLayout: (layout: DashboardLayoutDto) =>
    request<DashboardLayoutDto>('/api/dashboard/layout/default', { method: 'PUT', body: JSON.stringify(layout) }),
  resetDefaultDashboardLayout: () => request<void>('/api/dashboard/layout/default', { method: 'DELETE' }),
  /** A widget's data at `siteId` (default: every readable site); SQL widgets ignore the site. */
  dashboardWidgetData: (widget: DashboardWidgetDto, siteId?: number, signal?: AbortSignal) =>
    request<DashboardDataDto>(`/api/dashboard/data${qs({ siteId })}`, {
      method: 'POST',
      body: JSON.stringify(widget),
      signal,
    }),
  dashboardSqlSchema: (database: string) =>
    request<DashboardSqlSchemaDto>(`/api/dashboard/sql/schema?database=${encodeURIComponent(database)}`),

  // Custom SQL reports (Reports ▸ Custom SQL reports)
  customReports: () => request<CustomReportsStateDto>('/api/reports/custom'),
  customReportCreate: (body: CustomReportSaveRequest) =>
    request<CustomReportDto>('/api/reports/custom', { method: 'POST', body: JSON.stringify(body) }),
  customReportUpdate: (id: number, body: CustomReportSaveRequest) =>
    request<CustomReportDto>(`/api/reports/custom/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  customReportDelete: (id: number) => request<void>(`/api/reports/custom/${id}`, { method: 'DELETE' }),
  customReportRun: (body: CustomReportRunRequest, signal?: AbortSignal) =>
    request<CustomReportResultDto>('/api/reports/custom/run', { method: 'POST', body: JSON.stringify(body), signal }),
  customReportExport: (body: CustomReportExportRequest) =>
    postDownload('/api/reports/custom/export', body, `custom-report.${body.format}`),
  customReportSchema: (database: string) =>
    request<DashboardSqlSchemaDto>(`/api/reports/custom/schema?database=${encodeURIComponent(database)}`),

  // Locations
  /** Locations in the sites the user can read; `siteId` narrows to one site. */
  locations: (game?: string, siteId?: number) =>
    request<LocationSummaryDto[]>(`/api/locations${qs({ game, siteId })}`),
  /** Matching cards per location for a collection search `q`; only locations with a match are returned. */
  locationSearchMatches: (q: string, game?: string, siteId?: number) =>
    request<LocationSearchMatchDto[]>(`/api/locations/search-matches${qs({ q, game, siteId })}`),
  locationSetSite: (id: number, siteId: number) =>
    request<void>(`/api/locations/${id}/site`, { method: 'PUT', body: JSON.stringify({ siteId }) }),

  // Saved views of the Collection / Location pages. `game` is the selected game (none = All Games).
  savedViews: (page: SavedViewPage, containerId: number | undefined, game: string | undefined) =>
    request<SavedViewListDto>(`/api/views${qs({ page, containerId, game })}`),
  savedView: (id: number) => request<SavedViewDto>(`/api/views/${id}`),
  savedViewCreate: (body: CreateSavedViewRequest) =>
    request<SavedViewDto>('/api/views', { method: 'POST', body: JSON.stringify(body) }),
  savedViewUpdate: (id: number, body: { name?: string; state?: SavedViewStateDto }) =>
    request<SavedViewDto>(`/api/views/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  savedViewDelete: (id: number) => request<void>(`/api/views/${id}`, { method: 'DELETE' }),
  /** Make a view the default on the current page — the user's own, or (`everyone`, admins) everyone's.
   * `game` is the game on screen (an any-game default replaces that game's default). */
  savedViewSetDefault: (
    id: number,
    page: SavedViewPage,
    containerId: number | undefined,
    game: string | undefined,
    everyone: boolean,
    on: boolean,
  ) =>
    request<void>(`/api/views/${id}/default${qs({ page, containerId, game, everyone })}`, {
      method: on ? 'PUT' : 'DELETE',
    }),
  savedViewCopy: (id: number, containerIds: number[], setDefault: boolean) =>
    request<{ copied: number }>(`/api/views/${id}/copy`, {
      method: 'POST',
      body: JSON.stringify({ containerIds, setDefault }),
    }),

  // Sites (major physical locations). Listing returns only the sites the user can see; the rest is admin-only.
  sites: () => request<SiteDto[]>('/api/sites'),
  siteCreate: (body: { name: string; description?: string | null }) =>
    request<SiteDto>('/api/sites', { method: 'POST', body: JSON.stringify(body) }),
  siteUpdate: (id: number, body: { name: string; description?: string | null }) =>
    request<SiteDto>(`/api/sites/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  siteDelete: (id: number, moveToSiteId?: number) =>
    request<void>(`/api/sites/${id}${qs({ moveToSiteId })}`, { method: 'DELETE' }),
  siteGrants: (id: number) => request<SiteGrantDto[]>(`/api/sites/${id}/grants`),
  siteSetGrants: (id: number, grants: SiteGrantDto[]) =>
    request<void>(`/api/sites/${id}/grants`, { method: 'PUT', body: JSON.stringify({ grants }) }),

  // Admin "Reset collection": preview what would be removed, then wipe (requires the exact phrase).
  collectionResetPreview: () => request<CollectionResetCountsDto>('/api/collection-reset'),
  collectionReset: (confirmation: string) =>
    request<CollectionResetCountsDto>('/api/collection-reset', {
      method: 'POST',
      body: JSON.stringify({ confirmation }),
    }),
  location: (id: number) => request<LocationSummaryDto>(`/api/locations/${id}`),
  locationProducts: (id: number) => request<LocationProductDto[]>(`/api/locations/${id}/products`),
  locationLanes: (id: number) => request<LocationLanesDto>(`/api/locations/${id}/lanes`),
  locationSetLanes: (id: number, body: SetLocationLanesRequest) =>
    request<LocationLanesDto>(`/api/locations/${id}/lanes`, { method: 'PUT', body: JSON.stringify(body) }),
  locationSplitLane: (id: number, laneId: number, name: string | null) =>
    request<LocationSummaryDto>(`/api/locations/${id}/lanes/${laneId}/split`, {
      method: 'POST',
      body: JSON.stringify({ name }),
    }),
  locationsMergePreview: (body: MergeLocationsRequest) =>
    request<MergeLocationsPreviewDto>('/api/locations/merge/preview', { method: 'POST', body: JSON.stringify(body) }),
  locationsMerge: (body: MergeLocationsRequest) =>
    request<MergeLocationsPreviewDto>('/api/locations/merge', { method: 'POST', body: JSON.stringify(body) }),

  // Sets
  sets: (game: string) => request<SetInfoDto[]>(`/api/sets${qs({ game })}`),
  /** Lower-cased codes of the sets the user owns at least one card in (readable sites; `siteId` narrows). */
  ownedSetCodes: (game: string, siteId?: number) => request<string[]>(`/api/sets/owned${qs({ game, siteId })}`),
  /** A set's checklist; owned counts come from readable sites (`siteId` narrows to one). */
  setChecklist: (game: string, setCode: string, siteId?: number) =>
    request<SetChecklistDto>(`/api/sets/${encodeURIComponent(game)}/${encodeURIComponent(setCode)}${qs({ siteId })}`),

  // Binder
  binder: (id: number, spread: number) =>
    request<BinderStateDto>(`/api/binder/${id}${qs({ spread })}`),

  // Binder editing (BinderEditController — gated by the binder-edit passphrase, open when unset)
  binderUnplaced: (containerId: number, filter?: string) =>
    request<{ cards: BinderCardDto[] }>(`/api/binder/unplaced${qs({ containerId, filter })}`).then((r) => r.cards),
  binderAssign: (lotId: number, containerId: number, page: number, slot: number) =>
    request<void>('/api/binder/assign', { method: 'POST', body: JSON.stringify({ lotId, containerId, page, slot }) }),
  binderUnassign: (lotId: number) =>
    request<void>('/api/binder/unassign', { method: 'POST', body: JSON.stringify({ lotId }) }),
  binderAddPage: (containerId: number, mode: 'single' | 'double') =>
    request<{ spreadIndex: number }>('/api/binder/page/add', { method: 'POST', body: JSON.stringify({ containerId, mode }) }),
  /** Insert an empty sheet before sheet `insertIndex` (0-based; the sheet count appends). */
  binderInsertPage: (containerId: number, insertIndex: number, doubleSided: boolean) =>
    request<{ spreadIndex: number }>('/api/binder/page/insert', {
      method: 'POST',
      body: JSON.stringify({ containerId, insertIndex, doubleSided }),
    }),
  binderRemovePage: (containerId: number, page: number) =>
    request<void>('/api/binder/page/remove', { method: 'POST', body: JSON.stringify({ containerId, page }) }),
  /** Binder dividers (named section bookmarks). They never move or change a card. */
  binderDividerAdd: (containerId: number, page: number, name: string, color: string | null) =>
    request<BinderDividerDto>('/api/binder/divider/add', {
      method: 'POST',
      body: JSON.stringify({ containerId, page, name, color }),
    }),
  /** Null fields are kept; color '' clears it to the default. */
  binderDividerUpdate: (
    containerId: number,
    id: number,
    patch: { name?: string | null; color?: string | null; page?: number | null },
  ) =>
    request<BinderDividerDto>('/api/binder/divider/update', {
      method: 'POST',
      body: JSON.stringify({ containerId, id, name: patch.name ?? null, color: patch.color ?? null, page: patch.page ?? null }),
    }),
  binderDividerRemove: (containerId: number, id: number) =>
    request<void>('/api/binder/divider/remove', { method: 'POST', body: JSON.stringify({ containerId, id }) }),
  binderLayout: (containerId: number, slotsPerPage: number, columns: number) =>
    request<void>('/api/binder/layout', { method: 'POST', body: JSON.stringify({ containerId, slotsPerPage, columns }) }),
  /** Relocate one owned copy of a lot from wherever it lives into a binder pocket (splits a stack). */
  binderPlaceOwned: (lotId: number, containerId: number, page: number, slot: number) =>
    request<void>('/api/binder/card/place-owned', {
      method: 'POST',
      body: JSON.stringify({ lotId, containerId, page, slot }),
    }),
  /** Create a new loose lot from a catalog card and drop it straight into a binder pocket. */
  binderAddMissing: (body: {
    containerId: number;
    page: number;
    slot: number;
    game: string;
    gameSpecificId: string;
    name: string;
    setCode: string;
    setName: string;
    collectorNumber: string;
    rarity: string;
    imageUri?: string | null;
    condition: string;
    /** Printed language of the copy; omitted/unknown ⇒ English. */
    language?: string | null;
    isFoil: boolean;
    foilType?: string | null;
    purchasePrice?: number | null;
  }) => request<void>('/api/binder/card/add-missing', { method: 'POST', body: JSON.stringify(body) }),
  /** Paste a copied card into a pocket: a new copy of the source lot's card, finish, condition and language. */
  binderPaste: (sourceLotId: number, containerId: number, page: number, slot: number) =>
    request<void>('/api/binder/card/paste', {
      method: 'POST',
      body: JSON.stringify({ sourceLotId, containerId, page, slot }),
    }),
  /** Whether a catalog printing matches the binder's foil rule (a search query). */
  binderFoilRuleCheck: (game: string, rule: string, printing: { gameCardId: string; setCode: string; collectorNumber: string }) =>
    request<{ matches: boolean }>(
      `/api/binder/foil-rule/check${qs({ game, rule, id: printing.gameCardId, set: printing.setCode, cn: printing.collectorNumber })}`,
    ).then((r) => r.matches),

  // Collection
  collection: (opts: {
    game?: string;
    q?: string;
    containerId?: number;
    /** Narrow to one site (the server already limits results to sites the user can read). */
    siteId?: number;
    skip?: number;
    take?: number;
    stacked?: boolean;
    sort?: string;
    dir?: 'asc' | 'desc';
  }) => request<PagedResult<CardDto>>(`/api/collection${qs(opts)}`),
  /** The collection grouped by `groupBy` (outermost first); `toggled` groups differ from the default state. */
  collectionGrouped: (body: {
    game?: string;
    q?: string;
    containerId?: number;
    siteId?: number;
    skip: number;
    take: number;
    stacked: boolean;
    sort?: string;
    dir?: 'asc' | 'desc';
    groupBy: string[];
    collapsedByDefault: boolean;
    toggled: string[];
  }) => request<PagedResult<GroupedCardRowDto>>('/api/collection/grouped', { method: 'POST', body: JSON.stringify(body) }),
  /** Every row of one group (`groupId` from a grouped page), across all pages and collapsed subgroups. */
  collectionGroupCards: (body: {
    game?: string;
    q?: string;
    containerId?: number;
    siteId?: number;
    stacked: boolean;
    groupBy: string[];
    groupId: string;
  }) => request<CardDto[]>('/api/collection/grouped/cards', { method: 'POST', body: JSON.stringify(body) }),

  // Location writes
  /** Names are unique per name + game ("" / null = no fixed game, its own slot) + site. With `excludeId`
   * (a rename) the server uses that location's own game and site. */
  locationNameAvailable: (name: string, opts: { game?: string | null; siteId?: number | null; excludeId?: number } = {}) =>
    request<{ available: boolean }>(`/api/locations/name-available${qs({ name, ...opts })}`),
  locationCreate: (body: {
    name: string;
    /** How it behaves (enum name); `typeId`, when given, decides instead. */
    type: string;
    typeId?: number | null;
    slotsPerPage?: number;
    game?: string | null;
    deckTypeId?: number | null;
    /** Site to create the location in (omitted = the default site). */
    siteId?: number | null;
    /** Set codes the location's card searches start on (needs `game`). */
    defaultSets?: string[] | null;
  }) => request<LocationSummaryDto>('/api/locations', { method: 'POST', body: JSON.stringify(body) }),
  /** Fix a location to one game (null = any game) and set the sets its card searches start on. */
  locationSetCardFilter: (id: number, game: string | null, defaultSets: string[]) =>
    request<void>(`/api/locations/${id}/card-filter`, {
      method: 'PUT',
      body: JSON.stringify({ game, defaultSets }),
    }),
  // Location types: anyone signed in reads, admins change (Settings ▸ Location types).
  locationTypes: () => request<LocationTypeDto[]>('/api/location-types'),
  locationTypeCreate: (body: LocationTypeSaveRequest) =>
    request<LocationTypeDto>('/api/location-types', { method: 'POST', body: JSON.stringify(body) }),
  /** 409 with `conflicts` in the body when locations of the type hold a department being refused. */
  locationTypeUpdate: (id: number, body: LocationTypeSaveRequest) =>
    request<LocationTypeDto>(`/api/location-types/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  locationTypeDelete: (id: number) => request<void>(`/api/location-types/${id}`, { method: 'DELETE' }),
  locationAvailableTypes: (id: number) => request<AvailableLocationTypeDto[]>(`/api/locations/${id}/available-types`),
  locationSetType: (id: number, typeId: number, confirmClear: boolean) =>
    request<void>(`/api/locations/${id}/type`, { method: 'PUT', body: JSON.stringify({ typeId, confirmClear }) }),
  // Location movements (admins). `userId` 0 = the server itself; `to` is exclusive.
  locationMovements: (query: {
    userId?: number;
    fromLocationId?: number;
    toLocationId?: number;
    department?: string;
    item?: string;
    from?: string;
    to?: string;
    page: number;
    pageSize: number;
  }) => request<LocationMovementPageDto>(`/api/locations/movements${qs(query)}`),
  locationMovementUsers: () => request<LocationMovementUserDto[]>('/api/locations/movements/users'),
  locationMovement: (id: number) => request<LocationMovementDto>(`/api/locations/movements/${id}`),
  locationMovementCandidates: (id: number, q: string) =>
    request<LocationMovementCandidateDto[]>(`/api/locations/movements/${id}/candidates${qs({ q })}`),
  locationMovementEdit: (id: number, body: EditLocationMovementRequest) =>
    request<LocationMovementDto>(`/api/locations/movements/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  locationRename: (id: number, name: string) =>
    request<void>(`/api/locations/${id}`, { method: 'PUT', body: JSON.stringify({ name }) }),
  locationDelete: (id: number, moveToBulk: boolean) =>
    request<void>(`/api/locations/${id}${qs({ moveToBulk })}`, { method: 'DELETE' }),
  /** Ignore (or stop ignoring) locations when lists and decklist checks look for cards. */
  locationsSetIgnoredForLists: (ids: number[], value: boolean) =>
    request<LocationBulkResultDto>('/api/locations/ignore-for-lists', { method: 'PUT', body: JSON.stringify({ ids, value }) }),
  // Bulk edits (Locations page ▸ Select). All or nothing: a 422 carries `failures` (LocationBulkFailureDto[]).
  locationsBulkSetCardFilter: (body: BulkLocationCardFilterRequest) =>
    request<LocationBulkResultDto>('/api/locations/bulk/card-filter', { method: 'PUT', body: JSON.stringify(body) }),
  locationsBulkSetSite: (ids: number[], siteId: number) =>
    request<LocationBulkResultDto>('/api/locations/bulk/site', { method: 'PUT', body: JSON.stringify({ ids, siteId }) }),
  locationsBulkSetAlwaysAvailable: (ids: number[], value: boolean) =>
    request<LocationBulkResultDto>('/api/locations/bulk/always-available', {
      method: 'PUT',
      body: JSON.stringify({ ids, value }),
    }),
  /** What deleting the locations would do (changes nothing); its `token` must go back with the delete. */
  locationsBulkDeletePreview: (ids: number[], moveCardsToBulk: boolean) =>
    request<BulkLocationDeletePreviewDto>('/api/locations/bulk/delete/preview', {
      method: 'POST',
      body: JSON.stringify({ ids, moveCardsToBulk }),
    }),
  /** 409 when anything changed since the preview — preview again. */
  locationsBulkDelete: (body: {
    ids: number[];
    moveCardsToBulk: boolean;
    token: string;
    confirmLocationCount: number;
    confirmCopies?: number | null;
  }) =>
    request<BulkLocationDeleteResultDto>('/api/locations/bulk/delete', { method: 'POST', body: JSON.stringify(body) }),
  locationSetAlwaysAvailable: (id: number, value: boolean) =>
    request<void>(`/api/locations/${id}/always-available`, {
      method: 'PUT',
      body: JSON.stringify({ value }),
    }),
  // Deck box: assign/reassign game + deck type; legacy needs-game list; advisory legality check.
  locationSetDeckBox: (id: number, game: string, deckTypeId?: number | null) =>
    request<void>(`/api/locations/${id}/deck-box`, {
      method: 'PUT',
      body: JSON.stringify({ game, deckTypeId: deckTypeId ?? null }),
    }),
  deckBoxesNeedingGame: () =>
    request<DeckBoxNeedsGameDto[]>('/api/locations/deck-boxes/needs-game'),
  locationDeckLegality: (id: number) =>
    request<DeckLegalityDto>(`/api/locations/${id}/deck-legality`),
  /** Link a deck box to a Moxfield/Archidekt deck URL; a blank URL unlinks it. */
  setDeckLink: (id: number, url: string | null) =>
    request<void>(`/api/locations/${id}/deck-link`, { method: 'PUT', body: JSON.stringify({ url }) }),
  /** Fetch the linked deck and diff it against the deck box (changes nothing). */
  deckSyncPreview: (id: number) =>
    request<DeckSyncPreviewDto>(`/api/locations/${id}/deck-sync/preview`, { method: 'POST' }),
  deckSyncApply: (id: number, body: DeckSyncApplyRequest) =>
    request<DeckSyncResultDto>(`/api/locations/${id}/deck-sync/apply`, { method: 'POST', body: JSON.stringify(body) }),
  /** "Find a copy": owned cards of the deck box's game, by name, that could be moved into it. */
  deckSyncSearch: (id: number, q: string) =>
    request<DeckSyncSourceDto[]>(`/api/locations/${id}/deck-sync/search${qs({ q })}`),
  deckNotInCollection: (id: number) =>
    request<DeckBoxMissingCardDto[]>(`/api/locations/${id}/deck-sync/not-in-collection`),
  removeDeckNotInCollection: (id: number, cardName: string) =>
    request<void>(`/api/locations/${id}/deck-sync/not-in-collection${qs({ cardName })}`, { method: 'DELETE' }),
  /** Deconstruct a deck box (no `lots`) or return some of its cards to where they came from — preview only. */
  deckReturnPreview: (id: number, body: DeckReturnRequest) =>
    request<DeckReturnPreviewDto>(`/api/locations/${id}/deck-return/preview`, { method: 'POST', body: JSON.stringify(body) }),
  deckReturnApply: (id: number, body: DeckReturnRequest) =>
    request<DeckReturnResultDto>(`/api/locations/${id}/deck-return/apply`, { method: 'POST', body: JSON.stringify(body) }),
  /** The deck box's saved put-back reports, newest first. */
  deckReturnReports: (id: number) =>
    request<DeckReturnReportSummaryDto[]>(`/api/locations/${id}/deck-return/reports`),
  deckReturnReport: (id: number, reportId: number) =>
    request<DeckReturnLineDto[]>(`/api/locations/${id}/deck-return/reports/${reportId}`),
  deckReturnReportPdf: (id: number, reportId: number) =>
    download(`/api/locations/${id}/deck-return/reports/${reportId}.pdf`, 'put-back.pdf'),

  // Deck types (per-game formats): built-ins + custom
  deckTypes: (game: string) => request<DeckTypeDto[]>(`/api/deck-types${qs({ game })}`),
  deckTypeCreate: (body: DeckTypeUpsertRequest) =>
    request<DeckTypeDto>('/api/deck-types', { method: 'POST', body: JSON.stringify(body) }),
  deckTypeUpdate: (id: number, body: DeckTypeUpsertRequest) =>
    request<void>(`/api/deck-types/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  deckTypeDelete: (id: number) =>
    request<void>(`/api/deck-types/${id}`, { method: 'DELETE' }),

  // Card writes
  card: (id: number) => request<CardDto>(`/api/collection/${id}`),
  cardUpdate: (
    id: number,
    body: {
      condition: string;
      language?: string;
      isFoil: boolean;
      foilType?: string | null;
      quantity: number;
      purchasePrice?: number | null;
      note?: string | null;
    },
  ) => request<void>(`/api/collection/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  cardDelete: (id: number) => request<void>(`/api/collection/${id}`, { method: 'DELETE' }),
  /** Split `quantity` copies off a stacked lot into a new loose lot (returns the new lot id). */
  cardSplit: (id: number, quantity: number) =>
    request<{ lotId: number }>(`/api/collection/${id}/split`, {
      method: 'POST',
      body: JSON.stringify({ quantity }),
    }),
  /** Split a stacked lot into single copies — the original keeps one, each other copy gets its own
   *  loose lot (returns the new lot ids). */
  cardSplitSingles: (id: number) =>
    request<{ lotIds: number[] }>(`/api/collection/${id}/split-singles`, { method: 'POST' }),

  // CardNexus. No site is the whole store's connection.
  cardNexusSettings: (siteId?: number) => request<CardNexusSettingsDto>(`/api/cardnexus/settings${cardNexusSite(siteId)}`),
  /** A blank secret keeps the one saved. */
  cardNexusSave: (body: UpdateCardNexusSettingsRequest, siteId?: number) =>
    request<CardNexusSettingsDto>(`/api/cardnexus/settings${cardNexusSite(siteId)}`, { method: 'PUT', body: JSON.stringify(body) }),
  cardNexusRemove: (siteId?: number) =>
    request<CardNexusSettingsDto>(`/api/cardnexus/settings${cardNexusSite(siteId)}`, { method: 'DELETE' }),
  cardNexusTest: (siteId?: number) =>
    request<CardNexusConnectionTestResultDto>(`/api/cardnexus/test-connection${cardNexusSite(siteId)}`, { method: 'POST' }),
  cardNexusSyncStatus: (siteId?: number) => request<CardNexusSyncStatusDto>(`/api/cardnexus/orders/status${cardNexusSite(siteId)}`),
  /** Reads the CardNexus orders now. */
  cardNexusSync: (siteId?: number) =>
    request<CardNexusSyncResultDto>(`/api/cardnexus/orders/sync${cardNexusSite(siteId)}`, { method: 'POST' }),
  cardNexusOrder: (orderId: number) => request<CardNexusOrderDto>(`/api/cardnexus/orders/${orderId}`),
  cardNexusOrderRefresh: (orderId: number) =>
    request<CardNexusOrderDto>(`/api/cardnexus/orders/${orderId}/refresh`, { method: 'POST' }),

  // Shipping them.
  cardNexusShippingOptions: (orderId: number) => request<CardNexusShippingOptionsDto>(`/api/cardnexus/orders/${orderId}/shipping-options`),
  cardNexusCreateLabel: (orderId: number, methodId: string) =>
    request<CardNexusOrderDto>(`/api/cardnexus/orders/${orderId}/label`, { method: 'POST', body: JSON.stringify({ methodId }) }),
  /** Opens a document of the order's label, or its packing slip (`kind` null), in a new tab. */
  cardNexusDocument: (orderId: number, kind: 'label' | 'qr' | 'customs' | null) =>
    openDocument(`/api/cardnexus/orders/${orderId}/${kind ? `label/${kind}` : 'packing-slip'}`, `cardnexus-${kind ?? 'packing-slip'}-${orderId}`),
  cardNexusMarkShipped: (orderId: number, body: MarkCardNexusShippedRequest) =>
    request<CardNexusOrderDto>(`/api/cardnexus/orders/${orderId}/mark-shipped`, { method: 'POST', body: JSON.stringify(body) }),
  /** Marks several orders shipped; CardNexus works through them in the background (`cardNexusShipBatchStatus`). */
  cardNexusShipBatch: (orders: { orderId: number; trackingNumber: string | null }[]) =>
    request<CardNexusShipResultDto[]>('/api/cardnexus/orders/ship-batch', { method: 'POST', body: JSON.stringify({ orders }) }),
  cardNexusShipBatchStatus: (orderIds: number[]) =>
    request<CardNexusShipResultDto[]>(`/api/cardnexus/orders/ship-batch?${orderIds.map((id) => `orderIds=${id}`).join('&')}`),
  cardNexusCorrectTracking: (orderId: number, body: { trackingNumber: string; reason: string; reasonDetails: string | null }) =>
    request<CardNexusOrderDto>(`/api/cardnexus/orders/${orderId}/tracking`, { method: 'POST', body: JSON.stringify(body) }),
  cardNexusAcceptCancellation: (orderId: number, restock: boolean) =>
    request<{ order: CardNexusOrderDto; warning?: string | null }>(`/api/cardnexus/orders/${orderId}/accept-cancellation`, {
      method: 'POST',
      body: JSON.stringify({ restock }),
    }),
  cardNexusPostpone: (orderIds: number[], shipsOn: string, reason: string | null) =>
    request<CardNexusPostponeResultDto[]>('/api/cardnexus/orders/postpone', { method: 'POST', body: JSON.stringify({ orderIds, shipsOn, reason }) }),

  // What is for sale on CardNexus. Changes are sent there in the background.
  cardNexusAccounts: (siteId?: number) => request<CardNexusListingAccountDto[]>(`/api/cardnexus/listings/accounts${cardNexusSite(siteId)}`),
  cardNexusListings: (p: { siteId?: number; q: string; status: string; skip: number; take: number }) => {
    const query = new URLSearchParams({ q: p.q, status: p.status, skip: String(p.skip), take: String(p.take) });
    if (p.siteId != null) query.set('siteId', String(p.siteId));
    return request<CardNexusListingPageDto>(`/api/cardnexus/listings?${query}`);
  },
  cardNexusPreview: (lotIds: number[]) =>
    request<CardNexusPreviewItemDto[]>('/api/cardnexus/listings/preview', { method: 'POST', body: JSON.stringify({ lotIds }) }),
  /** Lists copies or changes their price; a null price follows OmniCard's. */
  cardNexusList: (items: { lotId: number; price: number | null }[]) =>
    request<void>('/api/cardnexus/listings', { method: 'POST', body: JSON.stringify({ items }) }),
  cardNexusDelist: (lotIds: number[]) =>
    request<void>('/api/cardnexus/listings/delist', { method: 'POST', body: JSON.stringify({ lotIds }) }),
  /** Sends copies again now that were put off after a refusal. */
  cardNexusRetry: (lotIds: number[]) =>
    request<void>('/api/cardnexus/listings/sync', { method: 'POST', body: JSON.stringify({ lotIds }) }),
  cardNexusLink: (settingsId: number) =>
    request<{ linked: number; unknown: number }>('/api/cardnexus/listings/link', { method: 'POST', body: JSON.stringify({ settingsId }) }),
  cardNexusReconcile: (settingsId: number) =>
    request<CardNexusJobDto>('/api/cardnexus/listings/reconcile', { method: 'POST', body: JSON.stringify({ settingsId }) }),
  cardNexusJobs: (siteId?: number) => request<CardNexusJobDto[]>(`/api/cardnexus/listings/jobs${cardNexusSite(siteId)}`),
  cardNexusJobErrors: (id: number) => request<CardNexusJobErrorDto[]>(`/api/cardnexus/listings/jobs/${id}/errors`),

  // Money on CardNexus.
  cardNexusFinancials: (siteId?: number) => request<CardNexusFinanceAccountDto[]>(`/api/cardnexus/financials${cardNexusSite(siteId)}`),
  cardNexusFinancialsSync: (siteId?: number) =>
    request<CardNexusFinanceAccountDto[]>(`/api/cardnexus/financials/sync${cardNexusSite(siteId)}`, { method: 'POST' }),
  /** An account's totals; `days` (yyyy-MM-dd) only with the period "custom". */
  cardNexusReport: (settingsId: number, period: string, days: { from: string; to: string } | null) =>
    request<CardNexusReportDto>(`/api/cardnexus/financials/${settingsId}/report?${new URLSearchParams({ period, ...days })}`),
  /** Saves a statement as a file. */
  cardNexusStatement: (id: number, format: 'invoice' | 'csv') =>
    download(`/api/cardnexus/financials/statements/${id}/${format}`, `cardnexus-statement-${id}`),
  cardNexusOrderMoney: (p: { siteId?: number; unpaidOnly: boolean; skip: number; take: number }) => {
    const query = new URLSearchParams({ unpaidOnly: String(p.unpaidOnly), skip: String(p.skip), take: String(p.take) });
    if (p.siteId != null) query.set('siteId', String(p.siteId));
    return request<CardNexusOrderMoneyPageDto>(`/api/cardnexus/financials/orders?${query}`);
  },

  // Buyers' offers.
  cardNexusOffers: (p: { siteId?: number; status: string; skip: number; take: number }) => {
    const query = new URLSearchParams({ status: p.status, skip: String(p.skip), take: String(p.take) });
    if (p.siteId != null) query.set('siteId', String(p.siteId));
    return request<CardNexusOfferPageDto>(`/api/cardnexus/offers?${query}`);
  },
  cardNexusOffersSync: (siteId?: number) => request<void>(`/api/cardnexus/offers/sync${cardNexusSite(siteId)}`, { method: 'POST' }),
  /** Answers the proposal the user saw. A 409 `offerChanged` carries the offer as it is now; nothing was answered. */
  cardNexusOfferAnswer: (id: number, body: { action: string; proposalId: string | null; total: number | null }) =>
    request<CardNexusOfferDto>(`/api/cardnexus/offers/${id}/answer`, { method: 'POST', body: JSON.stringify(body) }),

  // Graded cards (slabs)
  slabSettings: () => request<SlabSettingsDto>('/api/slabs/settings'),
  slabSaveSettings: (cacheDays: number) =>
    request<SlabSettingsDto>('/api/slabs/settings', { method: 'PUT', body: JSON.stringify({ cacheDays }) }),
  /** Saves the PSA token; the answer only holds its last characters. */
  slabSaveToken: (token: string) =>
    request<SlabSettingsDto>('/api/slabs/token', { method: 'PUT', body: JSON.stringify({ token }) }),
  slabDeleteToken: () => request<SlabSettingsDto>('/api/slabs/token', { method: 'DELETE' }),
  slabTest: () => request<SlabTestResultDto>('/api/slabs/test', { method: 'POST' }),
  /** `code` is a scanned barcode, a QR link or a typed number; `refresh` asks the company again. */
  slabVerify: (body: { company: string; code: string; refresh?: boolean }) =>
    request<VerifySlabResultDto>('/api/slabs/verify', { method: 'POST', body: JSON.stringify(body) }),
  slabImages: (company: string, code: string) =>
    request<string[]>('/api/slabs/images', { method: 'POST', body: JSON.stringify({ company, code }) }),
  slabAdd: (body: AddSlabRequest) => request<AddSlabResultDto>('/api/slabs', { method: 'POST', body: JSON.stringify(body) }),
  slabSet: (lotId: number, body: SlabInput) =>
    request<void>(`/api/slabs/lots/${lotId}`, { method: 'PUT', body: JSON.stringify(body) }),
  slabRemove: (lotId: number) => request<void>(`/api/slabs/lots/${lotId}`, { method: 'DELETE' }),

  cardMove: (cardIds: number[], containerId: number, section?: string) =>
    request<void>('/api/collection/move', {
      method: 'POST',
      body: JSON.stringify({ cardIds, containerId, section }),
    }),
  cardSetTags: (id: number, tags: string[]) =>
    request<void>(`/api/collection/${id}/tags`, { method: 'PUT', body: JSON.stringify({ tags }) }),
  /** Bulk-edit selected lots. Only fields with their `setX` flag are applied. */
  cardBulkUpdate: (body: {
    cardIds: number[];
    setCondition?: boolean;
    condition?: string;
    setLanguage?: boolean;
    language?: string;
    setFoil?: boolean;
    isFoil?: boolean;
    setQuantity?: boolean;
    quantity?: number;
    setPurchasePrice?: boolean;
    purchasePrice?: number | null;
    setNote?: boolean;
    note?: string | null;
    setTags?: boolean;
    tagsMode?: 'add' | 'replace';
    tags?: string[];
  }) => request<void>('/api/collection/bulk-update', { method: 'POST', body: JSON.stringify(body) }),

  // Tags
  tags: () => request<{ id: number; name: string; usageCount: number }[]>('/api/tags'),

  // Sales
  /** Orders of the readable sites, or just `siteId`'s. */
  orders: (siteId?: number) => request<OrderDto[]>(`/api/orders${qs({ siteId })}`),
  orderLanes: () => request<WorkflowLaneDto[]>('/api/orders/lanes'),
  orderSetStatus: (id: number, status: string, stageKey?: string) =>
    request<void>(`/api/orders/${id}/status`, {
      method: 'PUT',
      body: JSON.stringify({ status, stageKey }),
    }),
  order: (id: number) => request<OrderDetailDto>(`/api/orders/${id}`),
  orderCreate: (body: { customerId: number; channel: string; orderNumber?: string; siteId?: number }) =>
    request<OrderDto>('/api/orders', { method: 'POST', body: JSON.stringify(body) }),
  orderUpdate: (
    id: number,
    body: {
      channel: string;
      orderNumber?: string | null;
      trackingNumber?: string | null;
      carrier?: string | null;
      shippingChargedToBuyer: number;
      shippingCost: number;
      marketplaceFees: number;
      notes?: string | null;
      /** Moves the order to another site (omit to leave it). */
      siteId?: number;
    },
  ) => request<void>(`/api/orders/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  orderDelete: (id: number) => request<void>(`/api/orders/${id}`, { method: 'DELETE' }),
  /** Look up a scanned shipping-label barcode; with `ship`, a single open match is shipped at once. */
  orderShipScan: (code: string, ship: boolean) =>
    request<ShipScanResultDto>('/api/orders/ship-scan', { method: 'POST', body: JSON.stringify({ code, ship }) }),
  orderShip: (id: number) => request<OrderDto>(`/api/orders/${id}/ship`, { method: 'POST' }),
  /** Listed-for-sale cards (with copies free) matching `q` — the order editor's add-card search. */
  orderSellable: (opts: {
    q: string;
    game?: string;
    take?: number;
    siteId?: number;
    onlySite?: boolean;
    /** Every copy in stock (listed ones included), not only listed copies. */
    inStock?: boolean;
  }) =>
    request<SellableListingDto[]>(`/api/orders/sellable${qs(opts)}`),
  orderAddLine: (id: number, lotId: number, unitSalePrice: number, quantity = 1) =>
    request<OrderLineDto>(`/api/orders/${id}/lines`, {
      method: 'POST',
      body: JSON.stringify({ lotId, unitSalePrice, quantity }),
    }),
  /** Records a payment on a manual order (Server only). */
  orderPaymentAdd: (orderId: number, body: CounterPaymentRequest) =>
    request<OrderPaymentDto>(`/api/orders/${orderId}/payments`, { method: 'POST', body: JSON.stringify(body) }),
  orderPaymentRemove: (orderId: number, paymentId: number) =>
    request<void>(`/api/orders/${orderId}/payments/${paymentId}`, { method: 'DELETE' }),
  orderReturnPreview: (orderId: number) => request<ReturnPreviewDto>(`/api/orders/${orderId}/returns/preview`),
  orderReturn: (orderId: number, body: ReturnRequest) =>
    request<OrderReturnDto>(`/api/orders/${orderId}/returns`, { method: 'POST', body: JSON.stringify(body) }),
  orderVoid: (orderId: number, reason: string | null) =>
    request<OrderReturnDto>(`/api/orders/${orderId}/void`, { method: 'POST', body: JSON.stringify({ reason }) }),
  orderReturnReceiptUrl: (orderId: number, returnId: number) => `/api/orders/${orderId}/returns/${returnId}/receipt.html`,

  // Price history (Phase 2c)
  priceHistory: (p: { productId?: number; game?: string; cardId?: string; foil?: boolean }) =>
    request<PriceHistoryDto>(`/api/prices/history${qs(p)}`),
  priceMovers: (p: PriceMoversParams) => request<PriceMoverDto[]>(`/api/prices/movers${qs({ ...p })}`),

  // Pricing rules + reprice (Phase 2b)
  pricingRules: (game?: string) => request<PricingRuleDto[]>(`/api/pricing/rules${qs({ game })}`),
  pricingRuleCreate: (body: PricingRuleInput) =>
    request<PricingRuleDto>('/api/pricing/rules', { method: 'POST', body: JSON.stringify(body) }),
  pricingRuleUpdate: (id: number, body: PricingRuleInput) =>
    request<PricingRuleDto>(`/api/pricing/rules/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  pricingRuleDelete: (id: number) => request<void>(`/api/pricing/rules/${id}`, { method: 'DELETE' }),
  pricingRuleOrder: (game: string, ids: number[]) =>
    request<void>('/api/pricing/rules/order', { method: 'PUT', body: JSON.stringify({ game, ids }) }),
  pricingRulePreview: (body: PricingRuleInput) =>
    request<PricingRulePreviewDto>('/api/pricing/rules/preview', { method: 'POST', body: JSON.stringify(body) }),
  pricingSettings: () => request<PricingSettingsDto>('/api/pricing/settings'),
  bulkPricing: () => request<BulkPricingDto>('/api/bulk-pricing'),
  bulkPricingSave: (body: BulkPricingDto) =>
    request<BulkPricingDto>('/api/bulk-pricing', { method: 'PUT', body: JSON.stringify(body) }),
  pricingSettingsSave: (body: PricingSettingsDto) =>
    request<PricingSettingsDto>('/api/pricing/settings', { method: 'PUT', body: JSON.stringify(body) }),
  repricePreview: (body: RepriceRequest) =>
    request<RepricePreviewDto>('/api/pricing/reprice/preview', { method: 'POST', body: JSON.stringify(body) }),
  repriceApply: (items: RepriceApplyItem[]) =>
    request<RepriceRunDto>('/api/pricing/reprice/apply', { method: 'POST', body: JSON.stringify({ items }) }),
  repriceRuns: () => request<RepriceRunDto[]>('/api/pricing/runs'),
  repriceRun: (id: number) => request<RepriceRunDto>(`/api/pricing/runs/${id}`),
  reportSales: (req: SalesReportRequest) =>
    request<SalesReportDto>('/api/reports/sales', { method: 'POST', body: JSON.stringify(req) }),
  reportAging: (siteId?: number, game?: string, take?: number) =>
    request<AgingReportDto>(`/api/reports/aging${qs({ siteId, game, take })}`),
  pickReports: (siteId?: number, open?: boolean) =>
    request<PickReportSummaryDto[]>(`/api/pick-reports${qs({ siteId, open: open ? true : undefined })}`),
  pickReport: (id: number) => request<PickReportDto>(`/api/pick-reports/${id}`),
  pickReportFind: (code: string) => request<PickReportDto>(`/api/pick-reports/find${qs({ code })}`),
  pickReportCreate: (lotIds: number[], siteId?: number) =>
    request<PickReportDto>('/api/pick-reports', { method: 'POST', body: JSON.stringify({ lotIds, siteId }) }),
  pickReportPdf: (id: number, code: string) => download(`/api/pick-reports/${id}.pdf`, `pick-report-${code}.pdf`),
  pickReportVerify: (id: number, lineIds: number[], action: PickVerifyAction, destinationLocationId?: number) =>
    request<PickReportDto>(`/api/pick-reports/${id}/verify`, {
      method: 'POST',
      body: JSON.stringify({ lineIds, action, destinationLocationId }),
    }),
  pickReportReset: (id: number, lineIds: number[]) =>
    request<PickReportDto>(`/api/pick-reports/${id}/reset`, { method: 'POST', body: JSON.stringify({ lineIds }) }),
  reportSealed: (siteId?: number, game?: string) =>
    request<SealedStockRowDto[]>(`/api/reports/sealed${qs({ siteId, game })}`),
  reportJournalUrl: (from: string, to: string, siteId?: number) => `/api/reports/journal.csv${qs({ from, to, siteId })}`,
  reportDepartments: (from: string, to: string, siteId?: number, status?: DepartmentReportStatus, tender?: string) =>
    request<DepartmentReportDto>(`/api/reports/departments${qs({ from, to, siteId, status, tender })}`),
  reportDepartmentsCsvUrl: (from: string, to: string, siteId?: number, status?: DepartmentReportStatus, tender?: string) =>
    `/api/reports/departments.csv${qs({ from, to, siteId, status, tender })}`,

  // Departments (Settings ▸ Departments): anyone signed in reads, admins change.
  departments: (includeArchived = true) => request<DepartmentDto[]>(`/api/departments${qs({ includeArchived })}`),
  departmentCreate: (body: DepartmentSaveRequest) =>
    request<DepartmentDto>('/api/departments', { method: 'POST', body: JSON.stringify(body) }),
  departmentUpdate: (id: number, body: DepartmentSaveRequest) =>
    request<DepartmentDto>(`/api/departments/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  departmentArchive: (id: number) => request<DepartmentDto>(`/api/departments/${id}/archive`, { method: 'POST' }),
  departmentRestore: (id: number) => request<DepartmentDto>(`/api/departments/${id}/restore`, { method: 'POST' }),
  departmentDelete: (id: number) => request<void>(`/api/departments/${id}`, { method: 'DELETE' }),
  departmentReorder: (ids: number[]) =>
    request<DepartmentDto[]>('/api/departments/order', { method: 'PUT', body: JSON.stringify({ ids }) }),
  orderRemoveLine: (lineId: number) =>
    request<void>(`/api/orders/lines/${lineId}`, { method: 'DELETE' }),

  // Order CSV import
  orderImportFields: () => request<string[]>('/api/orders/import/fields'),
  orderImportTemplates: () => request<OrderImportTemplateDto[]>('/api/orders/import/templates'),
  orderImportTemplateSave: (body: {
    id?: string;
    name: string;
    channel: string;
    columnMappings: Record<string, string>;
  }) =>
    request<OrderImportTemplateDto>('/api/orders/import/templates', {
      method: 'POST',
      body: JSON.stringify(body),
    }),
  orderImportTemplateDelete: (id: string) =>
    request<void>(`/api/orders/import/templates/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  orderImportHeaders: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return postForm<{ headers: string[] }>('/api/orders/import/headers', form);
  },
  orderImportPreview: (file: File, mappings: Record<string, string>, channel: string) => {
    const form = new FormData();
    form.append('file', file);
    form.append('mappingsJson', JSON.stringify(mappings));
    form.append('channel', channel);
    return postForm<OrderImportPreviewDto>('/api/orders/import/preview', form);
  },
  orderImportCommit: (channel: string, rows: OrderImportRowDto[], siteId?: number) =>
    request<{ created: number }>('/api/orders/import/commit', {
      method: 'POST',
      body: JSON.stringify({ channel, rows, siteId }),
    }),
  listings: (game?: string, siteId?: number) => request<ActiveListingDto[]>(`/api/listings${qs({ game, siteId })}`),
  listingDetails: (game?: string, siteId?: number) =>
    request<ListingDetailDto[]>(`/api/listings/details${qs({ game, siteId })}`),
  /** The Listings grid: search (collection syntax + channel:/status:), sort, group and page. */
  listingSearch: (body: ListingSearchBody) =>
    request<ListingSearchResultDto>('/api/listings/search', { method: 'POST', body: JSON.stringify(body) }),
  listingCreate: (body: CreateListingBody) =>
    request<{ lotId: number }>('/api/listings', { method: 'POST', body: JSON.stringify(body) }),
  listingBulkCreate: (body: BulkListingBody) =>
    request<{ listed: number }>('/api/listings/bulk', { method: 'POST', body: JSON.stringify(body) }),
  listingPick: (lotIds: number[]) =>
    request<{ picked: number }>('/api/listings/pick', { method: 'POST', body: JSON.stringify({ lotIds }) }),
  listingUpdate: (id: number, body: ListingFields) =>
    request<void>(`/api/listings/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  listingUnlist: (lotId: number) =>
    request<void>(`/api/listings/lot/${lotId}`, { method: 'DELETE' }),
  /** A draft eBay listing (suggested title/description + category candidates) to prefill the dialog. */
  ebayListingPrepare: (lotId: number) =>
    request<EbayListingDraftDto>(`/api/listings/ebay/prepare${qs({ lotId })}`),
  /** List a lot for sale and push it to eBay. The lot is listed locally even if the eBay push fails. */
  ebayListingCreate: (body: CreateEbayListingBody) =>
    request<EbayListingResultDto>('/api/listings/ebay', { method: 'POST', body: JSON.stringify(body) }),
  /** Update (revise) an already-published eBay listing with edited price/details. */
  ebayListingRevise: (body: ReviseEbayListingBody) =>
    request<EbayListingResultDto>('/api/listings/ebay/revise', { method: 'POST', body: JSON.stringify(body) }),
  pickListPdfUrl: (game?: string, siteId?: number) => `/api/listings/picklist.pdf${qs({ game, siteId })}`,
  /** Sales settings; `forSaleLocationId` is `siteId`'s for-sale location (default: the default site's). */
  settings: (siteId?: number) => request<SalesSettingsDto>(`/api/settings${qs({ siteId })}`),
  settingsUpdate: (body: {
    /** The for-sale location of its own site; null clears `siteId`'s. */
    forSaleLocationId: number | null;
    siteId?: number;
    movePickedToForSaleLocation: boolean;
    orderSearchAllGames?: boolean;
  }) =>
    request<void>('/api/settings', { method: 'PUT', body: JSON.stringify(body) }),
  scanBadgeSettings: () => request<ScanBadgeSettingsDto>('/api/settings/scan-badges'),
  scanBadgeSettingsUpdate: (body: ScanBadgeSettingsDto) =>
    request<void>('/api/settings/scan-badges', { method: 'PUT', body: JSON.stringify(body) }),
  /** A printable, thermal-width receipt PDF for an order (open in a new tab, then print). */
  receiptPdfUrl: (orderId: number) => `/api/orders/${orderId}/receipt.pdf`,
  /** Print-ready HTML receipt sized to the configured roll width (auto-opens the print dialog). Preferred
   * for thermal printers — avoids the PDF padding the job out to a full sheet. */
  receiptHtmlUrl: (orderId: number) => `/api/orders/${orderId}/receipt.html`,
  receiptConfig: () => request<ReceiptConfigDto>('/api/settings/receipt'),
  receiptConfigUpdate: (body: {
    company: CompanyProfileDto;
    receipt: ReceiptLayoutDto;
  }) => request<void>('/api/settings/receipt', { method: 'PUT', body: JSON.stringify(body) }),
  receiptLogoUpload: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return postForm<LogoUploadResultDto>('/api/settings/receipt/logo', form);
  },
  receiptLogoDelete: () => request<void>('/api/settings/receipt/logo', { method: 'DELETE' }),
  customers: () => request<CustomerDto[]>('/api/customers'),
  customerCreate: (body: CustomerFields) =>
    request<CustomerDto>('/api/customers', { method: 'POST', body: JSON.stringify(body) }),
  customerUpdate: (id: number, body: CustomerFields) =>
    request<void>(`/api/customers/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  customerDelete: (id: number) =>
    request<void>(`/api/customers/${id}`, { method: 'DELETE' }),
  customerCredit: (id: number, query: StoreCreditQuery = {}) => {
    const p = new URLSearchParams();
    if (query.page) p.set('page', String(query.page));
    if (query.pageSize) p.set('pageSize', String(query.pageSize));
    if (query.search) p.set('search', query.search);
    if (query.type) p.set('type', query.type);
    const q = p.toString();
    return request<StoreCreditDto>(`/api/customers/${id}/credit${q ? `?${q}` : ''}`);
  },
  customerCreditAdjust: (id: number, body: { amount: number; reason: string; type: StoreCreditType }) =>
    request<StoreCreditDto>(`/api/customers/${id}/credit`, { method: 'POST', body: JSON.stringify(body) }),

  // Reward program
  rewardStatus: () => request<RewardStatusDto>('/api/rewards/status'),
  rewardProgram: () => request<RewardProgramDto>('/api/rewards'),
  rewardProgramSave: (body: RewardProgramSaveRequest) =>
    request<RewardProgramDto>('/api/rewards', { method: 'PUT', body: JSON.stringify(body) }),
  rewardLevelCreate: (body: RewardLevelSaveRequest) =>
    request<RewardLevelDto>('/api/rewards/levels', { method: 'POST', body: JSON.stringify(body) }),
  rewardLevelUpdate: (id: number, body: RewardLevelSaveRequest) =>
    request<RewardLevelDto>(`/api/rewards/levels/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  rewardLevelDelete: (id: number) => request<void>(`/api/rewards/levels/${id}`, { method: 'DELETE' }),
  rewardLevelReorder: (ids: number[]) =>
    request<RewardLevelDto[]>('/api/rewards/levels/order', { method: 'PUT', body: JSON.stringify({ ids }) }),
  customerKioskPinSet: (id: number, pin: string | null) =>
    request<{ pin: string }>(`/api/customers/${id}/kiosk-pin`, { method: 'PUT', body: JSON.stringify({ pin }) }),
  customerKioskPinClear: (id: number) => request<void>(`/api/customers/${id}/kiosk-pin`, { method: 'DELETE' }),
  customerRewards: (id: number) => request<CustomerRewardsDto>(`/api/customers/${id}/rewards`),
  customerPointsAdjust: (id: number, points: number, reason: string) =>
    request<CustomerRewardsDto>(`/api/customers/${id}/rewards/adjust`, { method: 'POST', body: JSON.stringify({ points, reason }) }),
  customerRewardLevel: (id: number, levelId: number | null, locked: boolean) =>
    request<CustomerRewardsDto>(`/api/customers/${id}/rewards/level`, { method: 'PUT', body: JSON.stringify({ levelId, locked }) }),
  /** The customer's points on an order that isn't paid for yet; null when they can't be used. */
  orderRewards: async (id: number) => (await request<RewardPreviewDto | undefined>(`/api/orders/${id}/rewards`)) ?? null,

  // Counter checkout (Sales ▸ Counter)
  counterStock: (q: string, siteId?: number) =>
    request<CounterStockDto[]>(`/api/counter/stock${qs({ q, siteId })}`),
  counterBarcode: (code: string, siteId?: number) =>
    request<CounterBarcodeResultDto>(`/api/counter/barcode${qs({ code, siteId })}`),
  counterDepartments: () => request<CounterDepartmentDto[]>('/api/counter/departments'),
  counterAdHoc: (id: number, body: CounterAdHocRequest) =>
    cartRequest(id, '/ad-hoc', { method: 'POST', body: JSON.stringify(body) }),
  counterCarts: (siteId?: number) => request<CounterDraftDto[]>(`/api/counter/carts${qs({ siteId })}`),
  counterCartCreate: (siteId?: number) =>
    request<CounterCartDto>('/api/counter/carts', { method: 'POST', body: JSON.stringify({ siteId }) }).then(seen),
  counterCart: (id: number) => request<CounterCartDto>(`/api/counter/carts/${id}`).then(seen),
  counterAdd: (id: number, lotId: number, quantity = 1) =>
    cartRequest(id, '/lines', { method: 'POST', body: JSON.stringify({ lotId, quantity }) }),
  counterLineUpdate: (id: number, lineId: number, body: CounterLineUpdateRequest) =>
    cartRequest(id, `/lines/${lineId}`, { method: 'PATCH', body: JSON.stringify(body) }),
  counterLineRemove: (id: number, lineId: number) =>
    cartRequest(id, `/lines/${lineId}`, { method: 'DELETE' }),
  /** `customerId` null = the walk-in customer. */
  counterCustomer: (id: number, customerId: number | null) =>
    cartRequest(id, '/customer', { method: 'PUT', body: JSON.stringify({ customerId }) }),
  counterCartUpdate: (id: number, body: CounterCartUpdateRequest) =>
    cartRequest(id, '', { method: 'PATCH', body: JSON.stringify(body) }),
  /** A ticket with payments on it needs `voidPayments`: every one goes back the way it was made. */
  counterCartDiscard: (id: number, options?: { voidPayments: boolean; reason?: string | null }) =>
    request<void>(
      `/api/counter/carts/${id}${qs({
        revision: cartRevisions.get(id),
        voidPayments: options?.voidPayments ? 'true' : undefined,
        reason: options?.reason ?? undefined,
      })}`,
      { method: 'DELETE' },
    ),
  /** Puts the ticket aside, its payments kept on it. */
  counterPark: (id: number) => cartRequest(id, '/park', { method: 'POST', body: JSON.stringify({}) }),
  /** Pays part of what's due; the ticket stays open. */
  counterPayment: async (id: number, body: CounterPartialPaymentRequest) => {
    const result = await request<CounterPaymentResultDto>(`/api/counter/carts/${id}/payments${qs({ revision: cartRevisions.get(id) })}`, {
      method: 'POST',
      body: JSON.stringify(body),
    });
    seen(result.cart);
    return result;
  },
  counterPaymentVoid: (id: number, paymentId: number, reason?: string | null) =>
    cartRequest(id, `/payments/${paymentId}/void`, { method: 'POST', body: JSON.stringify({ reason }) }),
  /** Gives back what was paid beyond the ticket's total. */
  counterRefundExcess: (id: number, tender: PaymentTender, reference?: string | null) =>
    cartRequest(id, '/refund-excess', { method: 'POST', body: JSON.stringify({ tender, reference }) }),
  counterTabUrl: (id: number) => `/api/counter/carts/${id}/tab.html`,
  counterTabPdfUrl: (id: number) => `/api/counter/carts/${id}/tab.pdf`,
  /** Use reward points on the cart: a number of points, or the points an amount of credit costs (0 = none). */
  counterPoints: (id: number, body: { points: number } | { credit: number }) =>
    cartRequest(id, '/points', { method: 'PUT', body: JSON.stringify(body) }),
  /** `payments` cover what earlier payments and the ticket's reward points leave of the total. */
  counterComplete: (id: number, body: CounterCompleteRequest) =>
    request<CounterCompleteResultDto>(`/api/counter/carts/${id}/complete${qs({ revision: cartRevisions.get(id) })}`, {
      method: 'POST',
      body: JSON.stringify(body),
    }),
  /** Sell (load) a gift card in the cart; a null code makes a new number. */
  counterGiftCardAdd: (id: number, code: string | null, amount: number) =>
    cartRequest(id, '/gift-cards', { method: 'POST', body: JSON.stringify({ code, amount }) }),
  giftCard: (code: string) => request<GiftCardDto>(`/api/counter/gift-cards/${encodeURIComponent(code)}`),
  giftCardAdjust: (code: string, amount: number, reason: string) =>
    request<GiftCardDto>(`/api/counter/gift-cards/${encodeURIComponent(code)}/adjust`, {
      method: 'POST',
      body: JSON.stringify({ amount, reason }),
    }),
  giftCardSetDisabled: (code: string, disabled: boolean) =>
    request<GiftCardDto>(`/api/counter/gift-cards/${encodeURIComponent(code)}`, {
      method: 'PUT',
      body: JSON.stringify({ disabled }),
    }),
  counterShift: (siteId?: number) =>
    request<RegisterShiftDto | undefined>(`/api/counter/shifts/current${qs({ siteId })}`).then((r) => r ?? null),
  counterShiftOpen: (siteId: number | undefined, openingFloat: number) =>
    request<RegisterShiftDto>('/api/counter/shifts/open', { method: 'POST', body: JSON.stringify({ siteId, openingFloat }) }),
  counterShiftCash: (id: number, type: CashMovementType, amount: number, reason: string | null) =>
    request<CashMovementDto>(`/api/counter/shifts/${id}/cash`, { method: 'POST', body: JSON.stringify({ type, amount, reason }) }),
  counterShiftClose: (id: number, countedCash: number, notes: string | null) =>
    request<RegisterShiftReportDto>(`/api/counter/shifts/${id}/close`, { method: 'POST', body: JSON.stringify({ countedCash, notes }) }),
  counterShiftReport: (id: number) => request<RegisterShiftReportDto>(`/api/counter/shifts/${id}`),
  counterShifts: (from: string, to: string, siteId?: number) =>
    request<RegisterShiftDto[]>(`/api/counter/shifts${qs({ from, to, siteId })}`),
  counterShiftReportUrl: (id: number) => `/api/counter/shifts/${id}/report.html`,
  counterShiftReportPdfUrl: (id: number) => `/api/counter/shifts/${id}/report.pdf`,
  counterSettings: () => request<CounterSettingsDto>('/api/counter/settings'),
  counterSettingsUpdate: (body: CounterSettingsDto) =>
    request<CounterSettingsDto>('/api/counter/settings', { method: 'PUT', body: JSON.stringify(body) }),

  // Intake (buying singles over the counter)
  /** The settings with `siteId`'s intake location (default: the default site). */
  intakeSettings: (siteId?: number) => request<IntakeSettingsDto>(`/api/intake/settings${qs({ siteId })}`),
  intakeSettingsUpdate: (body: IntakeSettingsDto) =>
    request<IntakeSettingsDto>('/api/intake/settings', { method: 'PUT', body: JSON.stringify(body) }),
  intakeQuote: (priceBasis: IntakePriceBasis, lines: IntakeQuoteLineRequest[], siteId?: number) =>
    request<IntakeQuoteDto>('/api/intake/quote', { method: 'POST', body: JSON.stringify({ priceBasis, lines, siteId }) }),
  intakeAccept: (body: IntakeAcceptRequest) =>
    request<IntakeAcceptResultDto>('/api/intake/accept', { method: 'POST', body: JSON.stringify(body) }),
  intakeHistory: (params: { page?: number; pageSize?: number; customerId?: number; siteId?: number }) =>
    request<IntakePageDto>(`/api/intake${qs(params)}`),
  intakeDetail: (id: number) => request<IntakeDetailDto>(`/api/intake/${id}`),

  // ── Store events ──
  events: (siteId?: number, past = false) => request<StoreEventDto[]>(`/api/events${qs({ siteId, past: past ? 'true' : undefined })}`),
  event: (id: number) => request<StoreEventDetailDto>(`/api/events/${id}`),
  /** Resolves with the ids of every date made. */
  eventCreate: (body: StoreEventRequest) => request<number[]>('/api/events', { method: 'POST', body: JSON.stringify(body) }),
  eventUpdate: (id: number, body: StoreEventRequest, following: boolean) =>
    request<StoreEventDetailDto>(`/api/events/${id}${following ? '?following=true' : ''}`, { method: 'PUT', body: JSON.stringify(body) }),
  eventStatus: (id: number, body: { status: StoreEventStatus; following?: boolean; reason?: string | null }) =>
    request<StoreEventDetailDto>(`/api/events/${id}/status`, { method: 'PUT', body: JSON.stringify(body) }),
  eventDelete: (id: number) => request<void>(`/api/events/${id}`, { method: 'DELETE' }),
  eventSync: (id: number) => request<StoreEventDetailDto>(`/api/events/${id}/sync`, { method: 'POST' }),
  eventRegister: (id: number, body: { customerId: number; playerId: string | null }) =>
    request<StoreEventDetailDto>(`/api/events/${id}/registrations`, { method: 'POST', body: JSON.stringify(body) }),
  eventPlayerId: (id: number, registrationId: number, playerId: string | null) =>
    request<StoreEventDetailDto>(`/api/events/${id}/registrations/${registrationId}`, { method: 'PUT', body: JSON.stringify({ playerId }) }),
  eventCheckIn: (id: number, registrationId: number, checkedIn: boolean) =>
    request<StoreEventDetailDto>(`/api/events/${id}/registrations/${registrationId}/check-in`, { method: checkedIn ? 'POST' : 'DELETE' }),
  eventSeat: (id: number, registrationId: number) =>
    request<StoreEventDetailDto>(`/api/events/${id}/registrations/${registrationId}/seat`, { method: 'POST' }),
  eventCancelRegistration: (id: number, registrationId: number, body: { withoutRefund: boolean; reason: string | null }) =>
    request<StoreEventDetailDto>(`/api/events/${id}/registrations/${registrationId}/cancel`, { method: 'POST', body: JSON.stringify(body) }),
  eventRelease: (id: number) => request<EventActionResultDto>(`/api/events/${id}/release-unclaimed`, { method: 'POST' }),
  eventPrizes: (id: number, prizes: { registrationId: number; amount: number; previous: number }[]) =>
    request<EventActionResultDto>(`/api/events/${id}/prizes`, { method: 'POST', body: JSON.stringify({ prizes }) }),
  eventKits: (id: number) => request<EventActionResultDto>(`/api/events/${id}/kits`, { method: 'POST' }),
  eventRosterCsv: (id: number) => download(`/api/events/${id}/roster.csv`, 'roster.csv'),
  eventSettings: () => request<EventSettingsDto>('/api/events/settings'),
  eventSettingsUpdate: (body: EventSettingsDto) => request<EventSettingsDto>('/api/events/settings', { method: 'PUT', body: JSON.stringify(body) }),
  googleCalendar: () => request<GoogleCalendarStatusDto>('/api/google-calendar'),
  googleCalendarClient: (clientId: string, clientSecret: string | null) =>
    request<GoogleCalendarStatusDto>('/api/google-calendar/client', { method: 'PUT', body: JSON.stringify({ clientId, clientSecret }) }),
  googleCalendarConnect: () => request<{ url: string }>('/api/google-calendar/connect', { method: 'POST' }),
  googleCalendarDisconnect: () => request<GoogleCalendarStatusDto>('/api/google-calendar/disconnect', { method: 'POST' }),
  googleCalendars: () => request<GoogleCalendarDto[]>('/api/google-calendar/calendars'),
  googleCalendarPick: (calendarId: string) =>
    request<GoogleCalendarStatusDto>('/api/google-calendar/calendar', { method: 'PUT', body: JSON.stringify({ calendarId }) }),

  // Inventory (sealed)
  // Reads count only sites the user can read; `siteId` narrows to one (a product held only elsewhere is left out).
  inventoryProducts: (filters: InventoryProductFilters = {}) =>
    request<ProductDto[]>(
      `/api/inventory/products${qs({ ...filters, lowStock: filters.lowStock ? 'true' : undefined })}`,
    ),
  /** What a scanned/typed barcode or SKU names among the store's products (Inventory ▸ Receive). */
  inventoryLookup: (code: string, siteId?: number) =>
    request<InventoryCodeLookupDto>(`/api/inventory/lookup${qs({ code, siteId })}`),
  inventoryValuation: (siteId?: number) =>
    request<InventoryValuationDto>(`/api/inventory/valuation${qs({ siteId })}`),
  inventoryLots: (productId: number, siteId?: number) =>
    request<InventoryLotDto[]>(`/api/inventory/products/${productId}/lots${qs({ siteId })}`),
  inventoryProductCreate: (body: ProductFields) =>
    request<ProductDto>('/api/inventory/products', { method: 'POST', body: JSON.stringify(body) }),
  inventoryProductUpdate: (id: number, body: ProductFields) =>
    request<void>(`/api/inventory/products/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  inventoryProductDelete: (id: number) =>
    request<void>(`/api/inventory/products/${id}`, { method: 'DELETE' }),
  inventoryAddLot: (productId: number, body: LotFields) =>
    request<InventoryLotDto>(`/api/inventory/products/${productId}/lots`, {
      method: 'POST',
      body: JSON.stringify(body),
    }),
  inventoryUpdateLot: (lotId: number, body: LotFields) =>
    request<void>(`/api/inventory/lots/${lotId}`, { method: 'PUT', body: JSON.stringify(body) }),
  inventoryDeleteLot: (lotId: number) =>
    request<void>(`/api/inventory/lots/${lotId}`, { method: 'DELETE' }),
  inventoryCatalogSearch: (q: string, game?: string, take?: number) =>
    request<SealedCatalogProductDto[]>(`/api/inventory/catalog${qs({ q, game, take })}`),
  inventoryUpcLookup: (code: string, game?: string) =>
    request<UpcLookupDto>(`/api/inventory/catalog/upc/${encodeURIComponent(code)}${qs({ game })}`),
  inventoryLink: (productId: number, tcgplayerProductId: number | null) =>
    request<ProductDto>(`/api/inventory/products/${productId}/link`, {
      method: 'PUT',
      body: JSON.stringify({ tcgplayerProductId }),
    }),
  inventoryLinkSuggestions: (game?: string) =>
    request<SealedLinkSuggestionDto[]>(`/api/inventory/link-suggestions${qs({ game })}`),
  inventoryLinkBulk: (links: { productId: number; tcgplayerProductId: number }[]) =>
    request<{ linked: number }>('/api/inventory/link-bulk', { method: 'POST', body: JSON.stringify({ links }) }),

  // Open product + remove from inventory
  openFind: (q: string, siteId?: number) => request<ProductDto[]>(`/api/inventory/open/find${qs({ q, siteId })}`),
  openProduct: (productId: number, siteId?: number) =>
    request<OpenProductDto>(`/api/inventory/open/products/${productId}${qs({ siteId })}`),
  open: (body: OpenProductRequest) =>
    request<OpeningDto>('/api/inventory/open', { method: 'POST', body: JSON.stringify(body) }),
  openings: (siteId?: number, take?: number) => request<OpeningDto[]>(`/api/inventory/openings${qs({ siteId, take })}`),
  opening: (id: number) => request<OpeningDto>(`/api/inventory/openings/${id}`),
  openingUndo: (id: number) => request<OpeningDto>(`/api/inventory/openings/${id}/undo`, { method: 'POST' }),
  // Stock transfers between sites (OmniCard Server)
  transfers: (view?: string, siteId?: number, q?: string) =>
    request<StockTransferSummaryDto[]>(`/api/stock-transfers${qs({ view, siteId, q })}`),
  incomingTransferCount: (siteId?: number) => request<number>(`/api/stock-transfers/incoming-count${qs({ siteId })}`),
  transfersInTransit: (siteId?: number) => request<InTransitItemDto[]>(`/api/stock-transfers/in-transit${qs({ siteId })}`),
  transferSites: () => request<TransferSiteDto[]>('/api/stock-transfers/sites'),
  /** Stock to send: found by words (`q`), or by a scanned `code`. */
  transferStock: (by: { siteId: number; q?: string; code?: string }) =>
    request<TransferStockDto[]>(`/api/stock-transfers/stock${qs(by)}`),
  transferStockOf: (lotIds: number[]) =>
    request<TransferStockDto[]>('/api/stock-transfers/stock', { method: 'POST', body: JSON.stringify({ lotIds }) }),
  transfer: (id: number) => request<StockTransferDto>(`/api/stock-transfers/${id}`),
  createTransfer: (body: StockTransferCreateRequest) =>
    request<StockTransferDto>('/api/stock-transfers', { method: 'POST', body: JSON.stringify(body) }),
  updateTransfer: (id: number, body: StockTransferUpdateRequest) =>
    request<StockTransferDto>(`/api/stock-transfers/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  submitTransfer: (id: number, revision: number) =>
    request<StockTransferDto>(`/api/stock-transfers/${id}/submit`, { method: 'POST', body: JSON.stringify({ revision }) }),
  /** 409 with `code: "listed"` when listings must end first: ask, then send `endListings`. */
  dispatchTransfer: (id: number, body: StockTransferDispatchRequest) =>
    request<StockTransferDto>(`/api/stock-transfers/${id}/dispatch`, { method: 'POST', body: JSON.stringify(body) }),
  cancelTransfer: (id: number, revision: number, reason: string | null) =>
    request<StockTransferDto>(`/api/stock-transfers/${id}/cancel`, { method: 'POST', body: JSON.stringify({ revision, reason }) }),
  /** The ids of the transfer's items a scanned code names. */
  findInTransfer: (id: number, code: string) => request<number[]>(`/api/stock-transfers/${id}/find${qs({ code })}`),
  receiveTransfer: (id: number, body: StockTransferReceiveRequest) =>
    request<StockTransferDto>(`/api/stock-transfers/${id}/receive`, { method: 'POST', body: JSON.stringify(body) }),
  transferPdf: (id: number, kind: 'packing-slip' | 'discrepancies', number: string) =>
    download(`/api/stock-transfers/${id}/${kind}.pdf`, `${number}-${kind}.pdf`),
  writeOffTarget: (lotId: number) => request<WriteOffTargetDto>(`/api/inventory/lots/${lotId}/write-off`),
  writeOffTargets: (lotIds: number[]) =>
    request<WriteOffTargetDto[]>(`/api/inventory/lots/write-off?${lotIds.map((id) => `ids=${id}`).join('&')}`),
  searchWriteOffTargets: (q: string, siteId?: number, game?: string) =>
    request<WriteOffTargetDto[]>(`/api/inventory/write-off-targets${qs({ q, siteId, game })}`),
  writeOff: (body: WriteOffRequest) =>
    request<WriteOffDto>('/api/inventory/write-offs', { method: 'POST', body: JSON.stringify(body) }),
  writeOffBatch: (body: WriteOffBatchRequest) =>
    request<WriteOffDto[]>('/api/inventory/write-offs/batch', { method: 'POST', body: JSON.stringify(body) }),
  voidWriteOff: (id: number, reason: string) =>
    request<WriteOffDto>(`/api/inventory/write-offs/${id}/void`, { method: 'POST', body: JSON.stringify({ reason }) }),
  customerGifts: (customerId: number) => request<WriteOffDto[]>(`/api/inventory/write-offs${qs({ customerId })}`),
  reportCustomerPurchases: (query: CustomerPurchaseQuery) =>
    request<CustomerPurchaseReportDto>(`/api/reports/customer-purchases${qs({ ...query })}`),
  reportWriteOffs: (from: string, to: string, siteId?: number) =>
    request<WriteOffDto[]>(`/api/reports/write-offs${qs({ from, to, siteId })}`),
  reportShrinkage: (q: ShrinkageReportQuery) => request<ShrinkageReportDto>(`/api/reports/shrinkage${qs({ ...q })}`),
  reportShrinkageCsvUrl: (q: ShrinkageReportQuery) => `/api/reports/shrinkage.csv${qs({ ...q })}`,
  accountingChart: () => request<AccountingChartDto>('/api/accounting/chart'),
  accountingChartSave: (body: AccountingChartUpdateRequest) =>
    request<AccountingChartDto>('/api/accounting/chart', { method: 'PUT', body: JSON.stringify(body) }),
  accountingJournal: (q: AccountingJournalQuery) => request<AccountingJournalPreviewDto>(`/api/accounting/journal${qs({ ...q })}`),
  accountingJournalPdfUrl: (q: AccountingJournalQuery) => `/api/accounting/journal.pdf${qs({ ...q })}`,
  /** Downloads the import file and marks its days exported. */
  accountingExport: (q: AccountingJournalQuery & { confirmReExport?: boolean }) => postDownload('/api/accounting/exports', q, 'journal.csv'),
  accountingExports: (siteId?: number) => request<AccountingExportBatchDto[]>(`/api/accounting/exports${qs({ siteId })}`),
  salesTaxReport: (from: string, to: string, siteId?: number) =>
    request<SalesTaxReportDto>(`/api/accounting/sales-tax${qs({ from, to, siteId })}`),
  salesTaxFileUrl: (type: 'csv' | 'pdf', from: string, to: string, siteId?: number) =>
    `/api/accounting/sales-tax.${type}${qs({ from, to, siteId })}`,
  reportShrinkagePdfUrl: (q: ShrinkageReportQuery) => `/api/reports/shrinkage.pdf${qs({ ...q })}`,

  // Import / Export
  exportUrl: (format: string, game?: string, q?: string) =>
    `/api/export/collection${qs({ format, game, q })}`,
  exportSelection: async (ids: number[], format: string) => {
    const res = await fetch('/api/export/selection', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ ids, format }),
      credentials: 'same-origin',
    });
    if (!res.ok) {
      let message = res.statusText || `HTTP ${res.status}`;
      try {
        const b = await res.json();
        if (b?.error) message = b.error;
      } catch {
        /* non-JSON error body */
      }
      throw new ApiError(res.status, message);
    }
    const blob = await res.blob();
    const disposition = res.headers.get('Content-Disposition') ?? '';
    const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition);
    const filename = match ? decodeURIComponent(match[1]) : `selection-${format}.csv`;
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
  },
  importCsv: async (file: File, skipDuplicates: boolean, targetContainerId?: number) => {
    const form = new FormData();
    form.append('file', file);
    const res = await fetch(`/api/import/csv${qs({ skipDuplicates, targetContainerId })}`, {
      method: 'POST',
      body: form,
      credentials: 'same-origin',
    });
    if (!res.ok) {
      let message = res.statusText || `HTTP ${res.status}`;
      try {
        const b = await res.json();
        if (b?.error) message = b.error;
      } catch {
        /* ignore */
      }
      throw new ApiError(res.status, message);
    }
    return announceHolds((await res.json()) as CsvImportResultDto);
  },
  /** Import a Moxfield/Archidekt deck URL straight into a location as owned lots. */
  importUrl: (body: { url: string; game: string; containerId: number; condition: string; skipDuplicates: boolean }) =>
    request<ImportUrlResultDto>('/api/import/url', { method: 'POST', body: JSON.stringify(body) }),
  /** All-or-nothing CSV import into one location (the Location view's Import). A rejected import
   *  throws an ApiError (422) whose body is a LocationImportFailureDto listing every problem. */
  importCsvToLocation: (locationId: number, file: File, lane: string | null = null) => {
    const form = new FormData();
    form.append('file', file);
    if (lane) form.append('lane', lane);
    return postForm<LocationImportResultDto>(`/api/import/location/${locationId}/csv`, form);
  },
  /** All-or-nothing Moxfield/Archidekt deck import into one location (422 + LocationImportFailureDto on rejection). */
  importUrlToLocation: (locationId: number, body: { url: string; condition: string; lane?: string | null }) =>
    request<LocationImportResultDto>(`/api/import/location/${locationId}/url`, {
      method: 'POST',
      body: JSON.stringify(body),
    }),
  decklistCheck: (body: DecklistCheckRequest) =>
    request<DecklistCheckDto>('/api/decklist/check', { method: 'POST', body: JSON.stringify(body) }),
  /** Download the printable pull list (owned copies to pull, with tick-boxes) for a decklist. */
  decklistPullListPdf: (body: DecklistCheckRequest) =>
    postDownload('/api/decklist/pull-list.pdf', body, 'pull-list.pdf'),
  /** Download the printable missing-cards list (with prices and tick-boxes) for a decklist. */
  decklistMissingListPdf: (body: DecklistCheckRequest) =>
    postDownload('/api/decklist/missing-list.pdf', body, 'missing-cards.pdf'),
  /** Move a decklist check's picks into a deck box (stacks are split so only the needed copies move). */
  decklistMoveToDeckBox: (containerId: number, picks: { lotId: number; quantity: number }[]) =>
    request<{ moved: number }>('/api/decklist/move-to-deck-box', {
      method: 'POST',
      body: JSON.stringify({ containerId, picks }),
    }),

  // Trades (read-only history)
  trades: () => request<TradeSummaryDto[]>('/api/trades'),

  // Trade builder (in-progress draft session → applied to the collection on finalize)
  tradeSession: () =>
    request<{ session: TradeSessionState | null }>('/api/trade-session').then((r) => r.session),
  tradeStart: () =>
    request<{ session: TradeSessionState }>('/api/trade-session/start', { method: 'POST' }).then((r) => r.session),
  tradeAddOwned: (lotId: number) =>
    request<{ session: TradeSessionState }>('/api/trade-session/add-owned', {
      method: 'POST',
      body: JSON.stringify({ lotId }),
    }).then((r) => r.session),
  tradeRemoveItem: (index: number) =>
    request<{ session: TradeSessionState }>('/api/trade-session/remove-item', {
      method: 'POST',
      body: JSON.stringify({ index }),
    }).then((r) => r.session),
  tradeAddOffDb: (name: string, value: number | null, photo: File | null) => {
    const form = new FormData();
    if (name) form.append('name', name);
    if (value != null) form.append('value', String(value));
    if (photo) form.append('photo', photo);
    return postForm<{ session: TradeSessionState }>('/api/trade-session/add-offdb', form).then((r) => r.session);
  },
  tradeFinalize: (note: string, receivedValue: number | null, receivedPhoto: File | null) => {
    const form = new FormData();
    if (note) form.append('note', note);
    if (receivedValue != null) form.append('receivedValue', String(receivedValue));
    if (receivedPhoto) form.append('receivedPhoto', receivedPhoto);
    return postForm<{ applied: number }>('/api/trade-session/finalize', form);
  },
  tradeCancel: () => request<void>('/api/trade-session/cancel', { method: 'POST' }),
  tradeSearch: (q: string) =>
    request<{ results: TradeSearchResult[] }>(`/api/trade-session/search${qs({ q })}`).then((r) => r.results),

  // Card lists
  lists: (game: string) => request<CardListDto[]>(`/api/lists${qs({ game })}`),
  listCreate: (name: string, game: string) =>
    request<CardListDto>('/api/lists', { method: 'POST', body: JSON.stringify({ name, game }) }),
  listRename: (id: number, name: string) =>
    request<void>(`/api/lists/${id}`, { method: 'PUT', body: JSON.stringify({ name }) }),
  listDelete: (id: number) => request<void>(`/api/lists/${id}`, { method: 'DELETE' }),
  listItems: (id: number, siteId?: number) => request<CardListItemDto[]>(`/api/lists/${id}/items${qs({ siteId })}`),
  /** Add a single "wholly new" card (chosen from the catalog) to a list. Records a printing reference
   * only — no lot is created and the collection is untouched. */
  listAddItem: (id: number, body: AddListItemRequest) =>
    request<CardListItemDto>(`/api/lists/${id}/items`, { method: 'POST', body: JSON.stringify(body) }),
  /** Add a card the user already owns to a list by referencing an existing lot. The lot is not moved or
   * mutated; on commit the referenced copies are relocated to the target location instead of duplicated. */
  listAddFromCollection: (id: number, lotId: number, quantity: number) =>
    request<CardListItemDto>(`/api/lists/${id}/items/from-collection`, {
      method: 'POST',
      body: JSON.stringify({ lotId, quantity }),
    }),
  listRemoveItem: (itemId: number) =>
    request<void>(`/api/lists/items/${itemId}`, { method: 'DELETE' }),
  listSetItemQuantity: (itemId: number, quantity: number) =>
    request<void>(`/api/lists/items/${itemId}`, { method: 'PUT', body: JSON.stringify({ quantity }) }),
  listRefreshPrices: (id: number) =>
    request<void>(`/api/lists/${id}/refresh-prices`, { method: 'POST' }),
  /** Fulfil a list: owned copies (exact printing) move to `moveToContainerId`, copies not in the collection
   * are created as new lots at `addToContainerId`. Omit either to do only the other half. Done copies come
   * off the list; an emptied list is deleted. */
  listFulfill: (id: number, body: FulfillListRequest, siteId?: number) =>
    request<FulfillListResultDto>(`/api/lists/${id}/fulfill${qs({ siteId })}`, { method: 'POST', body: JSON.stringify(body) }),
  /** Download the whole list as a printable PDF (quantities, owned counts, prices). */
  listPrintPdf: (id: number, siteId?: number) => download(`/api/lists/${id}/print.pdf${qs({ siteId })}`, 'list.pdf'),
  /** Download the pick list: owned copies to pull, grouped by location, with tick-boxes. */
  listPickListPdf: (id: number, siteId?: number) =>
    download(`/api/lists/${id}/pick-list.pdf${qs({ siteId })}`, 'pick-list.pdf'),
  /** Download the buy list: copies not in the collection, with prices and tick-boxes. */
  listBuyListPdf: (id: number, siteId?: number) =>
    download(`/api/lists/${id}/buy-list.pdf${qs({ siteId })}`, 'buy-list.pdf'),
  /** The list (or its to-buy / owned part) as decklist text ("1x Aragorn, the Uniter (LTR) 192") or CSV. */
  listExportText: (id: number, scope: ListExportScope, format: ListExportFormat, siteId?: number) =>
    requestText(`/api/lists/${id}/export${qs({ scope, format, siteId })}`),
  /** Download the same export as a .txt / .csv file. */
  listExportDownload: (id: number, scope: ListExportScope, format: ListExportFormat, siteId?: number) =>
    download(`/api/lists/${id}/export${qs({ scope, format, siteId })}`, format === 'csv' ? 'list.csv' : 'list.txt'),
  /** Import a Moxfield/Archidekt decklist URL. Omit `listId` to create a new list named after the deck. */
  listImportUrl: (url: string, game: string, listId?: number, language?: string | null) =>
    request<ImportListResultDto>('/api/lists/import-url', {
      method: 'POST',
      body: JSON.stringify({ url, game, listId, language: language || null }),
    }),
  /** Force a list's card language (`null` = any language). */
  listSetLanguage: (id: number, language: string | null) =>
    request<void>(`/api/lists/${id}/language`, { method: 'PUT', body: JSON.stringify({ language }) }),
  /** Re-fetch the list's deck (its stored URL, or `url`) and return the changes, without applying them. */
  listUpdatePreview: (id: number, url?: string, siteId?: number) =>
    request<ListUpdatePreviewDto>(`/api/lists/${id}/update-preview${qs({ siteId })}`, {
      method: 'POST',
      body: JSON.stringify({ url: url || null }),
    }),
  /** Apply the approved update rows and remember `url` as the list's source. */
  listUpdateApply: (id: number, url: string, rows: ListUpdateRowDto[]) =>
    request<void>(`/api/lists/${id}/update-apply`, { method: 'POST', body: JSON.stringify({ url, rows }) }),
  /** Owned copies of other printings that could stand in for cards the collection is missing. */
  listSubstitutes: (id: number, siteId?: number) =>
    request<ListItemSubstitutesDto[]>(`/api/lists/${id}/substitutes${qs({ siteId })}`, { method: 'POST' }),
  /** Apply approved stand-ins. */
  listApplySubstitutes: (id: number, substitutions: ListSubstitutionDto[], siteId?: number) =>
    request<void>(`/api/lists/${id}/substitutes/apply${qs({ siteId })}`, {
      method: 'POST',
      body: JSON.stringify({ substitutions }),
    }),

  // Catalog refresh
  catalogStatus: () => request<CatalogStatusDto>('/api/catalog/status'),
  catalogLanguages: () => request<CatalogLanguagesDto[]>('/api/catalog/languages'),
  catalogSetLanguages: (game: string, languages: string[]) =>
    request<CatalogLanguagesDto>('/api/catalog/languages', {
      method: 'PUT',
      body: JSON.stringify({ game, languages }),
    }),
  catalogRefresh: (game: string, operation: 'prices' | 'bulk' | 'hashes' | 'images' | 'setcodes' | 'sealed') =>
    request<void>('/api/catalog/refresh', {
      method: 'POST',
      body: JSON.stringify({ game, operation }),
    }),
  catalogSchedule: () => request<CatalogScheduleResponse>('/api/catalog/schedule'),
  catalogSetCodes: (game: string) =>
    request<CatalogSetCodesDto>(`/api/catalog/set-codes/${encodeURIComponent(game)}`),
  /** Admin only. A code equal to TCGplayer's removes the override. */
  catalogSaveSetCode: (game: string, groupId: number, setCode: string, note: string | null) =>
    request<CatalogSetCodesDto>(`/api/catalog/set-codes/${encodeURIComponent(game)}/${groupId}`, {
      method: 'PUT',
      body: JSON.stringify({ setCode, note }),
    }),
  /** Admin only. */
  catalogRemoveSetCode: (game: string, groupId: number) =>
    request<CatalogSetCodesDto>(`/api/catalog/set-codes/${encodeURIComponent(game)}/${groupId}`, {
      method: 'DELETE',
    }),
  /** Admin only. */
  catalogSetSchedule: (schedule: CatalogScheduleDto) =>
    request<CatalogScheduleResponse>('/api/catalog/schedule', {
      method: 'PUT',
      body: JSON.stringify(schedule),
    }),
  /** Admin only: run the saved schedule's games + updates now. */
  catalogRunSchedule: () => request<void>('/api/catalog/schedule/run', { method: 'POST' }),
  /** Per game: how many sets its catalog holds (0 = no card data yet). The Personal welcome uses it. */
  catalogSummary: () => request<CatalogGameSummaryDto[]>('/api/catalog/summary'),

  // OmniCard Personal backups (Settings ▸ Backup)
  backups: () => request<BackupListDto>('/api/backups'),
  backupCreate: () => request<BackupDto>('/api/backups', { method: 'POST' }),
  backupDelete: (name: string) => request<void>(`/api/backups/${encodeURIComponent(name)}`, { method: 'DELETE' }),
  backupDownloadUrl: (name: string) => `/api/backups/${encodeURIComponent(name)}/download`,
  backupUpload: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return postForm<BackupDto>('/api/backups/upload', form);
  },
  /** OmniCard stops and restores the backup when it starts again. */
  backupRestore: (name: string) =>
    request<{ restarting: boolean }>(`/api/backups/${encodeURIComponent(name)}/restore`, { method: 'POST' }),

  // Moving to OmniCard Server: Personal writes transfer files; Server imports one (uploaded in pieces like a
  // scan zip: each says where it starts, a 409 carries `received`, where to carry on from).
  transferExport: () => request<TransferExportStatusDto>('/api/transfer/export'),
  transferExportStart: () => request<TransferExportStatusDto>('/api/transfer/export', { method: 'POST' }),
  transferExportDelete: (name: string) =>
    request<void>(`/api/transfer/export/${encodeURIComponent(name)}`, { method: 'DELETE' }),
  transferExportDownloadUrl: (name: string) => `/api/transfer/export/${encodeURIComponent(name)}/download`,
  transferImportStatus: () => request<TransferImportStatusDto>('/api/transfer/import'),
  transferImport: (id: string) => request<TransferImportDto>(`/api/transfer/import/${encodeURIComponent(id)}`),
  transferImportStart: (req: TransferImportStartRequest) =>
    request<TransferImportDto>('/api/transfer/import', { method: 'POST', body: JSON.stringify(req) }),
  transferImportPiece: async (id: string, offset: number, piece: Blob, signal?: AbortSignal): Promise<number> => {
    const res = await fetch(`/api/transfer/import/${encodeURIComponent(id)}${qs({ offset })}`, {
      method: 'PUT',
      body: piece,
      headers: { 'Content-Type': 'application/octet-stream' },
      credentials: 'same-origin',
      signal,
    });
    let body: { received?: number; error?: string } | undefined;
    try {
      body = await res.json();
    } catch {
      /* non-JSON answer (a proxy's error page) */
    }
    if (!res.ok) throw new ApiError(res.status, body?.error || res.statusText || `HTTP ${res.status}`, body);
    return body?.received ?? offset + piece.size;
  },
  transferImportFinish: (id: string) =>
    request<TransferImportDto>(`/api/transfer/import/${encodeURIComponent(id)}/finish`, { method: 'POST' }),
  transferImportCancel: (id: string) =>
    request<void>(`/api/transfer/import/${encodeURIComponent(id)}`, { method: 'DELETE' }),

  // eBay
  ebayStatus: () => request<EbayStatusDto>('/api/ebay/status'),
  /** Top-level navigation URL to start the eBay OAuth consent flow. */
  ebayConnectUrl: '/api/ebay/connect',
  /** Finish connecting without a callback: the address eBay showed after consent, or the bare code.
   * A 400 body carries `reason`: "noCode" (nothing found in the input) or "rejected" (eBay refused it). */
  ebayConnectWithCode: (input: string) =>
    request<EbayStatusDto>('/api/ebay/connect/code', { method: 'POST', body: JSON.stringify({ input }) }),
  ebayDisconnect: () => request<void>('/api/ebay/disconnect', { method: 'POST' }),
  ebaySetup: () => request<EbaySetupResultDto>('/api/ebay/setup', { method: 'POST' }),
  ebaySelling: () => request<EbaySellingSettingsDto>('/api/ebay/selling'),
  ebaySellingSave: (body: EbaySellingSettingsDto) =>
    request<EbaySellingSettingsDto>('/api/ebay/selling', { method: 'PUT', body: JSON.stringify(body) }),

  // eBay order sync (issue #308): orders, money, watchers, notifications
  ebaySyncStatus: () => request<EbaySyncStatusDto>('/api/ebay/sync/status'),
  ebaySyncSave: (body: EbaySyncSettingsDto) =>
    request<EbaySyncStatusDto>('/api/ebay/sync/settings', { method: 'PUT', body: JSON.stringify(body) }),
  /** Runs the named parts now (orders, finances, engagement, tracking, drift; none = all). */
  ebaySyncRun: (parts: string[] = []) =>
    request<EbaySyncRunResultDto>('/api/ebay/sync/run', { method: 'POST', body: JSON.stringify({ parts }) }),
  ebaySyncNotificationsOn: () =>
    request<EbaySubscribeResultDto>('/api/ebay/sync/notifications', { method: 'POST' }),
  ebaySyncNotificationsTest: () => request<void>('/api/ebay/sync/notifications/test', { method: 'POST' }),
  ebaySyncLog: (take = 100) => request<EbaySyncLogEntryDto[]>(`/api/ebay/sync/log${qs({ take })}`),
  ebayPayouts: (take = 50) => request<EbayPayoutListDto>(`/api/ebay/sync/payouts${qs({ take })}`),
  ebayToShip: (siteId?: number | null) =>
    request<{ count: number }>(`/api/ebay/sync/to-ship${qs({ siteId: siteId ?? undefined })}`),
  ebayOrder: (orderId: number) => request<EbayOrderDto>(`/api/ebay/sync/orders/${orderId}`),
  ebayOrderPushTracking: (orderId: number) =>
    request<EbayOrderDto>(`/api/ebay/sync/orders/${orderId}/tracking`, { method: 'POST' }),
  ebayOrderRefresh: (orderId: number) =>
    request<EbayOrderDto>(`/api/ebay/sync/orders/${orderId}/refresh`, { method: 'POST' }),
  /** Offer a discount to a listing's interested buyers; eBay picks them and never names them. */
  ebaySendOffer: (body: EbaySendOfferBody) =>
    request<EbaySendOfferResultDto>('/api/ebay/sync/offers', { method: 'POST', body: JSON.stringify(body) }),

  // In-app notifications
  notifications: (after?: number) =>
    request<NotificationListDto>(`/api/notifications${qs({ take: 30, after })}`),
  notificationsSeen: (upToId: number) =>
    request<void>('/api/notifications/seen', { method: 'POST', body: JSON.stringify({ upToId }) }),

  // Scan (server-side image matching)
  /** `language` is the scan session's card language (blank = auto: read off the card / taken from
   * the matched printing). `scanner` is the scanner profile the image came from (blank = the default of
   * `locationId`'s site, else the overall default; `reference` for webcam / photo captures, already in the
   * reference layout). */
  scanMatch: async (
    image: File,
    game: string,
    isFoil: boolean,
    sets?: string[],
    language?: string,
    scanner?: string,
    locationId?: number | null,
  ) => {
    const form = new FormData();
    form.append('image', image);
    form.append('game', game);
    form.append('isFoil', String(isFoil));
    if (language) form.append('language', language);
    if (scanner) form.append('scanner', scanner);
    if (locationId) form.append('locationId', String(locationId));
    // One `set` entry per chosen art-fallback set; the server unions them.
    for (const s of sets ?? []) if (s) form.append('set', s);
    const res = await fetch('/api/scan/match', {
      method: 'POST',
      body: form,
      credentials: 'same-origin',
    });
    if (!res.ok) {
      let message = res.statusText || `HTTP ${res.status}`;
      try {
        const b = await res.json();
        if (b?.error) message = b.error;
      } catch {
        /* ignore */
      }
      throw new ApiError(res.status, message);
    }
    return (await res.json()) as ScanMatchDto;
  },
  // `sets` scopes the correction search to the chosen "Sets (art fallback)" (empty ⇒ all sets); the
  // server unions them, mirroring the set constraint used for auto-matching. `langs` likewise keeps only
  // catalog rows in those languages (empty ⇒ every language).
  /** `nameOrNumber`: a `q` that reads as a collector number ("0019", "LOB-EN019") also finds the printings
   *  with that number, listed first. */
  // `setQuery` (a typed set code/name) overrides `sets`; with several `sets`, results come set by set in order.
  scanSearch: (
    game: string,
    q: string,
    sets?: string[],
    cn?: string,
    langs?: string[],
    nameOrNumber?: boolean,
    setQuery?: string,
  ) => {
    const sp = new URLSearchParams({ game });
    if (q) sp.set('q', q);
    if (cn) sp.set('cn', cn);
    if (setQuery) sp.set('setQuery', setQuery);
    for (const s of sets ?? []) if (s) sp.append('set', s);
    for (const l of langs ?? []) if (l) sp.append('lang', l);
    if (nameOrNumber) sp.set('nameOrNumber', 'true');
    return request<ScanSearchResultDto[]>(`/api/scan/search?${sp.toString()}`);
  },
  scanFoilTypes: (game: string) => request<string[]>(`/api/scan/foil-types${qs({ game })}`),
  // `applyTagRules` has the server apply the tag rules to the new cards — for one-step adds with no
  // review. The Scan page leaves it off: its review already shows (and lets the user remove) rule tags.
  // `applyBuyList` counts the cards against the Buy List and sets wanted copies aside: the Scan page
  // turns it on; one-step adds leave it off, so a card added to a location stays there.
  /** `lane`: the lane of a box split into lanes the cards go into (null = each card's own, else automatic). */
  scanCommit: (
    containerId: number,
    items: ScanCommitItem[],
    applyTagRules = false,
    applyBuyList = false,
    lane: string | null = null,
  ) =>
    request<ScanCommitResultDto>('/api/scan/commit', {
      method: 'POST',
      body: JSON.stringify({ containerId, items, applyTagRules, applyBuyList, lane }),
    }),
  /** The automatic lane (lane rules first) each scanned, unsaved card would get in a box split into lanes. */
  scanLaneSuggestions: (containerId: number, game: string, items: ScanTagRuleItem[]) =>
    request<{ key: string; lane: string | null }[]>('/api/scan/lane-suggestions', {
      method: 'POST',
      body: JSON.stringify({ containerId, game, items }),
    }),
  /** Which scanned, not-yet-saved cards of one game are on its Buy List. */
  /** `locationId` is where they'll go, so its site's own list applies (with the global one); without it
   * every site's list flags. */
  scanBuyList: (game: string, items: ScanTagRuleItem[], locationId?: number) =>
    request<ScanBuyListResultDto[]>('/api/scan/buy-list', {
      method: 'POST',
      body: JSON.stringify({ game, items, locationId }),
    }),
  /** Current market prices for scanned cards of one game in the given finishes (after a correction or a
   * finish change; at most 500 per call). */
  scanPrices: (game: string, cards: ScanPriceKey[]) =>
    request<ScanPriceDto[]>('/api/scan/prices', {
      method: 'POST',
      body: JSON.stringify({ game, cards }),
    }),
  /** The enabled tag rules' tags for scanned, not-yet-saved cards of one game. */
  scanTagRules: (game: string, items: ScanTagRuleItem[]) =>
    request<ScanTagRuleResultDto[]>('/api/scan/tag-rules', {
      method: 'POST',
      body: JSON.stringify({ game, items }),
    }),
  /** The scanned cards of one game that DON'T match a validation query. */
  scanValidate: (game: string, query: string, items: ScanTagRuleItem[]) =>
    request<ScanValidationResultDto>('/api/scan/validate', {
      method: 'POST',
      body: JSON.stringify({ game, query, items }),
    }),
  scanValidationRules: (game: string) =>
    request<ScanValidationRuleDto[]>(`/api/scan/validation-rules${qs({ game })}`),
  /** Save a validation rule; one with the same name for the game is replaced. */
  scanValidationRuleSave: (game: string, name: string, query: string) =>
    request<ScanValidationRuleDto>('/api/scan/validation-rules', {
      method: 'POST',
      body: JSON.stringify({ game, name, query }),
    }),
  scanValidationRuleDelete: (id: number) =>
    request<void>(`/api/scan/validation-rules/${id}`, { method: 'DELETE' }),
  // ---- Labels ----
  labelTemplates: () => request<LabelTemplateDto[]>('/api/labels/templates'),
  labelTemplateCreate: (input: LabelTemplateInput) =>
    request<LabelTemplateDto>('/api/labels/templates', { method: 'POST', body: JSON.stringify(input) }),
  labelTemplateUpdate: (id: number, input: LabelTemplateInput) =>
    request<LabelTemplateDto>(`/api/labels/templates/${id}`, { method: 'PUT', body: JSON.stringify(input) }),
  labelTemplateDelete: (id: number) => request<void>(`/api/labels/templates/${id}`, { method: 'DELETE' }),
  /** The label values for the selected cards, or every card in a location. */
  labelData: (req: LabelDataRequest) =>
    request<LabelDataDto>('/api/labels/data', { method: 'POST', body: JSON.stringify(req) }),
  // Export staged scans WITHOUT adding them to the collection. One format ⇒ that file; several ⇒ a
  // zip with one file per format. `fileName` is the base name (no extension).
  scanExport: (formats: string[], items: ScanCommitItem[], fileName: string) =>
    postDownload(
      '/api/scan/export',
      { formats, items, fileName },
      formats.length === 1 ? `${fileName}-${formats[0]}.csv` : `${fileName}.zip`,
    ),
  // Location audit: the confirmed scans become the source of truth for the location (matched cards
  // kept, absent cards deleted, new cards added). Returns the per-bucket summary.
  /** `lane`: audit only that lane of a box split into lanes. `missing`: record the copies not found as
   * shrinkage (needs inventory.writeoff) instead of only removing them. */
  auditCommit: (
    containerId: number,
    items: ScanCommitItem[],
    lane: string | null = null,
    missing: { reason: ShrinkageReason; note?: string | null } | null = null,
  ) =>
    request<AuditCommitResultDto>('/api/scan/audit-commit', {
      method: 'POST',
      body: JSON.stringify({ containerId, items, lane, missingReason: missing?.reason ?? null, missingNote: missing?.note ?? null }),
    }),

  // Scan batches: images dropped in a watched folder, matched in the background. Changing a batch's
  // items requires holding its claim (a 409 means someone else has it, or it closed).
  scanBatches: () => request<ScanBatchSummaryDto[]>('/api/scan/batches'),
  scanBatchCount: () => request<{ unclaimed: number }>('/api/scan/batches/count'),
  scanBatch: (id: number) => request<ScanBatchDto>(`/api/scan/batches/${id}`),
  /** Start waiting (Collecting) batches now — the listed ones, or all when none are given. */
  scanBatchRun: (batchIds: number[] = []) =>
    request<{ started: number }>('/api/scan/batches/run', { method: 'POST', body: JSON.stringify({ batchIds }) }),
  /** Take every committed/discarded batch off the list (they're only hidden; open batches stay). */
  scanBatchClearCompleted: () =>
    request<{ cleared: number }>('/api/scan/batches/clear-completed', { method: 'POST' }),
  scanBatchClaim: (id: number, force = false) =>
    request<ScanBatchSummaryDto>(`/api/scan/batches/${id}/claim${qs({ force: force || undefined })}`, {
      method: 'POST',
    }),
  scanBatchRelease: (id: number) => request<void>(`/api/scan/batches/${id}/release`, { method: 'POST' }),
  scanBatchSaveItems: (id: number, edits: ScanBatchItemEdit[]) =>
    request<void>(`/api/scan/batches/${id}/items`, { method: 'PUT', body: JSON.stringify(edits) }),
  scanBatchRemove: (id: number, itemIds: number[]) =>
    request<{ batchClosed: boolean }>(`/api/scan/batches/${id}/items/remove`, {
      method: 'POST',
      body: JSON.stringify({ itemIds }),
    }),
  /** `scanner`: read the images as this scanner profile from now on (omit = keep each one's). */
  scanBatchRematch: (id: number, itemIds: number[], scanner?: string) =>
    request<void>(`/api/scan/batches/${id}/items/rematch`, {
      method: 'POST',
      body: JSON.stringify({ itemIds, scanner: scanner ?? null }),
    }),
  /** Match the whole batch again (after matching improved): the cards nobody confirmed or corrected, or
   * with `all` every card (dropping confirmations and corrections). Needs the batch unclaimed or yours. */
  scanBatchRematchAll: (id: number, all: boolean) =>
    request<{ queued: number }>(`/api/scan/batches/${id}/rematch`, {
      method: 'POST',
      body: JSON.stringify({ all }),
    }),
  scanBatchCommit: (id: number, containerId: number, itemIds: number[], lane: string | null = null) =>
    request<ScanBatchCommitResultDto>(`/api/scan/batches/${id}/commit`, {
      method: 'POST',
      body: JSON.stringify({ containerId, itemIds, lane }),
    }),
  scanBatchDiscard: (id: number) => request<void>(`/api/scan/batches/${id}/discard`, { method: 'POST' }),
  /** Start preparing a batch's diagnostics file (scans, matches, corrections) to send to the developer. */
  scanBatchDiagnosticsStart: (id: number, req: ScanBatchDiagnosticsRequest) =>
    request<ScanBatchDiagnosticsJobDto>(`/api/scan/batches/${id}/diagnostics`, {
      method: 'POST',
      body: JSON.stringify(req),
    }),
  scanBatchDiagnostics: (jobId: string) =>
    request<ScanBatchDiagnosticsJobDto>(`/api/scan/batches/diagnostics/${encodeURIComponent(jobId)}`),
  scanBatchDiagnosticsDownloadUrl: (jobId: string) =>
    `/api/scan/batches/diagnostics/${encodeURIComponent(jobId)}/download`,
  // Save the Scan page's scans as a batch: start (hidden, claimed by you), one upload per image, then
  // finish (released for anyone to review) — or cancel to throw a half-sent one away.
  scanBatchUploadStart: (req: ScanBatchUploadStartRequest) =>
    request<{ id: number; name: string }>('/api/scan/batches/upload', { method: 'POST', body: JSON.stringify(req) }),
  scanBatchUploadItem: (id: number, image: Blob, item: ScanBatchUploadItem, signal?: AbortSignal) => {
    const form = new FormData();
    form.append('image', image, image instanceof File && image.name ? image.name : 'scan.jpg');
    form.append('item', JSON.stringify(item));
    return postForm<{ duplicate: boolean }>(`/api/scan/batches/${id}/upload`, form, signal);
  },
  scanBatchUploadFinish: (id: number) =>
    request<ScanBatchUploadFinishedDto>(`/api/scan/batches/${id}/upload/finish`, { method: 'POST' }),
  scanBatchUploadCancel: (id: number) => request<void>(`/api/scan/batches/${id}/upload/cancel`, { method: 'POST' }),
  // Upload a zip of scans (Scan ▸ Upload zip): start, send it in pieces (each says where it starts; a 409
  // carries `received`, where to carry on from), then finish — the server unpacks it into batches.
  scanZipLimits: () => request<ScanZipUploadLimitsDto>('/api/scan/batches/zip/limits'),
  scanZipUploads: () => request<ScanZipUploadDto[]>('/api/scan/batches/zip'),
  scanZipUpload: (id: string) => request<ScanZipUploadDto>(`/api/scan/batches/zip/${encodeURIComponent(id)}`),
  scanZipStart: (req: ScanZipUploadStartRequest) =>
    request<ScanZipUploadDto>('/api/scan/batches/zip', { method: 'POST', body: JSON.stringify(req) }),
  scanZipPiece: async (id: string, offset: number, piece: Blob, signal?: AbortSignal): Promise<number> => {
    const res = await fetch(`/api/scan/batches/zip/${encodeURIComponent(id)}${qs({ offset })}`, {
      method: 'PUT',
      body: piece,
      headers: { 'Content-Type': 'application/octet-stream' },
      credentials: 'same-origin',
      signal,
    });
    let body: { received?: number; error?: string } | undefined;
    try {
      body = await res.json();
    } catch {
      /* non-JSON answer (a proxy's error page) */
    }
    if (!res.ok) throw new ApiError(res.status, body?.error || res.statusText || `HTTP ${res.status}`, body);
    return body?.received ?? offset + piece.size;
  },
  scanZipFinish: (id: string) =>
    request<ScanZipUploadDto>(`/api/scan/batches/zip/${encodeURIComponent(id)}/finish`, { method: 'POST' }),
  scanZipCancel: (id: string) =>
    request<void>(`/api/scan/batches/zip/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  // Tag rules (admin only).
  /** The global list plus readable sites' lists; `siteId` shows only that site's beside the global one. */
  buyList: (game: string | undefined, fulfilled: boolean, siteId?: number) =>
    request<BuyListPageDto>(`/api/buy-list${qs({ game, fulfilled, siteId })}`),
  buyListCreate: (body: BuyListEntryCreateRequest) =>
    request<BuyListEntryDto>('/api/buy-list', { method: 'POST', body: JSON.stringify(body) }),
  buyListUpdate: (id: number, body: BuyListEntryUpdateRequest) =>
    request<BuyListEntryDto>(`/api/buy-list/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  buyListDelete: (id: number) => request<void>(`/api/buy-list/${id}`, { method: 'DELETE' }),
  /** A site's set-aside location for a game (the location's own site), or clears `siteId`'s. */
  buyListSetAside: (game: string, locationId: number | null, siteId?: number) =>
    request<void>('/api/buy-list/set-aside', { method: 'PUT', body: JSON.stringify({ game, locationId, siteId }) }),

  // Customer buy lists + holds.
  customerBuyList: (params: { customerId?: number; game?: string; closed?: boolean; siteId?: number }) =>
    request<CustomerBuyListPageDto>(`/api/customer-buy-list${qs(params)}`),
  customerBuyListOverview: (customerId: number) =>
    request<CustomerBuyListOverviewDto>(`/api/customers/${customerId}/buy-list`),
  customerBuyListCreate: (body: CustomerBuyListItemCreateRequest) =>
    request<CustomerBuyListItemDto>('/api/customer-buy-list', { method: 'POST', body: JSON.stringify(body) }),
  customerBuyListUpdate: (id: number, body: CustomerBuyListItemUpdateRequest) =>
    request<{ item: CustomerBuyListItemDto; customerHolds: CustomerHoldDto[] }>(`/api/customer-buy-list/${id}`, {
      method: 'PUT',
      body: JSON.stringify(body),
    }),
  customerBuyListDelete: (id: number) =>
    request<{ customerHolds: CustomerHoldDto[] }>(`/api/customer-buy-list/${id}`, { method: 'DELETE' }),
  customerBuyListBulk: (body: CustomerBuyListBulkRequest) =>
    request<CustomerBuyListBulkResultDto>('/api/customer-buy-list/bulk', { method: 'POST', body: JSON.stringify(body) }),
  /** Free copies in stock the request would take. */
  customerBuyListStock: (id: number) => request<CustomerHoldStockDto[]>(`/api/customer-buy-list/${id}/stock`),
  /** Hold those copies at once (every one it takes when `lotIds` is left out). */
  customerBuyListHoldStock: (id: number, lotIds?: number[]) =>
    request<CustomerHoldActionResultDto>(`/api/customer-buy-list/${id}/hold-stock`, {
      method: 'POST',
      body: JSON.stringify({ lotIds: lotIds ?? null }),
    }),
  customerHolds: (params: { siteId?: number; customerId?: number; history?: boolean }) =>
    request<CustomerHoldDto[]>(`/api/customer-holds${qs(params)}`),
  customerHoldCount: (siteId?: number) => request<CustomerHoldCountDto>(`/api/customer-holds/count${qs({ siteId })}`),
  customerHoldConfirm: (matchIds: number[], expiresAt?: string | null, moveToHoldLocation = false) =>
    request<CustomerHoldActionResultDto>('/api/customer-holds/confirm', {
      method: 'POST',
      body: JSON.stringify({ matchIds, expiresAt: expiresAt ?? null, moveToHoldLocation }),
    }),
  customerHoldContacted: (matchIds: number[], note?: string | null) =>
    request<CustomerHoldActionResultDto>('/api/customer-holds/contacted', {
      method: 'POST',
      body: JSON.stringify({ matchIds, note: note ?? null }),
    }),
  customerHoldExtend: (matchIds: number[], change: { hours?: number; until?: string }) =>
    request<CustomerHoldActionResultDto>('/api/customer-holds/extend', {
      method: 'POST',
      body: JSON.stringify({ matchIds, hours: change.hours ?? null, until: change.until ?? null }),
    }),
  customerHoldRelease: (matchIds: number[], note?: string | null, stopWanting = false) =>
    request<CustomerHoldActionResultDto>('/api/customer-holds/release', {
      method: 'POST',
      body: JSON.stringify({ matchIds, note: note ?? null, stopWanting }),
    }),
  customerHoldFulfill: (matchIds: number[], createOrder: boolean, note?: string | null) =>
    request<CustomerHoldActionResultDto>('/api/customer-holds/fulfill', {
      method: 'POST',
      body: JSON.stringify({ matchIds, createOrder, note: note ?? null }),
    }),
  customerHoldSettings: () => request<CustomerHoldSettingsDto>('/api/customer-holds/settings'),
  /** Admin only. */
  customerHoldSettingsSave: (body: CustomerHoldSettingsDto) =>
    request<CustomerHoldSettingsDto>('/api/customer-holds/settings', { method: 'PUT', body: JSON.stringify(body) }),

  tagRules: (game?: string) => request<TagRuleDto[]>(`/api/tag-rules${qs({ game })}`),
  tagRuleCreate: (body: TagRuleInput) =>
    request<TagRuleDto>('/api/tag-rules', { method: 'POST', body: JSON.stringify(body) }),
  tagRuleUpdate: (id: number, body: TagRuleInput) =>
    request<TagRuleDto>(`/api/tag-rules/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  tagRuleDelete: (id: number) => request<void>(`/api/tag-rules/${id}`, { method: 'DELETE' }),
  tagRuleValidate: (game: string, query: string) =>
    request<TagRuleValidationDto>('/api/tag-rules/validate', { method: 'POST', body: JSON.stringify({ game, query }) }),
  tagRulePreview: (game: string, query: string, tags: string[]) =>
    request<TagRulePreviewDto>('/api/tag-rules/preview', {
      method: 'POST',
      body: JSON.stringify({ game, query, tags }),
    }),
  tagRuleRun: (id: number) => request<TagRuleRunResultDto>(`/api/tag-rules/${id}/run`, { method: 'POST' }),
  scanFolderSettings: () => request<ScanFolderSettingsResponse>('/api/settings/scan-folders'),
  /** Scanner profiles (Settings ▸ Scan) and the default one. */
  scannerProfiles: () => request<ScannerProfilesResponse>('/api/scan/scanner-profiles'),
  /** Admin only. */
  scannerProfileSetDefault: (profileId: string) =>
    request<void>('/api/scan/scanner-profiles/default', { method: 'PUT', body: JSON.stringify({ profileId }) }),
  /** Admin only. A null profile clears the site's own default. */
  scannerProfileSetSiteDefault: (siteId: number, profileId: string | null) =>
    request<void>(`/api/scan/scanner-profiles/sites/${siteId}`, {
      method: 'PUT',
      body: JSON.stringify({ profileId }),
    }),
  /** Admin only. */
  scannerProfileCreate: (body: ScannerProfileSaveRequest) =>
    request<ScannerProfileDto>('/api/scan/scanner-profiles', { method: 'POST', body: JSON.stringify(body) }),
  /** Admin only; custom profiles only. */
  scannerProfileUpdate: (id: string, body: ScannerProfileSaveRequest) =>
    request<ScannerProfileDto>(`/api/scan/scanner-profiles/${encodeURIComponent(id)}`, {
      method: 'PUT',
      body: JSON.stringify(body),
    }),
  /** Admin only; custom profiles only. */
  scannerProfileDelete: (id: string) =>
    request<void>(`/api/scan/scanner-profiles/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  scanFolderSettingsUpdate: (body: ScanFolderSettingsDto) =>
    request<void>('/api/settings/scan-folders', { method: 'PUT', body: JSON.stringify(body) }),

  // Customer kiosk — staff queue (Sales ▸ Kiosk) and admin settings (Settings ▸ Kiosk)
  kioskQueue: (siteId?: number) => request<KioskQueueEntryDto[]>(`/api/kiosk-queue${qs({ siteId })}`),
  kioskQueueCount: (siteId?: number) => request<KioskQueueCountDto>(`/api/kiosk-queue/count${qs({ siteId })}`),
  kioskClaim: (id: number) => request<void>(`/api/kiosk-queue/${id}/claim`, { method: 'POST' }),
  kioskUnclaim: (id: number) => request<void>(`/api/kiosk-queue/${id}/unclaim`, { method: 'POST' }),
  kioskRemoveHold: (id: number, holdId: number, quantity?: number) =>
    request<void>(`/api/kiosk-queue/${id}/holds/${holdId}${qs({ quantity })}`, { method: 'DELETE' }),
  kioskCancel: (id: number) => request<void>(`/api/kiosk-queue/${id}/cancel`, { method: 'POST' }),
  kioskCreateOrder: (id: number, body: { customerId?: number | null; customerName?: string | null }) =>
    request<KioskCreateOrderResultDto>(`/api/kiosk-queue/${id}/order`, { method: 'POST', body: JSON.stringify(body) }),
  emailSettings: () => request<EmailSettingsDto>('/api/email-settings'),
  /** `password`: null keeps the saved one. */
  emailSettingsUpdate: (body: Omit<EmailSettingsDto, 'hasPassword' | 'configured'> & { password: string | null }) =>
    request<EmailSettingsDto>('/api/email-settings', { method: 'PUT', body: JSON.stringify(body) }),
  emailTest: (to: string) =>
    request<{ sent: boolean; error?: string | null }>('/api/email-settings/test', { method: 'POST', body: JSON.stringify({ to }) }),
  kioskSettings: () => request<KioskSettingsDto>('/api/kiosk-settings'),
  kioskSettingsUpdate: (body: KioskSettingsDto) =>
    request<KioskSettingsDto>('/api/kiosk-settings', { method: 'PUT', body: JSON.stringify(body) }),
  kioskDevices: () => request<KioskDeviceDto[]>('/api/kiosk-settings/devices'),
  kioskDeviceUpdate: (id: number, body: { siteId: number; searchOtherSites: boolean }) =>
    request<void>(`/api/kiosk-settings/devices/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  kioskDeviceRevoke: (id: number) => request<void>(`/api/kiosk-settings/devices/${id}/revoke`, { method: 'POST' }),
  kioskDeviceDelete: (id: number) => request<void>(`/api/kiosk-settings/devices/${id}`, { method: 'DELETE' }),

  // Purchasing: suppliers, purchase orders, receiving, reorder points, low stock
  purchasingSuppliers: () => request<SupplierDto[]>('/api/purchasing/suppliers'),
  purchasingSupplierSave: (id: number | null, body: SupplierRequest) =>
    request<SupplierDto>(id == null ? '/api/purchasing/suppliers' : `/api/purchasing/suppliers/${id}`, {
      method: id == null ? 'POST' : 'PUT',
      body: JSON.stringify(body),
    }),
  purchasingSupplierDelete: (id: number) => request<void>(`/api/purchasing/suppliers/${id}`, { method: 'DELETE' }),
  purchaseOrders: (siteId?: number, status?: string, supplierId?: number) =>
    request<PurchaseOrderSummaryDto[]>(`/api/purchasing/orders${qs({ siteId, status, supplierId })}`),
  purchaseOrder: (id: number) => request<PurchaseOrderDto>(`/api/purchasing/orders/${id}`),
  purchaseOrderCreate: (siteId: number | undefined, body: PurchaseOrderFields) =>
    request<PurchaseOrderDto>('/api/purchasing/orders', { method: 'POST', body: JSON.stringify({ siteId, ...body }) }),
  purchaseOrderUpdate: (id: number, body: PurchaseOrderFields) =>
    request<PurchaseOrderDto>(`/api/purchasing/orders/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  purchaseOrderDelete: (id: number) => request<void>(`/api/purchasing/orders/${id}`, { method: 'DELETE' }),
  purchaseOrderAddLine: (id: number, productId: number, quantity: number, unitCost: number) =>
    request<PurchaseOrderDto>(`/api/purchasing/orders/${id}/lines`, {
      method: 'POST',
      body: JSON.stringify({ productId, quantity, unitCost }),
    }),
  purchaseOrderUpdateLine: (id: number, lineId: number, quantity: number, unitCost: number) =>
    request<PurchaseOrderDto>(`/api/purchasing/orders/${id}/lines/${lineId}`, {
      method: 'PUT',
      body: JSON.stringify({ quantity, unitCost }),
    }),
  purchaseOrderRemoveLine: (id: number, lineId: number) =>
    request<PurchaseOrderDto>(`/api/purchasing/orders/${id}/lines/${lineId}`, { method: 'DELETE' }),
  purchaseOrderAction: (id: number, action: 'ordered' | 'cancel' | 'close') =>
    request<PurchaseOrderDto>(`/api/purchasing/orders/${id}/${action}`, { method: 'POST' }),
  purchaseOrderReceive: (id: number, body: PurchaseReceiveRequest) =>
    request<PurchaseReceiveResultDto>(`/api/purchasing/orders/${id}/receive`, { method: 'POST', body: JSON.stringify(body) }),
  purchasableProducts: (q: string, game?: string) =>
    request<PurchasableProductDto[]>(`/api/purchasing/products${qs({ q, game })}`),
  reorderPoints: (productId: number) => request<ReorderPointDto[]>(`/api/purchasing/products/${productId}/reorder`),
  reorderPointSet: (productId: number, siteId: number, body: { reorderAt: number; orderUpTo: number; supplierId: number | null } | null) =>
    request<ReorderPointDto[]>(`/api/purchasing/products/${productId}/reorder/${siteId}`, {
      method: body ? 'PUT' : 'DELETE',
      body: body ? JSON.stringify(body) : undefined,
    }),
  lowStock: (siteId?: number, game?: string) => request<LowStockRowDto[]>(`/api/purchasing/low-stock${qs({ siteId, game })}`),
  reorder: (siteId: number | undefined, picks: { productId: number; siteId: number }[] | null) =>
    request<ReorderResultDto>('/api/purchasing/reorder', { method: 'POST', body: JSON.stringify({ siteId, picks }) }),

  // ── Pre-orders (Sales ▸ Pre-orders) ──
  preOrders: (siteId?: number, status?: string, customerId?: number) =>
    request<PreOrderSummaryDto[]>(`/api/preorders${qs({ siteId, status, customerId })}`),
  preOrderProducts: (siteId?: number) => request<PreOrderProductDto[]>(`/api/preorders/products${qs({ siteId })}`),
  preOrderProductSearch: (q: string) => request<PreOrderableProductDto[]>(`/api/preorders/products/search${qs({ q })}`),
  preOrder: (id: number) => request<PreOrderDto>(`/api/preorders/${id}`),
  preOrderCreate: (body: PreOrderCreateRequest) =>
    request<PreOrderDto>('/api/preorders', { method: 'POST', body: JSON.stringify(body) }),
  preOrderSetItem: (id: number, productId: number, quantity: number, unitPrice: number | null) =>
    request<PreOrderDto>(`/api/preorders/${id}/items/${productId}`, {
      method: 'PUT',
      body: JSON.stringify({ quantity, unitPrice }),
    }),
  preOrderUpdate: (id: number, body: { notes?: string | null; told?: boolean | null }) =>
    request<PreOrderDto>(`/api/preorders/${id}`, { method: 'PATCH', body: JSON.stringify(body) }),
  preOrderPaymentAdd: (id: number, body: CounterPaymentRequest) =>
    request<PreOrderDto>(`/api/preorders/${id}/payments`, { method: 'POST', body: JSON.stringify(body) }),
  preOrderPaymentRemove: (id: number, paymentId: number) =>
    request<PreOrderDto>(`/api/preorders/${id}/payments/${paymentId}`, { method: 'DELETE' }),
  preOrderAllocate: (siteId?: number) =>
    request<PreOrderAllocationDto[]>(`/api/preorders/allocate${qs({ siteId })}`, { method: 'POST' }),
  preOrderPickUp: (id: number, expectedTotal: number, payments: CounterPaymentRequest[], giveBackTender: PaymentTender) =>
    request<PreOrderPickUpResultDto>(`/api/preorders/${id}/pick-up`, {
      method: 'POST',
      body: JSON.stringify({ expectedTotal, payments, giveBackTender }),
    }),
  preOrderCancel: (id: number, body: { refund: number; tender: PaymentTender; reference?: string | null; reason?: string | null }) =>
    request<PreOrderDto>(`/api/preorders/${id}/cancel`, { method: 'POST', body: JSON.stringify(body) }),
};
