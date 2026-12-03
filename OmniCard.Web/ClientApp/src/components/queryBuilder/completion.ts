import type { SearchFieldDto, SearchSchemaDto } from '../../api/types';
import { quoteValue } from './queryModel';

/**
 * What the caret is in, for the search box's autocomplete:
 * - `field`: a bare word that could be the start of a field name (`se` → `set:`);
 * - `value`: the value after `field:` / `field>=` … (`set:do` → `set:dom`).
 * `start`/`end` cover the whole token (after any leading `-`), which a completion replaces.
 */
export type CaretToken =
  | { stage: 'field'; start: number; end: number; negated: boolean; prefix: string }
  | {
      stage: 'value';
      start: number;
      end: number;
      negated: boolean;
      field: string;
      op: string;
      prefix: string;
    };

const OP = /^([a-z_][\w]*)(!=|<=|>=|:|=|<|>)(.*)$/is;
const WORD = /^[a-z_]\w*$/i;
const BREAK = /[\s()]/;

/** The token around the caret, or null when the caret isn't in one the autocomplete can help with. */
export function tokenAt(text: string, caret: number): CaretToken | null {
  if (caret < 0 || caret > text.length) return null;
  // Inside an open quote ("red bin|), the token began before that quote.
  const quotesBefore = (text.slice(0, caret).match(/"/g) ?? []).length;
  const inQuote = quotesBefore % 2 === 1;
  let start = inQuote ? text.lastIndexOf('"', caret - 1) : caret;
  while (start > 0 && !BREAK.test(text[start - 1])) start--;
  let end = caret;
  if (inQuote) {
    const close = text.indexOf('"', caret);
    end = close < 0 ? text.length : close + 1;
  } else {
    while (end < text.length && !BREAK.test(text[end]) && text[end] !== '"') end++;
    // A value that opens a quote after the caret (set:|"x") — leave it alone.
    if (text[end] === '"') return null;
  }

  let raw = text.slice(start, caret);
  let negated = false;
  if (raw.startsWith('-')) {
    negated = true;
    raw = raw.slice(1);
    start++;
  }
  if (!raw) return null;

  const m = OP.exec(raw);
  if (m) {
    const prefix = m[3].replace(/^"/, '').replace(/"$/, '');
    return { stage: 'value', start, end, negated, field: m[1].toLowerCase(), op: m[2], prefix };
  }
  if (WORD.test(raw) && !inQuote && !/^or$/i.test(raw)) return { stage: 'field', start, end, negated, prefix: raw };
  return null;
}

/** A field the token resolves to (by canonical name or alias). */
export function fieldForAlias(schema: SearchSchemaDto | undefined, alias: string): SearchFieldDto | undefined {
  const a = alias.toLowerCase();
  return schema?.fields.find((f) => f.canonical === a || f.aliases.some((x) => x.toLowerCase() === a));
}

/** One field suggestion: the alias the user is typing towards, and its field. */
export interface FieldSuggestion {
  alias: string;
  field: SearchFieldDto;
}

/** Fields whose name (or an alias) starts with the prefix; one entry per field, canonical name first. */
export function suggestFields(schema: SearchSchemaDto | undefined, prefix: string, max = 8): FieldSuggestion[] {
  const p = prefix.toLowerCase();
  const out: FieldSuggestion[] = [];
  for (const f of schema?.fields ?? []) {
    // foil: is the old spelling of is:foil.
    if (f.canonical === 'foil') continue;
    const alias = f.canonical.startsWith(p) ? f.canonical : f.aliases.find((a) => a.toLowerCase().startsWith(p));
    if (alias) out.push({ alias, field: f });
  }
  // Exact and canonical matches first, then shorter names.
  out.sort(
    (a, b) =>
      Number(b.alias.toLowerCase() === p) - Number(a.alias.toLowerCase() === p) ||
      Number(b.alias === b.field.canonical) - Number(a.alias === a.field.canonical) ||
      a.alias.length - b.alias.length ||
      a.alias.localeCompare(b.alias),
  );
  return out.slice(0, max);
}

/** The exact value first, then values (or labels) starting with the prefix, a word of the label, then anywhere. */
export function suggestValues<T extends { value: string; label: string }>(options: T[], prefix: string, max = 10): T[] {
  const p = prefix.toLowerCase();
  if (!p) return options.slice(0, max);
  const exact: T[] = [];
  const starts: T[] = [];
  const words: T[] = [];
  const contains: T[] = [];
  for (const o of options) {
    const v = o.value.toLowerCase();
    const l = o.label.toLowerCase();
    if (v === p) exact.push(o);
    else if (v.startsWith(p) || l.startsWith(p)) starts.push(o);
    else if (l.split(/[\s(]+/).some((w) => w.startsWith(p))) words.push(o);
    else if (v.includes(p) || l.includes(p)) contains.push(o);
  }
  const all = [...exact, ...starts, ...words, ...contains];
  // Nothing left to complete when the only match is what's already typed.
  if (all.length === 1 && all[0].value.toLowerCase() === p) return [];
  return all.slice(0, max);
}

/** The operator a completed field name gets. */
export const opFor = (f: SearchFieldDto) => (f.ops.includes(':') || f.ops.length === 0 ? ':' : f.ops[0]);

/** The text and caret after completing a field name: `se|` → `set:|`. */
export function completeField(text: string, token: CaretToken, s: FieldSuggestion): { text: string; caret: number } {
  const insert = `${s.alias}${opFor(s.field)}`;
  return {
    text: text.slice(0, token.start) + insert + text.slice(token.end),
    caret: token.start + insert.length,
  };
}

/** The text and caret after completing a value: `set:do|` → `set:dom |` (quoted when it has spaces). */
export function completeValue(text: string, token: CaretToken & { stage: 'value' }, value: string): { text: string; caret: number } {
  const insert = `${token.field}${token.op}${quoteValue(value)}`;
  const rest = text.slice(token.end);
  const spacer = rest.startsWith(' ') || rest.startsWith(')') ? '' : ' ';
  return {
    text: text.slice(0, token.start) + insert + spacer + rest,
    caret: token.start + insert.length + (spacer ? 1 : 0),
  };
}
