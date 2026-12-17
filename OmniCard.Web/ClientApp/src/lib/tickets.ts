/** What counter tickets (carts, parked sales, customers' tabs) need worked out without the server. */

const cents = (n: number) => Math.round(n * 100) / 100;

interface Owed {
  total: number;
  paid?: number;
  rewards?: { redeemCredit: number } | null;
}

/** What's left to pay: the total less what was already paid on the ticket, less what the reward points on it will pay. */
export const cartDue = (cart: Owed) => Math.max(0, cents(cart.total - (cart.paid ?? 0) - (cart.rewards?.redeemCredit ?? 0)));

/** A share of the balance, in whole cents (never nothing while something is due, never more than is due). */
export const shareOf = (balance: number, percent: number) =>
  balance <= 0 ? 0 : Math.min(balance, Math.max(0.01, cents((balance * percent) / 100)));

interface Ticket {
  id: number;
  customerName: string;
  walkIn: boolean;
  note?: string | null;
}

const fold = (s: string) =>
  s
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .toLowerCase();

/** Whether a parked ticket matches what was typed: its name, its customer or its number ("12" or "#12"), every word. */
export function matchesTicket(ticket: Ticket, query: string, walkInLabel = ''): boolean {
  const words = fold(query).split(/\s+/).filter(Boolean);
  const text = fold([ticket.note ?? '', ticket.walkIn ? walkInLabel : ticket.customerName].join(' '));
  return words.every((w) => text.includes(w) || String(ticket.id) === w.replace(/^#/, ''));
}

interface Payment {
  id: number;
  tender: string;
  amount: number;
  reversesPaymentId?: number | null;
}

/**
 * What's left of each payment (by id) once voids and money given back are off, as the server works it out
 * (`PaymentLedger.Left`): a void comes off the payment it names, any other refund off the latest payments of its own
 * tender, then off the other money. Points only come off points.
 */
export function paymentsLeft(payments: Payment[]): Map<number, number> {
  const taken = payments.filter((p) => p.amount > 0).sort((a, b) => b.id - a.id);
  const left = new Map(taken.map((p) => [p.id, p.amount]));
  const takeOff = (id: number, amount: number) => {
    const off = Math.min(amount, left.get(id)!);
    left.set(id, cents(left.get(id)! - off));
    return cents(amount - off);
  };
  const isVoid = (p: Payment) => p.reversesPaymentId != null && left.has(p.reversesPaymentId);
  const refunds = payments.filter((p) => p.amount < 0).sort((a, b) => a.id - b.id);
  for (const r of refunds.filter(isVoid)) takeOff(r.reversesPaymentId!, -r.amount);
  for (const r of refunds.filter((p) => !isVoid(p))) {
    let amount = -r.amount;
    const others = taken.filter((p) => r.tender !== 'RewardPoints' && p.tender !== r.tender && p.tender !== 'RewardPoints');
    for (const p of [...taken.filter((x) => x.tender === r.tender), ...others]) {
      if (amount <= 0) break;
      amount = takeOff(p.id, amount);
    }
  }
  return left;
}
