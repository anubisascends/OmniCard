import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  asCode,
  departmentKeyFor,
  emptyDefaults,
  enterSaves,
  isSealedTcg,
  parseBarcodeList,
  rememberLot,
  summarize,
  todayIso,
} from '../src/lib/inventoryModel.ts';

test('a numeric barcode is looked up as its digits; a SKU is trimmed', () => {
  assert.equal(asCode(' 0 12345-67890 5 '), '012345678905');
  assert.equal(asCode('  SLV-BLK-100 '), 'SLV-BLK-100');
  assert.equal(asCode('   '), null);
  assert.equal(asCode('--'), null);
});

test('other barcodes: one per code, without the main barcode (UPC-A and EAN-13 are the same code)', () => {
  // 012345678905 (UPC-A) and 0012345678905 (EAN-13) are one code; so are sku and SKU.
  assert.deepEqual(parseBarcodeList('0012345678905, 4006381333931\n4006381333931; abc1 ABC1', '012345678905'), [
    '4006381333931',
    'abc1',
  ]);
  assert.deepEqual(parseBarcodeList(''), []);
});

test('only TCG sealed product needs a game; a missing category is TCG sealed', () => {
  assert.equal(isSealedTcg('SealedTcg'), true);
  assert.equal(isSealedTcg(undefined), true);
  assert.equal(isSealedTcg('Supplies'), false);
});

test('a category suggests the department the server would pick', () => {
  assert.equal(departmentKeyFor('SealedTcg'), 'tcg_sealed');
  assert.equal(departmentKeyFor('Supplies'), 'accessories');
  assert.equal(departmentKeyFor('BoardGames'), 'tabletop');
  assert.equal(departmentKeyFor('MiniaturesAndRpg'), 'tabletop');
  assert.equal(departmentKeyFor('SnacksAndBeverages'), 'concessions');
  assert.equal(departmentKeyFor('ApparelAndMerch'), 'misc');
});

test('Receive remembers location, supplier and date for every lot, and the cost per product', () => {
  const start = emptyDefaults(new Date(2026, 11, 23, 9, 30));
  assert.equal(start.acquisitionDate, '2026-12-23');
  const afterOne = rememberLot(start, 7, { locationId: 3, source: 'Distributor', acquisitionDate: '2026-12-20', unitCost: 4.5 });
  assert.deepEqual(afterOne, {
    locationId: 3,
    source: 'Distributor',
    acquisitionDate: '2026-12-20',
    unitCostByProduct: { 7: 4.5 },
  });
  const afterTwo = rememberLot(afterOne, 8, { locationId: null, source: null, acquisitionDate: '', unitCost: 0 });
  assert.equal(afterTwo.acquisitionDate, '2026-12-20', 'a blank date keeps the last one');
  assert.equal(afterTwo.source, '');
  assert.deepEqual(afterTwo.unitCostByProduct, { 7: 4.5, 8: 0 });
});

test('session totals count lines and copies, and a lot without a cost adds nothing', () => {
  const row = (lotId: number, quantity: number, unitCost: number | null) => ({
    lotId,
    productId: lotId,
    productName: `P${lotId}`,
    quantity,
    unitCost,
    newProduct: false,
  });
  assert.deepEqual(summarize([row(1, 3, 1.1), row(2, 2, null), row(3, 1, 0)]), { lines: 3, units: 6, cost: 3.3 });
  assert.deepEqual(summarize([]), { lines: 0, units: 0, cost: 0 });
});

test('today is the local calendar date', () => {
  assert.equal(todayIso(new Date(2026, 0, 5, 23, 59)), '2026-01-05');
});

test('Enter saves from a one-line field, but not from an open list or while composing', () => {
  const input = (expanded?: string) => ({
    tagName: 'INPUT',
    getAttribute: (name: string) => (name === 'aria-expanded' ? (expanded ?? null) : null),
  });
  const target = (el: object) => el as unknown as EventTarget;
  assert.equal(enterSaves({ key: 'Enter', target: target(input()) }), true);
  assert.equal(enterSaves({ key: 'Enter', target: target(input('false')) }), true);
  assert.equal(enterSaves({ key: 'Enter', target: target(input('true')) }), false);
  assert.equal(enterSaves({ key: 'Enter', target: target(input()), nativeEvent: { isComposing: true } }), false);
  assert.equal(enterSaves({ key: 'Enter', target: target({ tagName: 'TEXTAREA' }) }), false);
  assert.equal(enterSaves({ key: 'a', target: target(input()) }), false);
});
