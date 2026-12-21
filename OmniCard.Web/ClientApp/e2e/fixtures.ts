import fs from 'node:fs/promises';
import { test as base, expect, type Page } from '@playwright/test';

/**
 * The `test` every spec imports. For each test it:
 *  - keeps the browser off the internet: anything not served by the OmniCard under test is aborted, so
 *    no spec can pass or fail on Scryfall, TCGCSV, a card-image CDN, eBay or GitHub;
 *  - fails the test on an uncaught page error, a console error, or any 5xx answer from the server
 *    (a failed request to an outside host, which we aborted, doesn't count).
 * A spec that expects a particular error can allow it: `test.use({ allowedErrors: [/Some message/] })`.
 */
export interface GuardOptions {
  allowedErrors: RegExp[];
}

interface Guard {
  /** Problems seen so far in this test (checked again automatically when the test ends). */
  problems: string[];
  /** 4xx answers from the API: not failures (the app asks for some on purpose), but attached to a
   *  failed test's report, since a refused request is often why a page didn't show what it should. */
  refusals: string[];
  /** Every API call with its timing, written out when the test fails (`api-calls.txt`). */
  calls: string[];
}

export const test = base.extend<GuardOptions & { guard: Guard }>({
  allowedErrors: [[], { option: true }],

  guard: [
    async ({ context, baseURL, allowedErrors }, use, testInfo) => {
      const origin = new URL(baseURL!).origin;
      const isOurs = (url: string) => {
        try {
          return new URL(url).origin === origin;
        } catch {
          return true; // data:, blob: and the like
        }
      };
      const allowed = (text: string) => allowedErrors.some((re) => re.test(text));
      const guard: Guard = { problems: [], refusals: [], calls: [] };
      const started = Date.now();
      const at = () => `+${String(Date.now() - started).padStart(6)}ms`;

      await context.route(
        (url) => url.protocol.startsWith('http') && url.origin !== origin,
        (route) => route.abort('blockedbyclient'),
      );

      const watch = (page: Page) => {
        page.on('pageerror', (err) => {
          const text = `page error: ${err.message}`;
          if (!allowed(text)) guard.problems.push(text);
        });
        page.on('console', (msg) => {
          if (msg.type() !== 'error') return;
          const source = msg.location().url;
          // "Failed to load resource" for a request we blocked, e.g. a card image on a CDN.
          if (source && !isOurs(source)) return;
          const text = `console error: ${msg.text()}${source ? ` (${source})` : ''}`;
          if (/Failed to load resource/.test(msg.text()) && /blockedbyclient|ERR_BLOCKED_BY_CLIENT|ERR_FAILED/i.test(msg.text())) return;
          // A 4xx the app asked for on purpose shows up as a console error too; 5xx is caught below.
          if (/Failed to load resource: the server responded with a status of 4\d\d/.test(msg.text())) return;
          if (!allowed(text)) guard.problems.push(text);
        });
        page.on('request', (req) => {
          if (isOurs(req.url()) && new URL(req.url()).pathname.startsWith('/api/'))
            guard.calls.push(`${at()} -> ${req.method()} ${new URL(req.url()).pathname}${new URL(req.url()).search}`);
        });
        page.on('response', (res) => {
          if (isOurs(res.url()) && new URL(res.url()).pathname.startsWith('/api/'))
            guard.calls.push(`${at()} <- ${res.status()} ${res.request().method()} ${new URL(res.url()).pathname}${new URL(res.url()).search}`);
          if (res.status() < 400 || !isOurs(res.url())) return;
          const url = new URL(res.url());
          const text = `HTTP ${res.status()} ${res.request().method()} ${url.pathname}${url.search}`;
          if (res.status() < 500) guard.refusals.push(text);
          else if (!allowed(text)) guard.problems.push(text);
        });
        page.on('requestfailed', (req) => {
          if (isOurs(req.url())) guard.refusals.push(`FAILED ${req.method()} ${new URL(req.url()).pathname}: ${req.failure()?.errorText}`);
        });
      };
      context.pages().forEach(watch);
      context.on('page', watch);

      await use(guard);

      // Written into the test's own results folder too (test-results/<test>/), not only into the HTML report.
      const note = async (name: string, lines: string[]) => {
        const file = testInfo.outputPath(`${name}.txt`);
        await fs.writeFile(file, lines.join('\n'));
        await testInfo.attach(name, { path: file, contentType: 'text/plain' });
      };
      if (guard.problems.length > 0) await note('browser-problems', guard.problems);
      if (testInfo.status !== testInfo.expectedStatus) {
        if (guard.refusals.length > 0) await note('refused-requests', guard.refusals);
        await note('api-calls', guard.calls);
      }
      expect(guard.problems, 'page errors, console errors or 5xx responses during the test').toEqual([]);
    },
    { auto: true },
  ],
});

export { expect };
