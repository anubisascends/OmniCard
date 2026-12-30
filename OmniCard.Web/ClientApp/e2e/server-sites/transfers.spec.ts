import type { Locator, Page } from '@playwright/test';
import { pokemon } from '../catalog';
import { addCardToNewBox } from '../cardFlows';
import { expect, test } from '../fixtures';
import { createLocation, openLoaded, unique } from '../helpers';
import { suppliesIn } from '../locationFlows';

const DEFAULT_SITE = 1;

async function post<T>(page: Page, path: string, data: unknown): Promise<T> {
  const res = await page.request.post(path, { data });
  expect(res.ok(), `POST ${path}: ${res.status()} ${await res.text()}`).toBe(true);
  return (await res.json()) as T;
}

/** A second store with one box in it, and a sleeve product in a box at the default site. */
async function twoSites(page: Page, quantity = 5) {
  const site = unique('E2E Branch');
  const { id: siteId } = await post<{ id: number }>(page, '/api/sites', { name: site });
  const box = unique('E2E Branch box');
  const { id: boxId } = await post<{ id: number }>(page, '/api/locations', { name: box, type: 'Box', siteId });
  const home = unique('E2E Home box');
  const homeId = await createLocation(page, home);
  const item = await suppliesIn(page, homeId, quantity);
  const sites = (await (await page.request.get('/api/stock-transfers/sites')).json()) as { id: number; name: string }[];
  return { site, siteId, box, boxId, home, item, homeSite: sites.find((s) => s.id === DEFAULT_SITE)!.name };
}

async function pickSite(page: Page, dialog: Locator, label: string, name: string) {
  const field = dialog.getByRole('combobox', { name: label });
  await field.click();
  await page.getByRole('option', { name, exact: true }).click();
  await expect(field).toHaveValue(name);
}

/** Makes a direct transfer in the New transfer dialog; it opens on its page. */
async function newTransfer(page: Page, s: { homeSite: string; site: string; item: { name: string } }, quantity: number) {
  await openLoaded(page, '/app/inventory/transfers', '/api/stock-transfers/sites');
  const main = page.getByRole('main');
  await main.getByRole('button', { name: 'New transfer' }).click();
  const dialog = page.getByRole('dialog', { name: 'New transfer' });
  await pickSite(page, dialog, 'From site', s.homeSite);
  await pickSite(page, dialog, 'To site', s.site);
  await dialog.getByRole('textbox', { name: 'Courier' }).fill('Van');
  await dialog.getByRole('textbox', { name: 'Add items' }).fill(s.item.name);
  await dialog.getByRole('button').filter({ hasText: s.item.name }).first().click();
  await expect(dialog.getByText(`Added ${s.item.name}.`)).toBeVisible();
  await dialog.getByRole('textbox', { name: `Quantity of ${s.item.name}` }).fill(String(quantity));
  await dialog.getByRole('button', { name: 'Create transfer' }).click();
  await expect(dialog).toHaveCount(0);
  await expect(main.getByText('Draft', { exact: true })).toBeVisible();
}

async function dispatch(page: Page, copies: string) {
  await page.getByRole('main').getByRole('button', { name: 'Dispatch' }).click();
  const dialog = page.getByRole('dialog', { name: /^Dispatch TR/ });
  await dialog.getByRole('button', { name: copies }).click();
  await expect(dialog).toHaveCount(0);
  await expect(page.getByRole('main').getByRole('heading', { name: 'Receive', exact: true })).toBeVisible();
}

async function quantityOf(page: Page, productId: number, siteId: number): Promise<number> {
  const lots = (await (await page.request.get(`/api/inventory/products/${productId}/lots?siteId=${siteId}`)).json()) as { quantity: number }[];
  return lots.reduce((sum, l) => sum + l.quantity, 0);
}

