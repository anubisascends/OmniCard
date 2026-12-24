import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  clampSize,
  cleanFavorites,
  gameInitials,
  gameSections,
  matchesGame,
  matchesText,
  parseSize,
  sortGames,
  toggleFavorite,
} from '../src/lib/gameSelector.ts';

const GAMES = [
  { id: 'Mtg', displayName: 'Magic: The Gathering' },
  { id: 'OnePiece', displayName: 'One Piece TCG' },
  { id: 'Riftbound', displayName: 'Riftbound' },
  { id: 'Pokemon', displayName: 'Pokémon' },
  { id: 'YuGiOh', displayName: 'Yu-Gi-Oh!' },
  { id: 'FinalFantasy', displayName: 'Final Fantasy TCG' },
  { id: 'Cyberpunk', displayName: 'Cyberpunk TCG' },
  { id: 'Lorcana', displayName: 'Disney Lorcana' },
  { id: 'StarWarsUnlimited', displayName: 'Star Wars: Unlimited' },
  { id: 'UnionArena', displayName: 'Union Arena' },
  { id: 'FleshAndBlood', displayName: 'Flesh and Blood' },
  { id: 'Gundam', displayName: 'Gundam Card Game' },
  { id: 'Sorcery', displayName: 'Sorcery: Contested Realm' },
  { id: 'Digimon', displayName: 'Digimon Card Game' },
  { id: 'DragonBallSuper', displayName: 'Dragon Ball Super CCG' },
];
const byId = (id: string) => GAMES.find((g) => g.id === id)!;
const names = (gs: { displayName: string }[]) => gs.map((g) => g.displayName);

test('games sort A–Z by display name, ignoring case and accents', () => {
  assert.deepEqual(names(sortGames(GAMES, 'en-US')), [
    'Cyberpunk TCG',
    'Digimon Card Game',
    'Disney Lorcana',
    'Dragon Ball Super CCG',
    'Final Fantasy TCG',
    'Flesh and Blood',
    'Gundam Card Game',
    'Magic: The Gathering',
    'One Piece TCG',
    'Pokémon',
    'Riftbound',
    'Sorcery: Contested Realm',
    'Star Wars: Unlimited',
    'Union Arena',
    'Yu-Gi-Oh!',
  ]);
  assert.deepEqual(names(sortGames([{ id: 'b', displayName: 'beta' }, { id: 'a', displayName: 'Alpha' }], 'en-US')), ['Alpha', 'beta']);
  // The input is left alone.
  assert.equal(GAMES[0].id, 'Mtg');
});

test('the short name comes from each word, keeping abbreviations whole', () => {
  assert.equal(gameInitials('Magic: The Gathering'), 'mtg');
  assert.equal(gameInitials('One Piece TCG'), 'optcg');
  assert.equal(gameInitials('Yu-Gi-Oh!'), 'ygo');
  assert.equal(gameInitials('Flesh and Blood'), 'fab');
  assert.equal(gameInitials('Star Wars: Unlimited'), 'swu');
  assert.equal(gameInitials('Final Fantasy TCG'), 'fftcg');
  assert.equal(gameInitials('Pokémon'), 'p');
});

test('a search finds names anywhere, ids, short names and ignores case, accents and punctuation', () => {
  const found = (q: string) => GAMES.filter((g) => matchesGame(g, q)).map((g) => g.id);
  assert.deepEqual(found('magic'), ['Mtg']);
  assert.deepEqual(found('MTG'), ['Mtg']);
  assert.deepEqual(found('optcg'), ['OnePiece']);
  assert.deepEqual(found('poke'), ['Pokemon']);
  assert.deepEqual(found('yugioh'), ['YuGiOh']);
  assert.deepEqual(found('ygo'), ['YuGiOh']);
  assert.deepEqual(found('swu'), ['StarWarsUnlimited']);
  assert.deepEqual(found('fab'), ['FleshAndBlood']);
  assert.deepEqual(found('  '), GAMES.map((g) => g.id));
  assert.deepEqual(found('digi'), ['Digimon']);
  assert.deepEqual(found('dcg'), ['Digimon']);
  assert.deepEqual(found('dbs'), ['DragonBallSuper']);
  assert.deepEqual(found('dragonball'), ['DragonBallSuper']);
  assert.deepEqual(found('vanguard'), []);
  assert.ok(found('tcg').includes('Cyberpunk') && found('tcg').includes('OnePiece'));
  assert.ok(!matchesGame(byId('Mtg'), '!!'));
});

