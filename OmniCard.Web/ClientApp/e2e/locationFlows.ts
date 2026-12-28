/** Location types and movements (issue #331): what both editions' specs share. Specs share one database, so they make
 *  their own type and never change what the built-in ones take. */
import { expect, type Page } from '@playwright/test';
import { createLocation, openLoaded, unique } from './helpers';

/** A sleeve product with one lot in `locationId`. */
export async function suppliesIn(page: Page, locationId: number, quantity = 5) {
  const name = unique('E2E Sleeves');
  const made = await page.request.post('/api/inventory/products', {
    data: { name, category: 'Other', retailCategory: 'Supplies' },
  });
  expect(made.ok(), await made.text()).toBe(true);
  const { id: productId } = (await made.json()) as { id: number };
  const lot = await page.request.post(`/api/inventory/products/${productId}/lots`, {
    data: { quantity, unitCost: 1, locationId },
  });
  expect(lot.ok(), await lot.text()).toBe(true);
  return { name, productId, lotId: ((await lot.json()) as { id: number }).id };
}

/** Makes a type in Settings ▸ Location types that takes everything but `refused`. */
export async function addLocationType(page: Page, refused: string): Promise<string> {
  const name = unique('E2E Type');
  await openLoaded(page, '/app/settings/location-types', '/api/location-types');
  const main = page.getByRole('main');
  await main.getByRole('button', { name: 'Add location type' }).click();
  const dialog = page.getByRole('dialog', { name: 'Add location type' });
  await dialog.getByRole('textbox', { name: 'Name' }).fill(name);
  await dialog.getByRole('checkbox', { name: refused, exact: true }).uncheck();
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toHaveCount(0);
  const row = main.getByRole('row').filter({ hasText: name });
  await expect(row).toContainText('Box');
  await expect(row).toContainText(refused);
  return name;
}

/** Puts a product in a new box and moves it to another. */
export async function moveSupplies(page: Page) {
  const [fromName, toName] = [unique('E2E From'), unique('E2E To')];
  const from = await createLocation(page, fromName);
  const to = await createLocation(page, toName);
  const item = await suppliesIn(page, from);
  const res = await page.request.put(`/api/inventory/lots/${item.lotId}`, {
    data: { quantity: 5, unitCost: 1, locationId: to },
  });
  expect(res.ok(), await res.text()).toBe(true);
  return { ...item, from, to, fromName, toName };
}

/** Opens Location movements on the move of `item` and returns its details. */
export async function openMovement(page: Page, move: { name: string; fromName: string; toName: string }) {
  await page.goto('/app/locations/movements');
  const main = page.getByRole('main');
  await main.getByRole('textbox', { name: 'Item name' }).fill(move.name);
  // Putting the item into the first box is listed too, as new stock.
  const row = main.getByRole('row').filter({ hasText: move.name }).filter({ hasText: move.toName });
  await expect(row).toContainText(move.fromName);
  await row.click();
  const drawer = page.getByRole('presentation').filter({ has: page.getByRole('heading', { name: /^Movement #/ }) }).last();
  await expect(drawer.getByRole('row').filter({ hasText: move.name })).toContainText('Supplies');
  return { drawer };
}
