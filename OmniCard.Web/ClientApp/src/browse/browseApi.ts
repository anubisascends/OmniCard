import type { BrowseFiltersDto, PagedResult, PublicBrowseInfoDto, PublicCardDto, PublicEventDto, PublicGameDto } from '../api/types';

/** The longest search the server takes. */
export const MAX_SEARCH_LENGTH = 100;

export class BrowseApiError extends Error {
  constructor(public status: number) {
    super(`HTTP ${status}`);
  }
}

async function get<T>(path: string, params: Record<string, string | number | boolean | undefined> = {}): Promise<T> {
  const sp = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== '') sp.set(k, String(v));
  const query = sp.size > 0 ? `?${sp}` : '';
  // No cookies: the page is the same for everyone, signed in or not.
  const res = await fetch(`/api/public/browse/${path}${query}`, { credentials: 'omit' });
  if (!res.ok) throw new BrowseApiError(res.status);
  return (await res.json()) as T;
}

/** The public browsing page's API (`/api/public/browse`): reading only, signed out. 404 while it's turned off. */
export const browseApi = {
  info: () => get<PublicBrowseInfoDto>('info'),
  games: () => get<PublicGameDto[]>('games'),
  /** Upcoming store events; empty when the store keeps them off this page. */
  events: () => get<PublicEventDto[]>('events'),
  filters: (game: string, graded: boolean) => get<BrowseFiltersDto>('filters', { game, graded: graded || undefined }),
  cards: (params: {
    game: string;
    /** The slabs instead of the raw cards. */
    graded?: boolean;
    q?: string;
    set?: string;
    condition?: string;
    rarity?: string;
    minPrice?: number;
    maxPrice?: number;
    sortBy: 'name' | 'price';
    sortDirection: 'asc' | 'desc';
    page: number;
    pageSize: number;
  }) => get<PagedResult<PublicCardDto>>('cards', params),
};
