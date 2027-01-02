/**
 * A stand-in for CardNexus's API (`CardNexus:BaseUrl`), answered by the TCGCSV stub's server. The API key decides the
 * answer: the seller's account, one whose key lacks scopes, or a refusal for any other key.
 * Its sales are the ones a spec puts there (`sellOnCardNexus`), and it ships, cancels and postpones those. Its inventory is what OmniCard sends, plus the lines a
 * spec adds as if by hand; it knows every TCGplayer id as a product. Its offers are a spec's too (`offerOnCardNexus`);
 * its balance, totals and one statement never change.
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
  sale: { orderNumber: string; buyer: string; name: string; customId: string | null; quantity: number; status?: string; more?: Record<string, unknown> },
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
    importVat: { scheme: 'ioss', number: 'IM0000000000' }, buyerContactEmail: `${sale.buyer}@buyers.example.com`, metadata: {}, cancellation: null, labelState: 'none', shipping: null, ...sale.more,
  };
  const res = await fetch(stubUrl + testSalesPath, { method: 'POST', body: JSON.stringify(body) });
  if (!res.ok) throw new Error(`CardNexus stub: ${res.status}`);
}

/** The sale as the stub has it now. */
export async function cardNexusSale(stubUrl: string, orderNumber: string): Promise<StubSale> {
  return (await (await fetch(`${stubUrl}${testSalesPath}?number=${orderNumber}`)).json()) as StubSale;
}

/** Where a spec makes or changes an offer. */
const testOffersPath = '/cardnexus/test/offers';
const eur = (amount: number) => ({ amount, currency: 'EUR' });

export interface StubOffer {
  id: string;
  status: string;
  awaitingResponseFrom: string | null;
  currentProposal: { id: string; authorRole: string; total: { amount: number; currency: string } };
  originalTotal: { amount: number; currency: string };
  [field: string]: unknown;
}
const offers = new Map<string, StubOffer>();

/** A buyer offers `total` euros for copies of one line (`listingId`), or changes their offer with the same id. */
export async function offerOnCardNexus(
  stubUrl: string,
  offer: { id: string; buyer: string; name: string; listingId: string; quantity: number; unitPrice: number; total: number; proposal: string },
) {
  const now = new Date().toISOString();
  const proposal = {
    id: offer.proposal, authorRole: 'buyer', total: eur(offer.total), createdAt: now,
    items: [{ listingId: offer.listingId, offeredUnitPrice: eur(offer.total / offer.quantity) }],
  };
  const body = {
    id: offer.id, status: 'pending', role: 'seller', buyer: { id: offer.buyer, username: offer.buyer }, itemCount: 1, totalQuantity: offer.quantity,
    originalTotal: eur(offer.unitPrice * offer.quantity), currentProposal: proposal, awaitingResponseFrom: 'seller', buyerProposalCount: 1,
    voidReason: null, createdAt: now, updatedAt: now, expiresAt: null, actions: ['accept', 'decline', 'counter'].map((id) => ({ id })),
    items: [{ listingId: offer.listingId, productName: offer.name, imageUrl: null, quantity: offer.quantity, originalUnitPrice: eur(offer.unitPrice) }],
    proposals: [proposal],
  };
  const res = await fetch(stubUrl + testOffersPath, { method: 'POST', body: JSON.stringify(body) });
  if (!res.ok) throw new Error(`CardNexus stub: ${res.status}`);
}

/** The offer as the stub has it now. */
export async function cardNexusOffer(stubUrl: string, id: string): Promise<StubOffer> {
  return (await (await fetch(`${stubUrl}${testOffersPath}?id=${id}`)).json()) as StubOffer;
}

