/**
 * A stand-in for CardNexus's API (`CardNexus:BaseUrl`), answered by the TCGCSV stub's server. The API key decides the
 * answer: the seller's account, one whose key lacks scopes, or a refusal for any other key.
 * Its sales are the ones a spec puts there (`sellOnCardNexus`).
 */
import type { IncomingMessage, ServerResponse } from 'node:http';

export const cardNexusKey = 'cnk_live_e2e0000000000005678';
export const cardNexusLimitedKey = 'cnk_live_e2e0000000000009999';
export const cardNexusBasePath = '/cardnexus/v1';
/** Where a spec adds or changes a sale; not part of CardNexus's API. */
const testSalesPath = '/cardnexus/test/sales';

export interface StubSale {
  orderNumber: string;
  status: string;
  placedAt: string;
  metadata: Record<string, string>;
  [field: string]: unknown;
}
const sales = new Map<string, StubSale>();

/** Puts a sale of `quantity` × €4.50 on the stub at `stubUrl`, or changes the one with the same number. */
export async function sellOnCardNexus(
  stubUrl: string,
  sale: { orderNumber: string; buyer: string; name: string; customId: string | null; quantity: number; status?: string },
) {
  const money = (amount: number) => ({ amount, currency: 'EUR' });
  const now = new Date();
  const body = {
    orderNumber: sale.orderNumber, status: sale.status ?? 'pending_shipment', placedAt: now.toISOString(), updatedAt: now.toISOString(),
    shippedAt: null, deliveredAt: null, completedAt: null, shippingService: 'tracked', webUrl: `https://cardnexus.com/orders/${sale.orderNumber}`,
    shipBy: new Date(now.getTime() + 5 * 86_400_000).toISOString(), shipsOn: null, untrackedCloseAt: null, currency: 'EUR',
    items: [{
      productId: 1, productName: sale.name, condition: 'NM', language: 'en', finish: 'Standard', quantity: sale.quantity,
      unitPrice: money(4.5), lineTotal: money(4.5 * sale.quantity), inventoryId: null, customId: sale.customId,
    }],
    subtotal: money(4.5 * sale.quantity), shippingAmount: money(1.95), shippingManagedByCardNexus: true,
    sellerFee: { percentage: 5, amount: money(0.45) }, payout: { amount: money(8.55), eligibleAt: null, paidOutAt: null }, refunded: money(0),
    buyer: { id: sale.buyer, username: sale.buyer, country: 'FR' },
    shippingAddress: { recipientName: `Buyer ${sale.buyer}`, line1: '1 Rue Exemple', line2: null, city: 'Lyon', state: null, postalCode: '69001', countryCode: 'FR', phone: null },
    importVat: { scheme: 'ioss', number: 'IM0000000000' }, buyerContactEmail: `${sale.buyer}@buyers.example.com`, metadata: {}, cancellation: null,
  };
  const res = await fetch(stubUrl + testSalesPath, { method: 'POST', body: JSON.stringify(body) });
  if (!res.ok) throw new Error(`CardNexus stub: ${res.status}`);
}

async function readJson(req: IncomingMessage): Promise<Record<string, unknown>> {
  const chunks: Buffer[] = [];
  for await (const chunk of req) chunks.push(chunk as Buffer);
  return JSON.parse(Buffer.concat(chunks).toString('utf8')) as Record<string, unknown>;
}

const account = (scopes: string[]) => ({
  id: '65f3a2b1c8d4e9f7a6b5c4d3', username: 'e2e_cards', email: 'seller@example.com', imageUrl: '',
  createdAt: '2024-08-14T10:23:11.000Z', scopes,
  seller: { type: 'pro', country: 'FR', currency: 'EUR', available: true, status: 'live', shippingManagedByCardNexus: true },
});

/** Answers a request for CardNexus's API; false when it isn't one. */
export async function answerCardNexus(req: IncomingMessage, res: ServerResponse, pathname: string): Promise<boolean> {
  if (pathname === testSalesPath) {
    const sale = (await readJson(req)) as StubSale;
    sales.set(sale.orderNumber, { ...sale, metadata: sales.get(sale.orderNumber)?.metadata ?? {} });
    res.writeHead(204).end();
    return true;
  }
  const [, number, metadata] = new RegExp(`^${cardNexusBasePath}/sales(?:/([^/]+)(/metadata)?)?$`).exec(pathname) ?? [null];
  const isSales = pathname.startsWith(`${cardNexusBasePath}/sales`);
  if (!isSales && pathname !== `${cardNexusBasePath}/account/me`) return false;
  const json = (status: number, body: unknown) =>
    res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' }).end(JSON.stringify(body));
  const key = req.headers.authorization?.replace(/^Bearer /, '');
  if (isSales) {
    if (key !== cardNexusKey) json(403, { code: 'FORBIDDEN', status: 403, message: 'Missing scope', data: { required: ['sales:read'] } });
    else if (!number) {
      const query = new URL(req.url ?? '/', 'http://stub').searchParams;
      const from = query.get('placedFrom');
      const data = [...sales.values()].filter(
        (s) => (query.get('needsAction') !== 'true' || s.status === 'pending_shipment') && (!from || new Date(s.placedAt) >= new Date(from)),
      );
      json(200, { data, pagination: { nextCursor: null } });
    } else {
      const sale = sales.get(number);
      if (sale && metadata) sale.metadata = (await readJson(req)).metadata as Record<string, string>;
      json(sale ? 200 : 404, sale ?? { code: 'NOT_FOUND', status: 404, message: 'No such sale', data: {} });
    }
  } else if (key === cardNexusKey) json(200, account(['*']));
  else if (key === cardNexusLimitedKey) json(200, account(['account:read', 'sales:read']));
  else json(401, { code: 'UNAUTHORIZED', status: 401, message: 'Invalid API key', data: {} });
  return true;
}
