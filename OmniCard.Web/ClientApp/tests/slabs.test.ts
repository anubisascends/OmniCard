import assert from 'node:assert/strict';
import { test } from 'node:test';
import { certUrl, isValidGrade } from '../src/lib/slabs.ts';

test('a grade is 1 to 10 or a word', () => {
  for (const ok of ['10', '9.5', ' 1 ', 'Authentic']) assert.equal(isValidGrade(ok), true, ok);
  for (const bad of ['', '  ', '0', '11', '-1', 'far too long a grade']) assert.equal(isValidGrade(bad), false, bad);
});

test('only PSA certificates have a known page', () => {
  assert.equal(certUrl('Psa', '12345678'), 'https://www.psacard.com/cert/12345678');
  assert.equal(certUrl('Bgs', '12345678'), null);
  assert.equal(certUrl('Psa', null), null);
});
