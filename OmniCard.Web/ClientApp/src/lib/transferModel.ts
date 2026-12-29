/**
 * Stock transfers between sites (Inventory ▸ Transfers): the counting rules of receiving one, kept free of React so
 * `tests/transferModel.test.ts` can check them. The server checks all of it again.
 */

export type TransferView = 'incoming' | 'outgoing' | 'transit' | 'history';
export const TRANSFER_VIEWS: TransferView[] = ['incoming', 'outgoing', 'transit', 'history'];

/** The part of a transfer's item that counting needs. */
export interface CountedItem {
  id: number;
  quantityDispatched: number;
  slabLabel?: string | null;
}

/** What the user has entered for one item; `quantity` is the text in its box. */
export interface ReceiveEntry {
  quantity: string;
  locationId: number | null;
  /** ShortShipped or DamagedInTransit; '' = not said. */
  reason: string;
  notes: string;
}

export type ReceiveEntries = Record<number, ReceiveEntry>;
export type ReceiveProblem = 'quantity' | 'slab' | 'location' | 'reason' | 'notes';

/** A whole number of 0 or more, else null. */
export function parseCount(text: string): number | null {
  const trimmed = text.trim();
  return /^\d{1,6}$/.test(trimmed) ? Number(trimmed) : null;
}

/** What still has to be filled in before this item can be received; null when it's fine. */
export function receiveProblem(item: CountedItem, entry: ReceiveEntry): ReceiveProblem | null {
  const count = parseCount(entry.quantity);
  if (count == null) return 'quantity';
  if (item.slabLabel && count > 1) return 'slab';
  if (count > 0 && entry.locationId == null) return 'location';
  if (count < item.quantityDispatched && !entry.reason) return 'reason';
  if (count !== item.quantityDispatched && !entry.notes.trim()) return 'notes';
  return null;
}

/** Copies counted and sent, short and extra, over the whole transfer. */
export function receiveTotals(items: CountedItem[], entries: ReceiveEntries) {
  const totals = { counted: 0, sent: 0, missing: 0, extra: 0 };
  for (const item of items) {
    const count = parseCount(entries[item.id]?.quantity ?? '') ?? 0;
    totals.counted += count;
    totals.sent += item.quantityDispatched;
    totals.missing += Math.max(0, item.quantityDispatched - count);
    totals.extra += Math.max(0, count - item.quantityDispatched);
  }
  return totals;
}

/**
 * The item a scan counts for: the first of the scanned ones still waiting for copies, else the first that can take an
 * extra one (never a slab, which is one copy). Null when none can.
 */
export function scannedItem<T extends CountedItem>(items: T[], entries: ReceiveEntries, ids: number[]): T | null {
  const matches = items.filter((i) => ids.includes(i.id));
  const count = (i: T) => parseCount(entries[i.id]?.quantity ?? '') ?? 0;
  return matches.find((i) => count(i) < i.quantityDispatched) ?? matches.find((i) => !i.slabLabel) ?? null;
}
