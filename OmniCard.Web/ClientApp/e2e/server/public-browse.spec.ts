import type { Browser, Page } from '@playwright/test';
import { addCardToNewBox } from '../cardFlows';
import { pokemon } from '../catalog';
import { createCustomer, createEvent } from '../eventFlows';
import { openLoaded, unique } from '../helpers';
import { expect, test } from '../fixtures';
import { startMailServer } from '../stubs/smtp';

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
    const credited = await page.request.post(`/api/customers/${id}/credit`, {
      data: { amount: 25, reason: 'Staff words', type: 'TradeInBuylist' },
    });
    expect(credited.ok(), await credited.text()).toBe(true);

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

    // Their store credit and where it came from, without what staff wrote.
    const credit = account.getByRole('region', { name: 'Store credit' });
    await expect(credit.getByText('$25.00', { exact: true })).toBeVisible();
    await credit.getByRole('button', { name: 'Show history' }).click();
    const entry = credit.getByRole('listitem').filter({ hasText: 'Trade-in' });
    await expect(entry).toContainText('+$25.00');
    await expect(entry).toContainText('Balance $25.00');
    await expect(account.getByText('Staff words')).toHaveCount(0);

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
    await view.clock.runFor(122_000);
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

  test('customers sign up for events at the kiosk, and the public page lists them', async ({ page, browser, baseURL }) => {
    await setKiosk(page, { enabled: true, publicBrowsing: true, customerAccounts: true });
    const [paid, full] = [unique('E2E Cup'), unique('E2E Small Cup')];
    const paidId = await createEvent(page, paid, { entryFee: 10, maxSlots: 8, description: 'Bring a <b>deck</b>' });
    const fullId = await createEvent(page, full, { maxSlots: 1, enableWaitlist: true });
    const other = await createCustomer(page, unique('E2E First'));
    await page.request.post(`/api/events/${fullId}/registrations`, { data: { customerId: other.id } });
    const name = unique('E2E Gil');
    const { id, email } = await createCustomer(page, name, 30);
    const pin = await page.request.put(`/api/customers/${id}/kiosk-pin`, { data: { pin: '4821' } });
    expect(pin.ok(), await pin.text()).toBe(true);
    const balance = async () => ((await (await page.request.get(`/api/customers/${id}/credit`)).json()) as { balance: number }).balance;

    const guest = await visitor(browser, baseURL!);
    const view = guest.page;
    // The page keeps its list for half a minute.
    await expect.poll(async () => (await view.request.get('/api/public/browse/events')).text(), { timeout: 45_000, intervals: [1000] }).toContain(full);
    await view.goto('/browse');
    await view.getByRole('tab', { name: 'Events' }).click();
    const listed = view.getByRole('article', { name: paid });
    await expect(listed).toContainText('$10.00');
    await expect(listed).toContainText('8 spots left');
    await expect(listed).toContainText('Bring a <b>deck</b>'); // text, not markup
    await expect(view.getByRole('article', { name: full })).toContainText('Full');
    await expect(listed.getByRole('button')).toHaveCount(0);

    // At the kiosk anyone sees them; a seat takes an account.
    await view.request.post('/api/kiosk/enroll', { data: { login: 'Admin', password: 'admin', deviceName: unique('E2E Device') } });
    await view.goto('/kiosk');
    await view.getByRole('button', { name: 'Events' }).click();
    const events = view.getByRole('dialog', { name: 'Upcoming events' });
    const cup = events.getByRole('article', { name: paid });
    await cup.getByRole('button', { name: 'Sign in to sign up' }).click();
    const signIn = view.getByRole('dialog', { name: 'Sign in to your account' });
    await signIn.getByLabel('Email or phone number').fill(email);
    await signIn.getByLabel('PIN', { exact: true }).fill('4821');
    await signIn.getByRole('button', { name: 'Sign in' }).click();
    await view.getByRole('dialog', { name: `Hi, ${name}` }).getByRole('button', { name: 'Close' }).click();

    // Paying at the counter is picked, and takes no store credit.
    await cup.getByRole('button', { name: 'Sign up' }).click();
    const join = view.getByRole('dialog', { name: paid });
    await expect(join.getByText(`${email[0]}•••@example.com`)).toBeVisible(); // a shared screen: not all of it
    await expect(join.getByText(email)).toHaveCount(0);
    await expect(join.getByLabel('Reserve, pay at the counter')).toBeChecked();
    await join.getByLabel('Player ID (optional)').fill('PKM-7');
    await join.getByRole('button', { name: 'Reserve my spot' }).click();
    await expect(cup.getByRole('alert')).toContainText(/Spot reserved\. Please pay at the counter by /);
    expect(await balance()).toBe(30);
    await cup.getByRole('button', { name: 'Give up my spot' }).click();
    await view.getByRole('dialog', { name: /^Give up your spot/ }).getByRole('button', { name: 'Give up my spot' }).click();

    // Choosing store credit pays at once.
    await cup.getByRole('button', { name: 'Sign up' }).click();
    await expect(join.getByLabel('Player ID (optional)')).toHaveValue('PKM-7');
    await join.getByLabel('Pay $10.00 now with store credit').check();
    await join.getByRole('button', { name: 'Pay $10.00' }).click();
    await expect(cup.getByRole('alert')).toContainText("You're signed up.");
    expect(await balance()).toBe(20);

    const small = events.getByRole('article', { name: full });
    await small.getByRole('button', { name: 'Join Waitlist' }).click();
    await view.getByRole('dialog', { name: full }).getByRole('button', { name: 'Join Waitlist' }).click();
    await expect(small.getByRole('alert')).toContainText("You're number 1 on the waitlist.");

    // Signed out, their places go with them.
    await events.getByRole('button', { name: 'Sign out' }).click();
    await expect(events.getByText(/You're number/)).toHaveCount(0);
    const roster = await (await page.request.get(`/api/events/${paidId}`)).text();
    expect(roster).toContain('"source":"Kiosk"');
    expect(guest.violations).toEqual([]);
    await guest.context.close();
  });

  test('a new customer makes their own account at the kiosk, without staff', async ({ page, browser, baseURL }) => {
    await setKiosk(page, { enabled: true, customerAccounts: true, allowSignUp: true });
    const name = unique('E2E Newcomer');
    const email = `${name.replace(/\W+/g, '-').toLowerCase()}@example.com`;
    const guest = await visitor(browser, baseURL!);
    const view = guest.page;
    await view.clock.install();
    await view.request.post('/api/kiosk/enroll', { data: { login: 'Admin', password: 'admin', deviceName: unique('E2E Device') } });
    await view.goto('/kiosk');

    const signUp = view.getByRole('dialog', { name: 'Create your account' });
    const newHere = view.getByRole('button', { name: 'New here? Create an account' });
    const create = signUp.getByRole('button', { name: 'Create account' });
    const fill = async (withEmail: string) => {
      await signUp.getByLabel('Your full name').fill(name);
      await signUp.getByLabel('Email address').fill(withEmail);
      await signUp.getByLabel('Choose a PIN').fill('8306');
      await signUp.getByLabel('PIN again').fill('8306');
    };

    // Left half filled in, it closes and forgets what was typed.
    await newHere.click();
    await fill(email);
    await view.clock.runFor(95_000);
    await expect(signUp).toHaveCount(0);

    // From the sign-in screen too. The PINs must agree.
    await view.getByRole('button', { name: 'Sign in' }).click();
    await view.getByRole('dialog', { name: 'Sign in to your account' }).getByRole('button', { name: 'New here? Create an account' }).click();
    await expect(signUp.getByLabel('Your full name')).toHaveValue('');
    await fill(email);
    await signUp.getByLabel('PIN again').fill('8307');
    await expect(create).toBeDisabled();
    await signUp.getByLabel('PIN again').fill('8306');
    await create.click();
    const account = view.getByRole('dialog', { name: `Hi, ${name}` });
    await expect(account).toBeVisible();
    await account.getByRole('button', { name: 'Sign out' }).click();
    await expect(account).toHaveCount(0);

    // Staff have the customer; the same email can't be used again.
    const customers = (await (await page.request.get('/api/customers')).json()) as { name: string; email: string }[];
    expect(customers.filter((c) => c.email === email).map((c) => c.name)).toEqual([name]);
    await newHere.click();
    await fill(email.toUpperCase());
    await create.click();
    await expect(signUp.getByText(/is already on file/)).toBeVisible();
    await signUp.getByRole('button', { name: 'Cancel' }).click();

    // An admin turns it off: signing in stays.
    await openLoaded(page, '/app/settings/kiosk', '/api/kiosk-settings');
    const main = page.getByRole('main');
    await main.getByLabel('New customers can create their own account').uncheck();
    await main.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(main.getByText('Kiosk settings saved.')).toBeVisible();
    await view.reload();
    await expect(view.getByRole('button', { name: 'Sign in' })).toBeVisible();
    await expect(newHere).toHaveCount(0);

    expect(guest.violations).toEqual([]);
    await guest.context.close();
  });

  test('a customer already on file sets their PIN with a code sent to their email', async ({ page, browser, baseURL }) => {
    await setKiosk(page, { enabled: true, customerAccounts: true, allowSignUp: true });
    const name = unique('E2E Regular');
    const email = `${name.replace(/\W+/g, '-').toLowerCase()}@example.com`;
    const made = await page.request.post('/api/customers', { data: { name, email } });
    expect(made.ok(), await made.text()).toBe(true);
    const guest = await visitor(browser, baseURL!);
    const view = guest.page;
    await view.request.post('/api/kiosk/enroll', { data: { login: 'Admin', password: 'admin', deviceName: unique('E2E Device') } });
    const mail = await startMailServer();
    try {
      // Without a mail server the kiosk sends them to the counter.
      await view.goto('/kiosk');
      const signIn = view.getByRole('dialog', { name: 'Sign in to your account' });
      await view.getByRole('button', { name: 'Sign in' }).click();
      await expect(signIn.getByText(/Ask at the counter\.$/)).toBeVisible();
      await expect(signIn.getByRole('button', { name: 'No PIN yet, or forgot it?' })).toHaveCount(0);

      // An admin sets one up and tests it.
      await openLoaded(page, '/app/settings/kiosk', '/api/email-settings');
      const main = page.getByRole('main');
      await main.getByLabel('Mail server (SMTP)').fill('127.0.0.1');
      await main.getByLabel('Port').fill(String(mail.port));
      await main.getByLabel('Encrypted connection (STARTTLS)').uncheck();
      await main.getByLabel('Send from (email address)').fill('shop@example.com');
      await main.getByLabel('Store name').fill('E2E Shop');
      await main.getByRole('button', { name: 'Save email settings' }).click();
      await expect(main.getByText('Email settings saved.')).toBeVisible();
      await main.getByLabel('Send a test to').fill('owner@example.com');
      await main.getByRole('button', { name: 'Send test' }).click();
      await expect(main.getByText('The mail server accepted the test message. Check that it arrived.')).toBeVisible();
      expect(mail.messages.map((m) => m.to)).toEqual(['owner@example.com']);

      // They try to sign up, are told they're on file, and get a code instead.
      await view.reload();
      await view.getByRole('button', { name: 'New here? Create an account' }).click();
      const signUp = view.getByRole('dialog', { name: 'Create your account' });
      await signUp.getByLabel('Your full name').fill(name);
      await signUp.getByLabel('Email address').fill(email);
      await signUp.getByLabel('Choose a PIN').fill('8306');
      await signUp.getByLabel('PIN again').fill('8306');
      await signUp.getByRole('button', { name: 'Create account' }).click();
      await signUp.getByRole('button', { name: 'Set your PIN' }).click();
      const setPin = view.getByRole('dialog', { name: 'Set your PIN' });
      await expect(setPin.getByLabel('Email address')).toHaveValue(email);
      await setPin.getByRole('button', { name: 'Send code' }).click();
      await expect(setPin.getByText(/^If that address is on file, a code is on its way\./)).toBeVisible();
      await expect.poll(() => mail.messages.length).toBe(2);
      expect(mail.messages[1].to).toBe(email);
      const code = /^\d{6}(?=\r?$)/m.exec(mail.messages[1].text)![0];

      await setPin.getByLabel('Code from the email').fill(code === '000000' ? '000001' : '000000');
      await setPin.getByLabel('New PIN', { exact: true }).fill('8306');
      await setPin.getByLabel('New PIN again').fill('8306');
      await setPin.getByRole('button', { name: 'Set PIN' }).click();
      await expect(setPin.getByText(/^That code is wrong or no longer works\./)).toBeVisible();
      await setPin.getByLabel('Code from the email').fill(code);
      await setPin.getByRole('button', { name: 'Set PIN' }).click();
      const account = view.getByRole('dialog', { name: `Hi, ${name}` });
      await expect(account).toBeVisible();
      await account.getByRole('button', { name: 'Sign out' }).click();

      // An address that isn't on file looks the same on screen, and gets nothing.
      await view.getByRole('button', { name: 'Sign in' }).click();
      await signIn.getByRole('button', { name: 'No PIN yet, or forgot it?' }).click();
      await setPin.getByLabel('Email address').fill(`nobody-${email}`);
      await setPin.getByRole('button', { name: 'Send code' }).click();
      await expect(setPin.getByText(/^If that address is on file, a code is on its way\./)).toBeVisible();
      expect(mail.messages).toHaveLength(2);
      expect(guest.violations).toEqual([]);
    } finally {
      await page.request.put('/api/email-settings', { data: { host: null, port: 587, useTls: true, password: '' } });
      await mail.close();
      await guest.context.close();
    }
  });

  test.afterAll(async ({ browser }) => {
    // Leave the page off, as it was.
    const page = await browser.newPage();
    await setKiosk(page, { publicBrowsing: false, publicTitle: null, publicMessage: null, locationIds: [], showSlabs: false, customerAccounts: true, allowSignUp: true });
    await page.close();
  });
});
