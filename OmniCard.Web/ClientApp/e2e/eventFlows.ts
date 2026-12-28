import { expect, type Page } from '@playwright/test';

/** Makes a published event through the API, `days` from now, and returns its id. */
export async function createEvent(page: Page, title: string, patch: Record<string, unknown> = {}, days = 3): Promise<number> {
  // Event times are the store's own time.
  const settings = (await (await page.request.get('/api/events/settings')).json()) as { timeZoneId: string | null; serverTimeZone: string };
  const local = new Intl.DateTimeFormat('sv-SE', {
    timeZone: settings.timeZoneId ?? settings.serverTimeZone,
    dateStyle: 'short',
    timeStyle: 'short',
  });
  const at = (hours: number) => local.format(Date.now() + days * 86_400_000 + hours * 3_600_000).replace(' ', 'T');
  const res = await page.request.post('/api/events', {
    data: { siteId: 1, title, eventType: 'Tournament', startsAtLocal: at(0), endsAtLocal: at(4), publish: true, ...patch },
  });
  expect(res.ok(), `POST /api/events: ${res.status()} ${await res.text()}`).toBe(true);
  return ((await res.json()) as number[])[0];
}

export async function createCustomer(page: Page, name: string, credit = 0): Promise<{ id: number; email: string }> {
  const email = `${name.replace(/\W+/g, '-').toLowerCase()}@example.com`;
  const res = await page.request.post('/api/customers', { data: { name, email } });
  expect(res.ok(), `POST /api/customers: ${res.status()}`).toBe(true);
  const { id } = (await res.json()) as { id: number };
  if (credit > 0) {
    const given = await page.request.post(`/api/customers/${id}/credit`, { data: { amount: credit, reason: 'E2E', type: 'ManualAdjustment' } });
    expect(given.ok(), `POST credit: ${given.status()}`).toBe(true);
  }
  return { id, email };
}
