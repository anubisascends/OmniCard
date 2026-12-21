import { test } from 'node:test';
import assert from 'node:assert/strict';
import { notificationArgs, seenFrom, unseenCount } from '../src/components/notifications/notificationModel.ts';

const fmt = {
  money: (v: number | null | undefined, c?: string) => `${c ?? 'USD'} ${(v ?? 0).toFixed(2)}`,
  date: (v: string | number | Date | null | undefined) => `D(${String(v)})`,
};

test('seen mark is the further of server and browser', () => {
  assert.equal(seenFrom(5, 3), 5);
  assert.equal(seenFrom(0, 7), 7);
  assert.equal(seenFrom(0, 0), 0);
});

test('unseen count is the server count until the browser read further', () => {
  const page = { items: [{ id: 9 }, { id: 8 }, { id: 7 }], unseen: 12, seenUpTo: 4 };
  assert.equal(unseenCount(page, 4), 12);
  assert.equal(unseenCount(page, 7), 2);
  assert.equal(unseenCount(page, 9), 0);
});

test('money and dates are formatted, other args pass through', () => {
  const args = notificationArgs({ orderNumber: '12-1', total: 25.6, currency: 'EUR', shipBy: '2026-12-23T00:00:00Z', buyer: null }, fmt);
  assert.equal(args.orderNumber, '12-1');
  assert.equal(args.total, 'EUR 25.60');
  assert.equal(args.shipBy, 'D(2026-12-23T00:00:00Z)');
  assert.equal(args.buyer, '');
  assert.deepEqual(notificationArgs(undefined, fmt), {});
});