/** The calls about money and offers; null for any other. `all` is false for the key that lacks scopes. */
async function answerMoney(req: IncomingMessage, path: string, all: boolean): Promise<[number, unknown] | null> {
  const query = new URL(req.url ?? '/', 'http://stub').searchParams;
  const now = new Date();
  const day = (days: number) => new Date(now.getTime() - days * 86_400_000).toISOString().slice(0, 10);
  if (path === '/sales/stats')
    return [200, { currency: 'EUR', awaitingShipment: { count: 2, value: eur(31.5) }, shipped: { count: 1, value: eur(12) }, pendingFunds: eur(7.25) }];
  if (path === '/sales/report')
    return [200, {
      currency: 'EUR', period: { from: query.get('from') ?? day(30), to: query.get('to') ?? day(0), timeZone: 'Europe/Paris' },
      totals: {
        orders: 5, cards: 9, revenue: eur(220), refunded: eur(10), sellerFees: eur(11), net: eur(199), itemSales: eur(200), shipping: eur(20), cancelledOrders: 1,
      },
      excluded: { otherCurrencyOrders: 0 },
    }];
  const scope = path.startsWith('/offers') ? 'offers:read' : path === '/account/balance' || path.startsWith('/financial/') ? 'financial:read' : null;
  if (!scope) return null;
  if (!all) return [403, { code: 'FORBIDDEN', status: 403, message: 'Missing scope', data: { required: [scope] } }];
  if (path === '/account/balance') return [200, { available: eur(140.5), pending: eur(23.75), updatedAt: '2026-01-01T00:00:00.000Z' }];
  if (path === '/financial/monthly-reports')
    return [200, {
      data: [{
        id: 'rep_nov', period: { year: 2026, month: 11 }, status: 'completed', sellerFees: eur(9.9), orderCount: 4, purchaseCount: 0,
        hasInvoice: true, hasCsv: true, createdAt: '2026-12-01T04:00:00.000Z',
      }],
    }];
  if (path === '/financial/monthly-reports/rep_nov/download')
    return [200, { url: `http://${req.headers.host}${filesPath}${query.get('format')}?signature=${nextLine++}`, expiresAt: new Date(now.getTime() + 900_000).toISOString() }];
  if (path === '/offers') {
    const statuses = query.getAll('status');
    // The list leaves the items out.
    const data = [...offers.values()].filter((o) => statuses.length === 0 || statuses.includes(o.status)).map((o) => ({ ...o, items: undefined, proposals: undefined }));
    return [200, { data, pagination: { nextCursor: null } }];
  }
  const [, id, action] = /^\/offers\/([^/]+)(?:\/(.+))?$/.exec(path) ?? [];
  const offer = offers.get(id ?? '');
  if (!offer) return [404, { code: 'NOT_FOUND', status: 404, message: 'No such offer', data: {} }];
  if (!action) return [200, offer];
  const sent = (await readJson(req)) as { proposalId?: string; total?: { amount: number; currency: string } };
  if (action !== 'cancel' && sent.proposalId !== offer.currentProposal.id)
    return [409, { code: 'CONFLICT', status: 409, message: 'The proposal is outdated', data: {} }];
  const next: Partial<StubOffer> = { updatedAt: now.toISOString(), awaitingResponseFrom: null, actions: [] };
  if (action === 'accept') Object.assign(next, { status: 'accepted', expiresAt: new Date(now.getTime() + 48 * 3_600_000).toISOString() });
  else if (action === 'decline') next.status = 'declined';
  else if (action === 'cancel') next.status = 'cancelled';
  else {
    const proposal = { id: `prop${nextLine++}`, authorRole: 'seller', total: sent.total!, createdAt: now.toISOString(), items: [] };
    Object.assign(next, { status: 'countered', awaitingResponseFrom: 'buyer', actions: [{ id: 'cancel' }], currentProposal: proposal, proposals: [proposal] });
  }
  Object.assign(offer, next);
  return [200, offer];
}

const pdf = '%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 288 432]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF';
const filesPath = '/cardnexus/files/';
let batch: { id: string; orders: { orderNumber: string; outcome: string; trackingNumber: string | null; carrier: string | null }[]; reads: number } | null = null;

function shipSale(sale: StubSale, trackingNumber: string | null) {
  sale.status = 'shipped';
  sale.shippedAt = new Date().toISOString();
  sale.shipping = { trackingNumber, carrier: trackingNumber ? 'Colissimo' : null, trackingUrl: null, status: null };
}

