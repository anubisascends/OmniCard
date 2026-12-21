/**
 * Rebuilds the TCGCSV fixture the browser tests update their Pokémon catalog from
 * (e2e/data/tcgcsv, served by e2e/stubs/tcgcsv.ts). It downloads the chosen groups from the real
 * tcgcsv.com once and keeps only the chosen products, with their image URLs removed so the catalog
 * update never reaches TCGplayer's image server. Commit the result.
 *
 *   node e2e/tools/make-tcgcsv-fixture.ts
 *
 * Specs look cards up by the names and numbers below: change them together.
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const category = 3; // Pokémon (English)

/** Group id → product ids kept. */
const keep: Record<number, number[]> = {
  // SV: Scarlet & Violet 151 (MEW): commons with reverse holos, double rares, a supporter, a hyper rare energy.
  23237: [502552, 502555, 502558, 517033, 516036, 516566, 517045, 516722, 517053],
  // Jungle (JU): holo rares and a common priced as 1st Edition / Unlimited.
  635: [45120, 45122, 45163, 106988],
};

const outDir = fileURLToPath(new URL(`../data/tcgcsv/tcgplayer/${category}`, import.meta.url));

interface Envelope<T> { totalItems?: number; success: boolean; errors: unknown[]; results: T[] }

async function get<T>(url: string): Promise<Envelope<T>> {
  const res = await fetch(url, { headers: { 'User-Agent': 'OmniCard-e2e-fixture' } });
  if (!res.ok) throw new Error(`${url}: ${res.status}`);
  return (await res.json()) as Envelope<T>;
}

function write(file: string, body: Envelope<unknown>) {
  mkdirSync(path.dirname(file), { recursive: true });
  writeFileSync(file, JSON.stringify({ ...body, totalItems: body.results.length }, null, 2) + '\n');
}

const base = `https://tcgcsv.com/tcgplayer/${category}`;
const groups = await get<{ groupId: number }>(`${base}/groups`);
write(path.join(outDir, 'groups.json'), {
  ...groups,
  results: groups.results.filter((g) => g.groupId in keep),
});

for (const [groupId, ids] of Object.entries(keep)) {
  const wanted = new Set(ids);
  const products = await get<{ productId: number; imageUrl?: string | null }>(`${base}/${groupId}/products`);
  const prices = await get<{ productId: number }>(`${base}/${groupId}/prices`);
  const kept = products.results.filter((p) => wanted.has(p.productId)).map((p) => ({ ...p, imageUrl: null }));
  const missing = ids.filter((id) => !kept.some((p) => p.productId === id));
  if (missing.length) throw new Error(`group ${groupId} no longer has ${missing.join(', ')}`);
  write(path.join(outDir, groupId, 'products.json'), { ...products, results: kept });
  write(path.join(outDir, groupId, 'prices.json'), {
    ...prices,
    results: prices.results.filter((p) => wanted.has(p.productId)),
  });
  console.log(`group ${groupId}: ${kept.length} products`);
}
