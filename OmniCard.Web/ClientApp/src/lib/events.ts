import type {
  EventRegistrationDto,
  EventRepeat,
  StoreEventDto,
  StoreEventRequest,
  StoreEventType,
} from '../api/types';

// Store events (Events page): the editor's form, roster filters and the copied roster. No React in here, so the logic is
// covered by plain tests.

export const EVENT_TYPES: StoreEventType[] = ['Tournament', 'PreRelease', 'SpecialRelease', 'League', 'OpenPlay', 'Other'];
export const REPEATS: EventRepeat[] = ['Weekly', 'BiWeekly', 'Monthly'];
/** The most dates one repeating event makes (the server's limit). */
export const MAX_DATES = 104;

/** The editor's fields as typed. Times are wall times in the store's zone (`yyyy-MM-ddTHH:mm`). */
export interface EventForm {
  siteId: number;
  title: string;
  eventType: StoreEventType;
  game: string;
  starts: string;
  ends: string;
  unlimited: boolean;
  maxSlots: string;
  enableWaitlist: boolean;
  /** Minutes before the start; empty = at the start. */
  cutoff: string;
  fee: string;
  isTaxable: boolean;
  holdHours: string;
  description: string;
  prizeNotes: string;
  kit: { id: number; name: string } | null;
  syncToGoogle: boolean;
  repeat: EventRepeat | '';
  repeatBy: 'count' | 'until';
  count: string;
  until: string;
}

const pad = (n: number) => String(n).padStart(2, '0');
/** A wall time moved by minutes. Read and written as UTC, so no browser's daylight saving gets in. */
export function shift(local: string, minutes: number): string {
  const at = Date.parse(`${local}:00Z`);
  if (Number.isNaN(at)) return local;
  return new Date(at + minutes * 60_000).toISOString().slice(0, 16);
}
export const minutesBetween = (from: string, to: string) => (Date.parse(`${to}:00Z`) - Date.parse(`${from}:00Z`)) / 60_000;

/** A new event: tomorrow at 18:00 for four hours. */
export function blankEvent(siteId: number, defaults: { holdHours: number; sync: boolean }, today = new Date()): EventForm {
  const next = new Date(today.getFullYear(), today.getMonth(), today.getDate() + 1);
  const starts = `${next.getFullYear()}-${pad(next.getMonth() + 1)}-${pad(next.getDate())}T18:00`;
  return {
    siteId,
    title: '',
    eventType: 'Tournament',
    game: '',
    starts,
    ends: shift(starts, 240),
    unlimited: true,
    maxSlots: '16',
    enableWaitlist: true,
    cutoff: '',
    fee: '',
    isTaxable: false,
    holdHours: String(defaults.holdHours),
    description: '',
    prizeNotes: '',
    kit: null,
    syncToGoogle: defaults.sync,
    repeat: '',
    repeatBy: 'count',
    count: '4',
    until: '',
  };
}

/** The form for changing an event, or with `duplicate` for a new one like it a week later. */
export function formOf(ev: StoreEventDto, duplicate = false): EventForm {
  const week = duplicate ? 7 * 24 * 60 : 0;
  return {
    siteId: ev.siteId,
    title: ev.title,
    eventType: ev.eventType,
    game: ev.game ?? '',
    starts: shift(ev.startsAtLocal, week),
    ends: shift(ev.endsAtLocal, week),
    unlimited: ev.maxSlots == null,
    maxSlots: String(ev.maxSlots ?? 16),
    enableWaitlist: ev.enableWaitlist,
    cutoff: ev.checkInCutoffMinutes ? String(ev.checkInCutoffMinutes) : '',
    fee: ev.entryFee ? String(ev.entryFee) : '',
    isTaxable: ev.isTaxable,
    holdHours: String(ev.reservationHoldHours),
    description: ev.description ?? '',
    prizeNotes: ev.prizeSupportNotes ?? '',
    kit: ev.linkedInventoryProductId ? { id: ev.linkedInventoryProductId, name: ev.linkedProductName ?? '' } : null,
    syncToGoogle: ev.syncToGoogle,
    repeat: '',
    repeatBy: 'count',
    count: '4',
    until: '',
  };
}

/** Moving the start keeps the event as long as it was. */
export function moveStart(form: EventForm, starts: string): EventForm {
  const length = minutesBetween(form.starts, form.ends);
  return { ...form, starts, ends: Number.isFinite(length) && length > 0 && starts ? shift(starts, length) : form.ends };
}

const whole = (text: string) => (/^\d+$/.test(text.trim()) ? Number(text) : NaN);

