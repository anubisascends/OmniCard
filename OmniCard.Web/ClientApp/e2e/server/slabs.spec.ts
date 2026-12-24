import type { Page } from '@playwright/test';
import { pokemon } from '../catalog';
import { expect, test } from '../fixtures';
import { createLocation, openLoaded, pickTopBarGame, unique } from '../helpers';
import {
  asksForAToken,
  enterASlabByHand,
  markACopyAsGraded,
  savePsaToken,
  verifyAndAddASlab,
  warnsAboutBadCertificates,
} from '../slabFlows';

/** In an open Add card dialog: a wanted card that a graded copy will do for too. */
async function wantClefableGradedToo(page: Page, submit: RegExp) {
  const dialog = page.getByRole('dialog').last();
  await dialog.getByRole('combobox', { name: 'Name or number' }).fill('Clefable');
  await dialog.getByRole('button').filter({ hasText: `${pokemon.clefable.set} · #${pokemon.clefable.number}` }).click();
  const slabs = dialog.getByRole('checkbox', { name: 'Also take graded copies (slabs)' });
  await expect(slabs).not.toBeChecked();
  await slabs.check();
  await dialog.getByRole('button', { name: submit }).click();
  await expect(dialog.getByText('1 card added')).toBeVisible();
  await dialog.getByRole('button', { name: 'Done' }).click();
}

test.describe('slabs', () => {
  // One test: the token is a setting the whole server shares, and the look-ups need it.
  test('a PSA token is saved and tested, and a scanned slab is verified and added', async ({ page }) => {
    await savePsaToken(page);
    await verifyAndAddASlab(page);
    await warnsAboutBadCertificates(page);
  });

  test('a copy is marked as graded by hand and made raw again', async ({ page }) => {
    await markACopyAsGraded(page);
  });

  test('without a token, Verify slab says where to add one', async ({ page }) => {
    await asksForAToken(page);
  });

  test('a slab counts for the Buy List and a customer who take graded copies', async ({ page }) => {
    test.slow(); // four pages, one after another
    const box = unique('E2E Wanted');
    await createLocation(page, box);
    const name = unique('E2E Collector');
    const created = await page.request.post('/api/customers', { data: { name } });
    expect(created.ok(), `POST /api/customers: ${created.status()}`).toBe(true);
    await page.goto('/app/');
    await pickTopBarGame(page, pokemon.displayName);
    const main = page.getByRole('main');

    await openLoaded(page, '/app/buy-list', '/api/buy-list');
    await main.getByRole('button', { name: /^Add card/ }).click();
    await wantClefableGradedToo(page, /^Add to Buy List/);
    await expect(main.getByText('Graded copies too').first()).toBeVisible();

    await openLoaded(page, '/app/sales/customers', '/api/customers');
    await main.getByRole('row').filter({ hasText: name }).getByRole('button', { name: /^Buy list/ }).click();
    const wanted = page.getByRole('dialog').filter({ hasText: name });
    await wanted.getByRole('button', { name: /^Add card/ }).click();
    await wantClefableGradedToo(page, /^Add to buy list/i);
    await expect(wanted.getByText(/Graded copies too/)).toBeVisible();

    await page.goto('/app/scan');
    const cert = await enterASlabByHand(page, box, { company: 'BGS', grade: '9.5', card: 'Clefable', number: pokemon.clefable.number });
    const hold = page.getByRole('dialog', { name: 'Hold a card for a customer?' });
    await expect(hold).toContainText(`1 × ${pokemon.clefable.name} (BGS 9.5 #${cert}) for ${name}`);
    await hold.getByRole('button', { name: 'Hold', exact: true }).click();
    await expect(hold).toHaveCount(0);
    await expect(page.getByRole('dialog', { name: 'Verify slab' }).getByRole('alert').filter({ hasText: 'Added' })).toContainText(
      '1 copy counted off the Buy List.',
    );
  });
});
