import { createHmac, randomUUID } from 'node:crypto';
import type { Page } from '@playwright/test';
import { tcgcsvStub } from '../env';
import { addCardToNewBox } from '../cardFlows';
import { pokemon } from '../catalog';
import { expect, test } from '../fixtures';
import { createLocation, openLoaded, unique } from '../helpers';
import { suppliesIn } from '../locationFlows';
import { cardNexusKey, cardNexusLimitedKey, cardNexusLines, cardNexusOffer, cardNexusSale, offerOnCardNexus, sellOnCardNexus, setCardNexusLines } from '../stubs/cardnexus';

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
function webhook(page: Page, type: string, data: object, key = SECRET) {
  const body = JSON.stringify({ type, eventId: randomUUID(), timestamp: new Date().toISOString(), recipientRole: 'seller', data });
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
    expect((await webhook(page, 'order.created', { orderNumber: first }, 'AAAAAAAAAAAAAAAA')).status()).toBe(400);
    expect((await webhook(page, 'order.created', { orderNumber: first })).status()).toBe(200);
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
    // Sold for €4.50 each: the order counts dollars, at the rate of that day.
    await expect(section).toContainText('1 EUR = 1.1 USD on the day of the sale');
    await expect(page.getByText('$4.95').first()).toBeVisible();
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

test('copies are listed on CardNexus, follow stock and price, and are replaced in full', async ({ page }) => {
  test.slow(); // the sync works in the background, several times over
  const url = tcgcsvStub.baseURL;
  await setCardNexusLines(url, []);
  const saved = await page.request.put(SETTINGS, { data: { apiKey: cardNexusKey, isEnabled: true, pollingIntervalMinutes: 0 } });
  expect(saved.ok(), await saved.text()).toBe(true);
  // Which tells OmniCard the account's currency.
  const tested = await page.request.post('/api/cardnexus/test-connection', { data: {} });
  expect(tested.ok(), await tested.text()).toBe(true);
  try {
    const card = pokemon.bulbasaur;
    const box = unique('E2E Marketplace');
    const boxId = await addCardToNewBox(page, box, card, 'Bulbasaur', 3);
    const lots = (await (await page.request.get(`/api/collection?q=${encodeURIComponent(`loc:"${box}"`)}`)).json()) as { items: { id: number }[] };
    const lotId = lots.items[0].id;
    const customId = `oc-card-${lotId}`;
    const line = async () => {
      const found = (await cardNexusLines(url)).find((l) => l.customId === customId);
      return found ? `${found.quantity} at ${found.price}` : 'none';
    };
    const sent = (what: string) => expect.poll(line, { timeout: 60_000 }).toBe(what);
    const main = page.getByRole('main');

    // From Collection, at a price of its own.
    await page.goto('/app/collection');
    const search = main.getByRole('textbox', { name: /^Search/ });
    await search.fill(`loc:"${box}"`);
    await search.press('Enter');
    const row = main.getByRole('row').filter({ hasText: card.name });
    // Not the unfiltered list, where other tests' copies are stacked with this one.
    await expect(row).not.toContainText('printings');
    await expect(row).toHaveCount(1);
    await main.getByRole('button', { name: 'Select', exact: true }).click();
    await row.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'List on CardNexus' }).click();
    const dialog = page.getByTestId('cardnexus-list-dialog');
    await expect(dialog).toContainText('3 free copies');
    await expect(dialog).toContainText('Empty: €0.18 (from $0.20)');
    const price = dialog.getByRole('textbox', { name: `CardNexus price of ${card.name}` });
    await price.fill('nope');
    await expect(dialog.getByRole('button', { name: 'List on CardNexus' })).toBeDisabled();
    await price.fill('7.25');
    await dialog.getByRole('button', { name: 'List on CardNexus' }).click();
    await expect(dialog).toHaveCount(0);
    await sent('3 at 7.25');

    // A copy leaves another way: CardNexus follows.
    const gone = await page.request.post('/api/inventory/write-offs', { data: { lotId, quantity: 1, reason: 'Damaged' } });
    expect(gone.ok(), await gone.text()).toBe(true);
    await sent('2 at 7.25');

    // Sales ▸ CardNexus shows it; without a price of its own it takes OmniCard's, in euros.
    await openLoaded(page, '/app/sales/cardnexus', '/api/cardnexus/listings');
    const section = page.getByTestId('cardnexus-section');
    const listed = section.getByRole('row').filter({ hasText: box });
    await expect(listed).toContainText('Listed');
    await expect(listed).toContainText('€7.25');
    await listed.getByRole('checkbox').check();
    await section.getByRole('button', { name: 'Change price' }).click();
    await price.fill('');
    await dialog.getByRole('button', { name: 'Save' }).click();
    await sent('2 at 0.18');

    // Something CardNexus can't know says why.
    const supplies = await suppliesIn(page, boxId, 1);
    const listing = await page.request.post('/api/cardnexus/listings', { data: { items: [{ lotId: supplies.lotId, price: 2 }] } });
    expect(listing.ok(), await listing.text()).toBe(true);
    const refused = section.getByRole('row').filter({ hasText: supplies.name });
    await expect(async () => {
      await page.reload();
      await expect(refused).toContainText("OmniCard doesn't know this product's TCGplayer ID", { timeout: 3000 });
    }).toPass({ timeout: 60_000 });
    await refused.getByRole('checkbox').check();
    await section.getByRole('button', { name: 'Take off CardNexus' }).click();
    await expect(refused).toHaveCount(0, { timeout: 60_000 });

    // Somebody changed CardNexus by hand: a full replacement puts it right, and empties what isn't OmniCard's.
    await setCardNexusLines(url, [
      { customId, quantity: 9, price: 1 },
      { customId: 'by-hand', quantity: 4, price: 3 },
    ]);
    await section.getByRole('button', { name: 'Replace CardNexus stock' }).click();
    const ask = page.getByRole('dialog', { name: 'Replace the whole CardNexus stock?' });
    await expect(ask).toContainText('Every other line on the CardNexus account goes to 0');
    await ask.getByRole('button', { name: 'Replace stock' }).click();
    await sent('2 at 0.18');
    expect((await cardNexusLines(url)).find((l) => l.customId === 'by-hand')?.quantity).toBe(0);
    await expect(section.getByTestId('cardnexus-jobs').getByRole('row').nth(1)).toContainText('Done', { timeout: 60_000 });
    await expect(section.getByTestId('cardnexus-jobs').getByRole('row').nth(1)).toContainText('1 of 1');

    // The card's own drawer takes it off again.
    await page.goto('/app/collection');
    await search.fill(`loc:"${box}" bulbasaur`);
    await search.press('Enter');
    // Not the unfiltered list, where other tests' copies are stacked with this one.
    await expect(row).not.toContainText('printings');
    await expect(row).toHaveCount(1);
    await row.getByRole('gridcell').nth(1).click();
    await page.getByRole('button', { name: 'Change on CardNexus' }).click();
    await dialog.getByRole('button', { name: 'Take off CardNexus' }).click();
    await sent('none');
  } finally {
    await page.request.delete(SETTINGS);
    await setCardNexusLines(url, []);
  }
});

