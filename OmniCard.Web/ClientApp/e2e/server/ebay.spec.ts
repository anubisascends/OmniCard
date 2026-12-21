import { test, expect } from '../fixtures';
import { openLoaded, sideNav } from '../helpers';

// eBay order sync (issue #308). The test servers are never connected to eBay, so these check what a store sees
// before connecting: the bell, the empty payouts page, the Order sync settings and a webhook that stays shut.
test.describe('eBay order sync', () => {
  test('the notification bell opens its list', async ({ page }) => {
    await page.goto('/app/');
    const bell = page.getByRole('button', { name: /^Notifications/ });
    await expect(bell).toBeVisible();
    await bell.click();
    const popover = page.getByRole('presentation').filter({ has: page.getByText('Notifications', { exact: true }) });
    await expect(popover.getByText('Notifications', { exact: true })).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(popover).toHaveCount(0);
  });

  test('Sales ▸ eBay payouts shows what is waiting and links to the settings', async ({ page }) => {
    await page.goto('/app/');
    const nav = sideNav(page);
    await nav.getByRole('button', { name: 'Sales' }).click();
    await nav.getByRole('link', { name: 'eBay payouts' }).click();
    await expect(page).toHaveURL(/\/app\/sales\/ebay$/);

    const main = page.getByRole('main');
    await expect(main.getByText('Waiting for payout')).toBeVisible();
    await expect(main.getByText(/No eBay payouts yet/)).toBeVisible();
    await main.getByRole('link', { name: 'eBay settings' }).click();
    await expect(page).toHaveURL(/\/app\/settings\/ebay$/);
  });

  test('Order sync settings save, and only an https address is taken', async ({ page }) => {
    await openLoaded(page, '/app/settings/ebay', '/api/ebay/sync/status');
    const card = page.getByTestId('ebay-sync-card');
    await expect(card.getByRole('heading', { name: 'Order sync' })).toBeVisible();
    await expect(card.getByText('Connect eBay above to start syncing.')).toBeVisible();

    const poll = card.getByRole('spinbutton', { name: 'Check for orders every (minutes)' });
    const before = await poll.inputValue();
    const endpoint = card.getByRole('textbox', { name: 'Public notification address' });
    const save = card.getByRole('button', { name: 'Save', exact: true });

    // eBay never calls plain http.
    await endpoint.fill('http://cards.example.com/api/ebay/notifications');
    await expect(card.getByText('eBay only calls https:// addresses.')).toBeVisible();
    await expect(save).toBeDisabled();
    await endpoint.fill('');

    const next = before === '7' ? '8' : '7';
    await poll.fill(next);
    const saved = page.waitForResponse(
      (r) => r.request().method() === 'PUT' && new URL(r.url()).pathname === '/api/ebay/sync/settings',
    );
    await save.click();
    expect((await saved).ok()).toBe(true);
    await expect(card.getByText('Saved.')).toBeVisible();

    await openLoaded(page, '/app/settings/ebay', '/api/ebay/sync/status');
    await expect(page.getByTestId('ebay-sync-card').getByRole('spinbutton', { name: 'Check for orders every (minutes)' })).toHaveValue(next);

    // Put it back for anyone else reading the settings.
    const again = page.getByTestId('ebay-sync-card');
    await again.getByRole('spinbutton', { name: 'Check for orders every (minutes)' }).fill(before);
    const restored = page.waitForResponse(
      (r) => r.request().method() === 'PUT' && new URL(r.url()).pathname === '/api/ebay/sync/settings',
    );
    await again.getByRole('button', { name: 'Save', exact: true }).click();
    expect((await restored).ok()).toBe(true);
  });

  test('the sync log opens', async ({ page }) => {
    await openLoaded(page, '/app/settings/ebay', '/api/ebay/sync/status');
    const card = page.getByTestId('ebay-sync-card');
    const log = page.waitForResponse((r) => new URL(r.url()).pathname === '/api/ebay/sync/log');
    await card.getByRole('button', { name: 'Show log' }).click();
    expect((await log).ok()).toBe(true);
    await expect(card.getByRole('button', { name: 'Hide log' })).toBeVisible();
  });

  test('the eBay webhook stays shut without a public address', async ({ request }) => {
    const challenge = await request.get('/api/ebay/notifications?challenge_code=e2e');
    expect(challenge.status()).toBe(404);
    const post = await request.post('/api/ebay/notifications', { data: { metadata: { topic: 'ITEM_SOLD' } } });
    expect(post.status()).toBe(404);
  });

  test('the Listings grid hides the eBay columns while no listing has eBay figures', async ({ page }) => {
    // The grid's search is a POST, so wait for it by hand (openLoaded waits for a GET).
    const loaded = page.waitForResponse(
      (r) => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api/listings/search' && r.ok(),
    );
    await page.goto('/app/sales/listings');
    await loaded;
    const main = page.getByRole('main');
    await expect(main.getByRole('columnheader', { name: 'Price' }).first()).toBeVisible();
    await expect(main.getByRole('columnheader', { name: 'Watchers' })).toHaveCount(0);
    await expect(main.getByText(/eBay never says who is watching/)).toHaveCount(0);
  });
});
