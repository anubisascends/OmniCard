import type { OpeningSplit } from '../api/types';

/** One row of what came out of an opening: how many items, and (to split by value) what one is worth. */
export interface OpeningShareRow {
  quantity: number;
  value: number;
}

const round4 = (n: number) => {
  const sign = n < 0 ? -1 : 1;
  return (sign * Math.round(Math.abs(n) * 10000 + Number.EPSILON)) / 10000;
};

/**
 * The cost of one item of each row: the opened cost shared evenly, or by value (falling back to even when there's
 * no value to go by), rounded to four places. Mirrors `OpeningMath.UnitCosts` on the server, which has the last word.
 * Empty when nothing came out.
 */
export function openingUnitCosts(totalCost: number, split: OpeningSplit, rows: OpeningShareRow[]): number[] {
  const items = rows.reduce((n, r) => n + Math.max(0, r.quantity), 0);
  if (items <= 0) return rows.map(() => 0);
  const weight =
    split === 'ByValue' ? rows.reduce((n, r) => n + Math.max(0, r.quantity) * Math.max(0, r.value), 0) : 0;
  if (weight <= 0) {
    const even = round4(totalCost / items);
    return rows.map(() => even);
  }
  return rows.map((r) => round4((totalCost * Math.max(0, r.value)) / weight));
}
