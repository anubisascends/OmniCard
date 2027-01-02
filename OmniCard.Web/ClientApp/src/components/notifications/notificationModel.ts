/** What the notification bell works out without the DOM (tested by `tests/notifications.test.ts`). */

export interface NotificationPageLike {
  items: { id: number }[];
  unseen: number;
  seenUpTo: number;
}

interface Formatters {
  money: (value: number | null | undefined, currency?: string) => string;
  date: (value: string | number | Date | null | undefined) => string;
}

/** Args holding money (shown with the args' `currency`) and dates, formatted for the message. */
const MONEY_ARGS = ['total', 'amount', 'original', 'price', 'market'];
const DATE_ARGS = ['shipBy', 'date'];

/** Where the user has read up to: the server's mark, or this browser's when that is further on (a site without
 *  sign-in has no server mark). */
export function seenFrom(serverSeenUpTo: number, localSeenUpTo: number): number {
  return Math.max(serverSeenUpTo || 0, localSeenUpTo || 0);
}

/** How many notifications are unseen: the server's count while its mark stands, else those on the page past
 *  `seen`. */
export function unseenCount(page: NotificationPageLike, seen: number): number {
  if (seen <= page.seenUpTo) return page.unseen;
  return page.items.filter((n) => n.id > seen).length;
}

/** The message's interpolation values: money and dates formatted, the rest as they came. */
export function notificationArgs(args: Record<string, unknown> | null | undefined, fmt: Formatters): Record<string, unknown> {
  const out: Record<string, unknown> = {};
  const currency = typeof args?.currency === 'string' ? args.currency : undefined;
  for (const [key, value] of Object.entries(args ?? {})) {
    if (MONEY_ARGS.includes(key) && typeof value === 'number') out[key] = fmt.money(value, currency);
    else if (DATE_ARGS.includes(key) && typeof value === 'string') out[key] = fmt.date(value);
    else out[key] = value ?? '';
  }
  return out;
}
