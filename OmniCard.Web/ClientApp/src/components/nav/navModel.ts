import type { ReactNode } from 'react';

/**
 * The sidebar's model: who sees what, which item a path belongs to, and the remembered drawer state. Pure
 * (no React), so the rules read in one place; the tree itself is in `navConfig.tsx`.
 */

/** What decides visibility: the signed-in user's rights and the edition. */
export interface NavGate {
  can: (permission: string) => boolean;
  isAdmin: boolean;
  isPersonal: boolean;
  /** A PIN sign-in at a register: only the counter's pages. */
  pinSession: boolean;
}

/** Visibility rules shared by sidebar items and the sections of a page. All must hold. */
export interface NavRule {
  /** The user needs at least one of these permissions. */
  perm?: string[];
  /** Administrators only. */
  requiresAdmin?: boolean;
  /** OmniCard Server only (several users / a store): hidden in OmniCard Personal. */
  requiresStoreEdition?: boolean;
  /** OmniCard Personal only. */
  personalOnly?: boolean;
}

/** A live count shown on an item's icon. */
export type NavBadge = 'scanBatches' | 'kioskQueue' | 'customerHolds' | 'ebayToShip' | 'incomingTransfers';

export interface NavItem extends NavRule {
  id: string;
  to: string;
  /** Full i18n key. */
  labelKey: string;
  /** Full i18n key of other words the menu search finds the item by (comma-separated, e.g. "POS, till"). */
  keywordsKey?: string;
  icon: ReactNode;
  badge?: NavBadge;
  /** Detail pages the item owns besides its own path and the paths under it (e.g. `/binder/`). */
  owns?: string[];
}

export interface NavGroup {
  id: string;
  labelKey: string;
  icon: ReactNode;
  items: NavItem[];
}

export interface NavTree {
  /** Above the groups (Dashboard). */
  pinned: NavItem[];
  groups: NavGroup[];
  /** Pinned to the bottom of the drawer (Help). */
  footer: NavItem[];
}

/** What a PIN sign-in (at a register) can open. */
export const PIN_SESSION_PATHS = ['/counter', '/register', '/preorders', '/help'];

export function isAllowed(rule: NavRule, gate: NavGate): boolean {
  if (rule.perm && rule.perm.length > 0 && !rule.perm.some((p) => gate.can(p))) return false;
  if (rule.requiresAdmin && !gate.isAdmin) return false;
  if (rule.requiresStoreEdition && gate.isPersonal) return false;
  if (rule.personalOnly && !gate.isPersonal) return false;
  return true;
}

function itemVisible(item: NavItem, gate: NavGate): boolean {
  if (!isAllowed(item, gate)) return false;
  return !gate.pinSession || PIN_SESSION_PATHS.some((p) => startsWithPath(item.to, p));
}

/** The tree this user sees: hidden items dropped, groups left empty dropped with them. */
export function visibleTree(tree: NavTree, gate: NavGate): NavTree {
  return {
    pinned: tree.pinned.filter((i) => itemVisible(i, gate)),
    groups: tree.groups
      .map((g) => ({ ...g, items: g.items.filter((i) => itemVisible(i, gate)) }))
      .filter((g) => g.items.length > 0),
    footer: tree.footer.filter((i) => itemVisible(i, gate)),
  };
}

export function allItems(tree: NavTree): NavItem[] {
  return [...tree.pinned, ...tree.groups.flatMap((g) => g.items), ...tree.footer];
}

/** `path` is `prefix` or a path under it (`/sales/orders` is under `/sales`; `/salesman` isn't). */
export function startsWithPath(path: string, prefix: string): boolean {
  if (prefix === '/') return path === '/';
  return path === prefix || path.startsWith(prefix.endsWith('/') ? prefix : `${prefix}/`);
}

/** How strongly `item` claims `pathname`: the length of the longest of its paths that matches, else 0. */
function claim(item: NavItem, pathname: string): number {
  let best = startsWithPath(pathname, item.to) ? item.to.length : 0;
  for (const p of item.owns ?? []) if (pathname.startsWith(p) && p.length > best) best = p.length;
  return best;
}

/** The item the page at `pathname` belongs to: the most specific match (`/intake/history` is Intake history,
 *  not Intake), or null (Account, an unknown page). */
export function activeItem(tree: NavTree, pathname: string): NavItem | null {
  let found: NavItem | null = null;
  let best = 0;
  for (const item of allItems(tree)) {
    const c = claim(item, pathname);
    if (c > best) {
      best = c;
      found = item;
    }
  }
  return found;
}

export function groupOf(tree: NavTree, itemId: string | undefined): NavGroup | null {
  if (!itemId) return null;
  return tree.groups.find((g) => g.items.some((i) => i.id === itemId)) ?? null;
}

