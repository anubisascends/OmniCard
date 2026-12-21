import { expect, type Page } from '@playwright/test';

/** The two-step sign-in screen (AuthGate): username, Continue, password, Sign in. */
export async function signIn(page: Page, username: string, password: string) {
  await page.getByLabel('Username or email').fill(username);
  await page.getByRole('button', { name: 'Continue' }).click();
  await page.getByLabel('Password', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
}

/** The sidebar (SideNav's `<nav aria-label="Main navigation">`). */
export const sideNav = (page: Page) => page.getByRole('navigation', { name: 'Main navigation' });

/** A short unique suffix, so specs running in parallel on one database never collide on names. */
export function unique(prefix: string): string {
  return `${prefix} ${Date.now().toString(36)}${Math.floor(Math.random() * 1296).toString(36)}`;
}

/**
 * Opens a page and waits for its list to load (the GET whose path is `api`), as a person sees the list
 * before adding to it. Don't skip this before a create: TanStack Query keeps a query's first load when it's
 * invalidated mid-flight, so a row added before the list arrived wouldn't show until the next refresh.
 */
export async function openLoaded(page: Page, path: string, api: string) {
  const loaded = page.waitForResponse(
    (r) => r.request().method() === 'GET' && new URL(r.url()).pathname === api && r.ok(),
  );
  await page.goto(path);
  await loaded;
}

/** Picks the top bar's game (kept per browser, in localStorage, so it never leaks into another test). */
export async function pickTopBarGame(page: Page, displayName: string) {
  const game = page.getByRole('banner').getByRole('combobox', { name: 'Game' });
  await game.click();
  // An option holds the name and a favorites button, so it has no accessible name of its own.
  await page.getByRole('option').filter({ has: page.getByText(displayName, { exact: true }) }).click();
  await expect(game).toHaveValue(displayName);
}

/** Makes a storage location through the API (for specs about what happens inside one) and returns its id. */
export async function createLocation(page: Page, name: string, type = 'Box'): Promise<number> {
  const res = await page.request.post('/api/locations', { data: { name, type } });
  expect(res.ok(), `POST /api/locations: ${res.status()} ${await res.text()}`).toBe(true);
  return ((await res.json()) as { id: number }).id;
}
