import { test, expect } from '../fixtures';
import { openLoaded, sideNav, unique } from '../helpers';

test.describe('sales', () => {
  test('the Orders board shows every status column', async ({ page }) => {
    await page.goto('/app/sales');

    await expect(page).toHaveURL(/\/app\/sales\/orders$/);
    for (const status of ['Created', 'Packed', 'Shipped', 'Completed', 'Cancelled']) {
      await expect(page.getByRole('heading', { name: status, level: 6 })).toBeVisible();
    }
  });

  test('a new customer is saved and listed', async ({ page }) => {
    const name = unique('E2E Customer');
    await page.goto('/app/');
    await sideNav(page).getByRole('button', { name: 'Sales' }).click();
    // Wait for the customer list before adding one (see openLoaded).
    const loaded = page.waitForResponse((r) => r.request().method() === 'GET' && new URL(r.url()).pathname === '/api/customers');
    await sideNav(page).getByRole('link', { name: 'Customers' }).click();
    await expect(page).toHaveURL(/\/app\/sales\/customers$/);
    await loaded;

    const main = page.getByRole('main');
    await main.getByRole('button', { name: /New customer|Add customer/ }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('textbox', { name: 'Name' }).fill(name);
    await dialog.getByRole('button', { name: /^(Save|Create|Add)$/ }).click();
    await expect(dialog).toHaveCount(0);

    await expect(main.getByText(name).first()).toBeVisible();
  });

  test('store credit is given with a reason, spent at the register, and comes back when the payment is voided', async ({ page }) => {
    const name = unique('E2E Credit');
    const made = await page.request.post('/api/customers', { data: { name } });
    expect(made.ok(), await made.text()).toBe(true);
    const { id } = (await made.json()) as { id: number };

    // Sales ▸ Customers: $45 for a trade-in, then $5 off again.
    await openLoaded(page, '/app/sales/customers', '/api/customers');
    const row = page.getByRole('row').filter({ hasText: name });
    await row.getByRole('button', { name: '$0.00' }).click();
    const dialog = page.getByRole('dialog', { name: `Store credit — ${name}` });
    await dialog.getByLabel('Amount').fill('45');
    await expect(dialog.getByRole('button', { name: 'Add credit' })).toBeDisabled();
    await dialog.getByRole('combobox', { name: 'For' }).click();
    await page.getByRole('option', { name: 'Trade-in / buylist' }).click();
    await dialog.getByLabel(/^Reason/).fill('Old binder');
    await dialog.getByRole('button', { name: 'Add credit' }).click();
    await expect(dialog.getByRole('row').filter({ hasText: 'Old binder' })).toContainText('Trade-in / buylist');
    await dialog.getByRole('button', { name: 'Deduct', exact: true }).click();
    await dialog.getByLabel('Amount').fill('5');
    await dialog.getByLabel(/^Reason/).fill('Counted twice');
    await dialog.getByRole('button', { name: 'Deduct credit' }).click();
    await expect(dialog.getByRole('row').filter({ hasText: 'Counted twice' })).toContainText('$40.00');
    await dialog.getByLabel('Search reason, staff or order number').fill('binder');
    await expect(dialog.getByRole('row').filter({ hasText: 'Counted twice' })).toHaveCount(0);
    await expect(dialog.getByRole('row').filter({ hasText: 'Old binder' })).toBeVisible();
    await dialog.getByRole('button', { name: 'Close' }).click();

    // A ticket of $60 for them, picked up at the register.
    const cart = await (await page.request.post('/api/counter/carts', { data: { siteId: 1 } })).json();
    const theirs = await page.request.put(`/api/counter/carts/${cart.id}/customer`, { data: { customerId: id } });
    expect(theirs.ok(), await theirs.text()).toBe(true);
    const rung = await page.request.post(`/api/counter/carts/${cart.id}/ad-hoc`, { data: { departmentId: 3, unitPrice: 60, quantity: 1 } });
    expect(rung.ok(), await rung.text()).toBe(true);
    await page.addInitScript((cartId) => localStorage.setItem('omnicard.counter.cart.1', String(cartId)), cart.id as number);
    await page.goto('/app/register');
    const credit = page.getByRole('region', { name: 'Available store credit' });
    await expect(credit).toContainText('$40.00');

    // Part of it from the keypad, the rest in one tap.
    await credit.getByRole('button', { name: 'Other amount' }).click();
    const partial = page.getByRole('dialog', { name: 'Partial payment' });
    await expect(partial.getByRole('button', { name: 'Store credit ($40.00)' })).toHaveAttribute('aria-pressed', 'true');
    await partial.getByRole('button', { name: '25%' }).click();
    await partial.getByRole('button', { name: 'Take $15.00' }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Keep working on this ticket' }).click();
    await credit.getByRole('button', { name: 'Apply $25.00 store credit' }).click();
    await expect(credit).toContainText('$0.00');
    await expect(page.getByRole('button', { name: 'Pay $20.00' })).toBeVisible();

    // Voiding one puts it back, as its own entry.
    await page.getByRole('button', { name: 'Void', exact: true }).last().click();
    await page.getByRole('dialog').getByRole('button', { name: 'Void payment' }).click();
    await expect(credit).toContainText('$25.00');
    const ledger = await (await page.request.get(`/api/customers/${id}/credit`)).json();
    expect(ledger.balance).toBe(25);
    expect(ledger.entries.map((e: { type: string; amount: number }) => [e.type, e.amount])).toEqual([
      ['OrderVoidReversal', 25],
      ['OrderRedemption', -25],
      ['OrderRedemption', -15],
      ['ManualAdjustment', -5],
      ['TradeInBuylist', 45],
    ]);
  });
});
