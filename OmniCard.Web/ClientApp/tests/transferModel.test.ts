// The counting rules of receiving a stock transfer (lib/transferModel.ts). Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseCount, receiveProblem, receiveTotals, scannedItem, type ReceiveEntry } from '../src/lib/transferModel.ts';

const entry = (over: Partial<ReceiveEntry> = {}): ReceiveEntry => ({ quantity: '0', locationId: null, reason: '', notes: '', ...over });
const item = (id: number, quantityDispatched: number, slabLabel: string | null = null) => ({ id, quantityDispatched, slabLabel });

test('a count is a whole number of 0 or more', () => {
  assert.equal(parseCount(' 12 '), 12);
  assert.equal(parseCount('0'), 0);
  for (const bad of ['', '-1', '1.5', 'x', '1e3']) assert.equal(parseCount(bad), null, bad);
});

test('everything arrived: only a location is needed', () => {
  assert.equal(receiveProblem(item(1, 3), entry({ quantity: '3' })), 'location');
  assert.equal(receiveProblem(item(1, 3), entry({ quantity: '3', locationId: 5 })), null);
});

test('a shortage needs a reason and a note, and no location when nothing arrived', () => {
  assert.equal(receiveProblem(item(1, 3), entry()), 'reason');
  assert.equal(receiveProblem(item(1, 3), entry({ reason: 'ShortShipped' })), 'notes');
  assert.equal(receiveProblem(item(1, 3), entry({ reason: 'ShortShipped', notes: 'box was open' })), null);
});

test('extra copies need a note but no reason; a slab is never more than one', () => {
  assert.equal(receiveProblem(item(1, 3), entry({ quantity: '4', locationId: 5 })), 'notes');
  assert.equal(receiveProblem(item(1, 3), entry({ quantity: '4', locationId: 5, notes: 'one more' })), null);
  assert.equal(receiveProblem(item(1, 1, 'PSA 10'), entry({ quantity: '2', locationId: 5, notes: 'x' })), 'slab');
});

test('totals keep shortages and extras apart', () => {
  const entries = { 1: entry({ quantity: '1' }), 2: entry({ quantity: '5' }), 3: entry({ quantity: '' }) };
  assert.deepEqual(receiveTotals([item(1, 3), item(2, 4), item(3, 1)], entries), { counted: 6, sent: 8, missing: 3, extra: 1 });
});

test('a scan counts for the item still waiting, then for an extra, never for a counted slab', () => {
  const items = [item(1, 1), item(2, 2), item(3, 1, 'PSA 9')];
  assert.equal(scannedItem(items, { 1: entry({ quantity: '1' }), 2: entry({ quantity: '1' }) }, [1, 2])?.id, 2);
  assert.equal(scannedItem(items, { 1: entry({ quantity: '1' }), 2: entry({ quantity: '2' }) }, [1, 2])?.id, 1);
  assert.equal(scannedItem(items, { 3: entry({ quantity: '1' }) }, [3]), null);
  assert.equal(scannedItem(items, {}, []), null);
});
