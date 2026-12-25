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

  test('Dragon Ball Super CCG is found by its short name and its catalog answers', async ({ page }) => {
    await page.goto('/app/sets');
    await page.getByRole('banner').getByRole('combobox', { name: 'Game' }).click();
    await page.getByRole('textbox', { name: 'Search games' }).fill('dbs');
    await expect(page.getByRole('option')).toHaveCount(1);
    await page.getByRole('option', { name: 'Dragon Ball Super CCG' }).click();
    await expect(page.getByText('Pick a game in the top bar to browse its sets.')).toHaveCount(0);

    // Its search fields come from the server, so the catalog service is registered and its database opens.
    const res = await page.request.get('/api/scan/search?game=DragonBallSuper&q=char:vegeta%20power%3E%3D20000');
    expect(res.ok(), `card search: ${res.status()}`).toBe(true);
  });
});