test('CardNexus orders ship by label, by hand and together; one is cancelled and one postponed', async ({ page }) => {
  test.slow(); // the batch is followed in the background
  const url = tcgcsvStub.baseURL;
  const saved = await page.request.put(SETTINGS, { data: { apiKey: cardNexusKey, isEnabled: true, pollingIntervalMinutes: 0 } });
  expect(saved.ok(), await saved.text()).toBe(true);
  try {
    const boxId = await createLocation(page, unique('E2E CardNexus ship'));
    const item = await suppliesIn(page, boxId, 10);
    const tag = unique('s').replace(/\W/g, '');
    const buyer = `buyer_${tag}`;
    const number = (what: string) => `OR-${tag}-${what}`;
    const day = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);
    const sell = (what: string, more: Record<string, unknown> = { shippingManagedByCardNexus: false, labelState: null }, status?: string) =>
      sellOnCardNexus(url, { orderNumber: number(what), buyer, name: item.name, customId: `oc-inv-${item.lotId}`, quantity: 1, status, more });
    await sell('LABEL', {});
    await sell('HAND');
    await sell('B1');
    await sell('B2', { shippingManagedByCardNexus: false, labelState: null, shippingService: 'untracked' });
    await sell('PRE', { shippingManagedByCardNexus: false, labelState: null, shipsOn: day(5) });
    await sell('CANCEL');
    const status = async (what: string) => (await cardNexusSale(url, number(what))).status;

    await openLoaded(page, '/app/sales/orders', '/api/orders');
    await page.getByRole('button', { name: 'Sync CardNexus orders' }).click();
    await expect(page.getByText(/CardNexus: 6 new/)).toBeVisible();
    // The list leaves a cancellation out: a single sale has it, which the drawer's refresh reads.
    await sell('CANCEL', { shippingManagedByCardNexus: false, labelState: null, cancellation: { reason: 'Bought twice', autoAcceptAt: new Date(Date.now() + 30 * 3_600_000).toISOString() } }, 'cancellation_requested');

    const board = page.getByRole('main');
    const section = page.getByTestId('cardnexus-order-section');
    const openOrder = async (what: string) => {
      await board.getByText(`CardNexus · ${number(what)}`).click();
      await expect(section).toContainText(number(what));
    };
    const close = async () => {
      // The drawer takes the focus back a moment after a button in it went away; an Escape before that goes nowhere.
      await expect(async () => {
        await page.keyboard.press('Escape');
        await expect(section).toHaveCount(0, { timeout: 1000 });
      }).toPass();
    };

    // A label from CardNexus: pick the service, print it. The order waits for the carrier's scan.
    await openOrder('LABEL');
    await section.getByRole('button', { name: 'Get a label' }).click();
    const labels = page.getByTestId('cardnexus-label-dialog');
    await expect(labels.getByRole('button', { name: 'Make the label' })).toBeDisabled();
    await labels.getByRole('radio', { name: /Mondial Relay Point Relais/ }).check();
    await labels.getByRole('button', { name: 'Make the label' }).click();
    await expect(labels).toHaveCount(0);
    await expect(section).toContainText(/Mondial Relay Point Relais MR\d+/);
    await expect(section.getByRole('button', { name: 'Get a label' })).toHaveCount(0);
    for (const [button, path] of [['Print label', 'label/label'], ['Packing slip', 'packing-slip']]) {
      const [response, tab] = await Promise.all([
        page.waitForResponse((r) => r.url().endsWith(path)),
        page.waitForEvent('popup'),
        section.getByRole('button', { name: button }).click(),
      ]);
      expect(response.status()).toBe(200);
      expect(response.headers()['content-type']).toBe('application/pdf');
      expect(response.headers()['cache-control']).toBe('no-store');
      await tab.close();
    }
    await close();
    expect(await status('LABEL')).toBe('pending_shipment');

    // Shipped by hand with its own tracking number, which is corrected afterwards.
    await openOrder('HAND');
    await section.getByRole('button', { name: 'Mark as shipped' }).click();
    const ship = page.getByTestId('cardnexus-ship-dialog');
    const confirm = ship.getByRole('button', { name: 'Mark as shipped' });
    await expect(confirm).toBeDisabled();
    await ship.getByRole('textbox', { name: 'Tracking', exact: true }).fill('6A1');
    await expect(ship.getByText('Use 5 to 50 letters, digits, - or _.')).toBeVisible();
    await ship.getByRole('textbox', { name: 'Tracking', exact: true }).fill('6A12 3456 789');
    await confirm.click();
    await expect(ship).toHaveCount(0);
    await expect(section).toContainText('Colissimo 6A123456789');
    expect(await status('HAND')).toBe('shipped');
    await section.getByRole('button', { name: 'Correct tracking number' }).click();
    const correct = page.getByTestId('cardnexus-correct-dialog');
    await correct.getByRole('textbox', { name: 'Tracking', exact: true }).fill('6A999999999');
    await correct.getByRole('button', { name: 'Save' }).click();
    await expect(correct).toHaveCount(0);
    await expect(section).toContainText('Colissimo 6A999999999');
    await close();

    // The buyer asks to cancel: time left, and accepting it frees the copy.
    await openOrder('CANCEL');
    await section.getByRole('button', { name: 'Refresh from CardNexus' }).click();
    await expect(section).toContainText(/Cancel request: 1d 5h left/);
    await expect(section).toContainText('Reason: Bought twice');
    await expect(section.getByRole('button', { name: 'Mark as shipped' })).toHaveCount(0);
    await close();
    await expect(board.getByText(/Cancel request: 1d 5h left/)).toBeVisible();
    await openOrder('CANCEL');
    await section.getByRole('button', { name: 'Accept Cancellation' }).click();
    const cancel = page.getByTestId('cardnexus-cancel-dialog');
    await expect(cancel).toContainText('The copies are free to sell again.');
    await cancel.getByRole('button', { name: 'Accept Cancellation' }).click();
    await expect(section).toContainText('Cancelled by the buyer');
    expect(await status('CANCEL')).toBe('cancelled_buyer');
    await close();

    // Two at once; the untracked one needs no number.
    await page.getByRole('button', { name: 'Ship CardNexus orders' }).click();
    const together = page.getByTestId('cardnexus-batch-dialog');
    const row = (what: string) => together.getByRole('row').filter({ hasText: number(what) });
    await expect(row('B2').getByRole('checkbox')).toBeChecked();
    await expect(row('B1').getByRole('checkbox')).toBeDisabled();
    await expect(row('LABEL')).toHaveCount(0);
    await together.getByRole('textbox', { name: `Tracking number of ${number('B1')}` }).fill('LX123456789FR');
    await expect(row('B1').getByRole('checkbox')).toBeChecked();
    await together.getByRole('button', { name: 'Ship 2 orders' }).click();
    await expect(row('B1')).toContainText('Shipped', { timeout: 60_000 });
    await expect(row('B2')).toContainText('Shipped');
    await together.getByRole('button', { name: 'Close' }).click();
    expect((await cardNexusSale(url, number('B1'))).shipping).toMatchObject({ trackingNumber: 'LX123456789FR' });

    // The pre-order moves to a later day.
    await page.getByRole('button', { name: 'Postpone pre-orders' }).click();
    const postpone = page.getByTestId('cardnexus-postpone-dialog');
    await postpone.getByLabel('New ship date').fill(day(120));
    await expect(postpone.getByRole('button', { name: 'Postpone' })).toBeDisabled();
    await postpone.getByLabel('New ship date').fill(day(30));
    await postpone.getByRole('textbox', { name: 'Reason (optional)' }).fill('Late from the distributor');
    await postpone.getByRole('button', { name: 'Postpone' }).click();
    await expect(postpone).toHaveCount(0);
    expect((await cardNexusSale(url, number('PRE'))).shipsOn).toBe(day(30));

    // Shipping it any other way in OmniCard tells CardNexus too.
    const orders = (await (await page.request.get('/api/orders')).json()) as { id: number; orderNumber: string; status: string }[];
    const pre = orders.find((o) => o.orderNumber === number('PRE'))!;
    expect(orders.find((o) => o.orderNumber === number('B1'))?.status).toBe('Shipped');
    const header = await page.request.put(`/api/orders/${pre.id}`, { data: { channel: 'CardNexus', orderNumber: number('PRE'), trackingNumber: 'LX987654321FR', carrier: 'La Poste', shippingChargedToBuyer: 0, shippingCost: 0, marketplaceFees: 0, notes: null } });
    expect(header.ok(), await header.text()).toBe(true);
    const moved = await page.request.put(`/api/orders/${pre.id}/status`, { data: { status: 'Shipped' } });
    expect(moved.ok(), await moved.text()).toBe(true);
    await expect.poll(() => status('PRE'), { timeout: 30_000 }).toBe('shipped');
  } finally {
    await page.request.delete(SETTINGS);
  }
});

