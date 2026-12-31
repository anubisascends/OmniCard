import type { Page } from '@playwright/test';
import { expect, test } from '../fixtures';
import { openLoaded } from '../helpers';
import { cardNexusKey, cardNexusLimitedKey } from '../stubs/cardnexus';

const SETTINGS = '/api/cardnexus/settings';
const open = (page: Page) => openLoaded(page, '/app/settings/cardnexus', SETTINGS);

// One test: the connection is a setting the whole server shares.
test('the CardNexus connection is saved, tested, changed and removed', async ({ page }) => {
  await open(page);
  const card = page.getByTestId('cardnexus-card');
  const connection = card.getByTestId('cardnexus-connection');
  const apiKey = card.getByLabel('API key', { exact: true });
  const saveAndTest = card.getByRole('button', { name: 'Save & Test Connection' });
  await expect(connection).toHaveText('Disconnected');
  await expect(saveAndTest).toBeDisabled();

  // A wrong key is refused, in words.
  await apiKey.fill('cnk_live_wrong0000000000');
  await expect(apiKey).toHaveAttribute('type', 'password');
  await card.getByRole('button', { name: 'Show API key' }).click();
  await expect(apiKey).toHaveAttribute('type', 'text');
  await saveAndTest.click();
  await expect(connection).toHaveText('Error');
  await expect(card.getByText(/CardNexus doesn't accept this API key/)).toBeVisible();

  // The right one shows whose it is.
  await apiKey.fill(cardNexusKey);
  await card.getByLabel('Webhook signing secret', { exact: true }).fill('whsec_e2eSecretSecret4321');
  await saveAndTest.click();
  await expect(connection).toHaveText('Connected');
  const account = card.getByTestId('cardnexus-account');
  await expect(account).toContainText('e2e_cards');
  await expect(account).toContainText('EUR');
  await expect(account).toContainText('Full access');
  await expect(account).toContainText('Yes: you ship with labels from CardNexus');

  // Other settings save without the secrets, which only come back masked.
  await card.getByRole('spinbutton', { name: 'Polling interval (minutes)' }).fill('12');
  await card.getByRole('checkbox', { name: 'Enable the CardNexus integration' }).uncheck();
  await card.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(card.getByText('Saved.', { exact: true })).toBeVisible();
  await open(page);
  await expect(connection).toHaveText('Connected');
  await expect(card.getByText('Turned off')).toBeVisible();
  await expect(card.getByText('Saved: cnk_live_••••5678')).toBeVisible();
  await expect(card.getByText('Saved: whsec_••••4321')).toBeVisible();
  await expect(card.getByRole('spinbutton', { name: 'Polling interval (minutes)' })).toHaveValue('12');
  const raw = await (await page.request.get(SETTINGS)).text();
  expect(raw).not.toContain(cardNexusKey);
  expect(raw).not.toContain('SecretSecret');

  // A key that may not do everything says what it lacks.
  await apiKey.fill(cardNexusLimitedKey);
  await saveAndTest.click();
  await expect(account.getByRole('alert')).toContainText('inventory:write');

  await expect(card.getByRole('textbox', { name: 'Webhook endpoint URL' })).toHaveValue(/^https:\/\/.+\/api\/webhooks\/cardnexus$/);
  await card.getByRole('button', { name: 'Copy the webhook URL' }).click();
  await expect(card.getByText('Copied', { exact: true })).toBeVisible();

  page.once('dialog', (d) => void d.accept());
  await card.getByRole('button', { name: 'Remove connection' }).click();
  await expect(connection).toHaveText('Disconnected');
  await expect(account).toHaveCount(0);
});
