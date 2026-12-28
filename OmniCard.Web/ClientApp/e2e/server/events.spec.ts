import fs from 'node:fs/promises';
import type { Page } from '@playwright/test';
import { tcgcsvStub } from '../env';
import { createCustomer, createEvent } from '../eventFlows';
import { expect, test } from '../fixtures';
import { openLoaded, sideNav, unique } from '../helpers';
import { googleCalendar, refuseWord } from '../stubs/google';

/** Sales ▸ Events for staff. Customers' own sign-ups are in public-browse.spec.ts, with the kiosk. */
const rowOf = (page: Page, name: string) => page.getByRole('region', { name: 'Players' }).getByRole('row').filter({ hasText: name });

async function signUp(page: Page, name: string, playerId?: string) {
  await page.getByRole('button', { name: 'Sign up a customer' }).click();
  const dialog = page.getByRole('dialog', { name: 'Sign up a customer' });
  await dialog.getByRole('combobox', { name: 'Customer' }).fill(name);
  await page.getByRole('option').filter({ hasText: name }).click();
  if (playerId) await dialog.getByLabel('Player ID (optional)').fill(playerId);
  await dialog.getByRole('button', { name: 'Sign up', exact: true }).click();
  await expect(dialog).toHaveCount(0);
}

test.describe('store events', () => {
  test('staff publish a weekly event, change one date and cancel the rest', async ({ page }) => {
    const title = unique('E2E Weekly');
    await page.goto('/app/');
    await sideNav(page).getByRole('button', { name: 'Sales' }).click();
    await sideNav(page).getByRole('link', { name: 'Events', exact: true }).click();
    await expect(page).toHaveURL(/\/app\/events$/);
    await expect(page.getByRole('heading', { level: 1, name: 'Events' })).toBeVisible();

    await page.getByRole('button', { name: 'New event' }).click();
    const editor = page.getByRole('dialog', { name: 'New event' });
    await editor.getByRole('button', { name: 'Publish' }).click();
    await expect(editor.getByText('Give the event a title.')).toBeVisible();
    await editor.getByLabel('Title').fill(title);
    await editor.getByLabel('No limit on players').uncheck();
    await editor.getByLabel('Most players').fill('8');
    await editor.getByRole('combobox', { name: 'Repeat' }).click();
    await page.getByRole('option', { name: 'Every week', exact: true }).click();
    await editor.getByRole('textbox', { name: 'Dates' }).fill('3');
    await editor.getByRole('button', { name: 'Publish' }).click();
    await expect(page.getByText('3 dates added.')).toBeVisible();

    await page.getByLabel('Find an event').fill(title);
    const rows = page.getByRole('row').filter({ hasText: title });
    await expect(rows).toHaveCount(3);
    await expect(rows.first()).toContainText('0 of 8');
    await expect(rows.first()).toContainText('Free');
    await rows.nth(1).getByRole('link', { name: title }).click();

    // The second date and the one after it.
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    const edit = page.getByRole('dialog', { name: 'Edit event' });
    await edit.getByLabel('Title').fill(`${title} Modern`);
    await edit.getByLabel('Also change the later date of this series').check();
    await edit.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: `${title} Modern` })).toBeVisible();
    await page.getByRole('button', { name: 'Cancel event' }).click();
    const cancel = page.getByRole('dialog', { name: 'Cancel event' });
    await cancel.getByLabel('Also the later date of this series').check();
    await cancel.getByRole('button', { name: 'Cancel event' }).click();
    await expect(page.getByText('Cancelled', { exact: true })).toBeVisible();

    await page.getByRole('link', { name: 'All events' }).click();
    await page.getByLabel('Find an event').fill(title);
    await expect(rows).toHaveCount(1);
    await expect(rows.first()).not.toContainText('Modern');
  });

  test('a seat is paid at the counter, checked in, and the waitlist moves up', async ({ page }) => {
    const [ann, bob, cy] = [unique('E2E Ann'), unique('E2E Bob'), unique('E2E Cy')];
    for (const name of [ann, bob, cy]) await createCustomer(page, name);
    const title = unique('E2E Paid');
    const id = await createEvent(page, title, { maxSlots: 2, entryFee: 15, enableWaitlist: true });
    await page.goto(`/app/events/${id}`);
    await signUp(page, ann, 'P-100');
    await signUp(page, bob);
    await signUp(page, cy);
    await expect(rowOf(page, ann)).toContainText('Seat reserved');
    await expect(rowOf(page, ann)).toContainText('P-100');
    await expect(rowOf(page, ann)).toContainText(/Pay by /);
    await expect(rowOf(page, cy)).toContainText('Waitlist #1');

    // Bob drops out: Cy gets the seat.
    await rowOf(page, bob).getByRole('button', { name: 'Remove from event' }).click();
    await page.getByRole('dialog', { name: `Remove ${bob}` }).getByRole('button', { name: 'Remove', exact: true }).click();
    await expect(rowOf(page, cy)).toContainText('Seat reserved');
    await expect(rowOf(page, bob)).toHaveCount(0);

    // Ann pays: her ticket opens at the counter with the entry on it, one seat, no quantity to change.
    await rowOf(page, ann).getByRole('link', { name: 'Take payment' }).click();
    await expect(page).toHaveURL(/\/app\/counter$/);
    await expect(page.getByText(/^Event entry/)).toBeVisible();
    await expect(page.getByRole('combobox', { name: 'Customer' })).toHaveValue(ann);
    await expect(page.getByLabel('Qty')).toHaveCount(0);
    const roster = async () => {
      const detail = (await (await page.request.get(`/api/events/${id}`)).json()) as {
        registrations: { customerName: string; status: string; paymentStatus: string; orderId: number }[];
      };
      return detail.registrations.find((r) => r.customerName === ann)!;
    };
    const paid = await page.request.post(`/api/counter/carts/${(await roster()).orderId}/complete`, {
      data: { expectedTotal: 15, paidBefore: 0, payments: [{ tender: 'Cash', amount: 15 }] },
    });
    expect(paid.ok(), await paid.text()).toBe(true);
    expect(await roster()).toMatchObject({ status: 'Registered', paymentStatus: 'Paid' });

    await page.goto(`/app/events/${id}`);
    await rowOf(page, ann).getByRole('button', { name: 'Check in' }).click();
    await expect(rowOf(page, ann)).toContainText('Checked in');
    await page.getByRole('combobox', { name: 'Show' }).click();
    await page.getByRole('option', { name: 'Not Checked In' }).click();
    await expect(rowOf(page, ann)).toHaveCount(0);
    await expect(rowOf(page, cy)).toBeVisible();
    await expect(page.getByRole('button', { name: 'Release Unchecked-In Spots' })).toBeDisabled();

    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: 'Download CSV' }).click();
    const csv = await fs.readFile(await (await download).path(), 'utf8');
    expect(csv).toContain('Customer Name,Email,Game Player ID,Payment Status,Check-In Status');
    expect(csv).toMatch(new RegExp(`${ann},[^,]+,P-100,Paid,Checked In`));
    await page.getByRole('button', { name: 'Copy roster' }).click();
    await expect(page.getByText('Roster copied.')).toBeVisible();
  });

  test('unclaimed seats are released after check-in, and winners get store credit', async ({ page }) => {
    const [dee, eve] = [unique('E2E Dee'), unique('E2E Eve')];
    const winner = await createCustomer(page, dee);
    await createCustomer(page, eve);
    // Starts in an hour and check-in closed two hours before that: staff still sign up by hand.
    const id = await createEvent(page, unique('E2E Tonight'), { checkInCutoffMinutes: 120, maxSlots: 4 }, 1 / 24);
    await page.goto(`/app/events/${id}`);
    await signUp(page, dee);
    await signUp(page, eve);
    await rowOf(page, dee).getByRole('button', { name: 'Check in' }).click();
    await expect(rowOf(page, dee)).toContainText('Checked in');
    page.once('dialog', (d) => void d.accept());
    await page.getByRole('button', { name: 'Release Unchecked-In Spots' }).click();
    await expect(page.getByText('1 seat released.')).toBeVisible();
    await expect(rowOf(page, eve)).toHaveCount(0);

    await page.getByRole('button', { name: 'Start event' }).click();
    await page.getByRole('button', { name: 'Complete event' }).click();
    await page.getByRole('dialog', { name: 'Complete event' }).getByRole('button', { name: 'Complete event' }).click();
    await page.getByRole('button', { name: 'Give prizes' }).click();
    const prizes = page.getByRole('dialog', { name: 'Store credit prizes' });
    await prizes.getByLabel(`Prize for ${dee}`).fill('12.50');
    await prizes.getByRole('button', { name: 'Give $12.50' }).click();
    await expect(page.getByText('1 prize added to store credit.')).toBeVisible();
    await expect(rowOf(page, dee)).toContainText('Prize $12.50');
    const credit = await (await page.request.get(`/api/customers/${winner.id}/credit`)).text();
    expect(credit).toContain('EventPrize');
    expect(credit).toContain('12.5');
  });

  test('starting an event offers to hand out its kits', async ({ page }) => {
    const kit = unique('E2E Prerelease kit');
    const product = (await (await page.request.post('/api/inventory/products', { data: { name: kit, game: 'Pokemon', category: 'Box' } })).json()) as { id: number };
    const lot = await page.request.post(`/api/inventory/products/${product.id}/lots`, { data: { quantity: 3, unitCost: 20 } });
    expect(lot.ok(), await lot.text()).toBe(true);
    const fay = unique('E2E Fay');
    await createCustomer(page, fay);
    const title = unique('E2E Prerelease');
    const source = await createEvent(page, title);

    // Duplicated in the editor, where the kit is picked.
    await page.goto(`/app/events/${source}`);
    await page.getByRole('button', { name: 'Duplicate' }).click();
    const editor = page.getByRole('dialog', { name: 'Duplicate event' });
    await expect(editor.getByLabel('Title')).toHaveValue(title);
    await editor.getByRole('combobox', { name: 'Kit for each player' }).fill(kit);
    await page.getByRole('option', { name: kit }).click();
    await editor.getByRole('button', { name: 'Publish' }).click();
    await expect(editor).toHaveCount(0);
    await expect(page.getByText(`Kit: ${kit} (3 in stock)`)).toBeVisible();

    await signUp(page, fay);
    await rowOf(page, fay).getByRole('button', { name: 'Check in' }).click();
    await expect(rowOf(page, fay)).toContainText('Checked in');
    await page.getByRole('button', { name: 'Start event' }).click();
    const kits = page.getByRole('dialog', { name: 'Hand out kits' });
    await kits.getByRole('button', { name: 'Hand out' }).click();
    await expect(page.getByText('1 kit taken out of inventory.')).toBeVisible();
    await expect(rowOf(page, fay)).toContainText('Has a kit');
    await expect(page.getByText(`Kit: ${kit} (2 in stock)`)).toBeVisible();
  });

  test('an admin connects Google Calendar, and events follow; a refused one can be retried', async ({ page, context, request }) => {
    await openLoaded(page, '/app/settings/google-calendar', '/api/google-calendar');
    const main = page.getByRole('main');
    await expect(main.getByText('Not connected')).toBeVisible();
    await main.getByLabel('Client ID').fill('e2e-client');
    await main.getByLabel('Client secret').fill('e2e-secret');
    await main.getByRole('button', { name: 'Save client' }).click();
    await expect(main.getByText('A secret is saved. Leave empty to keep it.')).toBeVisible();
    // Google's sign-in page, saying yes at once.
    await context.route('https://accounts.google.com/**', (route) => {
      const asked = new URL(route.request().url()).searchParams;
      const back = `${asked.get('redirect_uri')}?${new URLSearchParams({ code: 'yes', state: asked.get('state')! })}`;
      return route.fulfill({ contentType: 'text/html', body: `<script>location.replace(${JSON.stringify(back)})</script>` });
    });
    await main.getByRole('button', { name: 'Connect Google Calendar' }).click();
    await expect(page).toHaveURL(/google-calendar\?google=connected$/);
    await main.getByRole('combobox', { name: 'Calendar' }).click();
    await page.getByRole('option', { name: googleCalendar.name }).click();
    await expect(main.getByText('Upcoming events move along when you pick another one.')).toBeVisible();
    expect(await (await page.request.get('/api/google-calendar')).text()).not.toContain('e2e-secret');

    const written = async () => {
      const list = (await (await request.get(`${tcgcsvStub.baseURL}/calendar/v3/calendars/x/events`)).json()) as { items: { summary: string }[] };
      return list.items.map((e) => e.summary);
    };
    const title = unique('E2E Synced');
    const id = await createEvent(page, title, { syncToGoogle: true });
    await expect.poll(written).toContain(title);
    await page.goto(`/app/events/${id}`);
    await expect(page.getByText('In Google Calendar')).toBeVisible();

    const bad = unique(`E2E ${refuseWord}`);
    const refused = await createEvent(page, bad, { syncToGoogle: true });
    await expect
      .poll(async () => ((await (await page.request.get(`/api/events/${refused}`)).json()) as { event: { syncState: string } }).event.syncState)
      .toBe('Failed');
    await page.goto(`/app/events/${refused}`);
    await expect(page.getByText('Google Calendar failed')).toBeVisible();
    await page.getByRole('button', { name: 'Retry sync' }).click();
    // Renamed to something Google takes, it goes through.
    await page.getByRole('button', { name: 'Edit', exact: true }).click();
    const good = unique('E2E Accepted');
    await page.getByRole('dialog', { name: 'Edit event' }).getByLabel('Title').fill(good);
    await page.getByRole('dialog', { name: 'Edit event' }).getByRole('button', { name: 'Save', exact: true }).click();
    await expect.poll(written).toContain(good);

    await page.request.put(`/api/events/${id}/status`, { data: { status: 'Cancelled' } });
    await expect.poll(written).not.toContain(title);
  });

  test('events work on a phone', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    const title = unique('E2E Phone');
    const id = await createEvent(page, title);
    await page.goto(`/app/events/${id}`);
    await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  });
});
