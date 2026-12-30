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
  // The list names what the type takes, not what it refuses.
  await expect(row).toContainText('Sealed TCG');
  await expect(row).not.toContainText(refused);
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

/** Locations and a location's page show what isn't a single card, and lead to it in Inventory. */
export async function otherItemsAreShown(page: Page) {
  const box = unique('E2E Box');
  const boxId = await createLocation(page, box);
  const item = await suppliesIn(page, boxId);

  await page.goto('/app/locations');
  const main = page.getByRole('main');
  const count = main.getByRole('row').filter({ hasText: box }).getByRole('link', { name: '5', exact: true });
  await count.hover();
  await expect(page.getByRole('tooltip')).toHaveText('Supplies 5');
  await count.click();

  await expect(page).toHaveURL(new RegExp(`/location/${boxId}$`));
  await expect(main.getByText('5 other items (Supplies 5)')).toBeVisible();
  await expect(main.getByRole('button', { name: 'Add card' })).toBeVisible();
  const panel = main.getByRole('region', { name: 'Other items' });
  await expect(panel.getByRole('row').filter({ hasText: item.name })).toContainText('Supplies');
  await panel.getByRole('link', { name: item.name }).click();
  const drawer = page.getByRole('presentation').filter({ hasText: item.name });
  await expect(drawer.getByRole('button', { name: 'Edit lot' })).toBeVisible();
  await expect(page).toHaveURL(/\/inventory\/products$/);
}

/** A location whose type doesn't take singles shows nothing about cards: only its items. */
export async function itemsOnlyLocation(page: Page) {
  const typeName = await addLocationType(page, 'Singles');
  const types = (await (await page.request.get('/api/location-types')).json()) as { id: number; name: string }[];
  const name = unique('E2E Shelf');
  const made = await page.request.post('/api/locations', { data: { name, typeId: types.find((x) => x.name === typeName)!.id } });
  expect(made.ok(), await made.text()).toBe(true);
  const { id } = (await made.json()) as { id: number };

  const main = page.getByRole('main');
  await page.goto(`/app/location/${id}`);
  await expect(main.getByText('Nothing here yet.', { exact: false })).toBeVisible();

  const item = await suppliesIn(page, id);
  await page.goto('/app/locations');
  const row = main.getByRole('row').filter({ hasText: name });
  await expect(row.getByRole('link', { name: '5', exact: true })).toBeVisible();
  await expect(row.getByText('—', { exact: true })).toHaveCount(5); // Cards, Unique, Market, Cost, Δ
  await row.getByRole('link', { name }).click();

  await expect(main.getByRole('region', { name: 'Items', exact: true }).getByRole('link', { name: item.name })).toBeVisible();
  await expect(main.getByText('5 items (Supplies 5)', { exact: true })).toBeVisible();
  await expect(main.getByRole('grid')).toHaveCount(0);
  await expect(main.getByRole('button', { name: 'Add card' })).toHaveCount(0);
  await expect(main.getByRole('link', { name: 'Audit' })).toHaveCount(0);
  await expect(main.getByPlaceholder(/^Search/)).toHaveCount(0);
  if (process.env.SHOT_DIR) await page.screenshot({ path: `${process.env.SHOT_DIR}/only.png` });
}
