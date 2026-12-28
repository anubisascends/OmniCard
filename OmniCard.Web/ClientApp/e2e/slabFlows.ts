/** Slab (graded card) workflows both editions share. PSA's answers come from e2e/stubs/psa.ts. */
import { expect, type Locator, type Page } from '@playwright/test';
import { addCardToNewBox } from './cardFlows';
import { pokemon } from './catalog';
import { createLocation, unique } from './helpers';
import { psaToken } from './stubs/psa';

/** A certification number no other test (or an earlier try) used; `kind` picks the stub's answer. */
const newCert = (kind: '555' | '556' | '999') => kind + String(Date.now() % 100_000).padStart(5, '0');

const certBox = (dialog: Locator) => dialog.getByRole('textbox', { name: 'Certification number' });

async function pickLocation(page: Page, dialog: Locator, name: string) {
  await dialog.getByRole('textbox', { name: 'Location' }).click();
  const picker = page.getByRole('dialog', { name: 'Location' });
  await picker.getByPlaceholder(/Search/).fill(name);
  await picker.getByText(name, { exact: true }).click();
  await expect(picker).toHaveCount(0);
}

async function searchCollection(page: Page, query: string) {
  await page.goto('/app/collection');
  const search = page.getByRole('main').getByRole('textbox', { name: /^Search/ });
  await search.fill(query);
  await search.press('Enter');
}

/** Settings ▸ Slab Verification (PSA): the way to a token, a refused one, a good one, and that it never comes back. */
export async function savePsaToken(page: Page) {
  await page.goto('/app/settings/slabs');
  const main = page.getByRole('main');
  const link = main.getByRole('link', { name: 'Get PSA API Token' });
  await expect(link).toHaveAttribute('href', 'https://www.psacard.com/publicapi/accepteula');
  await expect(link).toHaveAttribute('target', '_blank');
  await expect(link).toHaveAttribute('rel', 'noopener noreferrer');

  const token = main.getByLabel(/PSA API token/);
  await token.fill('an-old-expired-token');
  await main.getByRole('button', { name: 'Save & Test' }).click();
  await expect(main.getByRole('alert')).toContainText('PSA refused the token');
  await expect(main.getByRole('alert')).toContainText('HTTP 401: Authorization has been denied');

  // Copied out of a code sample, quotes and all.
  await token.fill(`"Bearer ${psaToken}"`);
  await main.getByRole('button', { name: 'Save & Test' }).click();
  await expect(main.getByRole('alert')).toContainText('Connected');
  await expect(token).toHaveValue('');
  await expect(main.getByTestId('slab-token')).toHaveText('••••••••1234');

  const settings = await page.request.get('/api/slabs/settings');
  expect(await settings.text()).not.toContain(psaToken);
  await page.reload();
  await main.getByRole('button', { name: 'Test connection' }).click();
  await expect(main.getByRole('alert')).toContainText('Connected');
}

/** Scans a label's QR code into Verify slab, saves the slab PSA describes, and finds it by its grade. Needs the token. */
export async function verifyAndAddASlab(page: Page) {
  const box = unique('E2E Slabs');
  await createLocation(page, box);
  const cert = newCert('555');

  await page.goto('/app/collection');
  await page.getByRole('main').getByRole('button', { name: 'Add slab' }).click();
  const dialog = page.getByRole('dialog', { name: 'Verify slab' });
  // Like a handheld scanner: the box has the focus, and the code ends with Enter.
  await expect(certBox(dialog)).toBeFocused();
  await page.keyboard.insertText(`https://www.psacard.com/cert/${cert}`);
  await page.keyboard.press('Enter');

  const details = dialog.getByTestId('slab-cert');
  await expect(details).toContainText('PSA 10');
  await expect(details).toContainText('CHARIZARD ex');
  await expect(details).toContainText('1,234');
  await expect(certBox(dialog)).toHaveValue(cert);
  await expect(dialog.getByRole('combobox', { name: 'Game' })).toHaveValue(pokemon.displayName);
  const card = dialog.getByRole('button').filter({ hasText: pokemon.charizardEx.name });
  await expect(card).toHaveAttribute('aria-pressed', 'true');

  await pickLocation(page, dialog, box);
  await dialog.getByRole('spinbutton', { name: 'Purchase price' }).fill('250');
  await dialog.getByRole('button', { name: 'Add to collection' }).click();
  await expect(dialog.getByRole('alert').filter({ hasText: 'Added' })).toContainText(`PSA 10 ${pokemon.charizardEx.name}`);

  // Ready for the next one: the same label again is already here.
  await expect(certBox(dialog)).toBeFocused();
  await page.keyboard.insertText(cert);
  await page.keyboard.press('Enter');
  await expect(dialog.getByText('This slab is already in the collection')).toBeVisible();
  await expect(dialog.getByRole('button', { name: 'Add to collection' })).toBeDisabled();
  await dialog.getByRole('button', { name: 'Close', exact: true }).last().click();
  await expect(dialog).toHaveCount(0);

  await searchCollection(page, `loc:"${box}" grader:psa grade>=9`);
  const row = page.getByRole('main').getByRole('row').filter({ hasText: pokemon.charizardEx.name });
  await expect(row).toContainText('PSA 10');
  await row.getByRole('gridcell').first().click();
  const section = page.getByTestId('slab-section');
  await expect(section).toContainText('GEM MT 10');
  await expect(section.getByRole('link', { name: `Cert ${cert}` })).toHaveAttribute('rel', 'noopener noreferrer');
}

