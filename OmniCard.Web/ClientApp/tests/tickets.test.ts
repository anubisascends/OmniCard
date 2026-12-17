import { test } from 'node:test';
import assert from 'node:assert/strict';
import { cartDue, matchesTicket, paymentsLeft, shareOf } from '../src/lib/tickets.ts';

test('what is due leaves out earlier payments and the points on the ticket', () => {
  assert.equal(cartDue({ total: 100 }), 100);
  assert.equal(cartDue({ total: 100, paid: 30.1 }), 69.9);
  assert.equal(cartDue({ total: 100, paid: 30, rewards: { redeemCredit: 20 } }), 50);
  // Items were taken off after a payment: nothing is due (the rest goes back).
  assert.equal(cartDue({ total: 20, paid: 45 }), 0);
});

test('a share of the balance is whole cents within it', () => {
  assert.equal(shareOf(99.99, 25), 25);
  assert.equal(shareOf(99.99, 50), 50);
  assert.equal(shareOf(0.01, 25), 0.01);
  assert.equal(shareOf(0, 50), 0);
  assert.equal(shareOf(33.33, 100), 33.33);
});

test('a parked ticket is found by name, customer or number', () => {
  const tab = { id: 12, customerName: 'José Alvarez', walkIn: false, note: 'Blue binder' };
  assert.ok(matchesTicket(tab, ''));
  assert.ok(matchesTicket(tab, 'jose'));
  assert.ok(matchesTicket(tab, 'binder alv'));
  assert.ok(matchesTicket(tab, '#12'));
  assert.ok(matchesTicket(tab, '12'));
  assert.ok(!matchesTicket(tab, '1'));
  assert.ok(!matchesTicket(tab, 'red binder'));
  assert.ok(matchesTicket({ id: 3, customerName: 'Walk-in customer', walkIn: true }, 'walk', 'Walk-in'));
});

test('what is left of each payment: voids by name, refunds from the latest, points only from points', () => {
  const left = paymentsLeft([
    { id: 1, tender: 'Cash', amount: 50 },
    { id: 2, tender: 'Card', amount: 30 },
    { id: 3, tender: 'RewardPoints', amount: 10 },
    { id: 4, tender: 'Cash', amount: 20 },
    { id: 5, tender: 'Card', amount: -30, reversesPaymentId: 2 },
    { id: 6, tender: 'Cash', amount: -25 },
  ]);
  assert.deepEqual([...left.entries()].sort(), [
    [1, 45],
    [2, 0],
    [3, 10],
    [4, 0],
  ]);
});
