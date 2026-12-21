import { test, expect } from '../fixtures';
import { sideNav, unique } from '../helpers';

test.describe('sales', () => {
  test('the Orders board shows every status column', async ({ page }) => {
    await page.goto('/app/sales');

    await expect(page).toHaveURL(/\/app\/sales\/orders$/);
    for (const status of ['Created', 'Packed', 'Shipped', 'Completed', 'Cancelled']) {
      await expect(page.getByRole('heading', { name: status, level: 6 })).toBeVisible();
    }
  });

  test('a new customer is saved and listed', async ({ page }) => {
    const name = unique('E2E Customer');
    await page.goto('/app/');
    await sideNav(page).getByRole('button', { name: 'Sales' }).click();
    // Wait for the customer list before adding one (see openLoaded).
    const loaded = page.waitForResponse((r) => r.request().method() === 'GET' && new URL(r.url()).pathname === '/api/customers');
    await sideNav(page).getByRole('link', { name: 'Customers' }).click();
    await expect(page).toHaveURL(/\/app\/sales\/customers$/);
    await loaded;

    const main = page.getByRole('main');
    await main.getByRole('button', { name: /New customer|Add customer/ }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('textbox', { name: 'Name' }).fill(name);
    await dialog.getByRole('button', { name: /^(Save|Create|Add)$/ }).click();
    await expect(dialog).toHaveCount(0);

    await expect(main.getByText(name).first()).toBeVisible();
  });
});
