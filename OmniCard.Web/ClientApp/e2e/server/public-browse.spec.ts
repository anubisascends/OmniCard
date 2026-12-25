import type { Browser, Page } from '@playwright/test';
import { addCardToNewBox } from '../cardFlows';
import { pokemon } from '../catalog';
import { openLoaded, unique } from '../helpers';
import { expect, test } from '../fixtures';

/**
 * The public browsing page (/browse) as a visitor without an account sees it, and the kiosk with its customer accounts.
 * The kiosk settings are one per server, so these run one after another and nothing else in the suite changes them.
 */
test.describe.configure({ mode: 'serial' });

/** The server's first card list compiles its queries, while the scan specs may be using every core. */
const firstLoad = { timeout: 30_000 };

const signedOut = { storageState: { cookies: [], origins: [] } };

async function setKiosk(page: Page, patch: Record<string, unknown>) {
  const current = await (await page.request.get('/api/kiosk-settings')).json();
  const res = await page.request.put('/api/kiosk-settings', { data: { ...current, ...patch } });
  expect(res.ok(), `PUT /api/kiosk-settings: ${res.status()}`).toBe(true);
}

/** A page of its own without the admin's session, off the internet like every other test page. */
async function visitor(browser: Browser, baseURL: string) {
  const context = await browser.newContext({ ...signedOut, baseURL });
  await context.route(
    (url) => url.protocol.startsWith('http') && url.origin !== new URL(baseURL).origin,
    (route) => route.abort('blockedbyclient'),
  );
  const page = await context.newPage();
  const violations: string[] = [];
  page.on('console', (m) => /Content.Security.Policy/i.test(m.text()) && violations.push(m.text()));
  page.on('pageerror', (e) => violations.push(e.message));
  return { page, context, violations };
}