test('the CardNexus financials show balance, totals, statements and each order; a key without financial:read says so', async ({ page }) => {
  const url = tcgcsvStub.baseURL;
  const connect = async (apiKey: string) => {
    const saved = await page.request.put(SETTINGS, { data: { apiKey, webhookSecret: `whsec_${SECRET}`, isEnabled: true, pollingIntervalMinutes: 0 } });
    expect(saved.ok(), await saved.text()).toBe(true);
    const tested = await page.request.post('/api/cardnexus/test-connection', { data: {} });
    expect(tested.ok(), await tested.text()).toBe(true);
  };
  await connect(cardNexusKey);
  try {
    const item = await suppliesIn(page, await createLocation(page, unique('E2E CardNexus money')), 2);
    const tag = unique('m').replace(/\W/g, '');
    const number = `OR-${tag}`;
    await sellOnCardNexus(url, { orderNumber: number, buyer: `buyer_${tag}`, name: item.name, customId: `oc-inv-${item.lotId}`, quantity: 2 });
    expect((await webhook(page, 'order.created', { orderNumber: number })).status()).toBe(200);
    await expect
      .poll(async () => (await (await page.request.get('/api/orders')).text()).includes(number), { timeout: 30_000 })
      .toBe(true);

    await openLoaded(page, '/app/sales/cardnexus-financials', '/api/cardnexus/financials');
    const account = page.getByTestId('cardnexus-money-account');
    await page.getByRole('button', { name: 'Refresh from CardNexus' }).click();
    await expect(account).toContainText('€140.50');
    await expect(account).toContainText('€23.75');
    await expect(account).toContainText('This account sells in EUR.');
    const period = page.getByTestId('cardnexus-period');
    for (const amount of ['€220.00', '€11.00', '€199.00']) await expect(period).toContainText(amount);

    const order = page.getByRole('table', { name: 'Net proceeds per order' }).getByRole('row').filter({ hasText: number });
    await expect(order).toContainText('€0.45');
    await expect(order).toContainText('€8.55');
    await expect(order).toContainText('$9.41'); // €8.55 at the rate of the day
    await expect(order).toContainText('Not yet');

    // The statement comes through OmniCard: CardNexus's own link is never handed out.
    const statement = page.getByRole('table', { name: 'Monthly statements' }).getByRole('row').filter({ hasText: 'November 2026' });
    await expect(statement).toContainText('€9.90');
    const [download] = await Promise.all([page.waitForEvent('download'), statement.getByRole('button', { name: 'Download the invoice of November 2026' }).click()]);
    expect(download.suggestedFilename()).toMatch(/\.pdf$/);

    // The balance follows its webhook without being asked for.
    const balance = { available: { amount: 155.25, currency: 'EUR' }, pending: { amount: 1, currency: 'EUR' }, updatedAt: new Date().toISOString() };
    expect((await webhook(page, 'balance.updated', balance)).status()).toBe(200);
    await openLoaded(page, '/app/sales/cardnexus-financials', '/api/cardnexus/financials');
    await expect(account).toContainText('€155.25');

    // A key that may not read the money: the rest of the page still works.
    await connect(cardNexusLimitedKey);
    await openLoaded(page, '/app/sales/cardnexus-financials', '/api/cardnexus/financials');
    await page.getByRole('button', { name: 'Refresh from CardNexus' }).click();
    await expect(account.getByText(/The CardNexus API key lacks financial:read/)).toBeVisible();
    await expect(account).not.toContainText('€155.25');
    await expect(period).toContainText('€199.00');
    await open(page);
    await expect(page.getByTestId('cardnexus-account').getByRole('alert')).toContainText('financial:read');
  } finally {
    await page.request.delete(SETTINGS);
  }
});

