/**
 * Inventory's product model on the client: the retail categories (what kind of store product), the packaging types of
 * TCG sealed product, and the session state of Inventory ▸ Receive (sticky lot defaults, the "Received this session"
 * list). Pure functions, so `npm test` covers them. Server identifiers here are never translated: labels come from
 * `inventory.retailCategories.*` / `inventory.categories.*`.
 */

/** Packaging types of TCG sealed product (Single is managed in the Collection). Server identifiers. */
export const CATEGORIES = ['Case', 'Box', 'Pack', 'Deck', 'Bundle', 'Other'] as const;

/** What kind of store product (the server's RetailCategory), in menu order. */
export const RETAIL_CATEGORIES = [
  'SealedTcg',
  'Supplies',
  'BoardGames',
  'MiniaturesAndRpg',
  'SnacksAndBeverages',
  'ApparelAndMerch',
  'Other',
] as const;

/** The `game` filter value for products of no game (general retail). */
export const NO_GAME = 'none';

/** Only TCG sealed product must name a game (and has a packaging type, a set and a catalog link). */
export function isSealedTcg(retailCategory: string | null | undefined): boolean {
  return (retailCategory ?? 'SealedTcg') === 'SealedTcg';
}

/** The seeded department (system key) a product of this category most likely sells under; mirrors the server's
 *  RetailCategories.DepartmentKey. */
export function departmentKeyFor(retailCategory: string): string {
  switch (retailCategory) {
    case 'SealedTcg':
      return 'tcg_sealed';
    case 'Supplies':
      return 'accessories';
    case 'BoardGames':
    case 'MiniaturesAndRpg':
      return 'tabletop';
    case 'SnacksAndBeverages':
      return 'concessions';
    default:
      return 'misc';
  }
}

/** A code as it's looked up: a numeric barcode (digits with spaces or dashes) as its digits, anything else (a SKU)
 *  trimmed. Null when blank. */
export function asCode(text: string): string | null {
  const trimmed = text.trim();
  if (!trimmed) return null;
  if (/^[\d\s-]+$/.test(trimmed)) {
    const digits = trimmed.replace(/\D/g, '');
    return digits || null;
  }
  return trimmed;
}

/** Other barcodes typed into one box (separated by commas, spaces or new lines), each once, without the main one. */
export function parseBarcodeList(text: string, mainBarcode?: string | null): string[] {
  const key = (c: string) => (/^\d+$/.test(c) ? c.replace(/^0+/, '') : c.toUpperCase());
  const mainKey = mainBarcode ? key(asCode(mainBarcode) ?? '') : '';
  const seen = new Set<string>();
  const result: string[] = [];
  for (const part of text.split(/[\s,;]+/)) {
    const code = asCode(part);
    if (!code) continue;
    const k = key(code);
    if (!k || k === mainKey || seen.has(k)) continue;
    seen.add(k);
    result.push(code);
  }
  return result;
}

/** Today in the browser's time zone as yyyy-MM-dd (what a date field holds). */
export function todayIso(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/** The lot fields Receive remembers between scans, so a 30-item distributor box only needs quantity (and cost). */
export interface LotDefaults {
  locationId: number | null;
  source: string;
  acquisitionDate: string;
  /** The unit cost last entered per product id, offered again when that product is scanned again. */
  unitCostByProduct: Record<number, number | null>;
}

export function emptyDefaults(now: Date = new Date()): LotDefaults {
  return { locationId: null, source: '', acquisitionDate: todayIso(now), unitCostByProduct: {} };
}

/** The defaults after a lot was received: its location, supplier and date stick; its cost sticks for its product. */
export function rememberLot(
  defaults: LotDefaults,
  productId: number,
  lot: { locationId?: number | null; source?: string | null; acquisitionDate?: string | null; unitCost?: number | null },
): LotDefaults {
  return {
    locationId: lot.locationId ?? null,
    source: lot.source ?? '',
    acquisitionDate: lot.acquisitionDate || defaults.acquisitionDate,
    unitCostByProduct: { ...defaults.unitCostByProduct, [productId]: lot.unitCost ?? null },
  };
}

/** One lot received in this session (newest first in the list). */
export interface ReceivedRow {
  lotId: number;
  productId: number;
  productName: string;
  quantity: number;
  unitCost: number | null;
  /** True when the product was made during this session (an unknown barcode). */
  newProduct: boolean;
}

/** Totals of the session list: lines, copies, and what they cost (lots without a cost add nothing). */
export function summarize(rows: ReceivedRow[]): { lines: number; units: number; cost: number } {
  let units = 0;
  let cost = 0;
  for (const r of rows) {
    units += r.quantity;
    cost += r.quantity * (r.unitCost ?? 0);
  }
  return { lines: rows.length, units, cost: Math.round(cost * 100) / 100 };
}

/** Whether an Enter key press in a dialog's field should save the dialog: in a one-line input, but not while a
 *  combobox (the location picker) has its list open (Enter picks an option there) or an IME is composing. */
export function enterSaves(e: { key: string; target: EventTarget | null; nativeEvent?: { isComposing?: boolean } }): boolean {
  if (e.key !== 'Enter' || e.nativeEvent?.isComposing) return false;
  const el = e.target as { tagName?: string; getAttribute?: (name: string) => string | null } | null;
  if (!el || el.tagName !== 'INPUT') return false;
  return el.getAttribute?.('aria-expanded') !== 'true';
}
