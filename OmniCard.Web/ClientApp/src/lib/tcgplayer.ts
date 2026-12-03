/**
 * "View on TCGplayer" links. Every card view hands over what it knows about the printing; the server
 * (`GET /api/tcgplayer/go`) looks the catalog row up and redirects to the TCGplayer product page, or to
 * a name + set search when TCGplayer has no product for it. The link is a plain URL, so it opens in a
 * new tab like any other link (middle-click and "open in new window" included).
 */
export interface TcgCardRef {
  /** Enum name ("Mtg", "OnePiece", …) or its number. */
  game: string | number;
  /** The catalog card id. */
  gameCardId?: string | null;
  name?: string | null;
  setName?: string | null;
  /** With `foilType` "Etched" an MTG etched foil, which TCGplayer lists as its own product. */
  isFoil?: boolean | null;
  foilType?: string | null;
}

/** The link for a card, or null when there's nothing to look it up by. */
export function tcgPlayerHref(card: TcgCardRef | null | undefined): string | null {
  if (!card || card.game === '' || card.game == null) return null;
  if (!card.gameCardId && !card.name) return null;
  const params = new URLSearchParams({ game: String(card.game) });
  if (card.gameCardId) params.set('id', card.gameCardId);
  if (card.name) params.set('name', card.name);
  if (card.setName) params.set('set', card.setName);
  if (card.isFoil && card.foilType?.toLowerCase().includes('etched')) params.set('etched', 'true');
  return `/api/tcgplayer/go?${params}`;
}
