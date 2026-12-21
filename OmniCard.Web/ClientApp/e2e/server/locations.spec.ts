import { test, expect } from '../fixtures';
import { openLoaded, unique } from '../helpers';

test.describe('storage locations', () => {
  test('a new location is listed, refuses a duplicate name and opens its own page', async ({ page }) => {
    const name = unique('E2E Box');
    await openLoaded(page, '/app/locations', '/api/locations');
    const main = page.getByRole('main');

    await main.getByRole('textbox', { name: 'New location name' }).fill(name);
    await main.getByRole('button', { name: 'Add', exact: true }).click();

    const row = main.getByRole('row').filter({ hasText: name });
    await expect(row).toBeVisible();
    await expect(main.getByRole('textbox', { name: 'New location name' })).toHaveValue('');

    // Same name, same game (any), same site: taken.
    await main.getByRole('textbox', { name: 'New location name' }).fill(name);
    await expect(main.getByText('This site already has a location with this name for the same game')).toBeVisible();
    await expect(main.getByRole('button', { name: 'Add', exact: true })).toBeDisabled();

    await row.getByRole('link', { name }).click();
    await expect(page).toHaveURL(/\/app\/location\/\d+/);
    await expect(page.getByRole('main').getByText(name).first()).toBeVisible();
  });
});
