/**
 * A stand-in for CardNexus's API (`CardNexus:BaseUrl`), answered by the TCGCSV stub's server. The API key decides the
 * answer: the seller's account, one whose key lacks scopes, or a refusal for any other key.
 */
import type { IncomingMessage, ServerResponse } from 'node:http';

export const cardNexusKey = 'cnk_live_e2e0000000000005678';
export const cardNexusLimitedKey = 'cnk_live_e2e0000000000009999';
export const cardNexusBasePath = '/cardnexus/v1';

const account = (scopes: string[]) => ({
  id: '65f3a2b1c8d4e9f7a6b5c4d3', username: 'e2e_cards', email: 'seller@example.com', imageUrl: '',
  createdAt: '2024-08-14T10:23:11.000Z', scopes,
  seller: { type: 'pro', country: 'FR', currency: 'EUR', available: true, status: 'live', shippingManagedByCardNexus: true },
});

/** Answers a request for CardNexus's API; false when it isn't one. */
export function answerCardNexus(req: IncomingMessage, res: ServerResponse, pathname: string): boolean {
  if (pathname !== `${cardNexusBasePath}/account/me`) return false;
  const json = (status: number, body: unknown) =>
    res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' }).end(JSON.stringify(body));
  const key = req.headers.authorization?.replace(/^Bearer /, '');
  if (key === cardNexusKey) json(200, account(['*']));
  else if (key === cardNexusLimitedKey) json(200, account(['account:read', 'sales:read']));
  else json(401, { code: 'UNAUTHORIZED', status: 401, message: 'Invalid API key', data: {} });
  return true;
}
