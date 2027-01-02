import { test, expect } from '../fixtures';
import { openLoaded, sideNav, unique } from '../helpers';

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

    for (const item of ['Counter', 'POS Register', 'Intake', 'Kiosk queue', 'Customer holds', 'Customer buy lists', 'Events']) {
      await expect(nav.getByRole('link', { name: item, exact: true })).toHaveCount(0);
    }
  });

  test('has no public browsing page', async ({ page }) => {
    await page.goto('/browse');
    await expect(page.getByRole('heading', { name: 'Public catalog is currently unavailable' })).toBeVisible();
  });

  test('has no Buying group, and the reports leave out shrinkage and write-offs', async ({ page }) => {
    await page.goto('/app/reports/sales');
    const nav = sideNav(page);
    await expect(nav.getByRole('link', { name: 'Stock aging' })).toBeVisible();
    await expect(nav.getByRole('button', { name: 'Buying' })).toHaveCount(0);
    for (const item of ['Shrinkage', 'Write-offs & gifts', 'Register shifts', 'Sales tax', 'Accounting export']) {
      await expect(nav.getByRole('link', { name: item, exact: true })).toHaveCount(0);
    }
  });

  test('the menu search never finds a store-only page', async ({ page }) => {
    await page.goto('/app/');
    const nav = sideNav(page);
    const search = page.getByRole('textbox', { name: 'Search menu' });
    // It does find what Personal has.
    await search.fill('locations');
    await expect(nav.getByRole('link', { name: 'Locations & Binders' })).toBeVisible();
    for (const words of ['suppliers', 'purchase orders', 'low stock', 'shrinkage', 'customer buy lists', 'tournaments', 'google calendar', 'stock transfer', 'packing slip', 'quickbooks', 'cardnexus']) {
      await search.fill(words);
      await expect(page.getByText('No matching menu items')).toBeVisible();
    }
  });

  for (const path of ['/counter', '/purchasing', '/purchasing/low-stock', '/purchasing/orders/1', '/intake', '/preorders', '/events', '/events/1']) {
    test(`${path} reached directly says it is part of OmniCard Server`, async ({ page }) => {
      await page.goto(`/app${path}`);
      await expect(page.getByRole('main').getByRole('alert')).toContainText('available in OmniCard Server');
    });
  }

  for (const [path, lands] of [
    ['/reports/shrinkage', /\/app\/reports\/sales$/],
    ['/reports/write-offs', /\/app\/reports\/sales$/],
    ['/reports/sales-tax', /\/app\/reports\/sales$/],
    ['/reports/accounting-export', /\/app\/reports\/sales$/],
    ['/settings/accounting', /\/app\/settings\/sales$/],
    ['/settings/cardnexus', /\/app\/settings\/sales$/],
    ['/sales/cardnexus', /\/app\/sales\/orders$/],
    ['/sales/cardnexus-offers', /\/app\/sales\/orders$/],
    ['/sales/cardnexus-financials', /\/app\/sales\/orders$/],
    ['/sales/customer-buy-lists', /\/app\/sales\/orders$/],
    ['/sales/holds', /\/app\/sales\/orders$/],
    ['/inventory/transfers', /\/app\/inventory\/products$/],
  ] as const) {
    test(`${path} goes to a page Personal has`, async ({ page }) => {
      await page.goto(`/app${path}`);
      await expect(page).toHaveURL(lands);
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    });
  }

  test('Inventory keeps its products but not the write-off, shrinkage and reorder tools', async ({ page, request }) => {
    const name = unique('E2E Personal box');
    const made = await request.post('/api/inventory/products', { data: { name, game: 'Pokemon', category: 'Box' } });
    expect(made.ok(), await made.text()).toBe(true);
    const { id } = (await made.json()) as { id: number };
    const lot = await request.post(`/api/inventory/products/${id}/lots`, { data: { quantity: 2, unitCost: 5 } });
    expect(lot.ok(), await lot.text()).toBe(true);

    await page.goto('/app/inventory/products');
    const main = page.getByRole('main');
    await main.getByText(name).click();
    const drawer = page.getByRole('presentation').filter({ hasText: name });
    await expect(drawer.getByRole('button', { name: 'Delete lot' })).toBeVisible();
    await expect(drawer.getByRole('button', { name: /shrinkage/i })).toHaveCount(0);
    await expect(drawer.getByRole('button', { name: /remove from inventory/i })).toHaveCount(0);
    await expect(drawer.getByText('Reorder levels')).toHaveCount(0);
    await expect(drawer.getByRole('button', { name: 'Transfer to another site' })).toHaveCount(0);
    await expect(page.getByRole('switch', { name: 'Low stock' })).toHaveCount(0);
  });

  test('Customers have no kiosk PIN and no store credit', async ({ page, request }) => {
    const name = unique('E2E Personal buyer');
    expect((await request.post('/api/customers', { data: { name, email: 'buyer@example.com' } })).ok()).toBe(true);
    await page.goto('/app/sales/customers');
    const row = page.getByRole('row').filter({ hasText: name });
    await expect(row).toBeVisible();
    await expect(row.getByRole('button', { name: /Kiosk PIN/ })).toHaveCount(0);
    await expect(page.getByRole('columnheader', { name: 'Email' })).toBeVisible();
    await expect(page.getByRole('columnheader', { name: 'Store credit' })).toHaveCount(0);
  });

  test('no page asks about CardNexus', async ({ page }) => {
    const asked: string[] = [];
    page.on('request', (r) => r.url().includes('/api/cardnexus') && asked.push(r.url()));
    await openLoaded(page, '/app/sales/orders', '/api/orders');
    await expect(page.getByRole('button', { name: 'New order' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Sync CardNexus orders' })).toHaveCount(0);
    await openLoaded(page, '/app/collection', '/api/collection');
    await openLoaded(page, '/app/inventory/products', '/api/inventory/products');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    expect(asked).toEqual([]);
  });

  test('the Dashboard P&L has no shrinkage line', async ({ page }) => {
    await page.goto('/app/');
    const main = page.getByRole('main');
    await expect(main.getByText('Net realized profit').first()).toBeVisible();
    await expect(main.getByText(/shrinkage/i)).toHaveCount(0);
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
