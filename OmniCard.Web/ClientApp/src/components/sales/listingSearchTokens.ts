/**
 * The Listings search's own `field:value` tokens (`channel:ebay`, `status:picked`), read and written so
 * the Channel / Status filter boxes and the search text stay one thing — and a saved view keeps them.
 * Only plain (not negated) tokens are touched; the server also accepts `-channel:` / `-status:`.
 */
const tokenPattern = (field: string, flags: string) => new RegExp(`(^|\s)${field}:("[^"]*"|\S+)`, flags);

/** The value of the first plain `field:` token in `q` (quotes removed), or null. */
export function readSearchToken(q: string, field: string): string | null {
  const m = q.match(tokenPattern(field, 'i'));
  return m ? m[2].replace(/^"|"$/g, '') : null;
}

/** `q` with every plain `field:` token removed and, when `value` is given, one `field:value` appended. */
export function writeSearchToken(q: string, field: string, value: string | null): string {
  const rest = q.replace(tokenPattern(field, 'gi'), ' ').replace(/\s+/g, ' ').trim();
  if (!value) return rest;
  const token = `${field}:${/\s/.test(value) ? `"${value}"` : value}`;
  return rest ? `${rest} ${token}` : token;
}
