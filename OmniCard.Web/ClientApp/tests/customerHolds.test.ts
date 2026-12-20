import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  contactMessage,
  durationParts,
  earliestExpiry,
  groupByCustomer,
  holdTime,
  mailtoLink,
} from '../src/lib/customerHolds.ts';
import type { CustomerHoldDto } from '../src/api/types.ts';

const NOW = Date.parse('2026-12-20T12:00:00Z');

function hold(over: Partial<CustomerHoldDto>): CustomerHoldDto {
  return {
    id: 1,
    itemId: 1,
    customerId: 1,
    customerName: 'Ann',
    game: 'Mtg',
    lotId: 1,
    quantity: 1,
    status: 'OnHold',
    active: true,
    expired: false,
    expiringSoon: false,
    name: 'Lightning Bolt',
    isFoil: false,
    priority: 'Normal',
    desiredQuantity: 1,
    expiresSetByHand: false,
    contactCount: 0,
    createdAt: '2026-12-19T12:00:00Z',
    canWrite: true,
    ...over,
  };
}

test('holdTime tells pending, no expiry, time left, expired and closed apart', () => {
  assert.deepEqual(holdTime(hold({ status: 'PendingHold' }), NOW), { kind: 'pending' });
  assert.deepEqual(holdTime(hold({ holdExpiresAt: null }), NOW), { kind: 'noExpiry' });
  assert.deepEqual(holdTime(hold({ holdExpiresAt: '2026-12-20T14:00:00Z', expiringSoon: true }), NOW), {
    kind: 'left',
    ms: 2 * 3600_000,
    soon: true,
  });
  assert.deepEqual(holdTime(hold({ status: 'Contacted', holdExpiresAt: '2026-12-20T11:00:00Z' }), NOW), {
    kind: 'expired',
    ms: 3600_000,
  });
  assert.deepEqual(holdTime(hold({ status: 'Released' }), NOW), { kind: 'closed' });
});

test('durationParts drops minutes once a duration is over a day', () => {
  assert.deepEqual(durationParts((26 * 60 + 30) * 60_000), { days: 1, hours: 2, minutes: 0 });
  assert.deepEqual(durationParts(95 * 60_000), { days: 0, hours: 1, minutes: 35 });
  assert.deepEqual(durationParts(-5), { days: 0, hours: 0, minutes: 0 });
});

test('groupByCustomer puts customers with something to do first, then the soonest end', () => {
  const groups = groupByCustomer([
    hold({ id: 1, customerId: 1, customerName: 'Calm', holdExpiresAt: '2026-12-22T00:00:00Z' }),
    hold({ id: 2, customerId: 2, customerName: 'Soon', holdExpiresAt: '2026-12-21T00:00:00Z' }),
    hold({ id: 3, customerId: 3, customerName: 'Waiting', status: 'PendingHold', active: true }),
    hold({ id: 4, customerId: 2, customerName: 'Soon', name: 'Abrade', holdExpiresAt: '2026-12-23T00:00:00Z' }),
    hold({ id: 5, customerId: 4, customerName: 'Late', expired: true, holdExpiresAt: '2026-12-20T00:00:00Z' }),
  ]);
  assert.deepEqual(
    groups.map((g) => g.customerName),
    ['Late', 'Waiting', 'Soon', 'Calm'],
  );
  const soon = groups[2];
  assert.deepEqual(
    soon.holds.map((h) => h.name),
    ['Abrade', 'Lightning Bolt'],
  );
  assert.equal(soon.firstExpiry, '2026-12-21T00:00:00Z');
  assert.equal(groups[1].pending, 1);
});

test('contactMessage lists each card and the hold time, and mailto encodes it', () => {
  const text = contactMessage({
    greeting: 'Hi Ann,',
    intro: 'We have these for you:',
    lines: [{ quantity: 2, name: 'Lightning Bolt', printing: 'M10 #146', price: '$1.50' }],
    until: 'We will hold them until Friday.',
    closing: 'Thanks!',
    signature: 'The Shop',
    formatLine: (l) => `${l.quantity} x ${l.name} (${l.printing}) ${l.price}`,
  });
  assert.equal(
    text,
    'Hi Ann,\n\nWe have these for you:\n- 2 x Lightning Bolt (M10 #146) $1.50\n\nWe will hold them until Friday.\n\nThanks!\nThe Shop',
  );
  assert.equal(mailtoLink('', 's', 'b'), null);
  assert.equal(mailtoLink('a@b.c', 'Your cards', 'x & y'), 'mailto:a%40b.c?subject=Your%20cards&body=x%20%26%20y');
});

test('earliestExpiry ignores closed holds and holds with no end', () => {
  assert.equal(
    earliestExpiry([
      { active: true, holdExpiresAt: null },
      { active: false, holdExpiresAt: '2026-12-01T00:00:00Z' },
      { active: true, holdExpiresAt: '2026-12-25T00:00:00Z' },
      { active: true, holdExpiresAt: '2026-12-24T00:00:00Z' },
    ]),
    '2026-12-24T00:00:00Z',
  );
});
