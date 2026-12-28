import { test } from 'node:test';
import assert from 'node:assert/strict';
import { departmentOf, refusedDepartments } from '../src/lib/locationDepartments.ts';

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
