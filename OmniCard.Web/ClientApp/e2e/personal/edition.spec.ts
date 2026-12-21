import { test, expect } from '../fixtures';
import { sideNav } from '../helpers';

test.describe('OmniCard Personal', () => {
  test('opens straight into the app with no sign-in', async ({ page, request }) => {
    const status = await (await request.get('/api/auth/status')).json();
    expect(status).toMatchObject({ authRequired: false });

    await page.goto('/app/');
    await expect(sideNav(page)).toBeVisible();
    await expect(page.getByLabel('Username or email')).toHaveCount(0);
  });

  test('hides the store-only pages from the sidebar', async ({ page }) => {
    await page.goto('/app/');
    const nav = sideNav(page);
    await nav.getByRole('button', { name: 'Sales' }).click();
    await expect(nav.getByRole('link', { name: 'Orders' })).toBeVisible();

    for (const item of ['Counter', 'POS Register', 'Intake', 'Kiosk queue']) {
      await expect(nav.getByRole('link', { name: item, exact: true })).toHaveCount(0);
    }
  });

  test('a store-only page reached directly says there is no access', async ({ page }) => {
    await page.goto('/app/counter');
    await expect(page.getByRole('main').getByRole('alert')).toBeVisible();
  });

  test('Administration offers Backup and the move to Server, not users or sites', async ({ page }) => {
    await page.goto('/app/settings');
    // The bare page moves to its first section; let it, or that redirect can land after a click.
    await expect(page).toHaveURL(/\/app\/settings\/[a-z-]+$/);
    const nav = sideNav(page);
    // On one of its pages the Administration group opens by itself.
    await expect(nav.getByRole('button', { name: 'Administration' })).toHaveAttribute('aria-expanded', 'true');

    await expect(nav.getByRole('link', { name: 'Backup', exact: true })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Move to OmniCard Server' })).toBeVisible();
    for (const section of ['Users', 'Roles', 'Sites']) {
      await expect(nav.getByRole('link', { name: section, exact: true })).toHaveCount(0);
    }

    await nav.getByRole('link', { name: 'Backup', exact: true }).click();
    await expect(page).toHaveURL(/\/app\/settings\/backup$/);
    await expect(page.getByRole('heading', { name: 'Backup', level: 1 })).toBeVisible();
  });

  test('eBay order sync polls only: no notification address to fill in', async ({ page }) => {
    await page.goto('/app/settings/ebay');
    const card = page.getByTestId('ebay-sync-card');
    await expect(card.getByRole('heading', { name: 'Order sync' })).toBeVisible();
    await expect(card.getByRole('spinbutton', { name: 'Check for orders every (minutes)' })).toBeVisible();
    await expect(card.getByRole('textbox', { name: 'Public notification address' })).toHaveCount(0);
    await expect(page.getByRole('button', { name: /^Notifications/ })).toBeVisible();
  });
});
