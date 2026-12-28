import type {
  BrowseFiltersDto,
  KioskAddressDto,
  KioskBuyListEntryDto,
  KioskCardDto,
  KioskCatalogCardDto,
  KioskCustomerAccountDto,
  KioskEventDto,
  KioskGameDto,
  KioskSessionDto,
  KioskStatusDto,
  KioskSubmitResultDto,
  KioskWantDto,
  KioskWantRequest,
  PagedResult,
} from '../api/types';

/** A failed kiosk call. `code` is the server's machine-readable reason (e.g. `name-taken`,
 *  `unavailable`, `no-session`, `not-enrolled`). */
export class KioskApiError extends Error {
  constructor(
    public status: number,
    message: string,
    public code?: string,
  ) {
    super(message);
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(path, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...(init?.headers ?? {}) },
    credentials: 'same-origin',
  });
  if (!res.ok) {
    let message = res.statusText;
    let code: string | undefined;
    try {
      const body = (await res.json()) as { error?: string; code?: string };
      if (body?.error) message = body.error;
      code = body?.code;
    } catch {
      /* non-JSON error body */
    }
    throw new KioskApiError(res.status, message, code);
  }
  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

const put = <T>(path: string, body: unknown) => request<T>(path, { method: 'PUT', body: JSON.stringify(body) });
const post = <T>(path: string, body?: unknown) =>
  request<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

/** The customer kiosk's API (`/api/kiosk`), authenticated by the kiosk device cookie — never the staff sign-in. */
export const kioskApi = {
  status: () => request<KioskStatusDto>('/api/kiosk/status'),
  enroll: (login: string, password: string, deviceName: string) =>
    post<KioskStatusDto>('/api/kiosk/enroll', { login, password, deviceName }),
  unenroll: (login: string, password: string) => post<void>('/api/kiosk/unenroll', { login, password }),
  startSession: (name: string) => post<KioskSessionDto>('/api/kiosk/session', { name }),
  endSession: () => request<void>('/api/kiosk/session', { method: 'DELETE' }),
  /** Null when the session already ended. */
  ping: () => post<KioskSessionDto | undefined>('/api/kiosk/session/ping'),
  addHold: (key: string, quantity = 1) => post<KioskSessionDto>('/api/kiosk/session/holds', { key, quantity }),
  removeHold: (key: string, quantity = 1) => post<KioskSessionDto>('/api/kiosk/session/holds/remove', { key, quantity }),
  submit: () => post<KioskSubmitResultDto>('/api/kiosk/session/submit'),
  /** With `otherSites` (when the kiosk allows it) other sites' kiosk locations count too. */
  games: (otherSites = false) => request<KioskGameDto[]>(`/api/kiosk/games${otherSites ? '?otherSites=true' : ''}`),
  buyList: () => request<KioskBuyListEntryDto[]>('/api/kiosk/buy-list'),
  /** Upcoming store events, for anyone at the kiosk. */
  events: () => request<KioskEventDto[]>('/api/kiosk/events'),
  /** The sets, conditions and rarities the game's cards can be filtered by. */
  filters: (game: string, otherSites = false, graded = false) =>
    request<BrowseFiltersDto>(
      `/api/kiosk/filters?${new URLSearchParams({ game, ...(otherSites ? { otherSites: 'true' } : {}), ...(graded ? { graded: 'true' } : {}) })}`,
    ),
  cards: (opts: {
    game: string;
    q?: string;
    sort?: string;
    skip?: number;
    take?: number;
    otherSites?: boolean;
    /** The slabs instead of the raw cards. */
    graded?: boolean;
    set?: string;
    condition?: string;
    rarity?: string;
    minPrice?: number;
    maxPrice?: number;
  }) => {
    const sp = new URLSearchParams();
    for (const [k, v] of Object.entries(opts)) if (v !== undefined && v !== '') sp.set(k, String(v));
    return request<PagedResult<KioskCardDto>>(`/api/kiosk/cards?${sp}`);
  },
  /** The signed-in customer's own account. The server knows who that is from a cookie; no call names a customer. A
   *  `signed-out` answer means the session ended. */
  account: {
    signIn: (login: string, pin: string) => post<KioskCustomerAccountDto>('/api/kiosk/account/sign-in', { login, pin }),
    signUp: (request: { name: string; email: string; phone: string; pin: string }) =>
      post<KioskCustomerAccountDto>('/api/kiosk/account/sign-up', request),
    /** Answers the same whether or not the address is on file. */
    sendPinCode: (email: string) => post<void>('/api/kiosk/account/pin-code', { email }),
    usePinCode: (code: string, newPin: string) => post<KioskCustomerAccountDto>('/api/kiosk/account/pin-code/use', { code, newPin }),
    signOut: () => post<void>('/api/kiosk/account/sign-out'),
    get: () => request<KioskCustomerAccountDto>('/api/kiosk/account'),
    ping: () => post<void>('/api/kiosk/account/ping'),
    updateAddress: (address: KioskAddressDto) => put<KioskCustomerAccountDto>('/api/kiosk/account/address', address),
    changePin: (currentPin: string, newPin: string) => put<void>('/api/kiosk/account/pin', { currentPin, newPin }),
    /** Upcoming events with the customer's own place in each. */
    events: () => request<KioskEventDto[]>('/api/kiosk/account/events'),
    joinEvent: (id: number, body: { playerId: string | null; payWithCredit: boolean; expectedTotal: number | null }) =>
      post<KioskEventDto>(`/api/kiosk/account/events/${id}`, body),
    leaveEvent: (id: number) => request<KioskEventDto>(`/api/kiosk/account/events/${id}`, { method: 'DELETE' }),
    games: () => request<{ game: string; name: string }[]>('/api/kiosk/account/games'),
    cards: (game: string, q: string) => request<KioskCatalogCardDto[]>(`/api/kiosk/account/cards?${new URLSearchParams({ game, q })}`),
    buyList: () => request<KioskWantDto[]>('/api/kiosk/account/buy-list'),
    addWant: (want: KioskWantRequest & { key?: string; game?: string; cardId?: string; name?: string }) =>
      post<KioskWantDto>('/api/kiosk/account/buy-list', want),
    updateWant: (id: number, want: KioskWantRequest) => put<KioskWantDto>(`/api/kiosk/account/buy-list/${id}`, want),
    removeWant: (id: number) => request<void>(`/api/kiosk/account/buy-list/${id}`, { method: 'DELETE' }),
  },
};
