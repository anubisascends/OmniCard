/**
 * Card workflows both editions share (the Server and Personal specs run them against their own
 * database): they need the Pokémon catalog the setup projects load (see catalog.ts).
 */
import { expect, type Page } from '@playwright/test';
import { pokemon } from './catalog';
import { createLocation, pickTopBarGame, unique } from './helpers';

/** Sets offers the catalog's sets for the picked game and lists a set's cards. */
export async function setsListPokemon(page: Page) {
  await page.goto('/app/sets');
  await pickTopBarGame(page, pokemon.displayName);
  const main = page.getByRole('main');
  await main.getByRole('combobox', { name: 'Set' }).click();
  const options = page.getByRole('option');
  for (const set of Object.values(pokemon.sets)) await expect(options.filter({ hasText: set.name })).toHaveCount(1);
  await options.filter({ hasText: pokemon.sets.mew.name }).click();
  await expect(main.getByText(pokemon.bulbasaur.name).first()).toBeVisible();
  await expect(main.getByText(pokemon.charizardEx.name).first()).toBeVisible();
}

/**
 * Adds a catalog card to a new box through Add card, finds it with a `loc:` search on Collection, and
 * edits its condition there. Checks the market value on the way, which only the prices job fills in.
 */
export async function addFindAndEditACard(page: Page) {
  const box = unique('E2E Cards');
  const id = await createLocation(page, box);
  const card = pokemon.bulbasaur;

  await page.goto('/app/');
  await pickTopBarGame(page, pokemon.displayName);

  // Add 2× Bulbasaur from the catalog.
  await page.goto(`/app/location/${id}`);
  const main = page.getByRole('main');
  await expect(main.getByText(box).first()).toBeVisible();
  await main.getByRole('button', { name: 'Add card', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: `Add card to ${box}` });
  await expect(dialog.getByRole('combobox', { name: 'Game' })).toHaveValue(pokemon.displayName);
  await dialog.getByRole('combobox', { name: 'Name or number' }).fill('Bulbasaur');
  await dialog.getByRole('button').filter({ hasText: `${card.set} · #${card.number}` }).click();
  await dialog.getByRole('spinbutton', { name: /^Quantity/ }).fill('2');
  await dialog.getByRole('button', { name: 'Add card', exact: true }).click();
  await expect(dialog.getByText(`Added 2 cards to ${box}.`)).toBeVisible();
  await dialog.getByRole('button', { name: 'Done' }).click();
  await expect(dialog).toHaveCount(0);

  // On the location: the copies, worth 2 × $0.20 (Normal market price).
  await expect(main.getByText('2 cards · $0.40 market')).toBeVisible();
  await expect(main.getByRole('row').filter({ hasText: card.name })).toBeVisible();

  // Collection finds it by location.
  await page.goto('/app/collection');
  const search = main.getByRole('textbox', { name: /^Search/ });
  await search.fill(`loc:"${box}"`);
  await search.press('Enter');
  const row = main.getByRole('row').filter({ hasText: card.name });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText('NM');

  // Edit it: LP instead of NM.
  await row.getByRole('gridcell').first().click();
  const drawer = page.getByRole('presentation').filter({ has: page.getByRole('heading', { name: card.name }) }).last();
  await expect(drawer.getByText('Market $0.20')).toBeVisible();
  await drawer.getByRole('combobox', { name: 'Condition' }).click();
  await page.getByRole('option', { name: 'LP', exact: true }).click();
  await drawer.getByRole('button', { name: 'Save' }).click();
  await expect(drawer).toHaveCount(0);
  await expect(row).toContainText('LP');
}
