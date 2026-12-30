import fs from 'node:fs/promises';
import { test, expect } from '../fixtures';
import { unique } from '../helpers';
import type { Page } from '@playwright/test';

/** Removes a box that cost `cost` from stock on `day`: the only thing in that day's journal. */
async function writeOffOn(page: Page, day: string, cost: number) {
  const post = async (path: string, data: unknown) => {
    const res = await page.request.post(path, { data });
    expect(res.ok(), `POST ${path}: ${res.status()} ${await res.text()}`).toBe(true);
    return (await res.json()) as { id: number };
  };
  const product = await post('/api/inventory/products', { name: unique('E2E Ledger Box'), game: 'Pokemon', category: 'Box' });
  const lot = await post(`/api/inventory/products/${product.id}/lots`, { quantity: 1, unitCost: cost });
  await post('/api/inventory/write-offs', { lotId: lot.id, quantity: 1, reason: 'Stolen', occurredAt: `${day}T18:00:00Z` });
}

/** Opens a report for one day. */
async function openForDay(page: Page, report: string, day: string) {
  await page.goto(`/app/reports/${report}`);
  await page.getByLabel('From', { exact: true }).fill(day);
  await page.getByLabel('To', { exact: true }).fill(day);
}

test.describe('accounting', () => {
  test('a day is exported once, warned about the second time, and Xero needs account codes', async ({ page }) => {
    // A day of its own, so no other test's sales are in it.
    const day = new Date(Date.UTC(2005, 0, 1 + Math.floor(Math.random() * 5000))).toISOString().slice(0, 10);
    await writeOffOn(page, day, 42.5);
    await openForDay(page, 'accounting-export', day);
    const main = page.getByRole('main');
    const pickFormat = async (name: string) => {
      await main.getByRole('combobox', { name: 'File format' }).click();
      await page.getByRole('option', { name }).click();
    };
    await pickFormat('QuickBooks Online (CSV)');

    // The preview: both sides of the entry, balanced.
    const totals = main.getByTestId('journal-totals');
    await expect(totals).toContainText('Total debits: $42.50');
    await expect(totals).toContainText('Total credits: $42.50');
    await expect(totals).toContainText('Balanced');
    await expect(main.getByRole('row').filter({ hasText: 'Inventory Shrinkage & Write-Offs' })).toContainText('$42.50');

    const download = page.waitForEvent('download');
    await main.getByRole('button', { name: 'Export', exact: true }).click();
    const file = await download;
    expect(file.suggestedFilename()).toBe(`journal-quickbooks-${day}-to-${day}.csv`);
    const lines = (await fs.readFile(await file.path(), 'utf8')).trim().split(/\r?\n/);
    expect(lines[0]).toBe('JournalNo,JournalDate,AccountName,Debits,Credits,Description,Name');
    expect(lines).toHaveLength(3);

    // Now it counts as exported.
    await expect(main.getByText(/Some of these dates were exported before/)).toBeVisible();
    await main.getByRole('button', { name: 'Export again' }).click();
    const again = page.getByRole('dialog', { name: 'Export these dates again?' });
    await again.getByRole('button', { name: 'Cancel' }).click();
    await expect(again).toHaveCount(0);
    await main.getByRole('checkbox', { name: 'Only dates not exported yet' }).check();
    await expect(main.getByText('Every date in this range has been exported already.')).toBeVisible();
    await main.getByRole('checkbox', { name: 'Only dates not exported yet' }).uncheck();

    // Xero goes by account code: none are set yet.
    await pickFormat('Xero (CSV)');
    await expect(main.getByText(/Xero needs an account code for: Inventory Asset, Inventory Shrinkage & Write-Offs/)).toBeVisible();
    await expect(main.getByRole('button', { name: 'Export again' })).toBeDisabled();

    await main.getByRole('link', { name: 'Chart of accounts' }).first().click();
    await expect(page).toHaveURL(/\/app\/settings\/accounting$/);
    await main.getByRole('textbox', { name: 'Inventory Asset: Code' }).fill('1400');
    await main.getByRole('textbox', { name: 'Inventory Shrinkage & Write-Offs: Code' }).fill('5100');
    await main.getByRole('button', { name: 'Save' }).click();
    await expect(main.getByRole('button', { name: 'Save' })).toBeDisabled();
    await expect(main.getByRole('textbox', { name: 'Inventory Asset: Code' })).toHaveValue('1400');

    await openForDay(page, 'accounting-export', day);
    await expect(main.getByRole('row').filter({ hasText: 'Inventory Asset' })).toContainText('1400');
    await expect(main.getByText(/Xero needs an account code/)).toHaveCount(0);
    await expect(main.getByRole('button', { name: 'Export again' })).toBeEnabled();
  });

  test('the sales tax report shows a sale and downloads as CSV', async ({ page }) => {
    const cart = (await (await page.request.post('/api/counter/carts', { data: { siteId: 1 } })).json()) as { id: number };
    const rung = await page.request.post(`/api/counter/carts/${cart.id}/ad-hoc`, { data: { departmentId: 3, unitPrice: 60, quantity: 1 } });
    expect(rung.ok(), await rung.text()).toBe(true);
    const { total } = (await rung.json()) as { total: number };
    const paid = await page.request.post(`/api/counter/carts/${cart.id}/complete`, {
      data: { expectedTotal: total, payments: [{ tender: 'Cash', amount: total }] },
    });
    expect(paid.ok(), await paid.text()).toBe(true);

    await page.goto('/app/reports/sales-tax');
    const main = page.getByRole('main');
    await expect(main.getByText('Net sales tax due')).toBeVisible();
    await expect(main.getByRole('table', { name: 'By site and rate' }).getByRole('row').last()).toContainText('Total');
    await expect(main.getByRole('table', { name: 'By department' }).getByRole('row').filter({ hasText: 'Accessories & Supplies' })).toBeVisible();

    const download = page.waitForEvent('download');
    await main.getByRole('link', { name: 'Export CSV' }).click();
    const text = await fs.readFile(await (await download).path(), 'utf8');
    expect(text).toContain('Section,Name,Rate %,Gross sales');
    expect(text).toContain('Department,Accessories & Supplies');
  });
});