// ── Menu search ─────────────────────────────────────────────────────────────────────────────────────

/** Lower case with accents dropped, so a search needn't match either (`precommandes` finds `Précommandes`). */
export function foldText(text: string): string {
  return text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
}

/** The words of a menu search; empty (no search) for blank or whitespace-only input. */
export function searchTerms(query: string): string[] {
  return foldText(query).split(/\s+/).filter(Boolean);
}

/** Turns an i18n key into what the user reads; returns '' for a missing keywords key. */
export type NavText = (key: string) => string;

function itemText(item: NavItem, text: NavText): string {
  return foldText(`${text(item.labelKey)} ${item.keywordsKey ? text(item.keywordsKey) : ''}`);
}

const hasAll = (haystack: string, terms: string[]) => terms.every((term) => haystack.includes(term));

/**
 * The part of `tree` (already `visibleTree`) a menu search finds: an item stays when every word of the query is
 * in its name, its keywords or its group's name. So a group whose name matches keeps all its items (`reports`),
 * a word only an item has keeps just that item (`aging`), and words can mix (`reports aging`). Groups left
 * empty are dropped. A blank query returns the tree unchanged.
 */
export function filterTree(tree: NavTree, query: string, text: NavText): NavTree {
  const terms = searchTerms(query);
  if (terms.length === 0) return tree;
  const keep = (item: NavItem, groupLabel = '') => hasAll(`${groupLabel} ${itemText(item, text)}`, terms);
  return {
    pinned: tree.pinned.filter((i) => keep(i)),
    groups: tree.groups
      .map((g) => {
        const groupLabel = foldText(text(g.labelKey));
        return { ...g, items: g.items.filter((i) => keep(i, groupLabel)) };
      })
      .filter((g) => g.items.length > 0),
    footer: tree.footer.filter((i) => keep(i)),
  };
}

export function isEmptyTree(tree: NavTree): boolean {
  return tree.pinned.length === 0 && tree.groups.length === 0 && tree.footer.length === 0;
}

// ── Sections: a page whose parts are sidebar items (`/sales/orders`, `/settings/catalog`) ─────────────

export interface NavSection extends NavRule {
  /** The URL segment: `/sales/<key>`. */
  key: string;
  labelKey: string;
}

/**
 * Where a request for a sectioned page should land: null when `segment` already names a section the user sees,
 * else the section to send them to. A legacy `?tab=` link (renamed through `legacyKeys`) is honoured, and so is
 * an unknown or hidden section, by falling back to the first one the user sees (or null when there is none).
 */
export function sectionTarget(
  visible: NavSection[],
  segment: string | undefined,
  legacyTab: string | null,
  legacyKeys: Record<string, string> = {},
): { section: NavSection | null; redirect: boolean } {
  const current = segment ? visible.find((s) => s.key === segment) : undefined;
  if (current) return { section: current, redirect: false };
  const wanted = !segment && legacyTab ? legacyKeys[legacyTab] ?? legacyTab : undefined;
  const target = (wanted ? visible.find((s) => s.key === wanted) : undefined) ?? visible[0] ?? null;
  return { section: target, redirect: target !== null };
}

// ── Remembered drawer state ─────────────────────────────────────────────────────────────────────────

export const EXPANDED_GROUPS_KEY = 'omnicard.nav.expandedGroups';
export const MINI_MODE_KEY = 'omnicard.nav.miniMode';
/** Open on a first visit, before anything is remembered. */
export const DEFAULT_EXPANDED = ['collection', 'scan'];

function storage(): Storage | null {
  try {
    return typeof window === 'undefined' ? null : window.localStorage;
  } catch {
    return null; // storage blocked (privacy mode)
  }
}

export function loadExpandedGroups(): string[] {
  const raw = storage()?.getItem(EXPANDED_GROUPS_KEY);
  if (raw == null) return DEFAULT_EXPANDED;
  try {
    const parsed: unknown = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed.filter((x): x is string => typeof x === 'string') : DEFAULT_EXPANDED;
  } catch {
    return DEFAULT_EXPANDED;
  }
}

export function saveExpandedGroups(ids: string[]): void {
  try {
    storage()?.setItem(EXPANDED_GROUPS_KEY, JSON.stringify(ids));
  } catch {
    // full or blocked: the drawer still works, it just won't remember
  }
}

export function loadMiniMode(): boolean {
  return storage()?.getItem(MINI_MODE_KEY) === 'true';
}

export function saveMiniMode(mini: boolean): void {
  try {
    storage()?.setItem(MINI_MODE_KEY, String(mini));
  } catch {
    // ignore
  }
}
