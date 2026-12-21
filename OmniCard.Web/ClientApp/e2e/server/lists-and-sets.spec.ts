import { test, expect } from '../fixtures';
import { openLoaded, unique } from '../helpers';

test.describe('lists and sets', () => {
  test('a new list is created for the chosen game', async ({ page }) => {
    const name = unique('E2E list');
    await openLoaded(page, '/app/lists', '/api/lists');
    const main = page.getByRole('main');

    await main.getByRole('textbox', { name: 'New list name' }).fill(name);
    await main.getByRole('button', { name: 'Create', exact: true }).click();

    await expect(main.getByText(name).first()).toBeVisible();
  });

  test('Sets asks for a game, then shows that game\'s sets', async ({ page }) => {
    await page.goto('/app/sets');
    await expect(page.getByText('Pick a game in the top bar to browse its sets.')).toBeVisible();

    await page.getByRole('banner').getByRole('combobox', { name: 'Game' }).click();
    await page.getByRole('option', { name: 'Magic: The Gathering' }).click();

    await expect(page.getByText('Pick a game in the top bar to browse its sets.')).toHaveCount(0);
    await expect(page.getByRole('heading', { name: 'Sets', level: 4 })).toBeVisible();
  });
});