test('a plain option matches by its text', () => {
  assert.ok(matchesText('All Games', 'all'));
  assert.ok(matchesText('All Games', ''));
  assert.ok(!matchesText('All Games', 'magic'));
});

test('favorites come first A–Z, then the rest A–Z, both narrowed by the search', () => {
  const all = gameSections(GAMES, ['YuGiOh', 'Mtg'], '', 'en-US');
  assert.deepEqual(names(all.favorites), ['Magic: The Gathering', 'Yu-Gi-Oh!']);
  assert.equal(all.others.length, GAMES.length - 2);
  assert.ok(!all.others.some((g) => g.id === 'Mtg' || g.id === 'YuGiOh'));
  assert.equal(all.others[0].displayName, 'Cyberpunk TCG');

  const tcg = gameSections(GAMES, ['OnePiece'], 'tcg', 'en-US');
  assert.deepEqual(names(tcg.favorites), ['One Piece TCG']);
  assert.deepEqual(names(tcg.others), ['Cyberpunk TCG', 'Final Fantasy TCG']);

  const none = gameSections(GAMES, [], 'magic', 'en-US');
  assert.deepEqual(none.favorites, []);
  assert.deepEqual(names(none.others), ['Magic: The Gathering']);
});

test('stored favorites are cleaned: strings of known games, once each', () => {
  assert.deepEqual(cleanFavorites(['Mtg', 'Mtg', 7, null, '', 'Gone', 'Pokemon'], GAMES), ['Mtg', 'Pokemon']);
  assert.deepEqual(cleanFavorites(['Gone'], undefined), ['Gone']); // List not loaded yet: keep them.
  assert.deepEqual(cleanFavorites('Mtg', GAMES), []);
  assert.deepEqual(cleanFavorites(undefined, GAMES), []);
});

test('toggling a favorite adds or removes it', () => {
  assert.deepEqual(toggleFavorite(['Mtg'], 'Pokemon'), ['Mtg', 'Pokemon']);
  assert.deepEqual(toggleFavorite(['Mtg', 'Pokemon'], 'Mtg'), ['Pokemon']);
});

test('a saved size is kept within the minimum and the window', () => {
  const desktop = { width: 1920, height: 1080 };
  assert.deepEqual(clampSize({ width: 400, height: 500 }, desktop), { width: 400, height: 500 });
  assert.deepEqual(clampSize({ width: 100, height: 50 }, desktop), { width: 240, height: 200 });
  // Saved on a big monitor, opened on a phone: it fits the phone.
  assert.deepEqual(clampSize({ width: 1500, height: 1000 }, { width: 390, height: 844 }), { width: 358, height: 812 });
  // A window smaller than the minimum wins over it.
  assert.deepEqual(clampSize({ width: 300, height: 300 }, { width: 200, height: 150 }), { width: 168, height: 118 });
});

test('a stored size is read back only when it is one', () => {
  assert.deepEqual(parseSize('{"width":320,"height":400}'), { width: 320, height: 400 });
  assert.equal(parseSize(null), null);
  assert.equal(parseSize('not json'), null);
  assert.equal(parseSize('{"width":"320","height":400}'), null);
  assert.equal(parseSize('{"width":0,"height":400}'), null);
  assert.equal(parseSize('[1,2]'), null);
});