test('offers from CardNexus are countered, accepted and declined, and one that changed is never answered blindly', async ({ page }) => {
  test.slow(); // listing the card works in the background
  const url = tcgcsvStub.baseURL;
  await setCardNexusLines(url, []);
  const saved = await page.request.put(SETTINGS, { data: { apiKey: cardNexusKey, webhookSecret: `whsec_${SECRET}`, isEnabled: true, pollingIntervalMinutes: 0 } });
  expect(saved.ok(), await saved.text()).toBe(true);
  const tested = await page.request.post('/api/cardnexus/test-connection', { data: {} });
  expect(tested.ok(), await tested.text()).toBe(true);
  try {
    // A card that is for sale on CardNexus.
    const card = pokemon.bulbasaur;
    const box = unique('E2E Offers');
    await addCardToNewBox(page, box, card, 'Bulbasaur', 3);
    const lots = (await (await page.request.get(`/api/collection?q=${encodeURIComponent(`loc:"${box}"`)}`)).json()) as { items: { id: number }[] };
    const lotId = lots.items[0].id;
    const listing = await page.request.post('/api/cardnexus/listings', { data: { items: [{ lotId, price: 10 }] } });
    expect(listing.ok(), await listing.text()).toBe(true);
    const line = async () => (await cardNexusLines(url)).find((l) => l.customId === `oc-card-${lotId}`);
    await expect.poll(async () => !!(await line()), { timeout: 60_000 }).toBe(true);
    const listingId = (await line())!.id;

    const tag = unique('o').replace(/\W/g, '');
    const offer = (who: string, total: number, proposal: string, listing = listingId) =>
      offerOnCardNexus(url, { id: `${who}-${tag}`, buyer: `${who}_${tag}`, name: card.name, listingId: listing, quantity: 2, unitPrice: 10, total, proposal });
    await offer('ann', 14, `a1-${tag}`);
    await offer('bob', 15, `b1-${tag}`);
    await offer('cat', 12, `c1-${tag}`, 'by-hand');
    expect((await webhook(page, 'offer.created', { id: `ann-${tag}` })).status()).toBe(200);
    await expect
      .poll(async () => (await (await page.request.get('/api/cardnexus/offers')).text()).includes(`cat_${tag}`), { timeout: 30_000 })
      .toBe(true);

    await openLoaded(page, '/app/sales/cardnexus-offers', '/api/cardnexus/offers');
    await page.getByRole('button', { name: /^Notifications/ }).click();
    await expect(
      page.getByRole('list', { name: 'Notifications' }).getByText(`ann_${tag} offers €14.00 on CardNexus for 2 item(s) listed at €20.00.`),
    ).toBeVisible();
    await page.keyboard.press('Escape');

    const of = (who: string) => page.getByTestId('cardnexus-offer').filter({ hasText: `Offer from ${who}_${tag}` });
    const ask = page.getByTestId('cardnexus-answer-dialog');
    await expect(of('ann')).toContainText('€14.00 30% below');
    await expect(of('ann')).toContainText('3 free copies');
    await expect(of('ann')).toContainText('Your cost');
    await expect(of('ann')).toContainText('$0.40'); // the market value of both
    await expect(of('cat')).toContainText('Not linked to a copy in OmniCard');

    // A counter-offer stays within CardNexus's limits.
    await of('ann').getByRole('button', { name: 'Counter' }).click();
    const price = ask.getByRole('textbox', { name: 'Your price (EUR)' });
    await price.fill('11.99');
    await expect(ask.getByRole('button', { name: 'Counter' })).toBeDisabled();
    await price.fill('17.50');
    await ask.getByRole('button', { name: 'Counter' }).click();
    await expect(ask).toHaveCount(0);
    await expect(of('ann')).toContainText('Waiting for the buyer');
    await expect(of('ann')).toContainText('€17.50');
    expect((await cardNexusOffer(url, `ann-${tag}`)).currentProposal).toMatchObject({ authorRole: 'seller', total: { amount: 17.5 } });
    await of('ann').getByRole('button', { name: 'Cancel offer' }).click();
    await ask.getByRole('button', { name: 'Cancel offer' }).click();
    await expect(of('ann')).toHaveCount(0);

    // Bob lowers his offer while it is being accepted: nothing is accepted, and the new amount shows.
    await of('bob').getByRole('button', { name: 'Accept' }).click();
    await expect(ask).toContainText('€15.00');
    await offer('bob', 12.5, `b2-${tag}`);
    await ask.getByRole('button', { name: 'Accept' }).click();
    await expect(ask.getByRole('alert')).toContainText('The offer changed in the meantime');
    await expect(ask.getByRole('button', { name: 'Accept' })).toHaveCount(0);
    expect((await cardNexusOffer(url, `bob-${tag}`)).status).toBe('pending');
    await ask.getByRole('button', { name: 'Close' }).click();
    await expect(of('bob')).toContainText('€12.50');
    await of('bob').getByRole('button', { name: 'Accept' }).click();
    await ask.getByRole('button', { name: 'Accept' }).click();
    await expect(ask).toHaveCount(0);
    expect((await cardNexusOffer(url, `bob-${tag}`)).status).toBe('accepted');

    await of('cat').getByRole('button', { name: 'Decline' }).click();
    await ask.getByRole('button', { name: 'Decline' }).click();
    await expect(of('cat')).toHaveCount(0);

    await page.getByRole('combobox', { name: 'Show' }).click();
    await page.getByRole('option', { name: 'Closed offers' }).click();
    await expect(of('bob')).toContainText('The buyer can buy at this price until');
    await expect(of('cat')).toContainText('Declined');
  } finally {
    await page.request.delete(SETTINGS);
    await setCardNexusLines(url, []);
  }
});
