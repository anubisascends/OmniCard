import { createHmac, randomUUID } from 'node:crypto';
import type { Page } from '@playwright/test';
import { tcgcsvStub } from '../env';
import { expect, test } from '../fixtures';
import { createLocation, openLoaded, unique } from '../helpers';
import { suppliesIn } from '../locationFlows';
import { cardNexusKey, cardNexusLimitedKey, sellOnCardNexus } from '../stubs/cardnexus';

const SETTINGS = '/api/cardnexus/settings';
const open = (page: Page) => openLoaded(page, '/app/settings/cardnexus', SETTINGS);

// One after the other: the connection is a setting the whole server shares.
test.describe.configure({ mode: 'serial' });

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
  await card.getByLabel('Webhook signing secret', { exact: true }).fill('whsec_e2eSecretSecretA4321');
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

const SECRET = 'e2eSecretSecretA4321';

/** Delivers a webhook the way CardNexus does (Svix's signature). */
function webhook(page: Page, orderNumber: string, type: string, key = SECRET) {
  const body = JSON.stringify({ type, eventId: randomUUID(), timestamp: new Date().toISOString(), recipientRole: 'seller', data: { orderNumber } });
  const [id, timestamp] = [`msg_${randomUUID()}`, String(Math.floor(Date.now() / 1000))];
  const signature = createHmac('sha256', Buffer.from(key, 'base64')).update(`${id}.${timestamp}.${body}`).digest('base64');
  return page.request.post('/api/webhooks/cardnexus', {
    data: body,
    headers: { 'Content-Type': 'application/json', 'webhook-id': id, 'webhook-timestamp': timestamp, 'webhook-signature': `v1,${signature}` },
  });
}

test('CardNexus orders come in by webhook and by the sync button, and follow a cancellation', async ({ page }) => {
  const saved = await page.request.put(SETTINGS, {
    // No polling: only the webhook and the button bring orders in.
    data: { apiKey: cardNexusKey, webhookSecret: `whsec_${SECRET}`, isEnabled: true, pollingIntervalMinutes: 0 },
  });
  expect(saved.ok(), await saved.text()).toBe(true);
  try {
    const item = await suppliesIn(page, await createLocation(page, unique('E2E CardNexus')), 2);
    const tag = unique('x').replace(/\W/g, '');
    const [first, second, buyer] = [`OR-${tag}-1`, `OR-${tag}-2`, `buyer_${tag}`];
    const board = page.getByRole('main');
    const card = (number: string) => board.getByText(`CardNexus · ${number}`);

    // A webhook that isn't signed with the secret is refused; a signed one brings the order in.
    await sellOnCardNexus(tcgcsvStub.baseURL, { orderNumber: first, buyer, name: item.name, customId: `oc-inv-${item.lotId}`, quantity: 2 });
    expect((await webhook(page, first, 'order.created', 'AAAAAAAAAAAAAAAA')).status()).toBe(400);
    expect((await webhook(page, first, 'order.created')).status()).toBe(200);
    await expect
      .poll(async () => (await (await page.request.get('/api/orders')).text()).includes(first), { timeout: 30_000 })
      .toBe(true);

    await openLoaded(page, '/app/sales/orders', '/api/orders');
    await card(first).click();
    const section = page.getByTestId('cardnexus-order-section');
    await expect(section).toContainText('To ship');
    await expect(section).toContainText(`Buyer: ${buyer}`);
    await expect(section).toContainText('IOSS number for the customs form: IM0000000000');
    await expect(section).toContainText('€8.55');
    await expect(section.getByText('Unlinked')).toHaveCount(0);
    await expect(page.getByRole('combobox', { name: 'Channel' })).toBeDisabled();
    await page.keyboard.press('Escape');
    await expect(section).toHaveCount(0);

    await page.getByRole('button', { name: /^Notifications/ }).click();
    await expect(page.getByRole('list', { name: 'Notifications' }).getByText(`New CardNexus order ${first} from Buyer ${buyer}: 2 item(s), €10.95.`)).toBeVisible();
    await page.keyboard.press('Escape');

    // The button finds a second order, whose copy is already promised to the first.
    await sellOnCardNexus(tcgcsvStub.baseURL, { orderNumber: second, buyer, name: item.name, customId: `oc-inv-${item.lotId}`, quantity: 1 });
    await page.getByRole('button', { name: 'Sync CardNexus orders' }).click();
    await expect(page.getByText(/CardNexus: 1 new, .* 1 copy couldn't be linked\./)).toBeVisible();
    await card(second).click();
    await expect(section.getByText('Unlinked', { exact: true })).toBeVisible();
    await page.keyboard.press('Escape');

    // One buyer is one customer, with both orders.
    await openLoaded(page, '/app/sales/customers', '/api/customers');
    const row = page.getByRole('row').filter({ hasText: buyer });
    await expect(row).toHaveCount(1);
    await expect(row).toContainText('2 orders');

    // The buyer cancels on CardNexus: the refresh in the drawer follows.
    await sellOnCardNexus(tcgcsvStub.baseURL, { orderNumber: second, buyer, name: item.name, customId: null, quantity: 1, status: 'cancelled_buyer' });
    await openLoaded(page, '/app/sales/orders', '/api/orders');
    await card(second).click();
    await section.getByRole('button', { name: 'Refresh from CardNexus' }).click();
    await expect(section).toContainText('Cancelled by the buyer');
  } finally {
    await page.request.delete(SETTINGS);
  }
  await openLoaded(page, '/app/sales/orders', '/api/orders');
  await expect(page.getByRole('button', { name: 'New order' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Sync CardNexus orders' })).toHaveCount(0);
});
