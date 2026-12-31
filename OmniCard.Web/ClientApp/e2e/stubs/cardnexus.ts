/**
 * A stand-in for CardNexus's API (`CardNexus:BaseUrl`), answered by the TCGCSV stub's server. The API key decides the
 * answer: the seller's account, one whose key lacks scopes, or a refusal for any other key.
 * Its sales are the ones a spec puts there (`sellOnCardNexus`). Its inventory is what OmniCard sends, plus the lines a
 * spec adds as if by hand; it knows every TCGplayer id as a product.
 */
import type { IncomingMessage, ServerResponse } from 'node:http';

export const cardNexusKey = 'cnk_live_e2e0000000000005678';
export const cardNexusLimitedKey = 'cnk_live_e2e0000000000009999';
export const cardNexusBasePath = '/cardnexus/v1';
/** Where a spec adds or changes a sale; not part of CardNexus's API. */
const testSalesPath = '/cardnexus/test/sales';
/** GET: the inventory. POST: replaces it. */
const testInventoryPath = '/cardnexus/test/inventory';

export interface StubLine {
  id: string;
  customId: string | null;
  quantity: number;
  /** In EUR; null when it isn't for sale. */
  price: number | null;
}
let lines: StubLine[] = [];
let nextLine = 1;
let job: { id: string; total: number; refused: number } | null = null;

export async function cardNexusLines(stubUrl: string): Promise<StubLine[]> {
  return (await (await fetch(stubUrl + testInventoryPath)).json()) as StubLine[];
}

/** Replaces the inventory on the stub. */
export async function setCardNexusLines(stubUrl: string, next: Omit<StubLine, 'id'>[]) {
  const res = await fetch(stubUrl + testInventoryPath, { method: 'POST', body: JSON.stringify(next) });
  if (!res.ok) throw new Error(`CardNexus stub: ${res.status}`);
}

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

async function readText(req: IncomingMessage): Promise<string> {
  const chunks: Buffer[] = [];
  for await (const chunk of req) chunks.push(chunk as Buffer);
  return Buffer.concat(chunks).toString('utf8');
}

const readJson = async (req: IncomingMessage) => JSON.parse(await readText(req)) as Record<string, unknown>;

interface SentLine {
  customId: string;
  quantity?: number | { adjust: number };
  listing?: { price: { amount: number } };
}

const lineJson = (l: StubLine) => ({
  id: l.id, customId: l.customId, quantity: l.quantity, forSale: l.price != null,
  listing: l.price == null ? null : { price: { amount: l.price, currency: 'EUR' } },
});

function changeLine(sent: SentLine, index: number, remove: boolean) {
  const line = lines.find((l) => l.customId === sent.customId);
  if (remove) lines = lines.filter((l) => l !== line);
  else if (!line) return { index, status: 'error', code: 'NOT_FOUND', data: {} };
  else {
    const adjust = typeof sent.quantity === 'object' ? sent.quantity.adjust : 0;
    if (line.quantity + adjust <= 0) return { index, status: 'error', code: 'INSUFFICIENT_QUANTITY', data: {} };
    line.quantity += adjust;
    if (sent.listing) line.price = sent.listing.price.amount;
  }
  return { index, status: 'ok', inventoryId: line?.id ?? null };
}

/** The catalogue, inventory and import calls; null for any other. */
async function answerStock(req: IncomingMessage, path: string): Promise<[number, unknown] | null> {
  const query = new URL(req.url ?? '/', 'http://stub').searchParams;
  const jobJson = () => ({
    job: { id: job!.id, status: 'completed', counts: { total: job!.total, succeeded: job!.total - job!.refused, failed: job!.refused } },
  });
  if (path === '/products/search') {
    const { tcgplayerId } = (await readJson(req)) as { tcgplayerId: number[] };
    const data = tcgplayerId.map((id) => ({
      id: id + 1_000_000, name: `Product ${id}`, finishes: ['Standard', 'Holofoil', 'Reverse Holo'], languages: ['en'],
      externalIds: { tcgplayer: [{ id }] },
    }));
    return [200, { data, pagination: { hasMore: false } }];
  }
  if (req.method === 'GET' && (path === '/inventory' || path === '/listings')) {
    const [id, prefix] = [query.get('customId'), query.get('customIdPrefix') ?? ''];
    const data = lines
      .filter((l) => (id ? l.customId === id : (l.customId ?? '').startsWith(prefix)))
      .filter((l) => path === '/inventory' || (l.price != null && l.quantity > 0));
    return [200, { data: data.map(lineJson), pagination: { nextCursor: null } }];
  }
  if (path === '/inventory') {
    const created = ((await readJson(req)).lines as (SentLine & { quantity: number })[]).map((l) => {
      const line: StubLine = { id: `inv${nextLine++}`, customId: l.customId, quantity: l.quantity, price: l.listing?.price.amount ?? null };
      lines.push(line);
      return lineJson(line);
    });
    return [200, { created, errors: [] }];
  }
  if (path === '/inventory/bulk/update' || path === '/inventory/bulk/delete') {
    const items = (await readJson(req)).items as SentLine[];
    return [200, { results: items.map((item, i) => changeLine(item, i, path.endsWith('delete'))) }];
  }
  if (path === '/inventory/bulk/import') {
    // The file is the only JSON array in the form.
    const form = await readText(req);
    const rows = JSON.parse(form.slice(form.indexOf('['), form.lastIndexOf(']') + 1)) as { customId: string; quantity: number; listingPrice: number }[];
    for (const l of lines) l.quantity = 0;
    for (const row of rows) {
      let line = lines.find((l) => l.customId === row.customId);
      if (!line) lines.push((line = { id: `inv${nextLine++}`, customId: row.customId, quantity: 0, price: null }));
      Object.assign(line, { quantity: row.quantity, price: row.listingPrice });
    }
    job = { id: `job${nextLine++}`, total: rows.length, refused: 0 };
    return [202, jobJson()];
  }
  if (job && path === `/inventory/bulk/jobs/${job.id}`) return [200, jobJson()];
  return null;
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
  if (pathname === testInventoryPath) {
    if (req.method === 'POST') lines = (JSON.parse(await readText(req)) as StubLine[]).map((l) => ({ ...l, id: `inv${nextLine++}` }));
    res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify(lines));
    return true;
  }
  if (!pathname.startsWith(`${cardNexusBasePath}/`)) return false;
  if (req.headers.authorization === `Bearer ${cardNexusKey}`) {
    const answer = await answerStock(req, pathname.slice(cardNexusBasePath.length));
    if (answer) {
      res.writeHead(answer[0], { 'Content-Type': 'application/json; charset=utf-8' }).end(JSON.stringify(answer[1]));
      return true;
    }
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
