import type { Page } from '@playwright/test';
import { test, expect } from '../fixtures';
import { openLoaded, unique } from '../helpers';

/** A 12-digit barcode no other test uses (specs run in parallel on one database, and a barcode is one product's). */
function uniqueBarcode(): string {
  return `9${Date.now().toString().slice(-8)}${Math.floor(Math.random() * 1000)
    .toString()
    .padStart(3, '0')}`;
}

/** Makes a product of no game through the API and returns its id. */
async function createRetailProduct(page: Page, name: string, upc: string): Promise<number> {
  const res = await page.request.post('/api/inventory/products', {
    data: { name, upc, game: null, retailCategory: 'Supplies', category: 'Other', brand: 'E2E Brand' },
  });
  expect(res.ok(), `POST /api/inventory/products: ${res.status()} ${await res.text()}`).toBe(true);
  return ((await res.json()) as { id: number }).id;
}

/** Picks an option of a dropdown (SelectField / GameSelector) by its text. */
async function pick(page: Page, combobox: ReturnType<Page['getByRole']>, option: string) {
  await combobox.click();
  await page.getByRole('option').filter({ has: page.getByText(option, { exact: true }) }).first().click();
}

/** The Products grid's quantity cell (columns: product, category, game, type, brand, set, qty). */
const QTY_CELL = 6;

