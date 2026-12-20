import type { CustomerHoldDto } from '../api/types';

/**
 * The pure rules behind the customer holds screens: how a hold's time stands, how holds group by customer, and the
 * message staff send (copied, or opened in the mail app). Tested by `tests/customerHolds.test.ts`.
 */

/** How a hold's time stands: `pending` = flagged, not confirmed yet; `noExpiry` = held with no end (no window, or
 *  the timer waits for the customer to be contacted); `left` = time remaining; `expired` = past its time. */
export type HoldTime =
  | { kind: 'pending' }
  | { kind: 'noExpiry' }
  | { kind: 'left'; ms: number; soon: boolean }
  | { kind: 'expired'; ms: number }
  | { kind: 'closed' };

export function holdTime(hold: Pick<CustomerHoldDto, 'status' | 'holdExpiresAt' | 'expiringSoon'>, now: number): HoldTime {
  if (hold.status === 'PendingHold') return { kind: 'pending' };
  if (hold.status !== 'OnHold' && hold.status !== 'Contacted') return { kind: 'closed' };
  if (!hold.holdExpiresAt) return { kind: 'noExpiry' };
  const ms = Date.parse(hold.holdExpiresAt) - now;
  return ms <= 0 ? { kind: 'expired', ms: -ms } : { kind: 'left', ms, soon: hold.expiringSoon };
}

/** A duration as whole days + hours, or hours + minutes under a day (never seconds). */
export function durationParts(ms: number): { days: number; hours: number; minutes: number } {
  const totalMinutes = Math.max(0, Math.floor(ms / 60_000));
  const days = Math.floor(totalMinutes / 1440);
  const hours = Math.floor((totalMinutes % 1440) / 60);
  return { days, hours, minutes: days > 0 ? 0 : totalMinutes % 60 };
}

export interface CustomerHoldGroup {
  customerId: number;
  customerName: string;
  email?: string | null;
  phone?: string | null;
  notes?: string | null;
  holds: CustomerHoldDto[];
  /** Flagged ones waiting to be confirmed, and held ones past their time — what needs someone. */
  pending: number;
  expired: number;
  /** The soonest end of the group's held copies (null = none ends). */
  firstExpiry: string | null;
}

/** Holds by customer: customers with something to do first (pending or expired), then the one whose hold ends first,
 *  then by name. Inside a group, cards by name. */
export function groupByCustomer(holds: CustomerHoldDto[]): CustomerHoldGroup[] {
  const byId = new Map<number, CustomerHoldGroup>();
  for (const h of holds) {
    let g = byId.get(h.customerId);
    if (!g) {
      g = {
        customerId: h.customerId,
        customerName: h.customerName,
        email: h.customerEmail,
        phone: h.customerPhone,
        notes: h.customerNotes,
        holds: [],
        pending: 0,
        expired: 0,
        firstExpiry: null,
      };
      byId.set(h.customerId, g);
    }
    g.holds.push(h);
    if (h.status === 'PendingHold') g.pending++;
    if (h.expired) g.expired++;
    if (h.active && h.holdExpiresAt && (!g.firstExpiry || h.holdExpiresAt < g.firstExpiry)) g.firstExpiry = h.holdExpiresAt;
  }
  const groups = [...byId.values()];
  for (const g of groups) g.holds.sort((a, b) => a.name.localeCompare(b.name) || a.id - b.id);
  return groups.sort(
    (a, b) =>
      Number(b.pending + b.expired > 0) - Number(a.pending + a.expired > 0) ||
      (a.firstExpiry ?? '\uffff').localeCompare(b.firstExpiry ?? '\uffff') ||
      a.customerName.localeCompare(b.customerName),
  );
}

/** One line of the message per card: "2 × Lightning Bolt (M10 #146, NM, Foil) — $1.50 each". */
export interface MessageLine {
  quantity: number;
  name: string;
  printing: string;
  price: string | null;
}

export interface ContactMessageParts {
  greeting: string;
  intro: string;
  lines: MessageLine[];
  /** "We'll hold them until …" (or that there's no end), already worded. */
  until: string;
  closing: string;
  signature?: string | null;
  /** How each line reads, e.g. `(l) => \`${l.quantity} × ${l.name}\``. */
  formatLine: (line: MessageLine) => string;
}

/** The whole message: greeting, intro, one bullet per card, how long they're held, closing, signature. */
export function contactMessage(parts: ContactMessageParts): string {
  const body = [
    parts.greeting,
    '',
    parts.intro,
    ...parts.lines.map((l) => `- ${parts.formatLine(l)}`),
    '',
    parts.until,
    '',
    parts.closing,
  ];
  if (parts.signature?.trim()) body.push(parts.signature.trim());
  return body.join('\n');
}

/** A mailto link with subject and body (encoded); null without an address. */
export function mailtoLink(email: string | null | undefined, subject: string, body: string): string | null {
  const address = email?.trim();
  if (!address) return null;
  return `mailto:${encodeURIComponent(address)}?subject=${encodeURIComponent(subject)}&body=${encodeURIComponent(body)}`;
}

/** The earliest end among held copies (null when none ends) — what the message promises. */
export function earliestExpiry(holds: Pick<CustomerHoldDto, 'holdExpiresAt' | 'active'>[]): string | null {
  let first: string | null = null;
  for (const h of holds) if (h.active && h.holdExpiresAt && (!first || h.holdExpiresAt < first)) first = h.holdExpiresAt;
  return first;
}

/** Where a held copy is, as short parts: location, lane, page/pocket. */
export function wherePart(hold: Pick<CustomerHoldDto, 'locationName' | 'section' | 'page' | 'slot'>): {
  location: string | null;
  section: string | null;
  page: number | null;
  slot: number | null;
} {
  return {
    location: hold.locationName ?? null,
    section: hold.section || null,
    page: hold.page ?? null,
    slot: hold.slot ?? null,
  };
}
