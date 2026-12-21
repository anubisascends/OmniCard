import { test } from '../fixtures';
import { addFindAndEditACard, setsListPokemon } from '../cardFlows';

/** The same card workflows on SQLite, with the Pokémon data the Welcome dialog downloaded. */
test.describe('cards (Personal)', () => {
  test('Sets lists the downloaded sets', async ({ page }) => {
    await setsListPokemon(page);
  });

  test('a card added to a location is found on Collection and can be edited', async ({ page }) => {
    await addFindAndEditACard(page);
  });
});
