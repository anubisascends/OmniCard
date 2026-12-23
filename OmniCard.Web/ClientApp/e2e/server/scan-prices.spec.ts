import { deflateSync } from 'node:zlib';
import type { Page } from '@playwright/test';
import { pokemon } from '../catalog';
import { expect, test } from '../fixtures';

/**
 * Scan review prices the card in hand: a scan corrected to another card, and a copy whose finish is changed,
 * get that card's catalog price in that finish (the value badge and its tooltip), not the match's.
 */

/** A plain grey PNG (no card on it, so nothing matches). */
function greyPng(width: number, height: number): Buffer {
  const crcTable = Array.from({ length: 256 }, (_, n) => {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    return c >>> 0;
  });
  const crc = (buf: Buffer) => {
    let c = 0xffffffff;
    for (const b of buf) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8);
    return (c ^ 0xffffffff) >>> 0;
  };
  const chunk = (type: string, data: Buffer) => {
    const len = Buffer.alloc(4);
    len.writeUInt32BE(data.length);
    const body = Buffer.concat([Buffer.from(type, 'ascii'), data]);
    const sum = Buffer.alloc(4);
    sum.writeUInt32BE(crc(body));
    return Buffer.concat([len, body, sum]);
  };
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header[8] = 8; // bit depth
  header[9] = 2; // RGB
  const row = Buffer.alloc(1 + width * 3, 0x80);
  row[0] = 0; // no filter
  const raw = Buffer.concat(Array.from({ length: height }, () => row));
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header),
    chunk('IDAT', deflateSync(raw)),
    chunk('IEND', Buffer.alloc(0)),
  ]);
}

/** The value badge's tooltip text in the review panel. */
async function valueTooltip(page: Page) {
  const badge = page.getByRole('main').getByLabel(/^value tier \d+ of \d+$/).last();
  await badge.hover();
  const tip = page.getByRole('tooltip');
  await expect(tip).toBeVisible();
  return tip;
}

test.describe('scan review prices', () => {
  test('a corrected card and a changed finish are priced from the catalog', async ({ page }) => {
    await page.goto('/app/scan');
    const main = page.getByRole('main');
    // The Scan page's own game (the session's), not the top bar's.
    const game = main.getByRole('combobox', { name: 'Game' });
    await game.click();
    await page.getByRole('option').filter({ has: page.getByText(pokemon.displayName, { exact: true }) }).click();
    await expect(game).toHaveValue(pokemon.displayName);
    await main
      .locator('input[type="file"][accept^="image/jpeg"]')
      .setInputFiles({ name: 'blank-card.png', mimeType: 'image/png', buffer: greyPng(320, 446) });

    // Nothing matches a blank image: correct it to Bulbasaur through Search catalog.
    await main.getByText('blank-card.png').first().click();
    await expect(main.getByRole('button', { name: 'Search catalog' })).toBeEnabled({ timeout: 30_000 });
    await main.getByRole('button', { name: 'Search catalog' }).click();
    await main.getByPlaceholder(/by name/).fill('Bulbasaur');
    await main.getByRole('button', { name: new RegExp(`^${pokemon.bulbasaur.name}`) }).first().click();

    // The corrected card shows its own price (Normal $0.20)…
    await expect(await valueTooltip(page)).toContainText('$0.20');
    await page.mouse.move(0, 0);

    // …and its foil price once the copy is marked foil (Reverse Holofoil $0.36).
    // The card's own Foil switch (the first one is the session default for new scans).
    await main.getByRole('checkbox', { name: 'Foil', exact: true }).last().check();
    await expect(await valueTooltip(page)).toContainText('$0.36');
  });
});
