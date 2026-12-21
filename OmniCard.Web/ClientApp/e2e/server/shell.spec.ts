import { test, expect } from '../fixtures';
import { sideNav } from '../helpers';

test.describe('app shell', () => {
  test('the Dashboard loads with the built-in layout', async ({ page }) => {
    await page.goto('/app/');

    await expect(page.getByRole('heading', { name: 'Dashboard', level: 4 })).toBeVisible();
    await expect(page.getByText('Total Units')).toBeVisible();
    await expect(page.getByRole('heading', { name: 'By Game' })).toBeVisible();
  });

  test('the sidebar reaches the main pages', async ({ page }) => {
    await page.goto('/app/');
    const nav = sideNav(page);
    const pages: [string, RegExp, string][] = [
      ['Cards', /\/app\/collection$/, 'Collection'],
      ['Sealed & Lots', /\/app\/inventory$/, 'Sealed Inventory'],
      ['Locations & Binders', /\/app\/locations$/, 'Locations'],
      ['Sets & Want Lists', /\/app\/sets$/, 'Sets'],
      ['Lists', /\/app\/lists$/, 'Lists'],
      ['Buy List', /\/app\/buy-list$/, 'Buy List'],
      ['Dashboard', /\/app\/?$/, 'Dashboard'],
    ];
    for (const [item, url, heading] of pages) {
      await nav.getByRole('link', { name: item, exact: true }).click();
      await expect(page).toHaveURL(url);
      await expect(page.getByRole('main').getByRole('heading', { name: heading, exact: true }).first()).toBeVisible();
    }
  });

  test('a collapsed sidebar group opens and its section pages load', async ({ page }) => {
    await page.goto('/app/');
    const nav = sideNav(page);

    await nav.getByRole('button', { name: 'Reports' }).click();
    await nav.getByRole('link', { name: 'Stock aging' }).click();

    await expect(page).toHaveURL(/\/app\/reports\/aging$/);
    await expect(page.getByRole('heading', { name: 'Stock aging', level: 1 })).toBeVisible();
  });

  test('Search menu narrows the sidebar to matching items', async ({ page }) => {
    await page.goto('/app/');
    const nav = sideNav(page);

    await page.getByRole('textbox', { name: 'Search menu' }).fill('binders');
    await expect(nav.getByRole('link', { name: 'Locations & Binders' })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Cards', exact: true })).toHaveCount(0);

    await page.getByRole('textbox', { name: 'Search menu' }).fill('zzzz-nothing');
    await expect(page.getByText('No matching menu items')).toBeVisible();
  });

  test('an unknown page shows Not Found inside the app', async ({ page }) => {
    await page.goto('/app/no-such-page');

    await expect(page.getByText('Not Found')).toBeVisible();
    await expect(sideNav(page)).toBeVisible();
  });
});
