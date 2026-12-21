import { test, expect } from '../fixtures';

test.describe('collection', () => {
  test('a search filters the grid', async ({ page }) => {
    await page.goto('/app/collection');
    const main = page.getByRole('main');
    await expect(main.getByRole('grid')).toBeVisible();

    const search = main.getByRole('textbox', { name: /^Search/ });
    await search.fill('name:"no such card e2e"');
    await search.press('Enter');

    await expect(main.getByText('No rows')).toBeVisible();
    await expect(main.getByText('0–0 of 0')).toBeVisible();
  });

  test('the Query builder reads the search back into rows and writes it into the box', async ({ page }) => {
    await page.goto('/app/collection');
    const main = page.getByRole('main');
    const search = main.getByRole('textbox', { name: /^Search/ });
    await search.fill('name:bolt');

    await main.getByRole('button', { name: 'Query builder' }).click();
    const builder = page.getByRole('dialog', { name: 'Query builder' });
    await expect(builder).toBeVisible();
    // The text is parsed server-side (POST /api/search/parse) into one condition row.
    await expect(builder.getByRole('button', { name: 'Remove condition' })).toHaveCount(1);
    await expect(builder.getByText('Name contains bolt')).toBeVisible();

    await builder.getByRole('button', { name: 'Add condition' }).click();
    await expect(builder.getByRole('button', { name: 'Remove condition' })).toHaveCount(2);
    await builder.getByRole('button', { name: 'Remove condition' }).last().click();

    // Apply is named by its tooltip. The builder writes the name condition as a bare word.
    await builder.getByRole('button', { name: /^Put this search in the box/ }).click();
    await expect(builder).toHaveCount(0);
    await expect(search).toHaveValue('bolt');
  });
});
