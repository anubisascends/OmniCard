import { test, expect } from '../fixtures';
import { sideNav } from '../helpers';

test.describe('administration', () => {
  test('every Administration section opens cleanly', async ({ page }) => {
    await page.goto('/app/settings');
    await expect(page).toHaveURL(/\/app\/settings\/[a-z-]+$/);

    const nav = sideNav(page);
    // On one of its pages the Administration group opens by itself.
    await expect(nav.getByRole('button', { name: 'Administration' })).toHaveAttribute('aria-expanded', 'true');
    const links = await nav.locator('a[href^="/app/settings/"]').all();
    expect(links.length).toBeGreaterThan(10);

    for (const link of links) {
      const label = (await link.innerText()).trim();
      const href = await link.getAttribute('href');
      await link.click();
      await expect(page).toHaveURL(new RegExp(`${href}$`));
      await expect(page.getByRole('main').getByRole('heading', { level: 1 }), `section "${label}"`).toBeVisible();
    }
  });

  test('Server-only sections are offered to the admin', async ({ page }) => {
    await page.goto('/app/settings');
    const nav = sideNav(page);
    for (const section of ['Users', 'Roles', 'Sites', 'Counter']) {
      await expect(nav.getByRole('link', { name: section, exact: true })).toBeVisible();
    }
    // OmniCard Personal's own sections are not.
    await expect(nav.getByRole('link', { name: 'Backup', exact: true })).toHaveCount(0);
  });
});
