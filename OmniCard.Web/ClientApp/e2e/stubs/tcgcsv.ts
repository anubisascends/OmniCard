/**
 * A stand-in for tcgcsv.com that the browser tests' servers update their catalogs from
 * (`CatalogSources:TcgCsv`, see OmniCard.Web's CatalogSourceRedirect). It answers
 * `/tcgplayer/<category>/groups` and `/tcgplayer/<category>/<group>/{products,prices}` from
 * e2e/data/tcgcsv/…json (made by e2e/tools/make-tcgcsv-fixture.ts) and 404s everything else.
 * It also stands in for PSA's certificate API (`CatalogSources:Psa`, e2e/stubs/psa.ts) and for Google Calendar
 * (`CatalogSources:GoogleApi`/`GoogleToken`, e2e/stubs/google.ts).
 * And for CardNexus's API (`CardNexus:BaseUrl`, e2e/stubs/cardnexus.ts).
 * Started by playwright.config.ts as a web server: `node e2e/stubs/tcgcsv.ts <port>`.
 */
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

import { answerCardNexus } from './cardnexus.ts';
import { answerGoogle } from './google.ts';
import { answerPsa } from './psa.ts';

const root = fileURLToPath(new URL('../data/tcgcsv/', import.meta.url));
const port = Number(process.argv[2] ?? 5057);

createServer(async (req, res) => {
  const { pathname } = new URL(req.url ?? '/', 'http://stub');
  if (answerPsa(req, res, pathname) || (await answerCardNexus(req, res, pathname)) || (await answerGoogle(req, res, pathname))) return;
  // The exchange rates: a euro is always $1.10.
  if (pathname === '/exchange/rates') {
    res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify([{ date: '2026-12-31', base: 'EUR', quote: 'USD', rate: 1.1 }]));
    return;
  }
  // Only what the real service serves, so a path can never climb out of the fixture folder.
  const ok = req.method === 'GET' && /^\/tcgplayer\/\d+\/(groups|\d+\/(products|prices))$/.test(pathname);
  if (ok) {
    try {
      const body = await readFile(path.join(root, `${pathname}.json`));
      res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' }).end(body);
      return;
    } catch {
      // not in the fixture: 404 below
    }
  }
  console.error(`tcgcsv stub: 404 ${req.method} ${pathname}`);
  res.writeHead(404, { 'Content-Type': 'application/json' }).end('{"success":false,"errors":["not in the fixture"],"results":[]}');
}).listen(port, '127.0.0.1', () => console.log(`tcgcsv stub on http://127.0.0.1:${port}`));
