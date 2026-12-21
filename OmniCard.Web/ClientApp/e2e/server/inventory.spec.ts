import { test, expect } from '../fixtures';
import { openLoaded, unique } from '../helpers';

test.describe('sealed inventory', () => {
  test('a new product takes a lot and shows its quantity in the grid', async ({ page }) => {
    const name = unique('E2E Booster Box');
    await openLoaded(page, '/app/inventory', '/api/inventory/products');
    const main = page.getByRole('main');

    await main.getByRole('button', { name: 'New product' }).click();
    const newProduct = page.getByRole('dialog', { name: 'New sealed product' });
    await newProduct.getByRole('textbox', { name: 'Name', exact: true }).fill(name);
    await newProduct.getByRole('button', { name: 'Save' }).click();
    await expect(newProduct).toHaveCount(0);

    // The new product opens in its drawer.
    const drawer = page.getByRole('presentation').filter({ has: page.getByText(name) }).last();
    await expect(drawer.getByText('No lots yet.')).toBeVisible();

    await drawer.getByRole('button', { name: 'Add lot' }).click();
    const addLot = page.getByRole('dialog', { name: 'Add lot' });
    await addLot.getByRole('spinbutton', { name: 'Quantity' }).fill('3');
    await addLot.getByRole('button', { name: 'Save' }).click();
    await expect(addLot).toHaveCount(0);
    await expect(drawer.getByText('No lots yet.')).toHaveCount(0);

    await page.keyboard.press('Escape');
    const row = main.getByRole('row').filter({ hasText: name });
    await expect(row).toBeVisible();
    await expect(row.getByRole('gridcell').nth(3)).toHaveText('3');
  });
});