test.describe('stock transfers between two sites', () => {
  test('stock is sent, shows as in transit, and is received short', async ({ page }) => {
    test.slow();
    const s = await twoSites(page);
    const main = page.getByRole('main');
    await newTransfer(page, s, 4);
    await dispatch(page, 'Send 4 copies');
    expect(await quantityOf(page, s.item.productId, DEFAULT_SITE)).toBe(1);

    // On its way: listed under In transit, and on Inventory, but in nobody's stock.
    const url = page.url();
    await openLoaded(page, '/app/inventory/products', '/api/inventory/products');
    await main.getByRole('textbox', { name: 'Search' }).fill(s.item.name);
    await main.getByRole('row').filter({ hasText: s.item.name }).click();
    const drawer = page.getByRole('presentation').filter({ hasText: s.item.name });
    await drawer.getByRole('button', { name: '4 in transit' }).click();
    await expect(page.getByRole('dialog', { name: 'In transit' })).toContainText(`${s.homeSite} → ${s.site}`);
    await page.goto(url);

    // Two scans' worth typed in, saved, then finished: one copy never came.
    const row = main.getByRole('group', { name: s.item.name });
    await row.getByRole('textbox', { name: 'Received' }).fill('3');
    await row.getByRole('textbox', { name: 'Put in' }).click();
    const picker = page.getByRole('dialog', { name: 'Put in' });
    await expect(picker.getByText(s.home)).toHaveCount(0);
    await picker.getByText(s.box, { exact: true }).click();
    await expect(row.getByRole('textbox', { name: 'Put in' })).toHaveValue(s.box);
    await main.getByRole('button', { name: 'Save progress' }).click();
    await expect(main.getByText('Your counts are saved.')).toBeVisible();
    expect(await quantityOf(page, s.item.productId, s.siteId)).toBe(0);

    await page.reload();
    await expect(row.getByRole('textbox', { name: 'Received' })).toHaveValue('3');
    await main.getByRole('button', { name: 'Complete' }).click();
    await expect(row.getByText('Say why fewer copies arrived.')).toBeVisible();
    await row.getByRole('combobox', { name: 'Why fewer arrived' }).click();
    await page.getByRole('option', { name: 'Not in the shipment' }).click();
    await row.getByRole('textbox', { name: 'What happened' }).fill('Bag was open');
    await expect(main.getByText('1 missing copy will be written off as shrinkage at cost.')).toBeVisible();
    await main.getByRole('button', { name: 'Complete and write off' }).click();

    await expect(main.getByText('Received with differences')).toBeVisible();
    await expect(main.getByText('Not in the shipment: Bag was open')).toBeVisible();
    expect(await quantityOf(page, s.item.productId, s.siteId)).toBe(3);

    for (const button of ['Packing slip', 'Discrepancy summary']) {
      const download = page.waitForEvent('download');
      await main.getByRole('button', { name: button }).click();
      expect((await download).suggestedFilename()).toMatch(/^TR.*\.pdf$/);
    }

    const number = (await main.getByRole('heading', { level: 2 }).first().textContent())!;
    await main.getByRole('button', { name: 'All transfers' }).click();
    await expect(main.getByRole('tab', { name: 'History' })).toBeVisible();
    // The packing slip's barcode opens the transfer from the list.
    await page.keyboard.type(number);
    await page.keyboard.press('Enter');
    await expect(main.getByRole('heading', { name: number })).toBeVisible();
    await main.getByRole('button', { name: 'All transfers' }).click();
    await main.getByRole('tab', { name: 'History' }).click();
    await main.getByRole('textbox', { name: /^Search number/ }).fill(s.item.name);
    await expect(main.getByRole('row').filter({ hasText: s.site })).toContainText('Received with differences');
  });

  test('scans count copies in, and Everything arrived fills in the rest', async ({ page }) => {
    const s = await twoSites(page);
    const code = `99${Date.now()}`;
    const saved = await page.request.put(`/api/inventory/products/${s.item.productId}`, {
      data: { name: s.item.name, category: 'Other', retailCategory: 'Supplies', upc: code },
    });
    expect(saved.ok(), await saved.text()).toBe(true);
    const main = page.getByRole('main');
    await newTransfer(page, s, 3);
    await dispatch(page, 'Send 3 copies');

    const scan = main.getByRole('textbox', { name: 'Scan or type a code' });
    await scan.fill(code);
    await scan.press('Enter');
    await expect(main.getByText(`${s.item.name}: 1 of 3`)).toBeVisible();
    await scan.fill(code);
    await scan.press('Enter');
    await expect(main.getByText(`${s.item.name}: 2 of 3`)).toBeVisible();
    await scan.fill('NOT-THERE');
    await scan.press('Enter');
    await expect(main.getByText("NOT-THERE isn't on this transfer.")).toBeVisible();

    await main.getByRole('button', { name: 'Everything arrived' }).click();
    await main.getByRole('textbox', { name: 'Put everything in' }).click();
    await page.getByRole('dialog', { name: 'Put everything in' }).getByText(s.box, { exact: true }).click();
    await main.getByRole('button', { name: 'Complete' }).click();
    await expect(main.getByText('Received', { exact: true }).first()).toBeVisible();
    await expect(main.getByRole('cell', { name: s.box })).toBeVisible();
    expect(await quantityOf(page, s.item.productId, s.siteId)).toBe(3);
  });

  test('another site is asked for stock, which can be called back on its way', async ({ page }) => {
    const s = await twoSites(page);
    const main = page.getByRole('main');
    await openLoaded(page, '/app/inventory/transfers', '/api/stock-transfers/sites');
    await main.getByRole('button', { name: 'New transfer' }).click();
    const dialog = page.getByRole('dialog', { name: 'New transfer' });
    await dialog.getByRole('button', { name: 'Request stock' }).click();
    await pickSite(page, dialog, 'To site', s.homeSite);
    await pickSite(page, dialog, 'From site', s.homeSite);
    await expect(dialog.getByText('Both ends are the same site.')).toBeVisible();
    await expect(dialog.getByRole('button', { name: 'Create transfer' })).toBeDisabled();
    await pickSite(page, dialog, 'To site', s.site);
    await dialog.getByRole('textbox', { name: 'Add items' }).fill(s.item.name);
    await dialog.getByRole('button').filter({ hasText: s.item.name }).first().click();
    await dialog.getByRole('button', { name: 'Create transfer' }).click();

    await main.getByRole('button', { name: 'Send request' }).click();
    await expect(main.getByText('Requested', { exact: true })).toBeVisible();
    await dispatch(page, 'Send 1 copy');
    expect(await quantityOf(page, s.item.productId, DEFAULT_SITE)).toBe(4);

    await main.getByRole('button', { name: 'Call back' }).click();
    await page.getByRole('dialog', { name: 'Call back' }).getByRole('button', { name: 'Call back' }).click();
    await expect(main.getByText('Cancelled', { exact: true })).toBeVisible();
    expect(await quantityOf(page, s.item.productId, DEFAULT_SITE)).toBe(5);
  });

  test('a card picked on Collection is sent once its listing is ended', async ({ page }) => {
    test.slow();
    const s = await twoSites(page);
    const home = unique('E2E Cards');
    await addCardToNewBox(page, home, pokemon.bulbasaur, 'Bulbasaur', 1);
    const main = page.getByRole('main');
    await page.goto('/app/collection');
    const search = main.getByRole('textbox', { name: /^Search/ });
    await search.fill(`loc:"${home}"`);
    await search.press('Enter');
    // By its box: before the search lands, the list can show other specs' copies of the same card.
    const row = main.getByRole('row').filter({ hasText: pokemon.bulbasaur.name }).filter({ hasText: home });
    await expect(row).toHaveCount(1);
    const lotId = Number(await row.getAttribute('data-id'));
    const listed = await page.request.post('/api/listings', { data: { lotId, quantity: 1, price: 2, channel: 'Manual' } });
    expect(listed.ok(), await listed.text()).toBe(true);

    await main.getByRole('button', { name: 'Select', exact: true }).click();
    await row.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Transfer to another site' }).click();
    const dialog = page.getByRole('dialog', { name: 'New transfer' });
    await expect(dialog.getByRole('combobox', { name: 'From site' })).toHaveValue(s.homeSite);
    await expect(dialog.getByText('1 copy is listed for sale')).toBeVisible();
    await pickSite(page, dialog, 'To site', s.site);
    await dialog.getByRole('button', { name: 'Create transfer' }).click();

    await main.getByRole('button', { name: 'Dispatch' }).click();
    const send = page.getByRole('dialog', { name: /^Dispatch / });
    await send.getByRole('button', { name: 'Send 1 copy' }).click();
    await send.getByRole('button', { name: 'End listings and send' }).click();
    await expect(main.getByRole('heading', { name: 'Receive', exact: true })).toBeVisible();

    await page.goto('/app/collection');
    await expect(main.getByRole('button', { name: /in transit$/ })).toBeVisible();
    await search.fill(`loc:"${home}"`);
    await search.press('Enter');
    await expect(row).toHaveCount(0);
  });
});