/** The first field that isn't right, or null when the event can be saved. */
export function formProblem(form: EventForm): keyof EventForm | null {
  if (!form.title.trim()) return 'title';
  if (!form.starts) return 'starts';
  if (!form.ends || minutesBetween(form.starts, form.ends) <= 0) return 'ends';
  if (!form.unlimited && !(whole(form.maxSlots) >= 1)) return 'maxSlots';
  if (form.cutoff.trim() && Number.isNaN(whole(form.cutoff))) return 'cutoff';
  if (form.fee.trim() && !(Number(form.fee) >= 0)) return 'fee';
  if (!(whole(form.holdHours) >= 1)) return 'holdHours';
  if (form.repeat && form.repeatBy === 'count' && !(whole(form.count) >= 1 && whole(form.count) <= MAX_DATES)) return 'count';
  if (form.repeat && form.repeatBy === 'until' && (!form.until || form.until < form.starts.slice(0, 10))) return 'until';
  return null;
}

/** What the server is sent. */
export function requestOf(form: EventForm, publish = false): StoreEventRequest {
  const fee = Math.round((Number(form.fee) || 0) * 100) / 100;
  return {
    siteId: form.siteId,
    title: form.title.trim(),
    eventType: form.eventType,
    game: form.game || null,
    startsAtLocal: form.starts,
    endsAtLocal: form.ends,
    maxSlots: form.unlimited ? null : whole(form.maxSlots),
    enableWaitlist: form.enableWaitlist,
    checkInCutoffMinutes: form.cutoff.trim() ? whole(form.cutoff) : null,
    entryFee: fee,
    isTaxable: fee > 0 && form.isTaxable,
    reservationHoldHours: whole(form.holdHours),
    description: form.description.trim() || null,
    prizeSupportNotes: form.prizeNotes.trim() || null,
    linkedInventoryProductId: form.kit?.id ?? null,
    syncToGoogle: form.syncToGoogle,
    recurrence: form.repeat
      ? {
          frequency: form.repeat,
          count: form.repeatBy === 'count' ? whole(form.count) : null,
          until: form.repeatBy === 'until' ? form.until : null,
        }
      : null,
    publish,
  };
}

// ── Roster ───────────────────────────────────────────────────────────────────────────────────

export const ROSTER_FILTERS = ['all', 'notCheckedIn', 'checkedIn', 'unpaid', 'waitlist', 'gone'] as const;
export type RosterFilter = (typeof ROSTER_FILTERS)[number];

const GONE = ['Cancelled', 'Expired', 'NoShow'];

export function rosterRows(rows: EventRegistrationDto[], filter: RosterFilter, search = ''): EventRegistrationDto[] {
  const words = search.trim().toLowerCase().split(/\s+/).filter(Boolean);
  return rows.filter((r) => {
    const gone = GONE.includes(r.status);
    const shown =
      filter === 'all'
        ? !gone || r.needsRefund
        : filter === 'notCheckedIn'
          ? r.status === 'Registered' || r.status === 'PendingPayment'
          : filter === 'checkedIn'
            ? r.status === 'CheckedIn'
            : filter === 'unpaid'
              ? r.status === 'PendingPayment'
              : filter === 'waitlist'
                ? r.status === 'Waitlisted'
                : gone;
    if (!shown) return false;
    const text = `${r.customerName} ${r.email ?? ''} ${r.phone ?? ''} ${r.playerId ?? ''}`.toLowerCase();
    return words.every((w) => text.includes(w));
  });
}

// What a customer typed must not turn into a formula or another cell when pasted into a spreadsheet.
const cell = (value: string) => {
  const flat = value.replace(/[\t\r\n]+/g, ' ');
  return /^[=+\-@]/.test(flat) ? `'${flat}` : flat;
};

/** The roster to paste into a spreadsheet: the CSV's columns, separated by tabs. */
export function rosterText(rows: EventRegistrationDto[]): string {
  const checkIn = (r: EventRegistrationDto) => (r.status === 'CheckedIn' ? 'Checked In' : r.status === 'NoShow' ? 'No Show' : 'Not Checked In');
  return [
    ['Customer Name', 'Email', 'Game Player ID', 'Payment Status', 'Check-In Status'],
    ...rows
      .filter((r) => ['PendingPayment', 'Registered', 'CheckedIn', 'NoShow'].includes(r.status))
      .sort((a, b) => a.customerName.localeCompare(b.customerName))
      .map((r) => [r.customerName, r.email ?? '', r.playerId ?? '', r.paymentStatus, checkIn(r)].map(cell)),
  ]
    .map((r) => r.join('\t'))
    .join('\n');
}
