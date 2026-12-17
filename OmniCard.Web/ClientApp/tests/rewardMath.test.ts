import { test } from 'node:test';
import assert from 'node:assert/strict';
import { creditFor, pointsEarned, pointsFor } from '../src/lib/rewardMath.ts';

// The same numbers the server's RewardMath gives (OmniCard.Tests/Services/RewardMathTests.cs).
test('points make whole cents of credit, rounded down', () => {
  assert.equal(creditFor(500, 100), 5);
  assert.equal(creditFor(1234, 100), 12.34);
  assert.equal(creditFor(50, 30), 1.66);
  assert.equal(creditFor(0, 100), 0);
  assert.equal(creditFor(-20, 100), 0);
});

test('credit costs whole points, rounded up', () => {
  assert.equal(pointsFor(5, 100), 500);
  assert.equal(pointsFor(1.66, 30), 50);
  assert.equal(pointsFor(0, 100), 0);
});

test('float noise never costs a cent or a point', () => {
  for (let cents = 1; cents <= 5000; cents++) {
    assert.equal(pointsFor(cents / 100, 100), cents);
    assert.equal(Math.round(creditFor(cents, 100) * 100), cents);
  }
});

test('a department earns whole points', () => {
  assert.equal(pointsEarned(100, 1), 100);
  assert.equal(pointsEarned(100, 2.5), 40);
  assert.equal(pointsEarned(100, 3), 33);
  assert.equal(pointsEarned(0.3, 0.1), 3);
  assert.equal(pointsEarned(100, 0), 0);
});
