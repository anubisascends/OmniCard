import { test, expect } from '../fixtures';
import { sideNav } from '../helpers';
import { addLocationType, itemsOnlyLocation, moveSupplies, openMovement, otherItemsAreShown } from '../locationFlows';

/** Location types are for both editions; Personal shows movements but can't correct them. */
test.describe('locations (Personal)', () => {
  test('location types can be made', async ({ page }) => {
    await addLocationType(page, 'Singles');
  });

  test('a location shows its sealed product, supplies and other items', async ({ page }) => {
    await otherItemsAreShown(page);
  });

  test('a location that does not take singles shows only its items', async ({ page }) => {
    await itemsOnlyLocation(page);
  });

  test('movements are listed, without a way to edit them', async ({ page }) => {
    const move = await moveSupplies(page);
    await page.goto('/app/locations');
    const nav = sideNav(page);
    await nav.getByRole('link', { name: 'Location movements' }).click();
    await expect(page.getByRole('heading', { name: 'Location movements', level: 1 })).toBeVisible();
    const { drawer } = await openMovement(page, move);
    await expect(drawer.getByRole('button', { name: 'Close' })).toBeVisible();
    await expect(drawer.getByRole('button', { name: 'Edit' })).toHaveCount(0);

    const list = (await (await page.request.get(`/api/locations/movements?item=${encodeURIComponent(move.name)}`)).json()) as { items: { id: number }[] };
    const edit = await page.request.put(`/api/locations/movements/${list.items[0].id}`, { data: { reason: 'x', revision: 0 } });
    expect(edit.status()).toBe(404);
  });
});