test.describe('inventory', () => {
  test('a new TCG sealed product takes a lot and shows its quantity in the grid', async ({ page }) => {
    const name = unique('E2E Booster Box');
    await openLoaded(page, '/app/inventory', '/api/inventory/products');
    await expect(page).toHaveURL(/\/app\/inventory\/products$/);
    const main = page.getByRole('main');
    await expect(main.getByRole('heading', { name: 'Inventory', exact: true })).toBeVisible();

    await main.getByRole('button', { name: 'New product' }).click();
    const newProduct = page.getByRole('dialog', { name: 'New product' });
    await expect(newProduct.getByRole('combobox', { name: 'Category' })).toHaveValue('TCG sealed');
    await newProduct.getByRole('textbox', { name: 'Name', exact: true }).fill(name);
    await newProduct.getByRole('button', { name: 'Save' }).click();
    await expect(newProduct).toHaveCount(0);

    // The new product opens in its drawer.
    const drawer = page.getByRole('presentation').filter({ has: page.getByText(name) }).last();
    await expect(drawer.getByText('No lots yet.')).toBeVisible();

    await drawer.getByRole('button', { name: 'Add lot' }).click();
    const addLot = page.getByRole('dialog', { name: 'Add lot' });
    await addLot.getByRole('spinbutton', { name: 'Quantity' }).fill('3');
    await addLot.getByRole('button', { name: 'Add lot' }).click();
    await expect(addLot).toHaveCount(0);
    await expect(drawer.getByText('No lots yet.')).toHaveCount(0);

    await page.keyboard.press('Escape');
    const row = main.getByRole('row').filter({ hasText: name });
    await expect(row).toBeVisible();
    await expect(row.getByRole('gridcell').nth(QTY_CELL)).toHaveText('3');
  });

  test('a product of no game is filtered by category, game and search', async ({ page }) => {
    const name = unique('E2E Sleeves');
    const sku = unique('SKU').replace(/\s+/g, '-');
    await openLoaded(page, '/app/inventory/products', '/api/inventory/products');
    const main = page.getByRole('main');

    await main.getByRole('button', { name: 'New product' }).click();
    const newProduct = page.getByRole('dialog', { name: 'New product' });
    await pick(page, newProduct.getByRole('combobox', { name: 'Category' }), 'Supplies & accessories');
    await pick(page, newProduct.getByRole('combobox', { name: 'Game' }), 'No game (general retail)');
    // General retail has no packaging type or set.
    await expect(newProduct.getByRole('combobox', { name: 'Type' })).toHaveCount(0);
    await newProduct.getByRole('textbox', { name: 'Name', exact: true }).fill(name);
    await newProduct.getByRole('textbox', { name: 'Brand (optional)' }).fill('E2E Brand');
    await newProduct.getByRole('textbox', { name: 'SKU (optional)' }).fill(sku);
    await newProduct.getByRole('button', { name: 'Save' }).click();
    await expect(newProduct).toHaveCount(0);
    // The product's drawer takes the focus back a moment after the dialog closed; an Escape before that goes nowhere.
    const search = main.getByRole('textbox', { name: 'Search' });
    await expect(async () => {
      await page.keyboard.press('Escape');
      await expect(search).toBeVisible({ timeout: 1000 });
    }).toPass();

    // By SKU, in its category and among products of no game.
    await search.fill(sku);
    const row = main.getByRole('row').filter({ hasText: name });
    await expect(row).toBeVisible();
    await expect(row).toContainText('Supplies & accessories');
    await expect(row).toContainText('General');

    await pick(page, main.getByRole('combobox', { name: 'Game' }), 'General (no game)');
    await expect(row).toBeVisible();
    await pick(page, main.getByRole('combobox', { name: 'Category' }), 'Board games');
    await expect(row).toHaveCount(0);
    await pick(page, main.getByRole('combobox', { name: 'Category' }), 'Supplies & accessories');
    await expect(row).toBeVisible();
  });

  test('Receive: a known barcode opens Add lot, and the supplier and cost stick for the next scan', async ({ page }) => {
    const name = unique('E2E Deck Box');
    const barcode = uniqueBarcode();
    await createRetailProduct(page, name, barcode);

    await page.goto('/app/inventory/receive');
    const main = page.getByRole('main');
    await expect(main.getByRole('heading', { name: 'Receive inventory' })).toBeVisible();
    const scan = main.getByRole('textbox', { name: 'Scan or type a barcode or SKU' });
    await expect(scan).toBeFocused();

    // Scanned as EAN-13 (a leading zero): the same product.
    await scan.fill(`0${barcode}`);
    await scan.press('Enter');
    const addLot = page.getByRole('dialog', { name: 'Add lot' });
    await expect(addLot.getByTestId('lot-product-summary')).toContainText(name);
    const quantity = addLot.getByRole('spinbutton', { name: 'Quantity' });
    await expect(quantity).toBeFocused();
    await quantity.fill('4');
    await addLot.getByRole('textbox', { name: 'Supplier or source (optional)' }).fill('E2E Distributor');
    const cost = addLot.getByRole('spinbutton', { name: 'Unit cost' });
    await cost.fill('2.5');
    await cost.press('Enter');
    await expect(addLot).toHaveCount(0);

    await expect(page.getByText(`Received 4 × ${name}.`)).toBeVisible();
    const session = main.getByRole('table', { name: 'Received this session' });
    await expect(session.getByRole('row').filter({ hasText: name })).toContainText('$10.00');
    await expect(main.getByText('Supplier: E2E Distributor')).toBeVisible();
    await expect(scan).toBeFocused();

    // The next copy of it: supplier and its cost are filled in.
    await scan.fill(barcode);
    await scan.press('Enter');
    await expect(addLot.getByRole('textbox', { name: 'Supplier or source (optional)' })).toHaveValue('E2E Distributor');
    await expect(addLot.getByRole('spinbutton', { name: 'Unit cost' })).toHaveValue('2.5');
    await addLot.getByRole('spinbutton', { name: 'Quantity' }).fill('2');
    await addLot.getByRole('spinbutton', { name: 'Quantity' }).press('Enter');
    await expect(addLot).toHaveCount(0);
    await expect(session.getByRole('row').filter({ hasText: name })).toHaveCount(2);

    // Both lots are in stock.
    await openLoaded(page, '/app/inventory/products', '/api/inventory/products');
    await main.getByRole('textbox', { name: 'Search' }).fill(barcode);
    await expect(main.getByRole('row').filter({ hasText: name }).getByRole('gridcell').nth(QTY_CELL)).toHaveText('6');
  });

  test('Receive: an unknown barcode makes a new product with it, then adds its lot', async ({ page }) => {
    const name = unique('E2E Playmat');
    const barcode = uniqueBarcode();
    // The barcode database the New product dialog asks for details (never reached from tests).
    await page.route(/\/api\/inventory\/catalog\/upc\//, (route) =>
      route.fulfill({
        json: { upc: barcode, exact: [], title: 'E2E Stitched Playmat', similar: [], brand: 'E2E Mats', imageUrl: null },
      }),
    );

    await page.goto('/app/inventory/receive');
    const main = page.getByRole('main');
    const scan = main.getByRole('textbox', { name: 'Scan or type a barcode or SKU' });
    await scan.fill(barcode);
    await scan.press('Enter');

    const newProduct = page.getByRole('dialog', { name: 'New product' });
    await expect(newProduct.getByRole('textbox', { name: 'UPC' })).toHaveValue(barcode);
    const productName = newProduct.getByRole('textbox', { name: 'Name', exact: true });
    await expect(productName).toHaveValue('E2E Stitched Playmat');
    await expect(newProduct.getByRole('textbox', { name: 'Brand (optional)' })).toHaveValue('E2E Mats');
    await productName.fill(name);
    await pick(page, newProduct.getByRole('combobox', { name: 'Category' }), 'Supplies & accessories');
    await pick(page, newProduct.getByRole('combobox', { name: 'Game' }), 'No game (general retail)');
    await newProduct.getByRole('button', { name: 'Save & add lot' }).click();
    await expect(newProduct).toHaveCount(0);

    const addLot = page.getByRole('dialog', { name: 'Add lot' });
    await expect(addLot.getByTestId('lot-product-summary')).toContainText(name);
    // A free copy is fine.
    await addLot.getByRole('spinbutton', { name: 'Unit cost' }).fill('0');
    await addLot.getByRole('spinbutton', { name: 'Quantity' }).fill('5');
    await addLot.getByRole('button', { name: 'Add lot' }).click();
    await expect(addLot).toHaveCount(0);

    const row = main.getByRole('table', { name: 'Received this session' }).getByRole('row').filter({ hasText: name });
    await expect(row).toContainText('New');
    await expect(row).toContainText('5');

    // Scanned again, it's a known product now.
    await scan.fill(barcode);
    await scan.press('Enter');
    await expect(addLot.getByTestId('lot-product-summary')).toContainText('5 in stock');
  });
});
