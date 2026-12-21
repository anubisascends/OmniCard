import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  clampDriftPercent,
  clampOfferPercent,
  clampPollMinutes,
  isDrifting,
  isHttpsUrl,
  payoutColor,
  payoutStateColor,
  viewSourceRows,
} from '../src/components/ebay/ebayModel.ts';

test('payout colours follow eBay status', () => {
  assert.equal(payoutColor('SUCCEEDED'), 'success');
  assert.equal(payoutColor('terminal_failed'), 'error');
  assert.equal(payoutColor('INITIATED'), 'info');
  assert.equal(payoutColor(undefined), 'default');
  assert.equal(payoutStateColor('pending'), 'warning');
  assert.equal(payoutStateColor('paid'), 'success');
});

test('drift is either way past the percent, and needs a market price', () => {
  assert.equal(isDrifting(0.3, 25), true);
  assert.equal(isDrifting(-0.3, 25), true);
  assert.equal(isDrifting(0.1, 25), false);
  assert.equal(isDrifting(null, 25), false);
  assert.equal(isDrifting(0.3, 0), false);
});

test('view sources are sorted and drop empty ones', () => {
  assert.deepEqual(viewSourceRows({ search: 3, direct: 0, store: 7 }), [
    { key: 'store', views: 7 },
    { key: 'search', views: 3 },
  ]);
  assert.deepEqual(viewSourceRows(null), []);
});

test('offer percent stays within eBay limits', () => {
  assert.equal(clampOfferPercent(2), 5);
  assert.equal(clampOfferPercent(95), 90);
  assert.equal(clampOfferPercent(12.4), 12);
  assert.equal(clampOfferPercent(Number.NaN), 10);
});

test('sync settings are clamped like the server does', () => {
  assert.equal(clampPollMinutes(0), 1);
  assert.equal(clampPollMinutes(999), 240);
  assert.equal(clampPollMinutes(Number.NaN), 5);
  assert.equal(clampDriftPercent(0), 1);
  assert.equal(clampDriftPercent(1000), 500);
  assert.equal(clampDriftPercent(12.5), 12.5);
});

test('eBay calls https addresses only', () => {
  assert.equal(isHttpsUrl('https://cards.example.com/api/ebay/notifications'), true);
  assert.equal(isHttpsUrl('http://cards.example.com/api/ebay/notifications'), false);
  assert.equal(isHttpsUrl('cards.example.com'), false);
});