test.describe('public browsing page', () => {
  test.slow(); // long flows with a cold first load (see firstLoad)

  test('is unavailable until it is turned on', async ({ page, browser, baseURL }) => {
    await setKiosk(page, { publicBrowsing: false });
    const guest = await visitor(browser, baseURL!);
    await guest.page.goto('/browse');
    await expect(guest.page.getByRole('heading', { name: 'Public catalog is currently unavailable' })).toBeVisible();
    expect((await guest.page.request.get('/api/public/browse/info')).status()).toBe(404);
    await guest.context.close();
  });

  test('an admin turns it on, and a visitor browses the kiosk locations read-only', async ({ page, browser, baseURL }) => {
    const box = unique('E2E Public');
    const shown = await addCardToNewBox(page, box, pokemon.bulbasaur, 'Bulbasaur', 2);
    await addCardToNewBox(page, unique('E2E Private'), pokemon.junglePikachu, 'Pikachu', 1);
    await setKiosk(page, { locationIds: [shown], showPrices: true });

    // Administration ▸ Kiosk.
    const title = unique('E2E Shop');
    await openLoaded(page, '/app/settings/kiosk', '/api/kiosk-settings');
    const main = page.getByRole('main');
    await main.getByRole('switch', { name: 'Enable public browsing' }).or(main.getByLabel('Enable public browsing')).first().check();
    await main.getByLabel('Public page title').fill(title);
    await main.getByLabel('Public page message').fill('Open every day <b>until 8</b>');
    await main.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(main.getByText('Kiosk settings saved.')).toBeVisible();
    await expect(main.getByRole('link', { name: /\/browse$/ })).toHaveAttribute('href', '/browse');

    const guest = await visitor(browser, baseURL!);
    const view = guest.page;
    const shell = await view.goto('/app/browse'); // the other address redirects
    expect(new URL(view.url()).pathname).toBe('/browse');
    expect(shell!.headers()['content-security-policy']).toContain("script-src 'self'");
    await expect(view.getByRole('heading', { name: title })).toBeVisible();
    await expect(view.getByText('Open every day <b>until 8</b>')).toBeVisible(); // text, not markup

    // The kiosk location's card and only that; no staff menu, no name, nothing to reserve with.
    const card = view.getByRole('button').filter({ hasText: pokemon.bulbasaur.name });
    await expect(card).toContainText('2 available', firstLoad);
    await expect(card).toContainText('$0.20');
    await expect(view.getByText('1 card', { exact: true })).toBeVisible();
    await expect(view.getByText(pokemon.junglePikachu.name, { exact: true })).toHaveCount(0);
    await expect(view.getByText(box)).toHaveCount(0);
    await expect(view.getByRole('navigation')).toHaveCount(0);
    const reserving = view.getByRole('button', { name: /^(Add|Add to my list|My list|Send to counter|Reserve|Hold)$/ });
    await expect(reserving).toHaveCount(0);

    await card.click();
    const details = view.getByRole('dialog', { name: pokemon.bulbasaur.name });
    await expect(details.getByText(`${pokemon.sets.mew.name} (${pokemon.sets.mew.code})`)).toBeVisible();
    await expect(reserving).toHaveCount(0);
    await details.getByRole('button', { name: 'Close' }).click();

    // Search and filters.
    const search = view.getByRole('textbox', { name: 'Search by card name or set' });
    await search.fill("' OR 1=1 --");
    await expect(view.getByText('No cards found. Try a different search.')).toBeVisible();
    await search.fill('bulba');
    await expect(card).toBeVisible();
    await view.getByLabel('Min price').fill('5');
    await expect(card).toHaveCount(0);
    await view.getByLabel('Min price').fill('');
    await expect(card).toBeVisible();
    await view.getByRole('combobox', { name: 'Set' }).click();
    await view.getByRole('option', { name: new RegExp(pokemon.sets.mew.code) }).click();
    await expect(card).toBeVisible();

    expect(guest.violations).toEqual([]);
    expect(await guest.context.cookies()).toEqual([]);

    // The API behind it: no writes, and everything else still wants a sign-in.
    const { request } = view;
    expect((await request.post('/api/public/browse/cards')).status()).toBe(405);
    expect((await request.post('/api/kiosk/session/holds', { data: { key: 'x', quantity: 1 } })).status()).toBe(401);
    for (const path of ['/api/collection', '/api/orders', '/api/kiosk-settings', '/api/customers'])
      expect((await request.get(path)).status(), path).toBe(401);
    await guest.context.close();
  });

  test('the kiosk offers the same filters, with its Add buttons', async ({ page, browser, baseURL }) => {
    const shown = await addCardToNewBox(page, unique('E2E Kiosk'), pokemon.bulbasaur, 'Bulbasaur', 1);
    await setKiosk(page, { locationIds: [shown], enabled: true });
    const guest = await visitor(browser, baseURL!);
    const view = guest.page;
    await view.request.post('/api/kiosk/enroll', { data: { login: 'Admin', password: 'admin', deviceName: unique('E2E Device') } });
    await view.goto('/kiosk');
    await view.getByLabel('Your name').fill(unique('Ada'));
    await view.getByRole('button', { name: 'Start browsing' }).click();

    const card = view.getByRole('button').filter({ hasText: pokemon.bulbasaur.name });
    await expect(card).toBeVisible(firstLoad);
    await view.getByLabel('Min price').fill('5');
    await expect(card).toHaveCount(0);
    await view.getByLabel('Min price').fill('');
    await view.getByRole('button', { name: 'Add', exact: true }).click();
    await expect(view.getByText('1 in your list')).toBeVisible();
    await card.click();
    await view.getByRole('dialog').getByRole('button', { name: 'Remove one' }).click();
    await expect(view.getByRole('dialog').getByRole('button', { name: 'Remove one' })).toHaveCount(0);
    expect(guest.violations).toEqual([]);
    await guest.context.close();
  });

  test('graded cards are a list of their own once an admin shows them', async ({ page, browser, baseURL }) => {
    const { name } = pokemon.bulbasaur;
    const box = unique('E2E Graded Shelf');
    const shown = await addCardToNewBox(page, box, pokemon.bulbasaur, 'Bulbasaur', 1);
    const cert = `777${String(Date.now() % 100_000).padStart(5, '0')}`;
    const slab = await page.request.post('/api/slabs', {
      data: { containerId: shown, game: pokemon.game, name: 'Venusaur', company: 'CGC', certNumber: cert, grade: '9.5' },
    });
    expect(slab.ok(), `POST /api/slabs: ${slab.status()}`).toBe(true);
    await setKiosk(page, { locationIds: [shown], showPrices: true, publicBrowsing: true, enabled: true, showSlabs: false });

    const guest = await visitor(browser, baseURL!);
    const view = guest.page;
    await view.goto('/browse');
    const card = view.getByRole('button').filter({ hasText: name });
    await expect(card).toBeVisible(firstLoad);
    await expect(view.getByRole('button', { name: 'Graded cards' })).toHaveCount(0);

    await openLoaded(page, '/app/settings/kiosk', '/api/kiosk-settings');
    const main = page.getByRole('main');
    await main.getByLabel('Show graded cards (slabs)').check();
    await main.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(main.getByText('Kiosk settings saved.')).toBeVisible();

    await view.reload();
    await expect(card).toBeVisible(firstLoad);
    await expect(view.getByText('Venusaur')).toHaveCount(0); // raw cards only
    await view.getByRole('button', { name: 'Graded cards' }).click();
    const row = view.getByRole('list', { name: 'Graded cards' }).getByRole('listitem');
    await expect(row).toHaveCount(1);
    await expect(row).toContainText('Venusaur');
    await expect(row).toContainText('CGC 9.5');
    await expect(row).toContainText('Ask for price');
    await expect(view.getByText(cert)).toHaveCount(0);
    await view.getByRole('combobox', { name: 'Grade' }).click();
    await view.getByRole('option', { name: 'CGC 9.5' }).click();
    await expect(row).toHaveCount(1);

    // The kiosk has the same list, with Add; staff get the certificate to pull the right slab.
    const customer = unique('Grace');
    await view.request.post('/api/kiosk/enroll', { data: { login: 'Admin', password: 'admin', deviceName: unique('E2E Device') } });
    await view.goto('/kiosk');
    await view.getByLabel('Your name').fill(customer);
    await view.getByRole('button', { name: 'Start browsing' }).click();
    await view.getByRole('button', { name: 'Graded cards' }).click();
    await row.getByRole('button', { name: 'Add', exact: true }).click();
    await expect(row.getByRole('button', { name: 'In your list' })).toBeDisabled();
    await view.request.post('/api/kiosk/session/submit');
    const queue = await (await page.request.get('/api/kiosk-queue')).text();
    expect(queue).toContain(`Venusaur (CGC 9.5 #${cert})`);
    expect(guest.violations).toEqual([]);
    await guest.context.close();
  });

  test('a customer signs in at the kiosk with a PIN from staff, and keeps their account and buy list', async ({ page, browser, baseURL }) => {
    const shown = await addCardToNewBox(page, unique('E2E Account Shelf'), pokemon.bulbasaur, 'Bulbasaur', 1);
    await setKiosk(page, { locationIds: [shown], enabled: true, customerAccounts: true, allowAddressEdit: true });
    const name = unique('Ivy');
    const email = `${name.replace(/\W/g, '').toLowerCase()}@example.com`;
    const made = await page.request.post('/api/customers', { data: { name, email } });
    expect(made.ok(), await made.text()).toBe(true);
    const { id } = (await made.json()) as { id: number };

    // Sales ▸ Customers: staff give them a PIN, shown once.
    await openLoaded(page, '/app/sales/customers', '/api/customers');
    const row = page.getByRole('row').filter({ hasText: name });
    await row.getByRole('button', { name: 'Kiosk PIN: not set' }).click();
    const pinDialog = page.getByRole('dialog', { name: `Kiosk PIN — ${name}` });
    await pinDialog.getByRole('button', { name: 'Set PIN' }).click();
    const pin = (await pinDialog.getByTestId('kiosk-pin').textContent())!.trim();
    expect(pin).toMatch(/^\d{6}$/);
    await pinDialog.getByRole('button', { name: 'Done' }).click();
    await expect(row.getByRole('button', { name: 'Kiosk PIN: set' })).toBeVisible();

    const guest = await visitor(browser, baseURL!);
    const view = guest.page;
    await view.clock.install();
    await view.request.post('/api/kiosk/enroll', { data: { login: 'Admin', password: 'admin', deviceName: unique('E2E Device') } });
    await view.goto('/kiosk');

    // A wrong PIN and an unknown login say the same.
    const signIn = view.getByRole('dialog', { name: 'Sign in to your account' });
    const signInAs = async (login: string, withPin: string) => {
      await signIn.getByLabel('Email or phone number').fill(login);
      await signIn.getByLabel('PIN', { exact: true }).fill(withPin);
      await signIn.getByRole('button', { name: 'Sign in' }).click();
    };
    await view.getByRole('button', { name: 'Sign in' }).click();
    for (const login of [email, `nobody-${email}`]) {
      await signInAs(login, '1357');
      await expect(signIn.getByText(/^Invalid credentials or PIN\./)).toBeVisible();
      await expect(signIn.getByLabel('PIN', { exact: true })).toHaveValue('');
    }
    await signInAs(email, pin);
    const account = view.getByRole('dialog', { name: `Hi, ${name}` });
    await expect(account.getByText('No address on file')).toBeVisible();

    // The address.
    await account.getByRole('button', { name: 'Edit address' }).click();
    const address = view.getByRole('dialog', { name: 'Edit address' });
    await address.getByLabel('Address line 1').fill('12 Fern Way');
    await address.getByLabel('City').fill('Pallet');
    await address.getByRole('button', { name: 'Save' }).click();
    await expect(account.getByText('12 Fern Way')).toBeVisible();

    // The buy list: a card from the catalog, changed, then one on show. The low price keeps other specs' cards from
    // being held for this customer.
    await account.getByRole('tab', { name: 'My buy list' }).click();
    await account.getByLabel('Card name or number').fill('Charizard');
    await account.getByRole('button').filter({ hasText: pokemon.charizardEx.name }).click();
    const want = view.getByRole('dialog', { name: pokemon.charizardEx.name });
    await want.getByRole('button', { name: 'One more' }).click();
    await want.getByLabel('Highest price (optional)').fill('0.01');
    await want.getByLabel('Note for the store (optional)').fill('A gift');
    await want.getByRole('button', { name: 'Add to my buy list' }).click();
    const wanted = account.getByRole('listitem').filter({ hasText: pokemon.charizardEx.name });
    await expect(wanted).toContainText('Looking for it');
    await expect(wanted).toContainText('0 of 2 received');
    await wanted.getByRole('button', { name: `Edit ${pokemon.charizardEx.name}` }).click();
    await want.getByRole('button', { name: 'One more' }).click();
    await want.getByRole('button', { name: 'Save' }).click();
    await expect(wanted).toContainText('0 of 3 received');
    await account.getByRole('button', { name: 'Close' }).click();

    // Signed in, their name is filled in; browsing, a card on show goes on the same list.
    await expect(view.getByLabel('Your name')).toHaveValue(name);
    await view.getByRole('button', { name: 'Start browsing' }).click();
    await view.getByRole('button').filter({ hasText: pokemon.bulbasaur.name }).click();
    await view.getByRole('dialog').getByRole('button', { name: 'Add to my buy list' }).click();
    const shownWant = view.getByRole('dialog').filter({ hasText: 'Highest price' });
    await shownWant.getByLabel('Highest price (optional)').fill('0.01');
    await shownWant.getByRole('button', { name: 'Add to my buy list' }).click();
    await expect(view.getByText(`${pokemon.bulbasaur.name} is on your buy list.`)).toBeVisible();

    // Staff see who added it and what they wrote; the kiosk's session opens nothing of theirs.
    const listed = await (await page.request.get(`/api/customers/${id}/buy-list`)).text();
    expect(listed).toContain('A gift');
    expect(listed).toContain('"addedAtKiosk":true');
    expect((await view.request.get(`/api/customers/${id}`)).status()).toBe(401);
    const own = await view.request.get('/api/kiosk/account');
    expect(own.headers()['cache-control']).toContain('no-store');

    // Left alone it asks, stays when tapped, and signs out by itself the next time, leaving nothing behind.
    await view.getByRole('dialog').getByRole('button', { name: 'Close' }).click();
    const idle = view.getByRole('dialog', { name: 'Still there?' });
    await view.clock.runFor(107_000);
    await idle.getByRole('button', { name: 'Tap to stay signed in' }).click();
    await expect(idle).toHaveCount(0);
    await expect(view.getByRole('button', { name: 'My account' })).toBeVisible();
    await view.clock.runFor(125_000);
    await expect(view.getByText("You've been signed out.")).toBeVisible();
    await expect(view.getByRole('button', { name: 'Sign in' })).toBeVisible();
    await expect.poll(async () => (await view.request.get('/api/kiosk/account')).status()).toBe(401);

    // Sign Out by hand.
    await view.getByRole('button', { name: 'Sign in' }).click();
    await signInAs(email, pin);
    await account.getByRole('tab', { name: 'My buy list' }).click();
    await account.getByRole('button', { name: `Remove ${pokemon.bulbasaur.name}` }).click();
    await view.getByRole('dialog').last().getByRole('button', { name: 'Remove', exact: true }).click();
    await expect(account.getByRole('listitem')).toHaveCount(1);
    await account.getByRole('button', { name: 'Sign out' }).click();
    await expect(view.getByText('12 Fern Way')).toHaveCount(0);
    await expect(view.getByRole('button', { name: 'My account' })).toHaveCount(0);

    // An admin turns accounts off: the button goes.
    await openLoaded(page, '/app/settings/kiosk', '/api/kiosk-settings');
    const main = page.getByRole('main');
    await main.getByLabel('Enable customer account access').uncheck();
    await main.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(main.getByText('Kiosk settings saved.')).toBeVisible();
    await view.reload();
    await expect(view.getByRole('button', { name: 'My list' })).toBeVisible();
    await expect(view.getByRole('button', { name: 'Sign in' })).toHaveCount(0);

    expect(guest.violations).toEqual([]);
    await guest.context.close();
  });

  test.afterAll(async ({ browser }) => {
    // Leave the page off, as it was.
    const page = await browser.newPage();
    await setKiosk(page, { publicBrowsing: false, publicTitle: null, publicMessage: null, locationIds: [], showSlabs: false, customerAccounts: true });
    await page.close();
  });
});