/** A status PSA flags is a warning, and a number it doesn't know says so but can still be saved by hand. Needs the token. */
export async function warnsAboutBadCertificates(page: Page) {
  await page.goto('/app/collection');
  await page.getByRole('main').getByRole('button', { name: 'Add slab' }).click();
  const dialog = page.getByRole('dialog', { name: 'Verify slab' });
  await certBox(dialog).fill(newCert('556'));
  await dialog.getByRole('button', { name: 'Verify with PSA' }).click();
  await expect(dialog.getByRole('alert')).toContainText('Under review');

  await certBox(dialog).fill(newCert('999'));
  await expect(dialog.getByTestId('slab-cert')).toHaveCount(0);
  await dialog.getByRole('button', { name: 'Verify with PSA' }).click();
  await expect(dialog.getByRole('alert')).toContainText('was not found or was deactivated');
  await expect(dialog.getByRole('textbox', { name: 'Grade' })).toBeEditable();
}

/** On a page with an Add slab button: saves a slab no one can look up, and returns its certification number. */
export async function enterASlabByHand(
  page: Page,
  box: string,
  slab: { company: string; grade: string; card: string; number: string },
): Promise<string> {
  await page.getByRole('main').getByRole('button', { name: 'Add slab' }).click();
  const dialog = page.getByRole('dialog', { name: 'Verify slab' });
  await dialog.getByRole('combobox', { name: 'Company' }).click();
  await page.getByRole('option', { name: slab.company, exact: true }).click();
  const cert = newCert('999');
  await certBox(dialog).fill(cert);
  await dialog.getByRole('textbox', { name: 'Grade' }).fill(slab.grade);
  await dialog.getByRole('textbox', { name: 'Find the catalog card' }).fill(slab.card);
  await dialog.getByRole('button', { name: 'Search', exact: true }).click();
  await dialog.getByRole('button').filter({ hasText: slab.number }).click();
  await pickLocation(page, dialog, box);
  await dialog.getByRole('button', { name: 'Add to collection' }).click();
  return cert;
}

/** Marks an owned copy as graded by hand (no look-up), then makes it a raw card again. */
export async function markACopyAsGraded(page: Page) {
  const box = unique('E2E Graded');
  await addCardToNewBox(page, box, pokemon.bulbasaur, 'Bulbasaur', 1);
  await searchCollection(page, `loc:"${box}"`);
  const row = page.getByRole('main').getByRole('row').filter({ hasText: pokemon.bulbasaur.name });
  await row.getByRole('gridcell').first().click();
  await page.getByRole('button', { name: 'Mark as graded' }).click();

  const dialog = page.getByRole('dialog', { name: `Grading details: ${pokemon.bulbasaur.name}` });
  await dialog.getByRole('combobox', { name: 'Company' }).click();
  await page.getByRole('option', { name: 'BGS', exact: true }).click();
  await expect(dialog.getByRole('button', { name: 'Verify with PSA' })).toHaveCount(0);
  await certBox(dialog).fill(`00${newCert('999')}`);
  await dialog.getByRole('textbox', { name: 'Grade' }).fill('11');
  await expect(dialog.getByRole('button', { name: 'Save' })).toBeDisabled();
  await dialog.getByRole('textbox', { name: 'Grade' }).fill('9.5');
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toHaveCount(0);

  const section = page.getByTestId('slab-section');
  await expect(section).toContainText('BGS 9.5');
  await expect(page.getByRole('spinbutton', { name: 'Quantity' })).toBeDisabled();

  page.once('dialog', (d) => void d.accept());
  await section.getByRole('button', { name: 'Remove grading' }).click();
  await expect(page.getByRole('button', { name: 'Mark as graded' })).toBeVisible();
}

/** Without a token the dialog says where to add one, and still takes a grade by hand. */
export async function asksForAToken(page: Page) {
  // Another test may have saved a token already: answer as a server without one would.
  await page.route('**/api/slabs/settings', (route) => route.fulfill({ json: { configured: false, maskedToken: null, cacheDays: 30 } }));
  await page.route('**/api/slabs/verify', (route) =>
    route.fulfill({ status: 409, json: { error: 'Add a PSA API token in Settings first.', code: 'notConfigured' } }),
  );
  await page.goto('/app/scan');
  await page.getByRole('main').getByRole('button', { name: 'Add slab' }).click();
  const dialog = page.getByRole('dialog', { name: 'Verify slab' });
  await expect(dialog.getByRole('alert')).toContainText('Add a PSA API token in Settings');
  await certBox(dialog).fill(newCert('555'));
  await dialog.getByRole('button', { name: 'Verify with PSA' }).click();
  await expect(dialog.getByRole('alert')).toContainText('Add a PSA API token in Settings first.');
  await expect(dialog.getByRole('textbox', { name: 'Grade' })).toBeEditable();
  await dialog.getByRole('link', { name: 'Open Settings' }).click();
  await expect(page).toHaveURL(/\/settings\/slabs$/);
  await expect(page.getByRole('main').getByText('No token')).toBeVisible();
}
