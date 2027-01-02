import assert from 'node:assert/strict';
import test from 'node:test';
import { counterAmount, discountOf } from '../src/components/cardnexus/offerModel.ts';

test('a counter-offer is an amount between 60% and the full price, in cents', () => {
  assert.equal(counterAmount('24', 24, 40), 24);
  assert.equal(counterAmount(' 36,50 ', 24, 40), 36.5);
  assert.equal(counterAmount('40.00', 24, 40), 40);
  for (const bad of ['', '23.99', '40.01', '30.001', '-30', '1e1', 'abc']) assert.equal(counterAmount(bad, 24, 40), null, bad);
});

test('the discount of an offer', () => {
  assert.equal(discountOf(30, 40), 0.25);
  assert.equal(discountOf(5, 0), 0);
});
