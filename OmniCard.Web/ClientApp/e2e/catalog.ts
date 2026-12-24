/**
 * Card data for the browser tests. Catalogs start empty; the setup projects fill Pokémon's through the
 * real catalog update, which the servers send to the local TCGCSV stub (e2e/stubs/tcgcsv.ts serving
 * e2e/data/tcgcsv: made by e2e/tools/make-tcgcsv-fixture.ts). Specs refer to the cards through
 * `pokemon` below, never by guessing at catalog contents.
 */
import { expect, type APIRequestContext } from '@playwright/test';

/** What the fixture holds (TCGplayer names; set codes are TCGplayer's abbreviations). */
export const pokemon = {
  game: 'Pokemon',
  displayName: 'Pokémon',
  sets: {
    mew: { code: 'MEW', name: 'SV: Scarlet & Violet 151' },
    jungle: { code: 'JU', name: 'Jungle' },
  },
  /** Bulbasaur - 001/165 (MEW): Normal $0.20, Reverse Holofoil $0.36. */
  bulbasaur: { name: 'Bulbasaur - 001/165', number: '001/165', set: 'MEW' },
  /** Charizard ex - 006/165 (MEW): Holofoil only. */
  charizardEx: { name: 'Charizard ex - 006/165', number: '006/165', set: 'MEW' },
  /** Pikachu (60/64, JU): priced as 1st Edition / Unlimited. */
  junglePikachu: { name: 'Pikachu', number: '60/64', set: 'JU' },
  /** Clefable (036/165, MEW): only for the wanted-card tests (Buy List, customer requests), which flag every copy
   *  that comes in anywhere on the server. */
  clefable: { name: 'Clefable', number: '036/165', set: 'MEW' },
  /** How many cards the fixture holds in all. */
  cardCount: 13,
} as const;

interface CatalogJob {
  game: string;
  operation: string;
  state: string;
  message: string;
  startedAt: string;
}

interface CatalogStatus {
  running: CatalogJob | null;
  recent: CatalogJob[];
}

/**
 * Waits until every one of `operations` for `game` that started at or after `since` has finished (and
 * nothing is running), failing with the server's message if one failed.
 */
export async function waitForCatalogJobs(
  request: APIRequestContext,
  game: string,
  operations: string[],
  since: number,
  timeout = 120_000,
): Promise<void> {
  await expect
    .poll(
      async () => {
        const res = await request.get('/api/catalog/status');
        expect(res.ok(), `GET /api/catalog/status: ${res.status()}`).toBe(true);
        const status = (await res.json()) as CatalogStatus;
        // A little slack: the server and the test share a clock, but its stamps are whole milliseconds of UTC.
        const ours = status.recent.filter((j) => j.game === game && Date.parse(j.startedAt) >= since - 2_000);
        const failed = ours.find((j) => j.state === 'failed');
        if (failed) throw new Error(`Catalog ${failed.operation} for ${game} failed: ${failed.message}`);
        if (status.running) return `running ${status.running.game} ${status.running.operation}`;
        const missing = operations.filter((op) => !ours.some((j) => j.operation === op && j.state === 'succeeded'));
        return missing.length ? `waiting for ${missing.join(', ')}` : 'done';
      },
      { timeout, intervals: [250, 500, 1_000] },
    )
    .toBe('done');
}

/** Downloads a game's card data, then its prices, through `POST /api/catalog/refresh` (needs an admin). */
export async function loadCatalog(request: APIRequestContext, game: string): Promise<void> {
  for (const operation of ['bulk', 'prices']) {
    const since = Date.now();
    const res = await request.post('/api/catalog/refresh', { data: { game, operation } });
    expect(res.ok(), `POST /api/catalog/refresh ${operation}: ${res.status()} ${await res.text()}`).toBe(true);
    await waitForCatalogJobs(request, game, [operation], since);
  }
}
