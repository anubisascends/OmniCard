import { test, expect } from '../fixtures';
import { createLocation, openLoaded, unique } from '../helpers';
import { addLocationType, itemsOnlyLocation, moveSupplies, openMovement, otherItemsAreShown, suppliesIn } from '../locationFlows';

async function stockIn(page: import('@playwright/test').Page, productId: number, locationId: number) {
  const res = await page.request.get(`/api/inventory/products/${productId}/lots`);
  expect(res.ok(), await res.text()).toBe(true);
  const lots = (await res.json()) as { locationId?: number | null; quantity: number }[];
  return lots.filter((l) => l.locationId === locationId).reduce((n, l) => n + l.quantity, 0);
}

test.describe('location types', () => {
  test('a type made in Settings is offered for new locations, and refuses what it does not take', async ({ page }) => {
    const type = await addLocationType(page, 'Supplies');
    const [shelf, box] = [unique('E2E Shelf'), unique('E2E Box')];
    const boxId = await createLocation(page, box);
    const item = await suppliesIn(page, boxId);

    await openLoaded(page, '/app/locations', '/api/locations');
    const main = page.getByRole('main');
    await main.getByRole('combobox', { name: 'Type' }).click();
    await page.getByRole('option', { name: type }).click();
    await main.getByRole('textbox', { name: 'New location name' }).fill(shelf);
    await main.getByRole('button', { name: 'Add', exact: true }).click();
    await expect(main.getByRole('row').filter({ hasText: shelf })).toContainText(type);

    // The lot's location picker lists the shelf greyed out, with the reason.
    await page.goto('/app/inventory/products');
    await main.getByText(item.name).click();
    const drawer = page.getByRole('presentation').filter({ hasText: item.name });
    await drawer.getByRole('button', { name: 'Edit lot' }).click();
    await page.getByRole('dialog').getByRole('textbox', { name: 'Location' }).click();
    const picker = page.getByRole('dialog').filter({ has: page.getByPlaceholder('Search locations…') });
    await picker.getByPlaceholder('Search locations…').fill(shelf);
    const choice = picker.getByRole('button').filter({ hasText: shelf }).first();
    await expect(choice).toContainText(`${type} locations don't take Supplies`);
    await expect(choice).toHaveAttribute('aria-disabled', 'true');
    await choice.locator('xpath=..').hover();
    await expect(page.getByRole('tooltip')).toContainText("don't take Supplies");

    // The server says no as well.
    const shelfId = ((await (await page.request.get('/api/locations')).json()) as { id: number; name: string }[]).find((l) => l.name === shelf)!.id;
    const refused = await page.request.put(`/api/inventory/lots/${item.lotId}`, { data: { quantity: 5, unitCost: 1, locationId: shelfId } });
    expect(refused.status()).toBe(409);
    expect(await stockIn(page, item.productId, boxId)).toBe(5);
  });

  test('Change type greys out a type that does not take what the location holds, and changes it otherwise', async ({ page }) => {
    const refusing = await addLocationType(page, 'Supplies');
    const taking = await addLocationType(page, 'Singles');
    const box = unique('E2E Box');
    await suppliesIn(page, await createLocation(page, box));

    await page.goto('/app/locations');
    const row = page.getByRole('main').getByRole('row').filter({ hasText: box });
    await row.getByRole('button').last().click();
    await page.getByRole('menuitem', { name: 'Change type…' }).click();
    const dialog = page.getByRole('dialog', { name: `Change type of ${box}` });
    await expect(dialog.getByRole('radio', { name: 'Box (now)' })).toBeChecked();
    await expect(dialog.getByRole('radio', { name: refusing })).toBeDisabled();
    await expect(dialog.getByText(`Contains Supplies, which are not allowed in ${refusing}.`)).toBeVisible();
    await dialog.getByRole('radio', { name: taking }).check();
    await dialog.getByRole('button', { name: 'Change type' }).click();
    await expect(dialog).toHaveCount(0);
    await expect(page.getByRole('main').getByRole('row').filter({ hasText: box }).filter({ hasText: taking })).toBeVisible();
  });

  test('a department cannot be refused while a location holds it: the location is named', async ({ page }) => {
    const type = await addLocationType(page, 'Singles');
    const box = unique('E2E Box');
    const types = (await (await page.request.get('/api/location-types')).json()) as { id: number; name: string }[];
    const made = await page.request.post('/api/locations', { data: { name: box, typeId: types.find((t) => t.name === type)!.id } });
    expect(made.ok(), await made.text()).toBe(true);
    await suppliesIn(page, ((await made.json()) as { id: number }).id);

    await page.goto('/app/settings/location-types');
    await page.getByRole('button', { name: `Edit ${type}` }).click();
    const dialog = page.getByRole('dialog', { name: `Edit ${type}` });
    await dialog.getByRole('checkbox', { name: 'Supplies', exact: true }).uncheck();
    await dialog.getByRole('button', { name: 'Save' }).click();
    await expect(dialog.getByRole('alert')).toContainText("Supplies can't be disallowed yet");
    await expect(dialog.getByRole('alert').getByRole('link', { name: box })).toBeVisible();
  });
});

test.describe('location movements', () => {
  test('a move is listed with who made it, and a correction moves the stock and keeps its history', async ({ page }) => {
    const move = await moveSupplies(page);
    const { drawer } = await openMovement(page, move);
    await expect(drawer.getByText(/ · Admin · Inventory$/)).toBeVisible();

    await drawer.getByRole('button', { name: 'Edit' }).click();
    const dialog = page.getByRole('dialog', { name: /^Edit movement #/ });
    await dialog.getByRole('spinbutton', { name: `Quantity of ${move.name}` }).fill('2');
    // Nothing is saved without a reason.
    await expect(dialog.getByRole('button', { name: 'Save correction' })).toBeDisabled();
    await dialog.getByRole('textbox', { name: 'Reason' }).fill('Only two went');
    await dialog.getByRole('button', { name: 'Save correction' }).click();
    await expect(dialog).toHaveCount(0);

    await expect(drawer.getByText('Edit history')).toBeVisible();
    await expect(drawer.getByText('Only two went')).toBeVisible();
    await expect(drawer.getByText(`${move.name}: 5 → 2`)).toBeVisible();
    expect(await stockIn(page, move.productId, move.from)).toBe(3);
    expect(await stockIn(page, move.productId, move.to)).toBe(2);
  });

  test('a correction that needs copies which are gone is refused, naming the item', async ({ page }) => {
    const move = await moveSupplies(page);
    // Four of the five have left since.
    const sold = await page.request.put(`/api/inventory/lots/${move.lotId}`, { data: { quantity: 1, unitCost: 1, locationId: move.to } });
    expect(sold.ok()).toBe(true);

    const { drawer } = await openMovement(page, move);
    await drawer.getByRole('button', { name: 'Edit' }).click();
    const dialog = page.getByRole('dialog', { name: /^Edit movement #/ });
    await dialog.getByRole('button', { name: `Remove: ${move.name}` }).click();
    await dialog.getByRole('textbox', { name: 'Reason' }).fill('Never moved');
    await dialog.getByRole('button', { name: 'Save correction' }).click();
    await expect(dialog.getByRole('alert')).toContainText(move.name);
    expect(await stockIn(page, move.productId, move.from)).toBe(0);
    expect(await stockIn(page, move.productId, move.to)).toBe(1);
  });
});

test('a location shows its sealed product, supplies and other items next to its cards', async ({ page }) => {
  await otherItemsAreShown(page);
});

test('a location that does not take singles shows only its items', async ({ page }) => {
  await itemsOnlyLocation(page);
});
