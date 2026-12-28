import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { EventRegistrationDto, StoreEventDto } from '../src/api/types.ts';
import { blankEvent, formOf, formProblem, moveStart, requestOf, rosterRows, rosterText, shift } from '../src/lib/events.ts';

const defaults = { holdHours: 24, sync: true };
const blank = () => blankEvent(1, defaults, new Date(2026, 11, 31, 9));

test('a new event is tomorrow evening, free and unlimited', () => {
  const form = { ...blank(), title: ' Friday Night ' };
  assert.deepEqual([form.starts, form.ends], ['2027-01-01T18:00', '2027-01-01T22:00']);
  const request = requestOf(form, true);
  assert.deepEqual(
    [request.title, request.maxSlots, request.entryFee, request.game, request.syncToGoogle, request.recurrence, request.publish],
    ['Friday Night', null, 0, null, true, null, true],
  );
});

test('moving the start keeps the length, also over a clock change', () => {
  assert.equal(moveStart(blank(), '2027-03-14T01:00').ends, '2027-03-14T05:00');
  assert.equal(shift('2027-02-28T23:30', 60), '2027-03-01T00:30');
});

test('a field that is wrong is named', () => {
  const ok = { ...blank(), title: 'X' };
  assert.equal(formProblem(ok), null);
  const cases: [Partial<typeof ok>, string][] = [
    [{ title: ' ' }, 'title'],
    [{ ends: ok.starts }, 'ends'],
    [{ unlimited: false, maxSlots: '0' }, 'maxSlots'],
    [{ cutoff: 'x' }, 'cutoff'],
    [{ fee: '-1' }, 'fee'],
    [{ holdHours: '' }, 'holdHours'],
    [{ repeat: 'Weekly', count: '105' }, 'count'],
    [{ repeat: 'Weekly', repeatBy: 'until', until: '2026-12-31' }, 'until'],
  ];
  for (const [change, field] of cases) assert.equal(formProblem({ ...ok, ...change }), field);
});

test('repeats end by a count or by a day, never both', () => {
  const form = { ...blank(), title: 'X', repeat: 'Monthly' as const, count: '3', until: '2027-06-01' };
  assert.deepEqual(requestOf(form).recurrence, { frequency: 'Monthly', count: 3, until: null });
  assert.deepEqual(requestOf({ ...form, repeatBy: 'until' }).recurrence, { frequency: 'Monthly', count: null, until: '2027-06-01' });
});

test('a duplicate is a week later and keeps the rest', () => {
  const ev = { siteId: 2, title: 'FNM', eventType: 'Tournament', game: 'Mtg', startsAtLocal: '2026-12-25T18:00', endsAtLocal: '2026-12-25T22:00',
    maxSlots: 8, enableWaitlist: false, checkInCutoffMinutes: 15, entryFee: 5, isTaxable: true, reservationHoldHours: 12, syncToGoogle: false } as StoreEventDto;
  assert.equal(formOf(ev).starts, '2026-12-25T18:00');
  const copy = requestOf(formOf(ev, true));
  assert.deepEqual([copy.startsAtLocal, copy.endsAtLocal, copy.maxSlots, copy.checkInCutoffMinutes, copy.entryFee, copy.isTaxable, copy.siteId],
    ['2027-01-01T18:00', '2027-01-01T22:00', 8, 15, 5, true, 2]);
});

const reg = (customerName: string, status: string, more: Partial<EventRegistrationDto> = {}) =>
  ({ id: 1, customerId: 1, customerName, status, paymentStatus: 'Free', kitGiven: false, prizeCredit: 0, needsRefund: false, ...more }) as EventRegistrationDto;
const rows = [
  reg('Bob', 'PendingPayment', { paymentStatus: 'Unpaid', playerId: '=1+1' }),
  reg('Ann', 'CheckedIn', { email: 'ann@example.com' }),
  reg('Cy', 'Registered'),
  reg('Dee', 'Waitlisted'),
  reg('Eve', 'NoShow'),
  reg('Fay', 'Cancelled', { needsRefund: true }),
  reg('Gus', 'Cancelled'),
];
const names = (list: EventRegistrationDto[]) => list.map((r) => r.customerName).join();

test('roster filters', () => {
  assert.equal(names(rosterRows(rows, 'all')), 'Bob,Ann,Cy,Dee,Fay');
  assert.equal(names(rosterRows(rows, 'notCheckedIn')), 'Bob,Cy');
  assert.equal(names(rosterRows(rows, 'gone')), 'Eve,Fay,Gus');
  assert.equal(names(rosterRows(rows, 'all', 'EXAMPLE.com an')), 'Ann');
});

test('the copied roster has the players only, and no formulas', () => {
  assert.equal(
    rosterText(rows),
    [
      'Customer Name\tEmail\tGame Player ID\tPayment Status\tCheck-In Status',
      'Ann\tann@example.com\t\tFree\tChecked In',
      "Bob\t\t'=1+1\tUnpaid\tNot Checked In",
      'Cy\t\t\tFree\tNot Checked In',
      'Eve\t\t\tFree\tNo Show',
    ].join('\n'),
  );
});
