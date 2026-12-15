import type { SearchSchemaDto } from '../../api/types';

/**
 * A starter search. It's offered only where it can work: every field in `fields` is one the box offers,
 * any `flag` is one of its `is:` values, and `games` (when set) includes the box's game. Names come from
 * `search.builder.templates.<id>`.
 */
export interface QueryTemplate {
  id: string;
  query: () => string;
  fields: string[];
  flag?: string;
  games?: string[];
}

const pad = (n: number) => String(n).padStart(2, '0');

export const QUERY_TEMPLATES: QueryTemplate[] = [
  // Value
  { id: 'valuable', query: () => 'price>=10', fields: ['price'] },
  { id: 'cheap', query: () => 'price<0.25', fields: ['price'] },
  { id: 'bulk', query: () => 'is:bulk', fields: ['is'], flag: 'bulk' },
  { id: 'leftBulk', query: () => 'loc:Bulk -is:bulk', fields: ['location', 'is'], flag: 'bulk' },
  // The copy
  { id: 'foils', query: () => 'is:foil', fields: ['is'], flag: 'foil' },
  { id: 'notNearMint', query: () => '-cond:nm', fields: ['condition'] },
  { id: 'notEnglish', query: () => '-lang:en', fields: ['lang'] },
  { id: 'addedThisYear', query: () => `date>=${new Date().getFullYear()}`, fields: ['date'] },
  {
    id: 'addedThisMonth',
    query: () => {
      const d = new Date();
      return `date>=${d.getFullYear()}-${pad(d.getMonth() + 1)}`;
    },
    fields: ['date'],
  },
  { id: 'missing', query: () => 'is:missing', fields: ['is'], flag: 'missing' },
  { id: 'buyList', query: () => 'is:buylist', fields: ['is'], flag: 'buylist' },
  // Listings
  { id: 'onEbay', query: () => 'channel:ebay', fields: ['channel'] },
  { id: 'onTcgplayer', query: () => 'channel:tcgplayer', fields: ['channel'] },
  { id: 'picked', query: () => 'status:picked', fields: ['status'] },
  // Magic
  { id: 'raresAndUp', query: () => 'r>=rare', fields: ['rarity'], games: ['Mtg'] },
  { id: 'mythics', query: () => 'r:mythic', fields: ['rarity'], games: ['Mtg'] },
  { id: 'commanders', query: () => 'is:commander', fields: ['is'], flag: 'commander' },
  { id: 'reserved', query: () => 'is:reserved', fields: ['is'], flag: 'reserved' },
  { id: 'commanderLegal', query: () => 'format:commander', fields: ['format'] },
  { id: 'modernStaples', query: () => 'format:modern price>=5', fields: ['format', 'price'] },
  { id: 'cheapCreatures', query: () => 'type:creature cmc<=2', fields: ['type', 'cmc'], games: ['Mtg'] },
];

/** The templates a box offers for its fields and game. */
export function templatesFor(schema: SearchSchemaDto | undefined, game: string | undefined): QueryTemplate[] {
  if (!schema) return [];
  const fields = new Map(schema.fields.map((f) => [f.canonical, f]));
  return QUERY_TEMPLATES.filter(
    (tpl) =>
      tpl.fields.every((f) => fields.has(f)) &&
      (!tpl.flag || (fields.get('is')?.choices ?? []).some((c) => c.toLowerCase() === tpl.flag)) &&
      (!tpl.games || (!!game && tpl.games.includes(game))),
  );
}
