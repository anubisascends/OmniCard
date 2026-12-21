import { test as setup, expect } from './fixtures';
import { signIn } from './helpers';
import { adminStorageState, adminUser } from './env';
import { loadCatalog, pokemon } from './catalog';

/**
 * Signs the seeded Admin in once per run (the `server` projects start every test from this session) and
 * loads the Pokémon catalog from the local TCGCSV stub, so specs have cards to work with.
 */
setup('sign in as the seeded Admin and load the Pokémon catalog', async ({ page }) => {
  setup.setTimeout(240_000);
  await page.goto('/app/');
  await signIn(page, adminUser.username, adminUser.password);
  await expect(page.getByRole('navigation', { name: 'Main navigation' })).toBeVisible();
  await page.context().storageState({ path: adminStorageState });

  await setup.step('load the Pokémon catalog', async () => {
    await loadCatalog(page.request, pokemon.game);
    const summary = await page.request.get('/api/catalog/summary');
    const games = (await summary.json()) as { game: string; setCount: number }[];
    expect(games.find((g) => g.game === pokemon.game)?.setCount).toBe(Object.keys(pokemon.sets).length);
  });
});
