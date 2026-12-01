// Search used by the location picker: every typed word must appear, in any order, in the location's name or
// in its other details (site, game, type, lane names), and the closest name matches rank first.

/** Case- and accent-insensitive ("pokemon" finds Pokémon). */
export const fold = (s: string) =>
  s
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .trim();

const isWordChar = (c: string | undefined) => !!c && /[\p{L}\p{N}]/u.test(c);

/** True when `token` occurs in `text` at the start of a word. */
function startsWord(text: string, token: string): boolean {
  for (let i = text.indexOf(token); i >= 0; i = text.indexOf(token, i + 1)) if (!isWordChar(text[i - 1])) return true;
  return false;
}

/**
 * How well a location matches `query`, lower is better, or null when it doesn't match. Every word of the
 * query must be found in `name` or in `details`:
 * 0 = the name starts with the whole query, 1 = each word starts a word of the name,
 * 2 = each word is somewhere in the name, 3 = some words are only in the details.
 */
export function locationMatchScore(name: string, details: string, query: string): number | null {
  const q = fold(query);
  if (!q) return 0;
  const n = fold(name);
  const d = fold(details);
  let allStartWords = true;
  let allInName = true;
  for (const token of q.split(/\s+/)) {
    if (n.includes(token)) {
      if (!startsWord(n, token)) allStartWords = false;
    } else if (d.includes(token)) {
      allStartWords = false;
      allInName = false;
    } else return null;
  }
  if (n.startsWith(q)) return 0;
  if (allStartWords) return 1;
  if (allInName) return 2;
  return 3;
}
