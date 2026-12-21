import { test } from '../fixtures';
import { addFindAndEditACard, setsListPokemon } from '../cardFlows';

/** Cards from the Pokémon catalog the `setup` project loaded from the TCGCSV stub. */
test.describe('cards', () => {
  test('Sets lists the downloaded sets', async ({ page }) => {
    await setsListPokemon(page);
  });

  test('a card added to a location is found on Collection and can be edited', async ({ page }) => {
    await addFindAndEditACard(page);
  });
});
