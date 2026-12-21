/** Pure helpers of the eBay screens (tested by `tests/ebayModel.test.ts`). */

export type ChipColor = 'default' | 'success' | 'warning' | 'error' | 'info';

/** A payout's chip colour: paid out green, failed red, on its way blue. */
export function payoutColor(status: string | null | undefined): ChipColor {
  switch ((status ?? '').toUpperCase()) {
    case 'SUCCEEDED':
      return 'success';
    case 'TERMINAL_FAILED':
    case 'REVERSED':
    case 'RETRYABLE_FAILED':
      return 'error';
    case 'INITIATED':
      return 'info';
    default:
      return 'default';
  }
}

/** An order's payout state (from the server) as a chip colour. */
export function payoutStateColor(state: string): ChipColor {
  return state === 'paid' ? 'success' : state === 'failed' ? 'error' : state === 'initiated' ? 'info' : 'warning';
}

/** Whether a listing's price is further from market than `percent` (both ways); no market price never drifts. */
export function isDrifting(drift: number | null | undefined, percent: number): boolean {
  return drift != null && percent > 0 && Math.abs(drift) * 100 > percent;
}

/** The view sources eBay reports, largest first, without the empty ones. */
export function viewSourceRows(sources: Record<string, number> | null | undefined): { key: string; views: number }[] {
  return Object.entries(sources ?? {})
    .filter(([, views]) => views > 0)
    .map(([key, views]) => ({ key, views }))
    .sort((a, b) => b.views - a.views || a.key.localeCompare(b.key));
}

/** Discount for an offer to watchers, clamped to what eBay takes (5–90 %). */
export function clampOfferPercent(value: number): number {
  if (!Number.isFinite(value)) return 10;
  return Math.min(90, Math.max(5, Math.round(value)));
}

/** Minutes between order polls, kept within what the server takes (1–240). */
export function clampPollMinutes(value: number): number {
  if (!Number.isFinite(value)) return 5;
  return Math.min(240, Math.max(1, Math.round(value)));
}

/** The price-drift alert threshold, kept within what the server takes (1–500 %). */
export function clampDriftPercent(value: number): number {
  if (!Number.isFinite(value)) return 25;
  return Math.min(500, Math.max(1, value));
}

/** Whether eBay can call this address: only absolute https:// URLs. */
export function isHttpsUrl(value: string): boolean {
  try {
    return new URL(value).protocol === 'https:';
  } catch {
    return false;
  }
}
