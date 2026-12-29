import { expect, test } from '../fixtures';
import { openLoaded, sideNav } from '../helpers';

// Transfers need two sites; what they do with them is in e2e/server-sites, which runs after these specs (a second site
// changes pages these use).
test.describe('stock transfers, one site', () => {
  test('Transfers is in the menu and says a second site is needed', async ({ page }) => {
    await openLoaded(page, '/app/inventory/transfers', '/api/stock-transfers/sites');
    const main = page.getByRole('main');
    await expect(sideNav(page).getByRole('link', { name: 'Transfers', exact: true })).toBeVisible();
    await expect(main.getByRole('heading', { name: 'Transfers', level: 1 })).toBeVisible();
    for (const tab of ['Incoming', 'Outgoing', 'In transit', 'History']) await expect(main.getByRole('tab', { name: tab })).toBeVisible();
    await expect(main.getByText('Configure at least two Sites in Settings to create Inter-Site Stock Transfers.')).toBeVisible();
    await expect(main.getByRole('button', { name: 'New transfer' })).toBeDisabled();
  });
});
