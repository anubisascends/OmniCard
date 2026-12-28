/**
 * A stand-in for Google's sign-in and Calendar API, answered by the TCGCSV stub's server. Any code signs in. An event whose
 * title contains `refuseWord` is refused, to see what a failed sync looks like. A test reads what was written at
 * `/calendar/v3/calendars/<id>/events`.
 */
import type { IncomingMessage, ServerResponse } from 'node:http';

export const googleCalendar = { id: 'store@e2e', name: 'E2E store events' };
export const refuseWord = 'REFUSED';

const events = new Map<string, Record<string, unknown>>();

async function bodyOf(req: IncomingMessage): Promise<string> {
  let body = '';
  for await (const chunk of req) body += chunk;
  return body;
}

/** Answers a request for Google; false when it isn't one. */
export async function answerGoogle(req: IncomingMessage, res: ServerResponse, pathname: string): Promise<boolean> {
  const json = (status: number, body: unknown) => {
    res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' }).end(JSON.stringify(body));
    return true;
  };
  const refuse = (status: number, message: string) => json(status, { error: { code: status, message, errors: [{ message }] } });
  if (pathname === '/token')
    return json(200, { access_token: 'e2e-access', refresh_token: 'e2e-refresh', expires_in: 3600, token_type: 'Bearer' });
  if (pathname === '/revoke') return json(200, {});
  if (pathname === '/calendar/v3/users/me/calendarList')
    return json(200, { items: [{ id: googleCalendar.id, summary: googleCalendar.name, primary: true, accessRole: 'owner' }] });

  const match = /^\/calendar\/v3\/calendars\/[^/]+\/events(?:\/([^/]+))?$/.exec(pathname);
  if (!match) return false;
  const id = match[1];
  if (req.method === 'GET') return json(200, { items: [...events.values()] });
  if (req.method === 'DELETE') {
    if (!events.delete(id)) return refuse(410, 'Resource has been deleted');
    res.writeHead(204).end();
    return true;
  }
  const event = JSON.parse(await bodyOf(req)) as { id: string; summary: string };
  if (event.summary.includes(refuseWord)) return refuse(403, 'Calendar usage limits exceeded.');
  if (req.method === 'POST' && events.has(event.id)) return refuse(409, 'The requested identifier already exists.');
  if (req.method === 'PUT' && !events.has(id)) return refuse(404, 'Not Found');
  events.set(event.id ?? id, event);
  return json(200, event);
}
