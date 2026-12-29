import { test } from 'node:test';
import assert from 'node:assert/strict';
import { departmentCounts, departmentOf, LOCATION_DEPARTMENTS, refusedDepartments, showsCards, showsProducts } from '../src/lib/locationDepartments.ts';

test('a single is Singles whatever its retail category; a product without one is sealed', () => {
  assert.equal(departmentOf({ category: 'Single', retailCategory: 'SealedTcg' }), 'Singles');
  assert.equal(departmentOf({ category: 'Other', retailCategory: 'Supplies' }), 'Supplies');
  assert.equal(departmentOf({ category: 'Box' }), 'SealedTcg');
});

test('only departments being moved that the location refuses are reported, once each', () => {
  const shelf = { disallowedDepartments: ['Singles', 'Other'] };
  assert.deepEqual(refusedDepartments(shelf, ['Singles', 'Singles', 'Supplies']), ['Singles']);
  assert.deepEqual(refusedDepartments(shelf, ['Supplies']), []);
  assert.deepEqual(refusedDepartments(shelf, undefined), []);
  assert.deepEqual(refusedDepartments({}, ['Singles']), []);
});

test('the store products of a location read as department and quantity', () => {
  const t = ((key: string, o: Record<string, string>) =>
    key.endsWith('departmentCount') ? `${o.department} ${o.countText}` : o.defaultValue) as never;
  const fmt = { number: (n: number) => String(n) };
  const productDepartments = [{ department: 'SealedTcg', quantity: 10 }, { department: 'Supplies', quantity: 2 }];
  assert.equal(departmentCounts({ productDepartments }, t, fmt), 'SealedTcg 10, Supplies 2');
  assert.equal(departmentCounts({}, t, fmt), '');
});

test('a location shows data only for what its type takes, or what is there all the same', () => {
  const empty = { cardCount: 0, productCount: 0 };
  assert.deepEqual([showsCards(empty), showsProducts(empty)], [true, true]);
  const itemsOnly = { ...empty, disallowedDepartments: ['Singles'] };
  assert.deepEqual([showsCards(itemsOnly), showsProducts(itemsOnly)], [false, true]);
  assert.equal(showsCards({ ...itemsOnly, cardCount: 1 }), true);
  const cardsOnly = { ...empty, disallowedDepartments: LOCATION_DEPARTMENTS.filter((d) => d !== 'Singles') };
  assert.deepEqual([showsCards(cardsOnly), showsProducts(cardsOnly)], [true, false]);
  assert.equal(showsProducts({ ...cardsOnly, productCount: 1 }), true);
});