/** The calls that ship, cancel or postpone a sale; null for any other. */
async function answerShipping(req: IncomingMessage, path: string): Promise<[number, unknown] | null> {
  const refuse = (status: number, code: string): [number, unknown] => [status, { code, status, message: code, data: {} }];
  const batchJson = () => ({ id: batch!.id, status: batch!.reads > 1 ? 'completed' : 'processing', counts: { total: batch!.orders.length } });
  if (path === '/sales/ship-batches') {
    const { orders } = (await readJson(req)) as { orders: { orderNumber: string; trackingNumber: string | null }[] };
    batch = { id: `batch${nextLine++}`, reads: 0, orders: orders.map((o) => ({ ...o, outcome: 'pending', carrier: 'Colissimo' })) };
    return [202, { batch: batchJson() }];
  }
  if (batch && path === `/sales/ship-batches/${batch.id}`) {
    // Done at the second look, like the real one takes its time.
    if (++batch.reads === 2)
      for (const o of batch.orders) {
        const sale = sales.get(o.orderNumber);
        o.outcome = sale ? 'shipped' : 'failed';
        if (sale) shipSale(sale, o.trackingNumber);
      }
    return [200, { batch: batchJson(), results: { data: batch.orders, pagination: { nextCursor: null } } }];
  }
  if (path === '/sales/postpone') {
    const { orderNumbers, shipsOn } = (await readJson(req)) as { orderNumbers: string[]; shipsOn: string };
    const data = orderNumbers.map((orderNumber) => {
      const sale = sales.get(orderNumber);
      if (!sale?.shipsOn) return { orderNumber, outcome: sale ? 'not_preorder' : 'not_found', shipsOn: null, shipBy: null };
      Object.assign(sale, { shipsOn, shipBy: `${shipsOn}T22:00:00.000Z` });
      return { orderNumber, outcome: 'postponed', shipsOn, shipBy: sale.shipBy };
    });
    return [200, { data }];
  }
  const [, number, action] = /^\/sales\/([^/]+)\/(.+)$/.exec(path) ?? [];
  const sale = number ? sales.get(number) : undefined;
  if (!sale || action === 'metadata') return null;
  if (action === 'packing-slip' || action.startsWith('shipping-label/documents/'))
    return [200, { url: `http://${req.headers.host}${filesPath}${action.split('/').pop()}?signature=${nextLine++}`, expiresAt: new Date(Date.now() + 900_000).toISOString() }];
  if (action === 'shipping-options')
    return [200, {
      data: [
        { methodId: 'relay', carrier: { code: 'mondial_relay', name: 'Mondial Relay' }, service: 'Point Relais', deliveryType: 'service_point', labelless: false, dropOff: true, signatureOnDelivery: false },
        { methodId: 'home', carrier: { code: 'colissimo', name: 'Colissimo' }, service: 'Domicile', deliveryType: 'home_delivery', labelless: false, dropOff: true, signatureOnDelivery: true },
      ],
      computedWeightGrams: 40, customsRequired: false,
    }];
  if (action === 'shipping-label') {
    const { methodId } = (await readJson(req)) as { methodId: string };
    if (sale.labelState === 'created') return refuse(409, 'LABEL_ALREADY_EXISTS');
    const label = { trackingNumber: `MR${nextLine++}00012345`, carrier: methodId === 'relay' ? 'Mondial Relay' : 'Colissimo' };
    Object.assign(sale, { labelState: 'created', shipping: { ...label, trackingUrl: null, status: null } });
    return [200, { ...label, service: 'Point Relais', documentKind: 'label', customsDocument: false }];
  }
  if (action === 'mark-shipped') {
    if (sale.status !== 'pending_shipment') return refuse(409, 'INVALID_STATUS');
    shipSale(sale, ((await readJson(req)).trackingNumber as string | null) ?? null);
    return [200, sale];
  }
  if (action === 'tracking') {
    sale.shipping = { ...(sale.shipping as object), trackingNumber: (await readJson(req)).trackingNumber };
    return [200, sale];
  }
  if (action === 'accept-cancellation') {
    if (sale.status !== 'cancellation_requested') return refuse(409, 'INVALID_STATUS');
    sale.status = 'cancelled_buyer';
    return [200, sale];
  }
  return null;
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
  if (pathname.startsWith(filesPath)) {
    res.writeHead(200, { 'Content-Type': 'application/pdf' }).end(pdf);
    return true;
  }
  if (pathname === testOffersPath) {
    if (req.method === 'POST') {
      const offer = (await readJson(req)) as unknown as StubOffer;
      offers.set(offer.id, offer);
    }
    const id = new URL(req.url ?? '/', 'http://stub').searchParams.get('id') ?? '';
    res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify(offers.get(id) ?? null));
    return true;
  }
  if (pathname === testSalesPath && req.method === 'GET') {
    const number = new URL(req.url ?? '/', 'http://stub').searchParams.get('number') ?? '';
    res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify(sales.get(number) ?? null));
    return true;
  }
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
  const all = req.headers.authorization === `Bearer ${cardNexusKey}`;
  if (all || req.headers.authorization === `Bearer ${cardNexusLimitedKey}`) {
    const path = pathname.slice(cardNexusBasePath.length);
    let answer = await answerMoney(req, path, all);
    if (!answer && all) answer = path.startsWith('/sales/') ? await answerShipping(req, path) : await answerStock(req, path);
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
