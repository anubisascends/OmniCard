import { test as setup, expect } from './fixtures';
import { pokemon, waitForCatalogJobs } from './catalog';

/**
 * OmniCard Personal's first run: no sign-in, and the Welcome dialog offers to download card data. The
 * `personal` specs need cards, so this downloads Pokémon through it (from the local TCGCSV stub), with
 * "keep up to date" off so no daily update is scheduled. Continuing puts the dialog away for good (user
 * preference `personal.welcome`); that is saved in the background, so wait for it, then check from a
 * fresh browser (the page also keeps a local copy, which would hide a save that never reached the server).
 */
setup('first run: the Welcome dialog downloads Pokémon card data', async ({ page, browser, baseURL }) => {
  setup.setTimeout(240_000);
  await page.goto('/app/');
  const welcome = page.getByRole('dialog', { name: 'Welcome to OmniCard Personal' });
  await expect(welcome).toBeVisible();
  const download = welcome.getByRole('button', { name: 'Download' });
  await expect(download).toBeDisabled();

  await welcome.getByRole('checkbox', { name: pokemon.displayName, exact: true }).check();
  await welcome.getByLabel(/Keep card data and prices up to date/).uncheck();
  const since = Date.now();
  await download.click();
  await expect(welcome.getByText('Downloading card data')).toBeVisible();
  await waitForCatalogJobs(page.request, pokemon.game, ['bulk', 'prices'], since);

  const saved = page.waitForResponse(
    (r) => r.request().method() === 'PUT' && r.url().includes('/api/account/preferences/personal.welcome'),
  );
  await welcome.getByRole('button', { name: 'Continue' }).click();
  expect((await saved).ok()).toBe(true);
  await expect(welcome).toHaveCount(0);

  // The download was a one-off: nothing is scheduled.
  const schedule = await page.request.get('/api/catalog/schedule');
  expect(((await schedule.json()) as { schedule: { enabled: boolean } }).schedule.enabled).toBe(false);

  const fresh = await browser.newContext({ baseURL });
  try {
    const again = await fresh.newPage();
    await again.goto('/app/');
    await expect(again.getByRole('heading', { name: 'Dashboard', level: 4 })).toBeVisible();
    await expect(again.getByRole('dialog', { name: 'Welcome to OmniCard Personal' })).toHaveCount(0);
  } finally {
    await fresh.close();
  }
});
