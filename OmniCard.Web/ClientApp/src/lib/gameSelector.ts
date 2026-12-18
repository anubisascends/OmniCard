/** What the shared game selector (`components/GameSelector.tsx`) needs worked out without the DOM: the order of
 *  its list, what a search finds, the user's favorites, and the remembered size of its menu. */

export interface GameChoice {
  id: string;
  displayName: string;
}

/** Case- and accent-insensitive ("poke" finds Pokémon), like `SelectField`. */
export const fold = (s: string) =>
  s
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .trim();

/** A name with everything but letters and digits taken out ("yugioh" finds Yu-Gi-Oh!). */
const compact = (s: string) => fold(s).replace(/[^\p{L}\p{N}]/gu, '');

/**
 * The short name players type for a game, built from its display name: each word gives its first letter, and a word
 * that is an abbreviation already (all capitals, like "TCG") gives itself. "Magic: The Gathering" → "mtg",
 * "One Piece TCG" → "optcg", "Yu-Gi-Oh!" → "ygo", "Flesh and Blood" → "fab", "Star Wars: Unlimited" → "swu".
 */
export function gameInitials(displayName: string): string {
  const words = displayName.normalize('NFD').replace(/[\u0300-\u036f]/g, '').split(/[^\p{L}\p{N}]+/u).filter(Boolean);
  return words
    .map((w) => (w.length > 1 && w === w.toUpperCase() && /\p{Lu}/u.test(w) ? w : w[0]))
    .join('')
    .toLowerCase();
}

/** True when `query` finds the game: anywhere in its name or id (punctuation ignored), or the start of its short
 *  name ("mtg", "optcg", "swu"). An empty query finds everything. */
export function matchesGame(game: GameChoice, query: string): boolean {
  const q = fold(query);
  if (!q) return true;
  if (fold(game.displayName).includes(q)) return true;
  const qc = compact(q);
  if (!qc) return false;
  return compact(game.displayName).includes(qc) || compact(game.id).includes(qc) || gameInitials(game.displayName).startsWith(qc);
}

/** True when `query` finds a plain text option (such as "All Games"). */
export const matchesText = (text: string, query: string) => {
  const q = fold(query);
  return !q || fold(text).includes(q);
};

const collator = (locale?: string) => new Intl.Collator(locale, { sensitivity: 'base' });

/** The games A–Z by display name (accents and case don't count). */
export function sortGames<T extends GameChoice>(games: readonly T[], locale?: string): T[] {
  const c = collator(locale);
  return [...games].sort((a, b) => c.compare(a.displayName, b.displayName) || c.compare(a.id, b.id));
}

/** The stored favorites made safe: only ids of known games (when the list is known), each once. */
export function cleanFavorites(stored: unknown, known?: readonly GameChoice[]): string[] {
  if (!Array.isArray(stored)) return [];
  const ids = known ? new Set(known.map((g) => g.id)) : null;
  const out: string[] = [];
  for (const v of stored) {
    if (typeof v !== 'string' || !v || out.includes(v)) continue;
    if (ids && !ids.has(v)) continue;
    out.push(v);
  }
  return out;
}

/** `favorites` with `id` added or taken off. */
export const toggleFavorite = (favorites: readonly string[], id: string): string[] =>
  favorites.includes(id) ? favorites.filter((f) => f !== id) : [...favorites, id];

export interface GameSections<T extends GameChoice> {
  /** The user's favorites that match the search, A–Z. */
  favorites: T[];
  /** Every other game that matches the search, A–Z. */
  others: T[];
}

/** The menu's two parts: matching favorites A–Z, then the other matching games A–Z. */
export function gameSections<T extends GameChoice>(
  games: readonly T[],
  favorites: readonly string[],
  query: string,
  locale?: string,
): GameSections<T> {
  const fav = new Set(favorites);
  const shown = sortGames(games, locale).filter((g) => matchesGame(g, query));
  return { favorites: shown.filter((g) => fav.has(g.id)), others: shown.filter((g) => !fav.has(g.id)) };
}

// ---- Menu size ----

export interface MenuSize {
  width: number;
  height: number;
}

/** Where the menu's size is remembered (this browser, every game selector). */
export const SIZE_STORAGE_KEY = 'omnicard.ui.gameSelector.size';

export const MIN_MENU_SIZE: MenuSize = { width: 240, height: 200 };
/** Space kept clear between the menu and the window's edges. */
export const VIEWPORT_MARGIN = 16;

/** A size kept within the smallest usable menu and what fits in a `viewport` (less a margin on each side), so a size
 *  saved on a large monitor never overflows a small screen. On a tiny screen the window wins over the minimum. */
export function clampSize(size: MenuSize, viewport: MenuSize): MenuSize {
  const maxW = Math.max(0, viewport.width - 2 * VIEWPORT_MARGIN);
  const maxH = Math.max(0, viewport.height - 2 * VIEWPORT_MARGIN);
  const fit = (v: number, min: number, max: number) => Math.round(Math.min(Math.max(v, min), max));
  return { width: fit(size.width, MIN_MENU_SIZE.width, maxW), height: fit(size.height, MIN_MENU_SIZE.height, maxH) };
}

/** A stored size, or null when there is none or it isn't one. */
export function parseSize(raw: string | null | undefined): MenuSize | null {
  if (!raw) return null;
  try {
    const v = JSON.parse(raw) as Partial<MenuSize> | null;
    if (!v || typeof v !== 'object') return null;
    const { width, height } = v;
    if (typeof width !== 'number' || typeof height !== 'number' || !Number.isFinite(width) || !Number.isFinite(height)) return null;
    if (width <= 0 || height <= 0) return null;
    return { width, height };
  } catch {
    return null;
  }
}

export function readSavedSize(): MenuSize | null {
  try {
    return parseSize(localStorage.getItem(SIZE_STORAGE_KEY));
  } catch {
    return null; // Storage unavailable (private mode).
  }
}

export function saveSize(size: MenuSize | null) {
  try {
    if (size) localStorage.setItem(SIZE_STORAGE_KEY, JSON.stringify({ width: Math.round(size.width), height: Math.round(size.height) }));
    else localStorage.removeItem(SIZE_STORAGE_KEY);
  } catch {
    /* Storage unavailable: the size just isn't remembered. */
  }
}
